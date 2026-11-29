using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace GlassDock
{
    public class WallpaperEntry
    {
        public string FileName { get; set; }
        public string DisplayName { get; set; }
        public string FilePath { get; set; }
        public bool IsDynamicSlot { get; set; }
    }

    public static class MacExtras
    {
        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPI_GETDESKWALLPAPER = 0x0073;
        private const int SPI_SETCURSORS = 0x0057;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDCHANGE = 0x02;
        private const int WM_COMMAND = 0x0111;

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, StringBuilder lpvParam, int fuWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

        [DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(int uAction, int uParam, IntPtr lpvParam, int fuWinIni);

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        public static int GetIdleSeconds()
        {
            LASTINPUTINFO lii = new LASTINPUTINFO();
            lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref lii)) return 0;
            uint elapsed = (uint)Environment.TickCount - lii.dwTime;
            return (int)(elapsed / 1000);
        }

        // === 1. DESKTOP ICONS INSTANT TOGGLE ===
        private static IntPtr FindDesktopShellView()
        {
            IntPtr progman = NativeMethods.FindWindow("Progman", null);
            IntPtr defView = NativeMethods.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView != IntPtr.Zero) return defView;

            IntPtr worker = IntPtr.Zero;
            while ((worker = NativeMethods.FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
            {
                defView = NativeMethods.FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero) return defView;
            }
            return IntPtr.Zero;
        }

        public static bool AreDesktopIconsVisible()
        {
            IntPtr defView = FindDesktopShellView();
            if (defView == IntPtr.Zero) return true;
            IntPtr listView = NativeMethods.FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
            if (listView == IntPtr.Zero) return true;
            return NativeMethods.IsWindowVisible(listView);
        }

        public static bool ToggleDesktopIcons()
        {
            IntPtr defView = FindDesktopShellView();
            if (defView != IntPtr.Zero)
            {
                SendMessage(defView, WM_COMMAND, new IntPtr(0x7402), IntPtr.Zero);
            }
            return AreDesktopIconsVisible();
        }

        // === 2. WALLPAPER GALLERY & DYNAMIC WALLPAPER ENGINE ===
        public static string GetWallpapersDir()
        {
            string wpDir = Path.Combine(AppCatalog.AppDir, "wallpapers");
            try
            {
                if (!Directory.Exists(wpDir)) Directory.CreateDirectory(wpDir);
            }
            catch { }
            return wpDir;
        }

        public static void OpenWallpapersFolder()
        {
            try
            {
                string dir = GetWallpapersDir();
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch { }
        }

        public static string GetCurrentWallpaperPath()
        {
            StringBuilder sb = new StringBuilder(512);
            SystemParametersInfo(SPI_GETDESKWALLPAPER, sb.Capacity, sb, 0);
            return sb.ToString();
        }

        public static void SetWallpaperPath(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                // Ensure Fill style so high-res wallpapers fit cleanly with zero stretching/black bars
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
                {
                    if (key != null)
                    {
                        key.SetValue("WallpaperStyle", "10");
                        key.SetValue("TileWallpaper", "0");
                    }
                }
            }
            catch { }
            SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, path, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        public static string GetCurrentTimeSlot()
        {
            int h = DateTime.Now.Hour;
            if (h >= 6 && h < 12) return "morning";
            if (h >= 12 && h < 17) return "day";
            if (h >= 17 && h < 21) return "sunset";
            return "night";
        }

        public static string GetTimeSlotTurkishName(string slot)
        {
            if (slot == "morning") return "Sabah — Yosemite Şafak";
            if (slot == "day") return "Gündüz — Alp Dağları";
            if (slot == "sunset") return "Gün Batımı — Altın Bulutlar";
            return "Gece — Kuzey Işıkları";
        }

        public static string FormatWallpaperDisplayName(string fileNameWithoutExt)
        {
            string lower = (fileNameWithoutExt ?? "").ToLowerInvariant();
            if (lower == "mac_morning") return "Sabah — Yosemite";
            if (lower == "mac_day") return "Gündüz — Alp Dağları";
            if (lower == "mac_sunset") return "Gün Batımı — Yayla";
            if (lower == "mac_night") return "Gece — Kuzey Işıkları";
            if (lower == "misty_pine_forest") return "Sisli Çam Ormanı";
            if (lower == "pacific_coast") return "Pasifik Sahili";
            if (lower == "starry_mountain_peak") return "Yıldızlı Zirve";
            if (lower == "minimal_misty_pines") return "Minimal Sisli Orman";
            if (lower == "winter_lake_snow") return "Karlı Göl";
            if (lower == "neon_tokyo_night") return "Neon Tokyo Gecesi";

            return fileNameWithoutExt.Replace('_', ' ').Replace('-', ' ').Trim();
        }

        public static List<WallpaperEntry> ListWallpapers()
        {
            List<WallpaperEntry> list = new List<WallpaperEntry>();
            string wpDir = GetWallpapersDir();
            if (!Directory.Exists(wpDir)) return list;

            string[] exts = new string[] { ".jpg", ".jpeg", ".png", ".bmp" };
            try
            {
                string[] files = Directory.GetFiles(wpDir);
                foreach (string f in files)
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (!exts.Contains(ext)) continue;

                    string nameNoExt = Path.GetFileNameWithoutExtension(f);
                    string lower = nameNoExt.ToLowerInvariant();
                    bool isDyn = (lower == "mac_morning" || lower == "mac_day" || lower == "mac_sunset" || lower == "mac_night");
                    list.Add(new WallpaperEntry
                    {
                        FileName = Path.GetFileName(f),
                        DisplayName = FormatWallpaperDisplayName(nameNoExt),
                        FilePath = f,
                        IsDynamicSlot = isDyn
                    });
                }
            }
            catch { }

            return list
                .OrderByDescending(delegate(WallpaperEntry w) { return w.IsDynamicSlot; })
                .ThenBy(delegate(WallpaperEntry w) { return w.DisplayName; }, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public static string FindDynamicWallpaperFile(string slot)
        {
            if (string.IsNullOrEmpty(slot)) slot = GetCurrentTimeSlot();
            string wpDir = GetWallpapersDir();
            string[] candidates = new string[]
            {
                Path.Combine(wpDir, "mac_" + slot + ".jpg"),
                Path.Combine(wpDir, "mac_" + slot + ".jpeg"),
                Path.Combine(wpDir, "mac_" + slot + ".png")
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            return null;
        }

        public static void ApplyDynamicWallpaper(string slot)
        {
            if (string.IsNullOrEmpty(slot)) slot = GetCurrentTimeSlot();
            string found = FindDynamicWallpaperFile(slot);
            if (!string.IsNullOrEmpty(found))
            {
                SetWallpaperPath(found);
                return;
            }

            // Fallback: use any available photo in wallpapers/ folder
            List<WallpaperEntry> all = ListWallpapers();
            if (all.Count > 0)
            {
                SetWallpaperPath(all[0].FilePath);
            }
        }

        public static string CycleNextWallpaper(string currentPath)
        {
            List<WallpaperEntry> all = ListWallpapers();
            if (all.Count == 0) return null;

            int idx = -1;
            if (!string.IsNullOrEmpty(currentPath))
            {
                idx = all.FindIndex(delegate(WallpaperEntry w)
                {
                    return string.Equals(w.FilePath, currentPath, StringComparison.OrdinalIgnoreCase);
                });
            }
            int nextIdx = (idx + 1) % all.Count;
            string nextPath = all[nextIdx].FilePath;
            SetWallpaperPath(nextPath);
            return nextPath;
        }

        // === 3. REFINED MACOS CURSOR PACK (OPT-IN) ===
        public static bool ApplyMacCursors(bool enable)
        {
            try
            {
                string curDir = Path.Combine(AppCatalog.AppDir, "cursors");
                if (!Directory.Exists(curDir)) Directory.CreateDirectory(curDir);

                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors", true))
                {
                    if (key == null) return false;

                    if (enable)
                    {
                        string arrowPath = Path.Combine(curDir, "mac_arrow_v2.cur");
                        string handPath = Path.Combine(curDir, "mac_hand_v2.cur");
                        string ibeamPath = Path.Combine(curDir, "mac_ibeam_v2.cur");

                        if (!File.Exists(arrowPath)) GenerateMacArrowCursor(arrowPath);
                        if (!File.Exists(handPath)) GenerateMacHandCursor(handPath);
                        if (!File.Exists(ibeamPath)) GenerateMacIBeamCursor(ibeamPath);

                        key.SetValue("Arrow", arrowPath);
                        key.SetValue("Hand", handPath);
                        key.SetValue("IBeam", ibeamPath);
                    }
                    else
                    {
                        key.SetValue("Arrow", "");
                        key.SetValue("Hand", "");
                        key.SetValue("IBeam", "");
                    }
                }
                SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, SPIF_SENDCHANGE);
                return true;
            }
            catch { return false; }
        }

        private static void GenerateMacArrowCursor(string path)
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                PointF[] arrow = new PointF[]
                {
                    new PointF(5.0f, 3.0f),
                    new PointF(5.0f, 22.8f),
                    new PointF(9.8f, 18.2f),
                    new PointF(13.2f, 25.8f),
                    new PointF(15.8f, 24.6f),
                    new PointF(12.4f, 17.0f),
                    new PointF(18.8f, 17.0f)
                };

                using (Pen shadow = new Pen(Color.FromArgb(65, 0, 0, 0), 3.6f) { LineJoin = LineJoin.Round })
                {
                    g.TranslateTransform(0.8f, 1.0f);
                    g.DrawPolygon(shadow, arrow);
                    g.ResetTransform();
                }
                using (Pen whiteOutline = new Pen(Color.White, 2.6f) { LineJoin = LineJoin.Round })
                {
                    g.DrawPolygon(whiteOutline, arrow);
                }
                using (SolidBrush blackFill = new SolidBrush(Color.FromArgb(255, 16, 16, 20)))
                {
                    g.FillPolygon(blackFill, arrow);
                }

                SaveBitmapAsCur(bmp, path, 5, 3);
            }
        }

        private static void GenerateMacHandCursor(string path)
        {
            // Clean, proportional rounded pointer hand silhouette
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                using (GraphicsPath hand = new GraphicsPath())
                {
                    // Index finger tip -> right side fingers -> rounded palm -> thumb -> index left side
                    PointF[] outline = new PointF[]
                    {
                        new PointF(12.5f, 3.5f),
                        new PointF(14.5f, 3.5f),
                        new PointF(15.2f, 11.2f),
                        new PointF(18.0f, 10.6f),
                        new PointF(18.6f, 12.2f),
                        new PointF(21.2f, 11.4f),
                        new PointF(21.8f, 13.0f),
                        new PointF(24.0f, 12.6f),
                        new PointF(24.4f, 18.5f),
                        new PointF(22.2f, 25.0f),
                        new PointF(12.4f, 25.0f),
                        new PointF(8.2f, 18.8f),
                        new PointF(7.2f, 15.2f),
                        new PointF(9.4f, 14.0f),
                        new PointF(11.6f, 16.4f),
                        new PointF(11.6f, 4.5f)
                    };
                    hand.AddClosedCurve(outline, 0.22f);

                    using (Pen darkEdge = new Pen(Color.FromArgb(255, 22, 22, 26), 2.2f) { LineJoin = LineJoin.Round })
                    {
                        g.DrawPath(darkEdge, hand);
                    }
                    g.FillPath(Brushes.White, hand);

                    using (Pen crease = new Pen(Color.FromArgb(150, 30, 30, 36), 1.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawLine(crease, 15.2f, 12.0f, 15.2f, 16.5f);
                        g.DrawLine(crease, 18.5f, 12.6f, 18.5f, 16.8f);
                        g.DrawLine(crease, 21.6f, 13.4f, 21.6f, 17.0f);
                    }
                }

                SaveBitmapAsCur(bmp, path, 13, 3);
            }
        }

        private static void GenerateMacIBeamCursor(string path)
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.Clear(Color.Transparent);

                using (Pen wPen = new Pen(Color.White, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (Pen bPen = new Pen(Color.FromArgb(255, 18, 18, 22), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(wPen, 16, 6, 16, 26);
                    g.DrawLine(wPen, 12, 6, 20, 6);
                    g.DrawLine(wPen, 12, 26, 20, 26);

                    g.DrawLine(bPen, 16, 6, 16, 26);
                    g.DrawLine(bPen, 12, 6, 20, 6);
                    g.DrawLine(bPen, 12, 26, 20, 26);
                }

                SaveBitmapAsCur(bmp, path, 16, 16);
            }
        }

        private static void SaveBitmapAsCur(Bitmap bmp, string path, ushort hotX, ushort hotY)
        {
            byte[] pngBytes;
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                pngBytes = ms.ToArray();
            }

            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write((ushort)0);
                bw.Write((ushort)2);
                bw.Write((ushort)1);

                bw.Write((byte)(bmp.Width >= 256 ? 0 : bmp.Width));
                bw.Write((byte)(bmp.Height >= 256 ? 0 : bmp.Height));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write(hotX);
                bw.Write(hotY);
                bw.Write((uint)pngBytes.Length);
                bw.Write((uint)22);

                bw.Write(pngBytes);
            }
        }
    }
}
