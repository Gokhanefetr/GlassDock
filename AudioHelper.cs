using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDock
{
    public class LiveMediaInfo
    {
        public bool HasSession { get; set; }
        public bool IsPlaying { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public byte[] ThumbnailBytes { get; set; }
        public ImageSource ThumbnailImage { get; set; }
    }

    public static class SystemControls
    {
        public static Func<string, LiveMediaInfo> MediaPollFunc;
        public static LiveMediaInfo LatestMedia = new LiveMediaInfo();
        private static string _cachedThumbTitle = "";
        private static ImageSource _cachedThumbImg = null;
        private static DateTime _lastMediaPoll = DateTime.MinValue;

        static SystemControls()
        {
            // Initialize CPU baseline immediately so first read is accurate
            try { GetCpuPercent(); } catch { }
        }

        public static LiveMediaInfo PollLiveMedia(bool force = false)
        {
            if (MediaPollFunc == null) return LatestMedia;
            if (!force && (DateTime.UtcNow - _lastMediaPoll).TotalMilliseconds < 750)
            {
                return LatestMedia;
            }
            _lastMediaPoll = DateTime.UtcNow;

            try
            {
                LiveMediaInfo info = MediaPollFunc(_cachedThumbTitle);
                if (info != null)
                {
                    if (info.ThumbnailBytes != null && info.ThumbnailBytes.Length > 0)
                    {
                        _cachedThumbImg = BytesToImage(info.ThumbnailBytes);
                        _cachedThumbTitle = info.Title ?? "";
                    }
                    else if (!string.Equals(info.Title ?? "", _cachedThumbTitle, StringComparison.Ordinal))
                    {
                        _cachedThumbImg = null;
                        _cachedThumbTitle = info.Title ?? "";
                    }
                    info.ThumbnailImage = _cachedThumbImg;
                    LatestMedia = info;
                }
            }
            catch { }
            return LatestMedia;
        }

        private static ImageSource BytesToImage(byte[] bytes)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 128;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch { return null; }
        }

        // Hardware Media Keys
        private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        private const byte VK_MEDIA_PREV_TRACK = 0xB1;
        private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        public static void MediaPlayPause() { SendKey(VK_MEDIA_PLAY_PAUSE); }
        public static void MediaNext() { SendKey(VK_MEDIA_NEXT_TRACK); }
        public static void MediaPrev() { SendKey(VK_MEDIA_PREV_TRACK); }

        private static void SendKey(byte vk)
        {
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        // Live CPU & RAM Telemetry (cached minimum interval so callers don't clobber deltas)
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME { public uint Low; public uint High; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        private static ulong _prevIdle;
        private static ulong _prevKernel;
        private static ulong _prevUser;
        private static bool _cpuInit;
        private static DateTime _lastCpuSample = DateTime.MinValue;
        private static int _cachedCpuPct;

        private static ulong ToUInt64(FILETIME ft)
        {
            return ((ulong)ft.High << 32) | ft.Low;
        }

        public static int GetCpuPercent()
        {
            DateTime now = DateTime.UtcNow;
            if (_cpuInit && (now - _lastCpuSample).TotalMilliseconds < 400)
            {
                return _cachedCpuPct;
            }

            FILETIME idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return _cachedCpuPct;

            ulong curIdle = ToUInt64(idle);
            ulong curKernel = ToUInt64(kernel);
            ulong curUser = ToUInt64(user);

            if (!_cpuInit)
            {
                _prevIdle = curIdle;
                _prevKernel = curKernel;
                _prevUser = curUser;
                _cpuInit = true;
                _lastCpuSample = now;
                return 0;
            }

            ulong dIdle = curIdle - _prevIdle;
            ulong dKernel = curKernel - _prevKernel;
            ulong dUser = curUser - _prevUser;

            _prevIdle = curIdle;
            _prevKernel = curKernel;
            _prevUser = curUser;
            _lastCpuSample = now;

            ulong total = dKernel + dUser;
            if (total == 0) return _cachedCpuPct;

            int pct = (int)Math.Round(((double)(total - dIdle) / (double)total) * 100.0);
            if (pct < 0) pct = 0;
            if (pct > 100) pct = 100;
            _cachedCpuPct = pct;
            return pct;
        }

        public static int GetRamPercent()
        {
            MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref mem))
            {
                return (int)mem.dwMemoryLoad;
            }
            return 0;
        }

        public static bool GetBatteryInfo(out int percent, out bool isCharging)
        {
            percent = 100;
            isCharging = false;
            try
            {
                System.Windows.Forms.PowerStatus ps = System.Windows.Forms.SystemInformation.PowerStatus;
                if (ps.BatteryChargeStatus == System.Windows.Forms.BatteryChargeStatus.NoSystemBattery ||
                    ps.BatteryChargeStatus == System.Windows.Forms.BatteryChargeStatus.Unknown)
                {
                    return false;
                }
                percent = Math.Max(0, Math.Min(100, (int)Math.Round(ps.BatteryLifePercent * 100.0f)));
                isCharging = (ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // Core Audio Master Volume (IMMDeviceEnumerator -> IAudioEndpointVolume)
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport]
        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr pNotify);
            int UnregisterControlChangeNotify(IntPtr pNotify);
            int GetChannelCount(out uint pnChannelCount);
            int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            int GetMasterVolumeLevel(out float pfLevelDB);
            int GetMasterVolumeLevelScalar(out float pfLevel);
            int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        private static IAudioEndpointVolume GetMasterVolumeEndpoint()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                int hr = enumerator.GetDefaultAudioEndpoint(0, 1, out device);
                if (hr != 0 || device == null) return null;

                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object obj;
                hr = device.Activate(ref iid, 23, IntPtr.Zero, out obj);
                if (hr != 0 || obj == null) return null;
                return (IAudioEndpointVolume)obj;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (device != null) try { Marshal.ReleaseComObject(device); } catch { }
                if (enumerator != null) try { Marshal.ReleaseComObject(enumerator); } catch { }
            }
        }

        public static int GetMasterVolumePercent()
        {
            IAudioEndpointVolume vol = GetMasterVolumeEndpoint();
            if (vol == null) return 50;
            try
            {
                float level;
                vol.GetMasterVolumeLevelScalar(out level);
                return (int)Math.Round(level * 100.0f);
            }
            catch { return 50; }
            finally { try { Marshal.ReleaseComObject(vol); } catch { } }
        }

        public static void SetMasterVolumePercent(int percent)
        {
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;
            IAudioEndpointVolume vol = GetMasterVolumeEndpoint();
            if (vol == null) return;
            try
            {
                Guid ctx = Guid.Empty;
                vol.SetMasterVolumeLevelScalar(percent / 100.0f, ref ctx);
            }
            catch { }
            finally { try { Marshal.ReleaseComObject(vol); } catch { } }
        }

        public static bool GetMasterMute()
        {
            IAudioEndpointVolume vol = GetMasterVolumeEndpoint();
            if (vol == null) return false;
            try
            {
                bool muted;
                vol.GetMute(out muted);
                return muted;
            }
            catch { return false; }
            finally { try { Marshal.ReleaseComObject(vol); } catch { } }
        }

        public static void SetMasterMute(bool mute)
        {
            IAudioEndpointVolume vol = GetMasterVolumeEndpoint();
            if (vol == null) return;
            try
            {
                Guid ctx = Guid.Empty;
                vol.SetMute(mute, ref ctx);
            }
            catch { }
            finally { try { Marshal.ReleaseComObject(vol); } catch { } }
        }
    }
}
