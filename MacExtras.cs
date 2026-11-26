using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace GlassDock
{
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

        // === 2. MACOS DYNAMIC WALLPAPER ENGINE ===
        public static string GetCurrentWallpaperPath()
        {
            StringBuilder sb = new StringBuilder(512);
            SystemParametersInfo(SPI_GETDESKWALLPAPER, sb.Capacity, sb, 0);
            return sb.ToString();
        }

        public static void SetWallpaperPath(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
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
            if (slot == "morning") return "Sabah (Şafak)";
            if (slot == "day") return "Gündüz (Berrak)";
            if (slot == "sunset") return "Gün Batımı";
            return "Gece (Aurora)";
        }

        public static void ApplyDynamicWallpaper(string slot)
        {
            if (string.IsNullOrEmpty(slot)) slot = GetCurrentTimeSlot();
            string wpDir = Path.Combine(AppCatalog.AppDir, "wallpapers");
            if (!Directory.Exists(wpDir)) Directory.CreateDirectory(wpDir);

            string filePath = Path.Combine(wpDir, "mac_" + slot + ".png");
            if (!File.Exists(filePath))
            {
                GenerateAppleWallpaper(filePath, slot);
            }
            SetWallpaperPath(filePath);
        }

        private static void GenerateAppleWallpaper(string outPath, string slot)
        {
            int w = 1920;
            int h = 1080;
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                Color skyTop, skyMid, skyBot, sunColor, m1, m2, m3, m4;
                bool showStars = false;
                bool showAurora = false;

                if (slot == "morning")
                {
                    skyTop = Color.FromArgb(24, 52, 108);
                    skyMid = Color.FromArgb(118, 134, 190);
                    skyBot = Color.FromArgb(246, 192, 168);
                    sunColor = Color.FromArgb(170, 255, 226, 178);
                    m1 = Color.FromArgb(110, 122, 168);
                    m2 = Color.FromArgb(74, 88, 134);
                    m3 = Color.FromArgb(46, 56, 94);
                    m4 = Color.FromArgb(24, 30, 52);
                }
                else if (slot == "day")
                {
                    skyTop = Color.FromArgb(14, 92, 196);
                    skyMid = Color.FromArgb(62, 152, 232);
                    skyBot = Color.FromArgb(164, 218, 248);
                    sunColor = Color.FromArgb(150, 255, 255, 235);
                    m1 = Color.FromArgb(84, 146, 206);
                    m2 = Color.FromArgb(48, 104, 168);
                    m3 = Color.FromArgb(26, 66, 122);
                    m4 = Color.FromArgb(14, 38, 76);
                }
                else if (slot == "sunset")
                {
                    skyTop = Color.FromArgb(28, 18, 66);
                    skyMid = Color.FromArgb(144, 54, 118);
                    skyBot = Color.FromArgb(248, 136, 84);
                    sunColor = Color.FromArgb(190, 255, 190, 120);
                    m1 = Color.FromArgb(118, 48, 98);
                    m2 = Color.FromArgb(78, 30, 74);
                    m3 = Color.FromArgb(46, 18, 52);
                    m4 = Color.FromArgb(22, 10, 30);
                }
                else // night
                {
                    skyTop = Color.FromArgb(5, 8, 22);
                    skyMid = Color.FromArgb(12, 22, 52);
                    skyBot = Color.FromArgb(22, 42, 78);
                    sunColor = Color.FromArgb(110, 180, 225, 255);
                    m1 = Color.FromArgb(24, 42, 76);
                    m2 = Color.FromArgb(16, 28, 54);
                    m3 = Color.FromArgb(10, 18, 36);
                    m4 = Color.FromArgb(6, 10, 20);
                    showStars = true;
                    showAurora = true;
                }

                // 3-stop Apple sky gradient
                using (LinearGradientBrush skyBrush = new LinearGradientBrush(new Rectangle(0, 0, w, h), skyTop, skyBot, LinearGradientMode.Vertical))
                {
                    ColorBlend blend = new ColorBlend(3);
                    blend.Colors = new Color[] { skyTop, skyMid, skyBot };
                    blend.Positions = new float[] { 0.0f, 0.52f, 1.0f };
                    skyBrush.InterpolationColors = blend;
                    g.FillRectangle(skyBrush, 0, 0, w, h);
                }

                // Soft Sun / Moon Radial Glow
                float cx = slot == "morning" ? w * 0.72f : (slot == "sunset" ? w * 0.34f : w * 0.65f);
                float cy = slot == "day" ? h * 0.24f : h * 0.48f;
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(cx - 420, cy - 420, 840, 840);
                    using (PathGradientBrush pgb = new PathGradientBrush(gp))
                    {
                        pgb.CenterColor = sunColor;
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, sunColor) };
                        g.FillPath(pgb, gp);
                    }
                }

                // Night Aurora Ribbon + Crisp Stars
                if (showAurora)
                {
                    using (GraphicsPath aur = new GraphicsPath())
                    {
                        aur.AddBezier(new PointF(-100, 320), new PointF(500, 120), new PointF(1300, 440), new PointF(2020, 180));
                        aur.AddLine(2020, 380, -100, 520);
                        aur.CloseFigure();
                        using (LinearGradientBrush ab = new LinearGradientBrush(new Point(0, 100), new Point(w, 480),
                            Color.FromArgb(52, 48, 225, 165), Color.FromArgb(46, 118, 92, 245)))
                        {
                            g.FillPath(ab, aur);
                        }
                    }
                }

                if (showStars)
                {
                    Random rng = new Random(2026);
                    for (int i = 0; i < 160; i++)
                    {
                        float sx = (float)(rng.NextDouble() * w);
                        float sy = (float)(rng.NextDouble() * (h * 0.56));
                        float sz = 1.0f + (float)(rng.NextDouble() * 2.2);
                        int alpha = rng.Next(90, 235);
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(alpha, 240, 248, 255)))
                        {
                            g.FillEllipse(sb, sx, sy, sz, sz);
                        }
                    }
                }

                // 4 Layered Apple Monterey/Big Sur Mountain Ridges
                DrawMountainLayer(g, w, h, 0.54f, m1, 101, 110);
                DrawMountainLayer(g, w, h, 0.65f, m2, 202, 95);
                DrawMountainLayer(g, w, h, 0.77f, m3, 303, 75);
                DrawMountainLayer(g, w, h, 0.87f, m4, 404, 52);

                bmp.Save(outPath, ImageFormat.Png);
            }
        }

        private static void DrawMountainLayer(Graphics g, int w, int h, float baseRatio, Color col, int seed, int amp)
        {
            Random rng = new Random(seed);
            int steps = 10;
            PointF[] pts = new PointF[steps + 1];
            float baseY = h * baseRatio;
            for (int i = 0; i <= steps; i++)
            {
                float x = (float)i * w / steps;
                float wave = (float)(Math.Sin(i * 0.9 + seed) * amp * 0.65 + (rng.NextDouble() - 0.5) * amp);
                pts[i] = new PointF(x, baseY + wave);
            }

            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddCurve(pts, 0.45f);
                gp.AddLine(w, h, 0, h);
                gp.CloseFigure();

                Color darkCol = Color.FromArgb(255, Math.Max(0, col.R - 18), Math.Max(0, col.G - 18), Math.Max(0, col.B - 18));
                using (LinearGradientBrush b = new LinearGradientBrush(new Point(0, (int)(baseY - amp)), new Point(0, h), col, darkCol))
                {
                    g.FillPath(b, gp);
                }
            }
        }

        // === 3. MACOS BLACK-AND-WHITE CURSOR PACK ===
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
                        string arrowPath = Path.Combine(curDir, "mac_arrow.cur");
                        string handPath = Path.Combine(curDir, "mac_hand.cur");
                        string ibeamPath = Path.Combine(curDir, "mac_ibeam.cur");

                        GenerateMacArrowCursor(arrowPath);
                        GenerateMacHandCursor(handPath);
                        GenerateMacIBeamCursor(ibeamPath);

                        key.SetValue("Arrow", arrowPath);
                        key.SetValue("Hand", handPath);
                        key.SetValue("IBeam", ibeamPath);
                    }
                    else
                    {
                        // Restore Windows 11 clean default system cursors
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
            // Authentic crisp 32x32 Apple macOS Jet-Black Arrow with Pure White Outline
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                PointF[] arrow = new PointF[]
                {
                    new PointF(4.0f, 3.0f),
                    new PointF(4.0f, 24.5f),
                    new PointF(9.4f, 19.6f),
                    new PointF(13.2f, 27.6f),
                    new PointF(16.2f, 26.2f),
                    new PointF(12.4f, 18.2f),
                    new PointF(19.6f, 18.2f)
                };

                using (Pen whiteOutline = new Pen(Color.White, 3.0f) { LineJoin = LineJoin.Round })
                {
                    g.DrawPolygon(whiteOutline, arrow);
                }
                using (SolidBrush blackFill = new SolidBrush(Color.FromArgb(255, 14, 14, 18)))
                {
                    g.FillPolygon(blackFill, arrow);
                }

                SaveBitmapAsCur(bmp, path, 4, 3);
            }
        }

        private static void GenerateMacHandCursor(string path)
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (GraphicsPath gp = new GraphicsPath())
                {
                    // Sleek Apple pointer finger + palm silhouette
                    gp.AddRectangle(new RectangleF(12, 3, 4.5f, 13));
                    gp.AddRectangle(new RectangleF(16.5f, 9, 4, 9));
                    gp.AddRectangle(new RectangleF(20.5f, 10.5f, 3.8f, 8));
                    gp.AddEllipse(new RectangleF(9.5f, 13, 15.5f, 14));
                    using (Pen outline = new Pen(Color.FromArgb(255, 18, 18, 22), 2.4f) { LineJoin = LineJoin.Round })
                    {
                        g.DrawPath(outline, gp);
                    }
                    g.FillPath(Brushes.White, gp);
                }

                SaveBitmapAsCur(bmp, path, 14, 3);
            }
        }

        private static void GenerateMacIBeamCursor(string path)
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (Pen wPen = new Pen(Color.White, 3.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (Pen bPen = new Pen(Color.FromArgb(255, 18, 18, 22), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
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

        // Writes a modern PNG-in-CUR (supported natively on Windows Vista through Windows 11!)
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
                // ICONDIR header (6 bytes)
                bw.Write((ushort)0); // Reserved
                bw.Write((ushort)2); // Type = 2 (CUR)
                bw.Write((ushort)1); // Image count = 1

                // ICONDIRENTRY (16 bytes)
                bw.Write((byte)(bmp.Width >= 256 ? 0 : bmp.Width));
                bw.Write((byte)(bmp.Height >= 256 ? 0 : bmp.Height));
                bw.Write((byte)0); // Color palette
                bw.Write((byte)0); // Reserved
                bw.Write(hotX);    // Hotspot X
                bw.Write(hotY);    // Hotspot Y
                bw.Write((uint)pngBytes.Length); // Data size
                bw.Write((uint)22); // Offset = 6 + 16

                bw.Write(pngBytes);
            }
        }
    }
}
