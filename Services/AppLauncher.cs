using System;
using System.Diagnostics;
using System.IO;

namespace SnapLite.Services;

/// <summary>
/// 从工具箱拉起外部程序。找不到程序时抛异常，由 ToolHost 统一转成托盘提示，
/// 这样热键按下后不会一声不响地什么都不发生。
/// </summary>
public static class AppLauncher
{
    /// <summary>
    /// 打开一个新的 WezTerm 窗口。程序已经在跑时，新进程只是把窗口交给已有的 mux
    /// 宿主再退出，不会叠出第二个终端服务。
    /// </summary>
    public static void OpenWezTerm()
    {
        string path = ResolveWezTerm() ?? throw new FileNotFoundException(
            "没找到 WezTerm，先装一个，或把 wezterm-gui.exe 放进 PATH");

        Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        });
    }

    /// <summary>安装目录优先，其次 PATH；都没有返回 null。</summary>
    private static string? ResolveWezTerm()
    {
        string[] installed =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "WezTerm", "wezterm-gui.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "WezTerm", "wezterm-gui.exe")
        };

        foreach (string candidate in installed)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        foreach (string name in new[] { "wezterm-gui.exe", "wezterm.exe" })
        {
            string? found = FindOnPath(name);
            if (found != null)
                return found;
        }

        return null;
    }

    private static string? FindOnPath(string fileName)
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
            return null;

        foreach (string dir in path.Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(dir))
                continue;

            try
            {
                string candidate = Path.Combine(dir.Trim('"'), fileName);
                if (File.Exists(candidate))
                    return candidate;
            }
            catch
            {
                // PATH 里格式不对的目录项直接跳过
            }
        }

        return null;
    }
}
