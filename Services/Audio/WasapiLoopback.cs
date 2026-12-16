using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace SnapLite.Services.Audio;

/// <summary>
/// WASAPI 回环采集：录的是「声卡正在播放的声音」，也就是网易云、腾讯会议、浏览器放出来的东西，
/// 不碰麦克风。采集在线程内完成，输出 16 kHz 单声道 float，每 0.1 秒抛一次。
/// </summary>
public sealed class WasapiLoopback : IDisposable
{
    public const int TargetRate = 16000;
    private const int ChunkSamples = TargetRate / 10;

    private const int eRender = 0;
    private const int eConsole = 0;
    private const int AUDCLNT_SHAREMODE_SHARED = 0;
    private const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        int GetDevice(string id, out IMMDevice device);
        int RegisterEndpointNotificationCallback(IntPtr client);
        int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        int OpenPropertyStore(int access, out IntPtr properties);
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        int GetState(out int state);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity,
            IntPtr format, IntPtr sessionGuid);
        int GetBufferSize(out int frames);
        int GetStreamLatency(out long latency);
        int GetCurrentPadding(out int frames);
        int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        int GetMixFormat(out IntPtr format);
        int GetDevicePeriod(out long defaultPeriod, out long minPeriod);
        int Start();
        int Stop();
        int Reset();
        int SetEventHandle(IntPtr handle);
        int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        int GetBuffer(out IntPtr data, out int frames, out int flags, out long devicePosition, out long qpcPosition);
        int ReleaseBuffer(int frames);
        int GetNextPacketSize(out int frames);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WAVEFORMATEXTENSIBLE
    {
        public WAVEFORMATEX Format;
        public ushort wValidBitsPerSample;
        public uint dwChannelMask;
        public Guid SubFormat;
    }

    private static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    private static readonly Guid IID_IAudioCaptureClient = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

    private Thread? _thread;
    private volatile bool _running;
    private IAudioClient? _client;

    /// <summary>16 kHz 单声道样本，每次 1600 个（0.1 秒）。</summary>
    public event Action<float[]>? SamplesReady;

    /// <summary>当前电平（0~1 的 RMS），用于界面上的电平条。</summary>
    public event Action<float>? LevelChanged;

    /// <summary>开始采集成功，参数是默认播放设备的名字。</summary>
    public event Action<string>? Started;

    public event Action<string>? Failed;

    public bool IsRunning => _running;

    public void Start()
    {
        if (_running)
            return;

        _running = true;
        _thread = new Thread(CaptureLoop)
        {
            IsBackground = true,
            Name = "SnapLite.Loopback"
        };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        try
        {
            _client?.Stop();
        }
        catch
        {
            // 关闭途中的异常没意义
        }
    }

    private void CaptureLoop()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out IMMDevice device));

            Guid iidClient = IID_IAudioClient;
            Marshal.ThrowExceptionForHR(device.Activate(ref iidClient, 0x17, IntPtr.Zero, out object clientObj));
            var client = (IAudioClient)clientObj;
            _client = client;

            Marshal.ThrowExceptionForHR(client.GetMixFormat(out IntPtr pFormat));
            var ext = Marshal.PtrToStructure<WAVEFORMATEXTENSIBLE>(pFormat);
            WAVEFORMATEX fmt = ext.Format;
            bool isFloat = ext.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71") || fmt.wFormatTag == 3;

            if (fmt.wFormatTag == 0xFFFE && ext.SubFormat != new Guid("00000001-0000-0010-8000-00aa00389b71") && !isFloat)
                isFloat = false;

            Marshal.ThrowExceptionForHR(client.Initialize(
                AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK, 0, 0, pFormat, IntPtr.Zero));

            Guid iidCapture = IID_IAudioCaptureClient;
            Marshal.ThrowExceptionForHR(client.GetService(ref iidCapture, out object captureObj));
            var capture = (IAudioCaptureClient)captureObj;

            Marshal.ThrowExceptionForHR(client.Start());
            Started?.Invoke(DescribeDevice(device, fmt));

            var downsample = new Downmixer(fmt, isFloat);
            var buffer = new List<float>(ChunkSamples * 2);

            while (_running)
            {
                int hr = capture.GetNextPacketSize(out int packetFrames);
                if (hr < 0)
                    break;

                if (packetFrames == 0)
                {
                    Thread.Sleep(6);
                    continue;
                }

                hr = capture.GetBuffer(out IntPtr data, out int frames, out int flags, out long _, out long _);
                if (hr < 0)
                    break;

                if (frames > 0)
                {
                    int bytes = frames * fmt.nBlockAlign;
                    if (downsample.Read(data, frames, bytes, buffer))
                    {
                        // buffer 里凑够了就发出去
                        while (buffer.Count >= ChunkSamples)
                        {
                            var chunk = buffer.GetRange(0, ChunkSamples).ToArray();
                            buffer.RemoveRange(0, ChunkSamples);
                            SamplesReady?.Invoke(chunk);

                            double sum = 0;
                            foreach (float v in chunk)
                                sum += v * v;
                            LevelChanged?.Invoke((float)Math.Sqrt(sum / chunk.Length));
                        }
                    }
                }

                capture.ReleaseBuffer(frames);
            }

            try
            {
                client.Stop();
            }
            catch
            {
                // 已停
            }
        }
        catch (Exception ex)
        {
            Failed?.Invoke(ex.Message);
        }
        finally
        {
            _running = false;
        }
    }

    private static string DescribeDevice(IMMDevice device, WAVEFORMATEX fmt)
    {
        _ = device;
        return $"默认播放设备 · {fmt.nSamplesPerSec / 1000.0:0.#} kHz · {fmt.nChannels} 声道";
    }

    public void Dispose() => Stop();

    /// <summary>把设备格式（可能有多个声道、不同采样率）转成 16 kHz 单声道 float。</summary>
    private sealed class Downmixer
    {
        private readonly int _channels;
        private readonly int _bytesPerSample;
        private readonly bool _isFloat;
        private readonly double _ratio;
        private readonly List<float> _pending = new(4096);
        private double _position;

        public Downmixer(WAVEFORMATEX fmt, bool isFloat)
        {
            _channels = Math.Max(1, (int)fmt.nChannels);
            _bytesPerSample = Math.Max(1, (int)fmt.wBitsPerSample / 8);
            _isFloat = isFloat;
            _ratio = fmt.nSamplesPerSec / (double)TargetRate;
        }

        /// <summary>读一包，降混 + 重采样后追加到 output；返回是否可能凑满一块。</summary>
        public bool Read(IntPtr data, int frames, int bytes, List<float> output)
        {
            var raw = new byte[bytes];
            Marshal.Copy(data, raw, 0, bytes);

            for (int i = 0; i < frames; i++)
            {
                double sum = 0;
                int baseOffset = i * _channels * _bytesPerSample;
                for (int c = 0; c < _channels; c++)
                    sum += Sample(raw, baseOffset + c * _bytesPerSample);
                _pending.Add((float)(sum / _channels));
            }

            // 线性插值到 16 kHz
            int count = _pending.Count;
            while (_position + 1 < count)
            {
                int index = (int)_position;
                double frac = _position - index;
                float a = _pending[index];
                float b = _pending[index + 1];
                output.Add((float)(a + (b - a) * frac));
                _position += _ratio;
            }

            int consumed = (int)_position;
            if (consumed > 0)
            {
                _pending.RemoveRange(0, consumed);
                _position -= consumed;
            }

            return output.Count > 0;
        }

        private float Sample(byte[] raw, int offset)
        {
            switch (_bytesPerSample)
            {
                case 4:
                    if (_isFloat)
                        return BitConverter.ToSingle(raw, offset);
                    return BitConverter.ToInt32(raw, offset) / 2147483648f;
                case 2:
                    return BitConverter.ToInt16(raw, offset) / 32768f;
                case 3:
                    int v = raw[offset] | (raw[offset + 1] << 8) | (raw[offset + 2] << 16);
                    if ((v & 0x800000) != 0)
                        v |= unchecked((int)0xFF000000);
                    return v / 8388608f;
                default:
                    return 0;
            }
        }
    }
}
