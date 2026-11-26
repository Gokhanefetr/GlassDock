using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace GlassDock
{
    public class TopBarWindow : Window
    {
        private TextBlock _activeAppText;
        private TextBlock _ramText;
        private StackPanel _batteryPanel;
        private TextBlock _batteryIcon;
        private TextBlock _batteryText;
        private TextBlock _clockText;
        private DispatcherTimer _timer;
        private int _myPid;
        private bool _appBarRegistered;
        private uint _appBarCallbackMsg;

        public Action OnOpenLaunchpad;
        public Action OnToggleWindowsTaskbar;
        public Action OnToggleAutoHideDock;
        public Action OnToggleStartup;
        public Action OnExitApp;
        public Func<bool> GetHideWindowsTaskbar;
        public Func<bool> GetAutoHideDock;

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

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public TopBarWindow()
        {
            _myPid = Process.GetCurrentProcess().Id;
            Title = "GlassDock TopBar";
            Height = 30;
            Width = SystemParameters.PrimaryScreenWidth;
            Left = 0;
            Top = 0;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.CornerRadius = new CornerRadius(0);
            chrome.GlassFrameThickness = new Thickness(-1);
            chrome.ResizeBorderThickness = new Thickness(0);
            WindowChrome.SetWindowChrome(this, chrome);

            BuildUI();

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += OnClosing;
        }

        private void BuildUI()
        {
            Border root = new Border();
            root.Background = new SolidColorBrush(Color.FromArgb(40, 12, 14, 20));
            root.BorderBrush = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255));
            root.BorderThickness = new Thickness(0, 0, 0, 1);
            root.Padding = new Thickness(12, 0, 14, 0);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // === LEFT SIDE: Apple-style Logo + Active App + Quick Menus ===
            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.VerticalAlignment = VerticalAlignment.Center;

            // Apple-inspired sleek glowing emblem button
            Border logoBtn = CreateTopButton(BuildLogoIcon(), "GlassDock Sistem Menüsü", null);
            logoBtn.Padding = new Thickness(8, 3, 8, 3);
            logoBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ContextMenu cm = BuildAppleMenu();
                cm.PlacementTarget = logoBtn;
                cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                cm.IsOpen = true;
            };
            left.Children.Add(logoBtn);

            // Bold Active App Name
            _activeAppText = new TextBlock();
            _activeAppText.Text = "Masaüstü";
            _activeAppText.FontFamily = new FontFamily("Segoe UI Semibold");
            _activeAppText.FontSize = 12.5;
            _activeAppText.Foreground = Brushes.White;
            _activeAppText.VerticalAlignment = VerticalAlignment.Center;
            _activeAppText.Margin = new Thickness(6, 0, 12, 0);
            left.Children.Add(_activeAppText);

            // Quick Menu Items
            left.Children.Add(CreateTextMenuButton("Dosyalar", delegate { AppCatalog.LaunchItem("explorer.exe", null); }));
            left.Children.Add(CreateTextMenuButton("Terminal", delegate { AppCatalog.LaunchItem("powershell.exe", null); }));
            left.Children.Add(CreateTextMenuButton("Görev Yöneticisi", delegate { AppCatalog.LaunchItem("taskmgr.exe", null); }));

            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            // === RIGHT SIDE: Status Strip (RAM, Wi-Fi, Sound, Battery, Spotlight, Clock) ===
            StackPanel right = new StackPanel();
            right.Orientation = Orientation.Horizontal;
            right.VerticalAlignment = VerticalAlignment.Center;

            // Subtle RAM pill
            Border ramPill = new Border();
            ramPill.CornerRadius = new CornerRadius(6);
            ramPill.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            ramPill.Padding = new Thickness(7, 2, 7, 2);
            ramPill.Margin = new Thickness(0, 0, 6, 0);
            ramPill.VerticalAlignment = VerticalAlignment.Center;
            ramPill.Cursor = Cursors.Hand;
            ramPill.ToolTip = "Görev Yöneticisini Aç";
            ramPill.MouseLeftButtonUp += delegate { AppCatalog.LaunchItem("taskmgr.exe", null); };
            _ramText = new TextBlock();
            _ramText.FontFamily = new FontFamily("Segoe UI");
            _ramText.FontSize = 11;
            _ramText.Foreground = new SolidColorBrush(Color.FromArgb(215, 255, 255, 255));
            ramPill.Child = _ramText;
            right.Children.Add(ramPill);

            // Sound button
            right.Children.Add(CreateGlyphButton("\uE767", "Ses Ayarları", delegate { AppCatalog.LaunchItem("ms-settings:sound", null); }));

            // Wi-Fi button
            right.Children.Add(CreateGlyphButton("\uE701", "Ağ ve Wi-Fi", delegate { AppCatalog.LaunchItem("ms-availablenetworks:", null); }));

            // Battery indicator (auto-hidden on desktop PCs without battery)
            _batteryPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
            _batteryIcon = new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0) };
            _batteryText = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 11.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            _batteryPanel.Children.Add(_batteryIcon);
            _batteryPanel.Children.Add(_batteryText);
            right.Children.Add(_batteryPanel);

            // Spotlight Search icon
            right.Children.Add(CreateGlyphButton("\uE721", "Spotlight / Launchpad (Alt+Space)", delegate
            {
                if (OnOpenLaunchpad != null) OnOpenLaunchpad();
            }));

            // Live Turkish Date & Time
            _clockText = new TextBlock();
            _clockText.FontFamily = new FontFamily("Segoe UI Semibold");
            _clockText.FontSize = 12;
            _clockText.Foreground = Brushes.White;
            _clockText.VerticalAlignment = VerticalAlignment.Center;

            Border clockBtn = CreateTopButton(_clockText, "Tarih ve Saat", delegate
            {
                if (OnOpenLaunchpad != null) OnOpenLaunchpad();
            });
            clockBtn.Margin = new Thickness(4, 0, 0, 0);
            right.Children.Add(clockBtn);

            Grid.SetColumn(right, 1);
            grid.Children.Add(right);

            root.Child = grid;
            Content = root;
        }

        private UIElement BuildLogoIcon()
        {
            // Clean crisp geometric Apple-inspired glowing orb/prism emblem
            Grid g = new Grid { Width = 14, Height = 14 };
            Ellipse outer = new Ellipse();
            outer.Width = 13;
            outer.Height = 13;
            outer.Fill = new LinearGradientBrush(
                Color.FromRgb(255, 255, 255),
                Color.FromRgb(175, 205, 255),
                new Point(0, 0), new Point(1, 1));
            Ellipse shine = new Ellipse();
            shine.Width = 5;
            shine.Height = 5;
            shine.Fill = new SolidColorBrush(Color.FromArgb(200, 10, 132, 255));
            shine.HorizontalAlignment = HorizontalAlignment.Center;
            shine.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(outer);
            g.Children.Add(shine);
            return g;
        }

        private Border CreateTextMenuButton(string text, Action onClick)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontFamily = new FontFamily("Segoe UI");
            tb.FontSize = 12;
            tb.Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
            tb.VerticalAlignment = VerticalAlignment.Center;
            return CreateTopButton(tb, null, onClick);
        }

        private Border CreateGlyphButton(string glyph, string tooltip, Action onClick)
        {
            TextBlock tb = new TextBlock();
            tb.Text = glyph;
            tb.FontFamily = new FontFamily("Segoe MDL2 Assets");
            tb.FontSize = 13;
            tb.Foreground = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255));
            tb.VerticalAlignment = VerticalAlignment.Center;
            return CreateTopButton(tb, tooltip, onClick);
        }

        private Border CreateTopButton(UIElement child, string tooltip, Action onClick)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(6);
            b.Background = Brushes.Transparent;
            b.Padding = new Thickness(7, 3, 7, 3);
            b.Margin = new Thickness(1, 0, 1, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Cursor = Cursors.Hand;
            if (!string.IsNullOrEmpty(tooltip)) b.ToolTip = tooltip;
            b.Child = child;

            b.MouseEnter += delegate { b.Background = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)); };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            if (onClick != null)
            {
                b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    onClick();
                };
            }
            return b;
        }

        private ContextMenu BuildAppleMenu()
        {
            ContextMenu cm = new ContextMenu();

            MenuItem miAbout = new MenuItem { Header = "Bu Bilgisayar Hakkında" };
            miAbout.Click += delegate { AppCatalog.LaunchItem("ms-settings:about", null); };
            cm.Items.Add(miAbout);

            MenuItem miSettings = new MenuItem { Header = "Sistem Ayarları..." };
            miSettings.Click += delegate { AppCatalog.LaunchItem("ms-settings:", null); };
            cm.Items.Add(miSettings);

            MenuItem miLaunch = new MenuItem { Header = "Launchpad / Başlat (Alt+Space)" };
            miLaunch.Click += delegate { if (OnOpenLaunchpad != null) OnOpenLaunchpad(); };
            cm.Items.Add(miLaunch);

            cm.Items.Add(new Separator());

            bool tbHidden = GetHideWindowsTaskbar != null && GetHideWindowsTaskbar();
            MenuItem miTaskbar = new MenuItem { Header = tbHidden ? "Windows Görev Çubuğunu Göster" : "Windows Görev Çubuğunu Gizle" };
            miTaskbar.Click += delegate { if (OnToggleWindowsTaskbar != null) OnToggleWindowsTaskbar(); };
            cm.Items.Add(miTaskbar);

            bool autoHide = GetAutoHideDock != null && GetAutoHideDock();
            MenuItem miAutoHide = new MenuItem { Header = autoHide ? "✓ Dock Otomatik Gizle (Açık)" : "Dock Otomatik Gizle" };
            miAutoHide.Click += delegate { if (OnToggleAutoHideDock != null) OnToggleAutoHideDock(); };
            cm.Items.Add(miAutoHide);

            MenuItem miStartup = new MenuItem { Header = AppCatalog.IsStartupEnabled() ? "✓ Windows Başlangıcında Çalıştır (Açık)" : "Windows Başlangıcında Çalıştır" };
            miStartup.Click += delegate { if (OnToggleStartup != null) OnToggleStartup(); };
            cm.Items.Add(miStartup);

            cm.Items.Add(new Separator());

            MenuItem miLock = new MenuItem { Header = "Ekranı Kilitle" };
            miLock.Click += delegate { NativeMethods.LockWorkStation(); };
            cm.Items.Add(miLock);

            MenuItem miSleep = new MenuItem { Header = "Uyku" };
            miSleep.Click += delegate { System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false); };
            cm.Items.Add(miSleep);

            MenuItem miRestart = new MenuItem { Header = "Yeniden Başlat..." };
            miRestart.Click += delegate
            {
                if (MessageBox.Show("Bilgisayarı yeniden başlatmak istiyor musunuz?", "GlassDock", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    Process.Start("shutdown", "/r /t 0");
                }
            };
            cm.Items.Add(miRestart);

            MenuItem miShutdown = new MenuItem { Header = "Sistemi Kapat..." };
            miShutdown.Click += delegate
            {
                if (MessageBox.Show("Bilgisayarı kapatmak istiyor musunuz?", "GlassDock", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    Process.Start("shutdown", "/s /t 0");
                }
            };
            cm.Items.Add(miShutdown);

            cm.Items.Add(new Separator());

            MenuItem miQuit = new MenuItem { Header = "GlassDock'tan Çık" };
            miQuit.Click += delegate { if (OnExitApp != null) OnExitApp(); };
            cm.Items.Add(miQuit);

            return cm;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle | NativeMethods.WS_EX_TOOLWINDOW);

            // Real Windows 11 Hardware Acrylic Glass Blur (cool dark tint, flat edges)
            NativeMethods.EnableAcrylicGlass(hwnd, 0x991E1713, NativeMethods.DWMWCP_DONOTROUND);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            RegisterTopAppBar();

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += delegate { RefreshStatus(); };
            _timer.Start();
            RefreshStatus();
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_timer != null) _timer.Stop();
            UnregisterTopAppBar();
        }

        private void RegisterTopAppBar()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                PresentationSource src = PresentationSource.FromVisual(this);
                double scaleX = 1.0;
                double scaleY = 1.0;
                if (src != null && src.CompositionTarget != null)
                {
                    scaleX = src.CompositionTarget.TransformToDevice.M11;
                    scaleY = src.CompositionTarget.TransformToDevice.M22;
                }

                _appBarCallbackMsg = NativeMethods.RegisterWindowMessage("GlassDock_TopAppBar_Msg");
                NativeMethods.APPBARDATA abd = new NativeMethods.APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(NativeMethods.APPBARDATA));
                abd.hWnd = hwnd;
                abd.uCallbackMessage = _appBarCallbackMsg;

                NativeMethods.SHAppBarMessage(NativeMethods.ABM_NEW, ref abd);
                _appBarRegistered = true;

                abd.uEdge = NativeMethods.ABE_TOP;
                abd.rc.Left = 0;
                abd.rc.Top = 0;
                abd.rc.Right = (int)Math.Round(SystemParameters.PrimaryScreenWidth * scaleX);
                abd.rc.Bottom = (int)Math.Round(Height * scaleY);

                NativeMethods.SHAppBarMessage(NativeMethods.ABM_QUERYPOS, ref abd);
                abd.rc.Bottom = abd.rc.Top + (int)Math.Round(Height * scaleY);
                NativeMethods.SHAppBarMessage(NativeMethods.ABM_SETPOS, ref abd);

                Left = 0;
                Top = 0;
                Width = SystemParameters.PrimaryScreenWidth;
            }
            catch { }
        }

        public void UnregisterTopAppBar()
        {
            if (!_appBarRegistered) return;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.APPBARDATA abd = new NativeMethods.APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(NativeMethods.APPBARDATA));
                abd.hWnd = hwnd;
                NativeMethods.SHAppBarMessage(NativeMethods.ABM_REMOVE, ref abd);
                _appBarRegistered = false;
            }
            catch { }
        }

        private void RefreshStatus()
        {
            try
            {
                _clockText.Text = DateTime.Now.ToString("dd MMM ddd  HH:mm");
                _activeAppText.Text = NativeMethods.GetForegroundAppName(_myPid);

                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref mem))
                {
                    _ramText.Text = string.Format("RAM %{0}", mem.dwMemoryLoad);
                }

                System.Windows.Forms.PowerStatus ps = System.Windows.Forms.SystemInformation.PowerStatus;
                if (ps.BatteryChargeStatus == System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)
                {
                    _batteryPanel.Visibility = Visibility.Collapsed;
                }
                else
                {
                    _batteryPanel.Visibility = Visibility.Visible;
                    int pct = (int)Math.Round(ps.BatteryLifePercent * 100);
                    bool charging = ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
                    _batteryIcon.Text = charging ? "\uEBAB" : "\uE83F";
                    _batteryText.Text = string.Format("%{0}", pct);
                }
            }
            catch { }
        }
    }
}
