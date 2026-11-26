using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDock
{
    public static class NativeMethods
    {
        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_APPWINDOW = 0x00040000;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WM_CLOSE = 0x0010;
        public const int WM_HOTKEY = 0x0312;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_NOREPEAT = 0x4000;
        public const uint VK_SPACE = 0x20;

        public const int SW_HIDE = 0;
        public const int SW_SHOWNORMAL = 1;
        public const int SW_SHOW = 5;
        public const int SW_MINIMIZE = 6;
        public const int SW_RESTORE = 9;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public const int DWMWA_CLOAKED = 14;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWCP_DONOTROUND = 1;
        public const int DWMWCP_ROUND = 2;
        public const int DWMWCP_ROUNDSMALL = 3;

        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        // AppBar constants
        public const int ABM_NEW = 0x00000000;
        public const int ABM_REMOVE = 0x00000001;
        public const int ABM_QUERYPOS = 0x00000002;
        public const int ABM_SETPOS = 0x00000003;
        public const int ABM_GETSTATE = 0x00000004;
        public const int ABM_SETSTATE = 0x0000000A;
        public const int ABS_AUTOHIDE = 0x00000001;
        public const int ABE_TOP = 1;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public IntPtr lParam;
        }

        public enum AccentState
        {
            ACCENT_DISABLED = 0,
            ACCENT_ENABLE_GRADIENT = 1,
            ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
            ACCENT_ENABLE_BLURBEHIND = 3,
            ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
            ACCENT_INVALID_STATE = 5
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public AccentState AccentState;
            public int AccentFlags;
            public uint GradientColor; // AABBGGRR
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        public const uint SHGFI_SYSICONINDEX = 0x000004000;
        public const int SHIL_EXTRALARGE = 0x2;
        public const int SHIL_JUMBO = 0x4;
        public const int ILD_TRANSPARENT = 0x00000001;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string className, string windowTitle);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool LockWorkStation();

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetConsoleWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetThreadDesktop(uint dwThreadId);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetUserObjectInformation(IntPtr hObj, int nIndex, StringBuilder pvInfo, uint nLength, out uint lpnLengthNeeded);

        public static string GetCurrentDesktopName()
        {
            try
            {
                uint needed;
                StringBuilder sb = new StringBuilder(256);
                if (GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()), 2, sb, 256, out needed))
                {
                    return sb.ToString();
                }
            }
            catch { }
            return "unknown";
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll", EntryPoint = "#727")]
        public static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern uint SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        [DllImport("shell32.dll")]
        public static extern uint SHAppBarMessage(int dwMessage, ref APPBARDATA pData);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint processAccess, bool bInheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [ComImport]
        [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IImageList
        {
            int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            int SetOverlayImage(int iImage, int iOverlay);
            int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            int Draw(IntPtr pimldp);
            int Remove(int i);
            int GetIcon(int i, int flags, out IntPtr picon);
        }

        public static void EnablePerMonitorDpi()
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
        }

        public static void EnableAcrylicGlass(IntPtr hwnd, uint abgrTint, int cornerPreference)
        {
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPreference, sizeof(int));

                // Subtle luminous glass border color (0x004A4644 subtle gray-white, or none 0xFFFFFFFE)
                int border = unchecked((int)0x00524844);
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));

                AccentPolicy accent = new AccentPolicy();
                accent.AccentState = AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND;
                accent.AccentFlags = 2;
                accent.GradientColor = abgrTint;

                int size = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                    data.Attribute = 19; // WCA_ACCENT_POLICY
                    data.SizeOfData = size;
                    data.Data = ptr;
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
            catch { }
        }

        public static string GetForegroundAppName(int myPid)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return "Masaüstü";

                StringBuilder cls = new StringBuilder(128);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW") return "Masaüstü";

                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                if ((int)pid == myPid) return "GlassDock";

                string exe = GetProcessPath((int)pid);
                if (!string.IsNullOrEmpty(exe))
                {
                    try
                    {
                        FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exe);
                        if (!string.IsNullOrWhiteSpace(fvi.FileDescription) && fvi.FileDescription.Length <= 26)
                        {
                            return fvi.FileDescription.Trim();
                        }
                    }
                    catch { }
                    string n = Path.GetFileNameWithoutExtension(exe);
                    if (n.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return "Dosyalar";
                    if (n.Equals("chrome", StringComparison.OrdinalIgnoreCase)) return "Google Chrome";
                    if (n.Equals("brave", StringComparison.OrdinalIgnoreCase)) return "Brave";
                    if (n.Equals("msedge", StringComparison.OrdinalIgnoreCase)) return "Microsoft Edge";
                    if (n.Length > 1) return char.ToUpper(n[0]) + n.Substring(1);
                    return n;
                }
            }
            catch { }
            return "Masaüstü";
        }

        public static string GetProcessPath(int pid)
        {
            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc == IntPtr.Zero) return null;
                StringBuilder sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (QueryFullProcessImageName(hProc, 0, sb, ref size))
                {
                    return sb.ToString();
                }
            }
            catch { }
            finally
            {
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
            return null;
        }

        public static bool IsWindowCloaked(IntPtr hWnd)
        {
            int cloaked = 0;
            int hr = DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out cloaked, Marshal.SizeOf(typeof(int)));
            return hr == 0 && cloaked != 0;
        }

        public const int SPI_SETWORKAREA = 0x002F;
        public const int SPI_GETWORKAREA = 0x0030;
        public const int SPIF_SENDCHANGE = 0x0002;
        public const int ASFW_ANY = -1;

        private static RECT _savedWorkArea;
        private static bool _hasSavedWorkArea;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(int uiAction, int uiParam, ref RECT pvParam, int fWinIni);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(int dwProcessId);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        public static void SetFullWorkArea(bool full)
        {
            try
            {
                if (!_hasSavedWorkArea)
                {
                    if (SystemParametersInfo(SPI_GETWORKAREA, 0, ref _savedWorkArea, 0))
                    {
                        _hasSavedWorkArea = true;
                    }
                }

                if (full)
                {
                    System.Drawing.Rectangle b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                    RECT fullRc = new RECT { Left = b.Left, Top = b.Top, Right = b.Right, Bottom = b.Bottom };
                    SystemParametersInfo(SPI_SETWORKAREA, 0, ref fullRc, SPIF_SENDCHANGE);
                }
                else if (_hasSavedWorkArea)
                {
                    RECT restoreRc = _savedWorkArea;
                    SystemParametersInfo(SPI_SETWORKAREA, 0, ref restoreRc, SPIF_SENDCHANGE);
                }
            }
            catch { }
        }

        public static bool IsForegroundWindowOverlappingBottom(int myPid, int dockZonePx)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;

                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                if ((int)pid == myPid) return false;

                StringBuilder cls = new StringBuilder(128);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Windows.UI.Core.CoreWindow")
                {
                    return false;
                }

                if (IsZoomed(fg)) return true;

                RECT rc;
                if (!GetWindowRect(fg, out rc)) return false;
                System.Drawing.Rectangle scr = System.Windows.Forms.Screen.FromHandle(fg).Bounds;
                return rc.Bottom > (scr.Bottom - dockZonePx);
            }
            catch { }
            return false;
        }

        public const int WS_EX_LAYERED = 0x00080000;
        public const uint LWA_ALPHA = 0x00000002;

        [DllImport("user32.dll")]
        public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        public static void EnsureWindowsTaskbarHidden()
        {
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero)
            {
                if (IsWindowVisible(tray))
                {
                    ShowWindow(tray, SW_HIDE);
                }
            }
            IntPtr sec = IntPtr.Zero;
            while ((sec = FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            {
                if (IsWindowVisible(sec))
                {
                    ShowWindow(sec, SW_HIDE);
                }
            }
        }

        public static void SetWindowsTaskbarVisible(bool visible)
        {
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                abd.hWnd = tray;
                abd.lParam = new IntPtr(visible ? 0 : ABS_AUTOHIDE);
                SHAppBarMessage(ABM_SETSTATE, ref abd);
            }
            catch { }

            int cmd = visible ? SW_SHOW : SW_HIDE;
            if (tray != IntPtr.Zero)
            {
                try
                {
                    int ex = GetWindowLong(tray, GWL_EXSTYLE);
                    if (!visible)
                    {
                        SetWindowLong(tray, GWL_EXSTYLE, ex | WS_EX_LAYERED);
                        SetLayeredWindowAttributes(tray, 0, 0, LWA_ALPHA);
                    }
                    else
                    {
                        SetLayeredWindowAttributes(tray, 0, 255, LWA_ALPHA);
                    }
                }
                catch { }
                ShowWindow(tray, cmd);
            }
            IntPtr sec = IntPtr.Zero;
            while ((sec = FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            {
                ShowWindow(sec, cmd);
            }
            SetFullWorkArea(!visible);
        }

        public static bool IsWindowsTaskbarVisible()
        {
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return false;
            return IsWindowVisible(tray);
        }

        public static void CloseWindowGraceful(IntPtr hWnd)
        {
            if (hWnd != IntPtr.Zero)
            {
                PostMessage(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
        }

        public static bool IsForegroundWindowFullscreen(int myPid)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;

                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                if ((int)pid == myPid) return false;

                StringBuilder cls = new StringBuilder(128);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Windows.UI.Core.CoreWindow")
                {
                    return false;
                }

                RECT rc;
                if (!GetWindowRect(fg, out rc)) return false;

                System.Drawing.Rectangle scr = System.Windows.Forms.Screen.FromHandle(fg).Bounds;
                bool coversScreen = (rc.Left <= scr.Left && rc.Top <= scr.Top && rc.Right >= scr.Right && rc.Bottom >= scr.Bottom);
                if (!coversScreen) return false;

                // True fullscreen apps (games, YouTube fullscreen, F11) lack standard caption or are not regular zoomed windows
                int style = GetWindowLong(fg, GWL_STYLE);
                bool hasCaption = (style & WS_CAPTION) == WS_CAPTION;
                if (hasCaption && IsZoomed(fg))
                {
                    return false;
                }
                return true;
            }
            catch { }
            return false;
        }

        public static void FocusOrToggleWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return;
            IntPtr fg = GetForegroundWindow();
            if (fg == hWnd && !IsIconic(hWnd))
            {
                ShowWindow(hWnd, SW_MINIMIZE);
                return;
            }

            uint fgThread = 0;
            uint dummyPid;
            if (fg != IntPtr.Zero) fgThread = GetWindowThreadProcessId(fg, out dummyPid);
            uint curThread = GetCurrentThreadId();
            bool attached = false;
            try
            {
                AllowSetForegroundWindow(ASFW_ANY);
                if (fgThread != 0 && fgThread != curThread)
                {
                    attached = AttachThreadInput(curThread, fgThread, true);
                }
                if (IsIconic(hWnd)) ShowWindow(hWnd, SW_RESTORE);
                else ShowWindow(hWnd, SW_SHOW);
                BringWindowToTop(hWnd);
                SetForegroundWindow(hWnd);
            }
            finally
            {
                if (attached) AttachThreadInput(curThread, fgThread, false);
            }
        }

        public static ImageSource ExtractHighResIcon(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return null;
            try
            {
                SHFILEINFO shfi = new SHFILEINFO();
                IntPtr res = SHGetFileInfo(filePath, 0, ref shfi, (uint)Marshal.SizeOf(shfi), SHGFI_SYSICONINDEX);
                if (res != IntPtr.Zero)
                {
                    ImageSource img = GetIconFromSystemImageList(shfi.iIcon, SHIL_JUMBO);
                    if (img != null) return img;
                    img = GetIconFromSystemImageList(shfi.iIcon, SHIL_EXTRALARGE);
                    if (img != null) return img;
                }
            }
            catch { }

            try
            {
                if (File.Exists(filePath))
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(filePath))
                    {
                        if (ico != null)
                        {
                            ImageSource src = Imaging.CreateBitmapSourceFromHIcon(
                                ico.Handle,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                            src.Freeze();
                            return src;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static ImageSource GetIconFromSystemImageList(int iconIndex, int shilSize)
        {
            try
            {
                Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                IImageList iml;
                int hr = SHGetImageList(shilSize, ref iid, out iml);
                if (hr == 0 && iml != null)
                {
                    IntPtr hIcon = IntPtr.Zero;
                    hr = iml.GetIcon(iconIndex, ILD_TRANSPARENT, out hIcon);
                    if (hr == 0 && hIcon != IntPtr.Zero)
                    {
                        try
                        {
                            using (Icon ico = (Icon)Icon.FromHandle(hIcon).Clone())
                            {
                                using (Bitmap bmp = ico.ToBitmap())
                                {
                                    if (shilSize == SHIL_JUMBO && IsTinyTopLeftIcon(bmp))
                                    {
                                        return null;
                                    }
                                    IntPtr hBitmap = bmp.GetHbitmap();
                                    try
                                    {
                                        BitmapSource bs = Imaging.CreateBitmapSourceFromHBitmap(
                                            hBitmap,
                                            IntPtr.Zero,
                                            Int32Rect.Empty,
                                            BitmapSizeOptions.FromEmptyOptions());
                                        bs.Freeze();
                                        return bs;
                                    }
                                    finally
                                    {
                                        DeleteObject(hBitmap);
                                    }
                                }
                            }
                        }
                        finally
                        {
                            DestroyIcon(hIcon);
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static bool IsTinyTopLeftIcon(Bitmap bmp)
        {
            if (bmp.Width < 128 || bmp.Height < 128) return false;
            for (int y = 96; y < bmp.Height; y += 16)
            {
                for (int x = 96; x < bmp.Width; x += 16)
                {
                    if (bmp.GetPixel(x, y).A > 10) return false;
                }
            }
            return true;
        }

        public static List<RunningWindowInfo> GetOpenAppWindows(int currentPid)
        {
            List<RunningWindowInfo> list = new List<RunningWindowInfo>();
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hWnd)) return true;
                if (IsWindowCloaked(hWnd)) return true;

                int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;

                IntPtr owner = GetWindow(hWnd, 4);
                if (owner != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0) return true;

                int titleLen = GetWindowTextLength(hWnd);
                if (titleLen == 0) return true;

                StringBuilder cls = new StringBuilder(128);
                GetClassName(hWnd, cls, cls.Capacity);
                string clsName = cls.ToString();
                if (clsName == "Progman" || clsName == "WorkerW" || clsName == "Shell_TrayWnd" ||
                    clsName == "Windows.UI.Core.CoreWindow")
                {
                    return true;
                }

                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if ((int)pid == currentPid) return true;

                StringBuilder title = new StringBuilder(titleLen + 1);
                GetWindowText(hWnd, title, title.Capacity);
                string titleStr = title.ToString();
                if (string.IsNullOrWhiteSpace(titleStr)) return true;

                string exePath = GetProcessPath((int)pid);
                if (string.IsNullOrEmpty(exePath)) return true;

                string procName = Path.GetFileNameWithoutExtension(exePath).ToLowerInvariant();
                if (procName == "textinputhost" || procName == "shellexperiencehost" ||
                    procName == "searchhost" || procName == "startmenuexperiencehost" ||
                    procName == "lockapp" || procName == "nvidia overlay")
                {
                    return true;
                }

                list.Add(new RunningWindowInfo
                {
                    Handle = hWnd,
                    ProcessId = (int)pid,
                    Title = titleStr,
                    ExePath = exePath,
                    ProcessName = procName
                });
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }

    public class RunningWindowInfo
    {
        public IntPtr Handle { get; set; }
        public int ProcessId { get; set; }
        public string Title { get; set; }
        public string ExePath { get; set; }
        public string ProcessName { get; set; }
    }
}
