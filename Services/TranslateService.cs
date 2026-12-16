using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SnapLite.Services;

/// <summary>把 OCR 出来的文字翻成另一种语言。用 MyMemory 的公开接口，不需要 key。</summary>
public static class TranslateService
{
    private const string Endpoint = "https://api.mymemory.translated.net/get";
    private const int ChunkSize = 480;   // 接口按 q 长度限流，500 字符以内最稳

    private static readonly HttpClient Http = CreateClient();

    private static readonly Regex HasCjk = new(@"[\u3400-\u9fff\u3040-\u30ff]", RegexOptions.Compiled);

    /// <summary>原文是中日文就译成英文，否则译成中文——最符合截图翻译的使用场景。</summary>
    public static string GuessTarget(string text) => HasCjk.IsMatch(text) ? "en" : "zh-CN";

    public static string Describe(string code) => code switch
    {
        "zh-CN" => "中文",
        "en" => "English",
        "ja" => "日本語",
        _ => code
    };

    /// <summary>逐段翻译，保留原来的换行结构。</summary>
    public static async Task<string> TranslateAsync(string text, string target, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        string source = HasCjk.IsMatch(text) ? "zh-CN" : "en";
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
            return text;   // 同一语言不用翻，直接原样返回

        var builder = new StringBuilder();
        foreach (string chunk in Split(text, ChunkSize))
        {
            if (chunk.Trim().Length == 0)
            {
                builder.Append('\n');
                continue;
            }

            string translated = await TranslateChunkAsync(chunk, source, target, token).ConfigureAwait(false);
            builder.Append(translated);
        }

        return builder.ToString().Trim();
    }

    private static async Task<string> TranslateChunkAsync(string chunk, string source, string target, CancellationToken token)
    {
        string url = $"{Endpoint}?q={Uri.EscapeDataString(chunk)}&langpair={Uri.EscapeDataString(source)}|{Uri.EscapeDataString(target)}";

        using HttpResponseMessage response = await Http.GetAsync(url, token).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"翻译服务返回 {(int)response.StatusCode}");

        using JsonDocument doc = JsonDocument.Parse(body);
        JsonElement root = doc.RootElement;

        if (root.TryGetProperty("responseStatus", out JsonElement status))
        {
            int code = status.ValueKind == JsonValueKind.Number ? status.GetInt32() : 0;
            if (code != 200)
            {
                string detail = root.TryGetProperty("responseDetails", out JsonElement d) ? d.ToString() : string.Empty;
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail)
                    ? $"翻译服务拒绝请求（{code}）"
                    : $"翻译服务拒绝请求（{code}）：{detail}");
            }
        }

        if (root.TryGetProperty("responseData", out JsonElement data)
            && data.TryGetProperty("translatedText", out JsonElement translated))
            return WebUtility.HtmlDecode(translated.GetString() ?? string.Empty);

        return string.Empty;
    }

    /// <summary>按段落切，单段超长再硬切，尽量不把一句话拆开。</summary>
    private static IEnumerable<string> Split(string text, int size)
    {
        int index = 0;
        while (index < text.Length)
        {
            int take = Math.Min(size, text.Length - index);
            if (index + take < text.Length)
            {
                int newline = text.LastIndexOf('\n', index + take - 1, take);
                int stop = text.LastIndexOfAny(new[] { '。', '！', '？', '.', '!', '?', ';', '；' }, index + take - 1, take);
                int cut = Math.Max(newline, stop);
                if (cut > index + size / 3)
                    take = cut - index + 1;
            }

            yield return text.Substring(index, take);
            index += take;
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "SnapLite/0.2 (+desktop screenshot tool)");
        return client;
    }
}
