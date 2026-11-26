using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace GlassDock
{
    public class DockBackdropWindow : Window
    {
        private uint _tint;

        public DockBackdropWindow(uint initialTint)
        {
            _tint = initialTint;
            Title = "GlassDock Backdrop";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            IsHitTestVisible = false;
            Width = 300;
            Height = 52;
            MinHeight = 36;
            MinWidth = 80;

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.CornerRadius = new CornerRadius(0);
            chrome.GlassFrameThickness = new Thickness(-1);
            chrome.ResizeBorderThickness = new Thickness(0);
            WindowChrome.SetWindowChrome(this, chrome);

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
                    exStyle | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE);

                NativeMethods.EnableAcrylicGlass(hwnd, _tint, NativeMethods.DWMWCP_ROUND);
            };
        }

        public void SetAcrylicTint(uint abgrTint)
        {
            _tint = abgrTint;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    NativeMethods.EnableAcrylicGlass(hwnd, _tint, NativeMethods.DWMWCP_ROUND);
                }
            }
            catch { }
        }
    }

    public class DockSlot
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string LaunchPath { get; set; }
        public string Arguments { get; set; }
        public string ProcessMatch { get; set; }
        public string Kind { get; set; }
        public bool IsRunning { get; set; }
        public IntPtr ActiveHwnd { get; set; }
        public List<RunningWindowInfo> OpenWindows { get; set; }

        public Grid Container { get; set; }
        public Border IconBox { get; set; }
        public Border RunningDot { get; set; }
        public TranslateTransform BounceTransform { get; set; }

        public double CurrentSize { get; set; }
        public double TargetSize { get; set; }

        public DockSlot()
        {
            OpenWindows = new List<RunningWindowInfo>();
        }
    }

    public class DockWindow : Window
    {
        private const int HOTKEY_ID = 9001;
        private const int HOTKEY_STANDBY = 9002;
        private const int HOTKEY_DESKICONS = 9003;

        private DockConfig _config;
        private DockBackdropWindow _backdrop;
        private TopBarWindow _topBar;
        private DynamicIslandWindow _island;
        private StageManagerWindow _stageManager;
        private StandByWindow _standBy;
        private LaunchpadWindow _launchpad;
        private ControlCenterWindow _controlCenter;
        private WindowPickerWindow _windowPicker;
        private string _lastWallpaperSlot;

        private Canvas _overlayCanvas;
        private Grid _dockContainer;
        private TranslateTransform _dockHideTransform;
        private Border _dockPill;
        private StackPanel _dockPanel;
        private StackPanel _tooltipWrap;
        private TextBlock _tooltipText;
        private TextBlock _dockClockTime;
        private TextBlock _dockClockDate;

        private List<DockSlot> _slots;
        private List<RunningWindowInfo> _lastRunning;
        private Dictionary<string, ImageSource> _iconCache;
        private DispatcherTimer _pollTimer;
        private System.Windows.Forms.NotifyIcon _trayIcon;
        private HwndSource _hwndSource;
        private int _myPid;
        private int _pollTick;
        private bool _isClosing;
        private bool _isFullscreenActive;
        private bool _isWindowDodging;
        private bool _dockRevealed;
        private DateTime _bottomEdgeHoverSince;
        private double _autoHideOffset;
        private double _lastBgLeft, _lastBgTop, _lastBgW, _lastBgH;

        // Drag-to-reorder state for pinned icons
        private DockSlot _dragSlot;
        private Point _dragStartPoint;
        private bool _didReorderDrag;

        public DockWindow()
        {
            _myPid = Process.GetCurrentProcess().Id;
            _dockRevealed = true;
            _bottomEdgeHoverSince = DateTime.MinValue;
            _config = AppCatalog.LoadOrCreateConfig();
            _slots = new List<DockSlot>();
            _lastRunning = new List<RunningWindowInfo>();
            _iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

            Title = "GlassDock";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            AllowDrop = true;
            Height = 112;

            _launchpad = new LaunchpadWindow();
            _launchpad.OnPinRequested = HandlePinFromLaunchpad;
            _launchpad.OnPinFolderRequested = HandlePinDroppedPath;
            _launchpad.OnOpenControlCenter = ToggleControlCenter;
            _launchpad.OnOpenStandBy = ShowStandByClock;
            _launchpad.OnToggleDesktopIcons = HandleToggleDesktopIcons;
            _launchpad.OnToggleStageManager = ToggleStageManager;
            _launchpad.OnToggleMacCursors = ToggleMacCursors;
            _launchpad.OnToggleDynamicWallpaper = ToggleDynamicWallpaper;

            _controlCenter = new ControlCenterWindow();
            _controlCenter.OnOpenStandBy = ShowStandByClock;
            _controlCenter.OnToggleDesktopIcons = HandleToggleDesktopIcons;
            _windowPicker = new WindowPickerWindow();
            _standBy = new StandByWindow();

            BuildUI();
            SetupTrayIcon();

            DragEnter += OnExternalDragEnter;
            DragLeave += OnExternalDragLeave;
            Drop += OnExternalDrop;

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += OnClosing;
        }

        private void BuildUI()
        {
            Grid root = new Grid();
            root.Background = null;

            _overlayCanvas = new Canvas();
            _overlayCanvas.IsHitTestVisible = false;

            // Floating Glass Tooltip Pill + Caret Arrow
            _tooltipWrap = new StackPanel();
            _tooltipWrap.Visibility = Visibility.Collapsed;
            _tooltipWrap.HorizontalAlignment = HorizontalAlignment.Center;

            Border tipPill = new Border();
            tipPill.CornerRadius = new CornerRadius(9);
            tipPill.Background = new SolidColorBrush(Color.FromArgb(236, 22, 24, 34));
            tipPill.BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255));
            tipPill.BorderThickness = new Thickness(1);
            tipPill.Padding = new Thickness(11, 4, 11, 4);
            tipPill.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 12,
                ShadowDepth = 2,
                Opacity = 0.5
            };

            _tooltipText = new TextBlock();
            _tooltipText.FontFamily = new FontFamily("Segoe UI Semibold");
            _tooltipText.FontSize = 11.5;
            _tooltipText.Foreground = Brushes.White;
            tipPill.Child = _tooltipText;

            Polygon arrow = new Polygon();
            arrow.Points = new PointCollection(new Point[] { new Point(0, 0), new Point(8, 0), new Point(4, 4) });
            arrow.Fill = new SolidColorBrush(Color.FromArgb(236, 22, 24, 34));
            arrow.HorizontalAlignment = HorizontalAlignment.Center;
            arrow.Margin = new Thickness(0, -1, 0, 0);

            _tooltipWrap.Children.Add(tipPill);
            _tooltipWrap.Children.Add(arrow);
            _overlayCanvas.Children.Add(_tooltipWrap);

            // Dock Container
            _dockHideTransform = new TranslateTransform(0, 0);
            _dockContainer = new Grid();
            _dockContainer.HorizontalAlignment = HorizontalAlignment.Center;
            _dockContainer.VerticalAlignment = VerticalAlignment.Bottom;
            _dockContainer.Margin = new Thickness(0, 0, 0, 7);
            _dockContainer.RenderTransform = _dockHideTransform;

            // Liquid Glass Pill Rim (sits right on top of Hardware Acrylic Backdrop)
            _dockPill = new Border();
            _dockPill.Height = GetPillHeightForBaseSize(_config.BaseIconSize);
            _dockPill.MinWidth = 100;
            _dockPill.VerticalAlignment = VerticalAlignment.Bottom;
            _dockPill.CornerRadius = new CornerRadius(15);
            _dockPill.BorderThickness = new Thickness(1);
            _dockPill.ContextMenu = BuildDockContextMenu();

            // Icons row
            _dockPanel = new StackPanel();
            _dockPanel.Orientation = Orientation.Horizontal;
            _dockPanel.VerticalAlignment = VerticalAlignment.Bottom;
            _dockPanel.Margin = new Thickness(10, 0, 10, 5);
            _dockPanel.ContextMenu = BuildDockContextMenu();

            _dockContainer.Children.Add(_dockPill);
            _dockContainer.Children.Add(_dockPanel);

            root.Children.Add(_dockContainer);
            root.Children.Add(_overlayCanvas);
            Content = root;
        }

        private double GetPillHeightForBaseSize(double baseSz)
        {
            return Math.Round(baseSz + 14.0);
        }

        private uint GetAcrylicTintForTheme(string theme)
        {
            if (theme == "light_glass") return 0x8AF4F2EE;
            if (theme == "transparent") return 0x26181614;
            if (theme == "neon_glow") return 0xB81C1410;
            return 0x9E201814; // dark_glass
        }

        private void ApplyThemeVisuals()
        {
            string t = string.IsNullOrEmpty(_config.ThemeMode) ? "dark_glass" : _config.ThemeMode;

            if (_backdrop != null)
            {
                _backdrop.SetAcrylicTint(GetAcrylicTintForTheme(t));
            }

            if (t == "light_glass")
            {
                _dockPill.Background = new LinearGradientBrush(
                    Color.FromArgb(95, 255, 255, 255),
                    Color.FromArgb(45, 230, 235, 245),
                    new Point(0, 0), new Point(0, 1));
                _dockPill.BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(190, 255, 255, 255),
                    Color.FromArgb(75, 200, 210, 225),
                    new Point(0, 0), new Point(0, 1));
                _dockPill.BorderThickness = new Thickness(1.1);
            }
            else if (t == "transparent")
            {
                // 100% pure transparent — floating icons directly over wallpaper, no box!
                _dockPill.Background = Brushes.Transparent;
                _dockPill.BorderBrush = Brushes.Transparent;
                _dockPill.BorderThickness = new Thickness(0);
                if (_backdrop != null && _backdrop.IsVisible) _backdrop.Hide();
            }
            else if (t == "neon_glow")
            {
                _dockPill.Background = new LinearGradientBrush(
                    Color.FromArgb(55, 24, 28, 48),
                    Color.FromArgb(30, 10, 12, 22),
                    new Point(0, 0), new Point(0, 1));
                LinearGradientBrush neon = new LinearGradientBrush();
                neon.StartPoint = new Point(0, 0);
                neon.EndPoint = new Point(1, 1);
                neon.GradientStops.Add(new GradientStop(Color.FromArgb(220, 10, 132, 255), 0.0));
                neon.GradientStops.Add(new GradientStop(Color.FromArgb(220, 191, 90, 242), 0.5));
                neon.GradientStops.Add(new GradientStop(Color.FromArgb(220, 100, 210, 255), 1.0));
                _dockPill.BorderBrush = neon;
                _dockPill.BorderThickness = new Thickness(1.5);
            }
            else // dark_glass
            {
                _dockPill.Background = new LinearGradientBrush(
                    Color.FromArgb(44, 255, 255, 255),
                    Color.FromArgb(14, 15, 18, 28),
                    new Point(0, 0), new Point(0, 1));
                _dockPill.BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(120, 255, 255, 255),
                    Color.FromArgb(28, 255, 255, 255),
                    new Point(0, 0), new Point(0, 1));
                _dockPill.BorderThickness = new Thickness(1);
            }

            bool isLight = (t == "light_glass");
            if (_dockClockTime != null) _dockClockTime.Foreground = isLight ? new SolidColorBrush(Color.FromRgb(22, 24, 30)) : Brushes.White;
            if (_dockClockDate != null) _dockClockDate.Foreground = isLight ? new SolidColorBrush(Color.FromArgb(190, 30, 34, 44)) : new SolidColorBrush(Color.FromArgb(180, 255, 255, 255));
        }

        private void OnExternalDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dockPill.BorderBrush = new SolidColorBrush(Color.FromRgb(10, 132, 255));
                _dockPill.BorderThickness = new Thickness(2);
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
        }

        private void OnExternalDragLeave(object sender, DragEventArgs e)
        {
            ApplyThemeVisuals();
        }

        private void OnExternalDrop(object sender, DragEventArgs e)
        {
            ApplyThemeVisuals();
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null)
                {
                    foreach (string f in files)
                    {
                        HandlePinDroppedPath(f);
                    }
                }
            }
        }

        private void HandlePinDroppedPath(string path)
        {
            DockItemConfig item = AppCatalog.CreateItemFromDroppedPath(path);
            if (item == null) return;
            bool exists = _config.PinnedApps.Any(delegate(DockItemConfig p)
            {
                return string.Equals(p.Name, item.Name, StringComparison.OrdinalIgnoreCase);
            });
            if (!exists)
            {
                _config.PinnedApps.Add(item);
                AppCatalog.SaveConfig(_config);
                RebuildDockSlots();
            }
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
                exStyle | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);

            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
                NativeMethods.RegisterHotKey(hwnd, HOTKEY_ID, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_SPACE);
                NativeMethods.RegisterHotKey(hwnd, HOTKEY_STANDBY, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x53); // Alt + S
                NativeMethods.RegisterHotKey(hwnd, HOTKEY_DESKICONS, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x48); // Alt + H
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HOTKEY_ID) { ToggleLaunchpad(); handled = true; }
                else if (id == HOTKEY_STANDBY) { ShowStandByClock(); handled = true; }
                else if (id == HOTKEY_DESKICONS) { HandleToggleDesktopIcons(); handled = true; }
            }
            return IntPtr.Zero;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _backdrop = new DockBackdropWindow(GetAcrylicTintForTheme(_config.ThemeMode));
            if (_config.ThemeMode != "transparent")
            {
                _backdrop.Show();
            }

            if (_config.ShowTopBar)
            {
                InitTopBar();
            }

            if (_config.ShowDynamicIsland)
            {
                InitDynamicIsland();
            }

            if (_config.ShowStageManager)
            {
                InitStageManager();
            }

            if (_config.EnableMacCursors)
            {
                MacExtras.ApplyMacCursors(true);
            }

            if (_config.EnableDynamicWallpaper)
            {
                ApplyTimeBasedWallpaper(false);
            }

            if (_config.HideWindowsTaskbar)
            {
                NativeMethods.SetWindowsTaskbarVisible(false);
            }

            WindowState = WindowState.Normal;
            Visibility = Visibility.Visible;
            RepositionDock();
            RebuildDockSlots();
            ApplyThemeVisuals();

            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
                NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                string logFile = System.IO.Path.Combine(AppCatalog.AppDir, "glassdock.log");
                File.AppendAllText(logFile, string.Format("{0:s} GlassDock v3 LOADED! Visible={1} Theme={2} FullscreenHide={3} Pos=({4},{5}) Slots={6}{7}",
                    DateTime.Now, IsVisible, _config.ThemeMode, _config.HideOnFullscreen, Left, Top, _slots.Count, Environment.NewLine));
            }
            catch { }

            CompositionTarget.Rendering += OnRenderFrame;

            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromMilliseconds(220);
            _pollTimer.Tick += delegate { PollRunningApps(); };
            _pollTimer.Start();
            PollRunningApps();
        }

        private void InitTopBar()
        {
            if (_topBar != null) return;
            _topBar = new TopBarWindow();
            _topBar.OnOpenLaunchpad = ToggleLaunchpad;
            _topBar.OnToggleWindowsTaskbar = ToggleWindowsTaskbar;
            _topBar.OnToggleAutoHideDock = ToggleAutoHideDock;
            _topBar.OnToggleStartup = ToggleStartup;
            _topBar.OnExitApp = delegate { Close(); };
            _topBar.GetHideWindowsTaskbar = delegate { return _config.HideWindowsTaskbar; };
            _topBar.GetAutoHideDock = delegate { return _config.AutoHideDock; };
            _topBar.Show();
        }

        private void InitDynamicIsland()
        {
            if (_island != null) return;
            _island = new DynamicIslandWindow();
            _island.OnOpenSpotlight = ToggleLaunchpad;
            _island.OnOpenControlCenter = ToggleControlCenter;
            _island.OnToggleIslandOff = ToggleDynamicIsland;
            _island.Show();
        }

        private void ToggleDynamicIsland()
        {
            _config.ShowDynamicIsland = !_config.ShowDynamicIsland;
            if (_config.ShowDynamicIsland)
            {
                InitDynamicIsland();
            }
            else if (_island != null)
            {
                _island.Close();
                _island = null;
            }
            AppCatalog.SaveConfig(_config);
        }

        private void InitStageManager()
        {
            if (_stageManager != null) return;
            _stageManager = new StageManagerWindow(_myPid);
            _stageManager.OnDisableStageManager = ToggleStageManager;
            _stageManager.Show();
        }

        private void ToggleStageManager()
        {
            _config.ShowStageManager = !_config.ShowStageManager;
            if (_config.ShowStageManager)
            {
                InitStageManager();
                NotifyIsland("\uE737", "Stage Manager Açık", "Sol kenar uygulama kartları aktif", Color.FromRgb(94, 92, 230));
            }
            else if (_stageManager != null)
            {
                _stageManager.Close();
                _stageManager = null;
                NotifyIsland("\uE737", "Stage Manager Kapatıldı", "İstediğiniz zaman sağ tıktan açabilirsiniz", Color.FromRgb(142, 142, 147));
            }
            AppCatalog.SaveConfig(_config);
        }

        private void ToggleMacCursors()
        {
            _config.EnableMacCursors = !_config.EnableMacCursors;
            MacExtras.ApplyMacCursors(_config.EnableMacCursors);
            AppCatalog.SaveConfig(_config);
            NotifyIsland("\uE8B0",
                _config.EnableMacCursors ? "macOS İmleç Aktif" : "Windows İmleç Geri Yüklendi",
                _config.EnableMacCursors ? "Apple siyah-beyaz imleç uygulandı" : "Standart sistem imleci aktif",
                Color.FromRgb(10, 132, 255));
        }

        private void HandleToggleDesktopIcons()
        {
            bool visible = MacExtras.ToggleDesktopIcons();
            NotifyIsland("\uE7F4",
                visible ? "Masaüstü İkonları Gösterildi" : "Temiz Apple Masaüstü",
                visible ? "Kısayollar tekrar görünür" : "Geri getirmek için Alt+H basın",
                Color.FromRgb(48, 209, 88));
        }

        private void ShowStandByClock()
        {
            if (_standBy != null && !_standBy.IsVisible)
            {
                _standBy.ShowStandBy();
            }
        }

        private void ToggleDynamicWallpaper()
        {
            _config.EnableDynamicWallpaper = !_config.EnableDynamicWallpaper;
            if (_config.EnableDynamicWallpaper)
            {
                ApplyTimeBasedWallpaper(true);
            }
            else
            {
                if (!string.IsNullOrEmpty(_config.OriginalWallpaper) && File.Exists(_config.OriginalWallpaper))
                {
                    MacExtras.SetWallpaperPath(_config.OriginalWallpaper);
                }
                NotifyIsland("\uEB9F", "Dinamik Duvar Kağıdı Kapalı", "Eski duvar kağıdınız geri yüklendi", Color.FromRgb(142, 142, 147));
            }
            AppCatalog.SaveConfig(_config);
        }

        private void ApplyTimeBasedWallpaper(bool notify, string forcedSlot = null)
        {
            try
            {
                if (string.IsNullOrEmpty(_config.OriginalWallpaper))
                {
                    string cur = MacExtras.GetCurrentWallpaperPath();
                    if (!string.IsNullOrEmpty(cur) && cur.IndexOf("GlassDock\\wallpapers", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        _config.OriginalWallpaper = cur;
                        AppCatalog.SaveConfig(_config);
                    }
                }
                string slot = string.IsNullOrEmpty(forcedSlot) ? MacExtras.GetCurrentTimeSlot() : forcedSlot;
                _lastWallpaperSlot = slot;
                MacExtras.ApplyDynamicWallpaper(slot);
                if (notify)
                {
                    NotifyIsland("\uEB9F", "macOS Duvar Kağıdı", MacExtras.GetTimeSlotTurkishName(slot) + " uygulandı", Color.FromRgb(255, 159, 10));
                }
            }
            catch { }
        }

        private void NotifyIsland(string glyph, string title, string sub, Color accent)
        {
            if (_island != null)
            {
                _island.ShowSystemToast(glyph, title, sub, accent);
            }
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _isClosing = true;
            CompositionTarget.Rendering -= OnRenderFrame;
            if (_pollTimer != null) _pollTimer.Stop();

            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.UnregisterHotKey(hwnd, HOTKEY_ID);
                NativeMethods.UnregisterHotKey(hwnd, HOTKEY_STANDBY);
                NativeMethods.UnregisterHotKey(hwnd, HOTKEY_DESKICONS);
            }
            catch { }

            NativeMethods.SetWindowsTaskbarVisible(true);

            if (_topBar != null) try { _topBar.Close(); } catch { }
            if (_island != null) try { _island.Close(); } catch { }
            if (_stageManager != null) try { _stageManager.Close(); } catch { }
            if (_standBy != null) try { _standBy.Close(); } catch { }
            if (_launchpad != null) try { _launchpad.Close(); } catch { }
            if (_controlCenter != null) try { _controlCenter.Close(); } catch { }
            if (_windowPicker != null) try { _windowPicker.Close(); } catch { }
            if (_backdrop != null) try { _backdrop.Close(); } catch { }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
        }

        public void RepositionDock()
        {
            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;
            Rect workArea = SystemParameters.WorkArea;

            Width = screenW;
            Left = 0;

            if (_config.HideWindowsTaskbar)
            {
                Top = screenH - Height;
            }
            else
            {
                double bottomEdge = (workArea.Bottom < screenH - 5) ? workArea.Bottom : (screenH - 48);
                Top = bottomEdge - Height + 4;
            }
        }

        private void SyncBackdrop()
        {
            if (_backdrop == null || _isClosing || _dockPill.ActualWidth <= 0) return;

            if (_config.ThemeMode == "transparent" || _autoHideOffset > 65)
            {
                if (_backdrop.IsVisible) _backdrop.Hide();
                return;
            }
            else
            {
                if (!_backdrop.IsVisible)
                {
                    _backdrop.Show();
                    IntPtr myHwnd = new WindowInteropHelper(this).Handle;
                    NativeMethods.SetWindowPos(myHwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                        NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                }
            }

            try
            {
                Point pillPos = _dockPill.TranslatePoint(new Point(0, 0), this);
                double targetLeft = Left + pillPos.X;
                double targetTop = Top + pillPos.Y;
                double targetW = _dockPill.ActualWidth;
                double targetH = _dockPill.ActualHeight;

                if (Math.Abs(targetLeft - _lastBgLeft) > 0.5 ||
                    Math.Abs(targetTop - _lastBgTop) > 0.5 ||
                    Math.Abs(targetW - _lastBgW) > 0.5 ||
                    Math.Abs(targetH - _lastBgH) > 0.5)
                {
                    _backdrop.Left = targetLeft;
                    _backdrop.Top = targetTop;
                    _backdrop.Width = targetW;
                    _backdrop.Height = targetH;
                    _lastBgLeft = targetLeft;
                    _lastBgTop = targetTop;
                    _lastBgW = targetW;
                    _lastBgH = targetH;
                }
            }
            catch { }
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new System.Windows.Forms.NotifyIcon();
            _trayIcon.Text = "GlassDock v3 — Apple Masaüstü (Alt+Space)";
            _trayIcon.Icon = CreateTrayIconGraphic();
            _trayIcon.Visible = true;

            System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Başlat / Spotlight (Alt+Space)", null, delegate { Dispatcher.Invoke(new Action(ToggleLaunchpad)); });
            menu.Items.Add("Kontrol Merkezi", null, delegate { Dispatcher.Invoke(new Action(ToggleControlCenter)); });
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Windows Görev Çubuğunu Gizle / Göster", null, delegate { Dispatcher.Invoke(new Action(ToggleWindowsTaskbar)); });
            menu.Items.Add("Windows Başlangıcında Çalıştır", null, delegate { Dispatcher.Invoke(new Action(ToggleStartup)); });
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("GlassDock'u Kapat", null, delegate { Dispatcher.Invoke(new Action(Close)); });

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += delegate { Dispatcher.Invoke(new Action(ToggleLaunchpad)); };
        }

        private System.Drawing.Icon CreateTrayIconGraphic()
        {
            using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(32, 32))
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (System.Drawing.SolidBrush bg = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 24, 28, 40)))
                {
                    g.FillEllipse(bg, 1, 1, 30, 30);
                }
                System.Drawing.Color[] dots = new System.Drawing.Color[]
                {
                    System.Drawing.Color.FromArgb(255, 255, 69, 58),
                    System.Drawing.Color.FromArgb(255, 255, 159, 10),
                    System.Drawing.Color.FromArgb(255, 48, 209, 88),
                    System.Drawing.Color.FromArgb(255, 10, 132, 255),
                    System.Drawing.Color.FromArgb(255, 191, 90, 242),
                    System.Drawing.Color.FromArgb(255, 100, 210, 255)
                };
                int idx = 0;
                for (int r = 0; r < 2; r++)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        using (System.Drawing.SolidBrush b = new System.Drawing.SolidBrush(dots[idx++]))
                        {
                            g.FillEllipse(b, 6 + c * 7, 9 + r * 8, 5, 5);
                        }
                    }
                }
                IntPtr hIcon = bmp.GetHicon();
                return (System.Drawing.Icon)System.Drawing.Icon.FromHandle(hIcon).Clone();
            }
        }

        private ContextMenu BuildDockContextMenu()
        {
            ContextMenu cm = new ContextMenu();
            cm.Opened += delegate
            {
                cm.Items.Clear();

                MenuItem miLaunch = new MenuItem { Header = "Başlat / Spotlight (Alt+Space)" };
                miLaunch.Click += delegate { ToggleLaunchpad(); };
                cm.Items.Add(miLaunch);

                MenuItem miCtrl = new MenuItem { Header = "Kontrol Merkezi" };
                miCtrl.Click += delegate { ToggleControlCenter(); };
                cm.Items.Add(miCtrl);

                cm.Items.Add(new Separator());

                // Themes
                string t = string.IsNullOrEmpty(_config.ThemeMode) ? "dark_glass" : _config.ThemeMode;
                MenuItem miT1 = new MenuItem { Header = (t == "dark_glass" ? "✓ " : "   ") + "Tema: Koyu Liquid Glass" };
                miT1.Click += delegate { SetTheme("dark_glass"); };
                cm.Items.Add(miT1);

                MenuItem miT2 = new MenuItem { Header = (t == "light_glass" ? "✓ " : "   ") + "Tema: Açık Buzlu Cam" };
                miT2.Click += delegate { SetTheme("light_glass"); };
                cm.Items.Add(miT2);

                MenuItem miT3 = new MenuItem { Header = (t == "transparent" ? "✓ " : "   ") + "Tema: Komple Şeffaf (Kutusuz)" };
                miT3.Click += delegate { SetTheme("transparent"); };
                cm.Items.Add(miT3);

                MenuItem miT4 = new MenuItem { Header = (t == "neon_glow" ? "✓ " : "   ") + "Tema: Neon Parlak Kenar" };
                miT4.Click += delegate { SetTheme("neon_glow"); };
                cm.Items.Add(miT4);

                cm.Items.Add(new Separator());

                // Size presets
                MenuItem miSizeSm = new MenuItem { Header = (_config.BaseIconSize <= 35 ? "✓ " : "   ") + "Boyut: Küçük (34px)" };
                miSizeSm.Click += delegate { SetIconSizePreset(34, 48); };
                cm.Items.Add(miSizeSm);

                MenuItem miSizeMd = new MenuItem { Header = (_config.BaseIconSize > 35 && _config.BaseIconSize <= 40 ? "✓ " : "   ") + "Boyut: Orta (38px)" };
                miSizeMd.Click += delegate { SetIconSizePreset(38, 54); };
                cm.Items.Add(miSizeMd);

                MenuItem miSizeLg = new MenuItem { Header = (_config.BaseIconSize > 40 ? "✓ " : "   ") + "Boyut: Büyük (44px)" };
                miSizeLg.Click += delegate { SetIconSizePreset(44, 62); };
                cm.Items.Add(miSizeLg);

                cm.Items.Add(new Separator());

                // Behavior toggles
                MenuItem miDodge = new MenuItem { Header = (_config.SmartDodgeWindows ? "✓ " : "   ") + "Akıllı Gizleme (Pencere Açılınca Çekil)" };
                miDodge.Click += delegate { _config.SmartDodgeWindows = !_config.SmartDodgeWindows; AppCatalog.SaveConfig(_config); };
                cm.Items.Add(miDodge);

                MenuItem miFs = new MenuItem { Header = (_config.HideOnFullscreen ? "✓ " : "   ") + "Tam Ekranda Otomatik Gizle (Oyun/Video)" };
                miFs.Click += delegate { _config.HideOnFullscreen = !_config.HideOnFullscreen; AppCatalog.SaveConfig(_config); };
                cm.Items.Add(miFs);

                MenuItem miAutoHide = new MenuItem { Header = (_config.AutoHideDock ? "✓ " : "   ") + "Dock Her Zaman Otomatik Gizle" };
                miAutoHide.Click += delegate { ToggleAutoHideDock(); };
                cm.Items.Add(miAutoHide);

                MenuItem miTaskbar = new MenuItem { Header = _config.HideWindowsTaskbar ? "✓ Tam Apple Modu (Windows Çubuğunu Geri Getir)" : "   Windows Görev Çubuğunu Gizle" };
                miTaskbar.Click += delegate { ToggleWindowsTaskbar(); };
                cm.Items.Add(miTaskbar);

                MenuItem miTopBar = new MenuItem { Header = (_config.ShowTopBar ? "✓ " : "   ") + "Apple Üst Menü Çubuğu" };
                miTopBar.Click += delegate { ToggleTopBar(); };
                cm.Items.Add(miTopBar);

                MenuItem miIsland = new MenuItem { Header = (_config.ShowDynamicIsland ? "✓ " : "   ") + "Dynamic Island (Üst Kapsül)" };
                miIsland.Click += delegate { ToggleDynamicIsland(); };
                cm.Items.Add(miIsland);

                MenuItem miStage = new MenuItem { Header = (_config.ShowStageManager ? "✓ " : "   ") + "Stage Manager (Sol Kartlar)" };
                miStage.Click += delegate { ToggleStageManager(); };
                cm.Items.Add(miStage);

                MenuItem miCursor = new MenuItem { Header = (_config.EnableMacCursors ? "✓ " : "   ") + "macOS İmleç Stili" };
                miCursor.Click += delegate { ToggleMacCursors(); };
                cm.Items.Add(miCursor);

                MenuItem miWall = new MenuItem { Header = (_config.EnableDynamicWallpaper ? "✓ " : "   ") + "Dinamik Duvar Kağıdı (Saate Göre)" };
                miWall.Click += delegate { ToggleDynamicWallpaper(); };
                cm.Items.Add(miWall);

                MenuItem miDesk = new MenuItem { Header = (MacExtras.AreDesktopIconsVisible() ? "   Masaüstü İkonlarını Gizle (Alt+H)" : "✓ Masaüstü İkonlarını Göster (Alt+H)") };
                miDesk.Click += delegate { HandleToggleDesktopIcons(); };
                cm.Items.Add(miDesk);

                MenuItem miStandBy = new MenuItem { Header = "   StandBy Saat Ekranını Aç (Alt+S)" };
                miStandBy.Click += delegate { ShowStandByClock(); };
                cm.Items.Add(miStandBy);

                MenuItem miIdle = new MenuItem { Header = (_config.StandByIdleMinutes > 0 ? "✓ " : "   ") + "5 Dk Boşta StandBy Saat" };
                miIdle.Click += delegate
                {
                    _config.StandByIdleMinutes = _config.StandByIdleMinutes > 0 ? 0 : 5;
                    AppCatalog.SaveConfig(_config);
                };
                cm.Items.Add(miIdle);

                MenuItem miStartup = new MenuItem { Header = (AppCatalog.IsStartupEnabled() ? "✓ " : "   ") + "Windows Başlangıcında Çalıştır" };
                miStartup.Click += delegate { ToggleStartup(); };
                cm.Items.Add(miStartup);

                cm.Items.Add(new Separator());

                MenuItem miExit = new MenuItem { Header = "GlassDock'u Kapat" };
                miExit.Click += delegate { Close(); };
                cm.Items.Add(miExit);
            };
            return cm;
        }

        private void SetTheme(string mode)
        {
            _config.ThemeMode = mode;
            AppCatalog.SaveConfig(_config);
            ApplyThemeVisuals();
        }

        private void ToggleWindowsTaskbar()
        {
            _config.HideWindowsTaskbar = !_config.HideWindowsTaskbar;
            NativeMethods.SetWindowsTaskbarVisible(!_config.HideWindowsTaskbar);
            AppCatalog.SaveConfig(_config);
            RepositionDock();
        }

        private void ToggleTopBar()
        {
            _config.ShowTopBar = !_config.ShowTopBar;
            if (_config.ShowTopBar)
            {
                InitTopBar();
            }
            else if (_topBar != null)
            {
                _topBar.Close();
                _topBar = null;
            }
            AppCatalog.SaveConfig(_config);
            RebuildDockSlots();
        }

        private void SetIconSizePreset(double baseSz, double maxSz)
        {
            _config.BaseIconSize = baseSz;
            _config.MaxIconSize = maxSz;
            _dockPill.Height = GetPillHeightForBaseSize(baseSz);
            AppCatalog.SaveConfig(_config);
            RebuildDockSlots();
        }

        private void ToggleAutoHideDock()
        {
            _config.AutoHideDock = !_config.AutoHideDock;
            AppCatalog.SaveConfig(_config);
        }

        private void ToggleStartup()
        {
            bool cur = AppCatalog.IsStartupEnabled();
            AppCatalog.SetStartupEnabled(!cur);
        }

        private void ToggleLaunchpad()
        {
            if (_controlCenter.IsVisible) _controlCenter.Hide();
            if (_windowPicker.IsVisible) _windowPicker.Hide();

            if (_launchpad.IsVisible)
            {
                _launchpad.Hide();
            }
            else
            {
                double dockTopY = Top + Height - (_dockPill.Height + 12);
                _launchpad.ShowAboveDock(dockTopY);
            }
        }

        private void ToggleControlCenter()
        {
            if (_launchpad.IsVisible) _launchpad.Hide();
            if (_windowPicker.IsVisible) _windowPicker.Hide();

            if (_controlCenter.IsVisible)
            {
                _controlCenter.Hide();
            }
            else
            {
                Point pillPos = _dockPill.TranslatePoint(new Point(_dockPill.ActualWidth, 0), this);
                double rightX = Left + pillPos.X;
                double dockTopY = Top + Height - (_dockPill.Height + 12);
                _controlCenter.ShowNearRightOfDock(rightX, dockTopY);
            }
        }

        private void HandlePinFromLaunchpad(InstalledAppInfo app)
        {
            if (app == null) return;
            bool exists = _config.PinnedApps.Any(delegate(DockItemConfig p)
            {
                return string.Equals(p.Name, app.Name, StringComparison.OrdinalIgnoreCase);
            });
            if (!exists)
            {
                _config.PinnedApps.Add(new DockItemConfig
                {
                    Name = app.Name,
                    LaunchPath = app.ShortcutPath,
                    Arguments = app.Arguments,
                    ProcessMatch = app.ProcessMatch,
                    IconPath = (!string.IsNullOrEmpty(app.TargetPath) && File.Exists(app.TargetPath)) ? app.TargetPath : app.ShortcutPath,
                    Kind = "app"
                });
                AppCatalog.SaveConfig(_config);
                RebuildDockSlots();
            }
        }

        private void UnpinApp(string name)
        {
            int removed = _config.PinnedApps.RemoveAll(delegate(DockItemConfig p)
            {
                return string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase);
            });
            if (removed > 0)
            {
                AppCatalog.SaveConfig(_config);
                RebuildDockSlots();
            }
        }

        private void MovePinnedApp(string name, int delta)
        {
            int idx = _config.PinnedApps.FindIndex(delegate(DockItemConfig p)
            {
                return string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase);
            });
            if (idx < 0) return;
            int targetIdx = idx + delta;
            if (targetIdx < 0 || targetIdx >= _config.PinnedApps.Count) return;

            DockItemConfig item = _config.PinnedApps[idx];
            _config.PinnedApps.RemoveAt(idx);
            _config.PinnedApps.Insert(targetIdx, item);
            AppCatalog.SaveConfig(_config);
            RebuildDockSlots();
        }

        private void RebuildDockSlots()
        {
            _dockPanel.Children.Clear();
            _slots.Clear();

            // 1. Apple Launchpad / Start Button
            DockSlot launchSlot = CreateSlot(
                "sys_launchpad", "Başlat / Spotlight (Alt+Space)", null, null, null, "launchpad",
                BuildLaunchpadVectorIcon());
            AddSlotToPanel(launchSlot);

            AddDivider();

            // 2. Pinned Apps
            HashSet<string> pinnedProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DockItemConfig item in _config.PinnedApps)
            {
                if (!string.IsNullOrEmpty(item.ProcessMatch)) pinnedProcs.Add(item.ProcessMatch);
                UIElement visual = BuildFileIconVisual(!string.IsNullOrEmpty(item.IconPath) ? item.IconPath : item.LaunchPath, item.Name);
                DockSlot slot = CreateSlot(
                    "pin_" + item.Name, item.Name, item.LaunchPath, item.Arguments, item.ProcessMatch, "pinned", visual);
                AddSlotToPanel(slot);
            }

            // 3. Dynamic Open Apps (not pinned)
            List<RunningWindowInfo> unpinnedRunning = new List<RunningWindowInfo>();
            HashSet<string> seenRunning = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RunningWindowInfo rw in _lastRunning)
            {
                if (string.IsNullOrEmpty(rw.ProcessName)) continue;
                if (pinnedProcs.Contains(rw.ProcessName)) continue;
                if (rw.ProcessName == "applicationframehost") continue;
                if (seenRunning.Contains(rw.ProcessName)) continue;

                seenRunning.Add(rw.ProcessName);
                unpinnedRunning.Add(rw);
            }

            if (unpinnedRunning.Count > 0)
            {
                AddDivider();
                foreach (RunningWindowInfo rw in unpinnedRunning)
                {
                    string displayName = System.IO.Path.GetFileNameWithoutExtension(rw.ExePath);
                    if (displayName.Length > 1) displayName = char.ToUpper(displayName[0]) + displayName.Substring(1);
                    UIElement visual = BuildFileIconVisual(rw.ExePath, displayName);
                    DockSlot slot = CreateSlot(
                        "run_" + rw.ProcessName, displayName, rw.ExePath, null, rw.ProcessName, "running", visual);
                    AddSlotToPanel(slot);
                }
            }

            // 4. Right System Section (Settings + Trash + Control Center + Mini Clock)
            AddDivider();
            DockSlot settingsSlot = CreateSlot(
                "sys_settings", "Ayarlar", "ms-settings:", null, "systemsettings", "settings",
                BuildSettingsVectorIcon());
            AddSlotToPanel(settingsSlot);

            DockSlot trashSlot = CreateSlot(
                "sys_trash", "Çöp Kutusu", "shell:RecycleBinFolder", null, null, "trash",
                BuildTrashVectorIcon());
            AddSlotToPanel(trashSlot);

            DockSlot ctrlSlot = CreateSlot(
                "sys_control", "Kontrol Merkezi", null, null, null, "controlcenter",
                BuildControlCenterVectorIcon());
            AddSlotToPanel(ctrlSlot);

            if (!_config.ShowTopBar)
            {
                AddDivider();
                _dockPanel.Children.Add(BuildMiniClockWidget());
            }

            UpdateRunningIndicators();
            ApplyThemeVisuals();
        }

        private UIElement BuildMiniClockWidget()
        {
            Border b = new Border();
            b.VerticalAlignment = VerticalAlignment.Bottom;
            b.Margin = new Thickness(1, 0, 4, 6);
            b.Padding = new Thickness(7, 3, 7, 3);
            b.CornerRadius = new CornerRadius(9);
            b.Background = Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.ToolTip = "Kontrol Merkezi";

            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            _dockClockTime = new TextBlock();
            _dockClockTime.Text = DateTime.Now.ToString("HH:mm");
            _dockClockTime.FontFamily = new FontFamily("Segoe UI Semibold");
            _dockClockTime.FontSize = 12.5;
            _dockClockTime.Foreground = Brushes.White;
            _dockClockTime.HorizontalAlignment = HorizontalAlignment.Center;
            _dockClockTime.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 6, ShadowDepth = 1, Opacity = 0.85 };

            _dockClockDate = new TextBlock();
            _dockClockDate.Text = DateTime.Now.ToString("dd MMM");
            _dockClockDate.FontFamily = new FontFamily("Segoe UI");
            _dockClockDate.FontSize = 10;
            _dockClockDate.Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
            _dockClockDate.HorizontalAlignment = HorizontalAlignment.Center;
            _dockClockDate.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 5, ShadowDepth = 1, Opacity = 0.85 };

            sp.Children.Add(_dockClockTime);
            sp.Children.Add(_dockClockDate);
            b.Child = sp;

            b.MouseEnter += delegate { b.Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)); };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ToggleControlCenter();
            };
            return b;
        }

        private void AddDivider()
        {
            Border sep = new Border();
            sep.Width = 1;
            sep.Height = 26;
            sep.Margin = new Thickness(5, 0, 5, 8);
            sep.VerticalAlignment = VerticalAlignment.Bottom;
            sep.Background = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255));
            sep.CornerRadius = new CornerRadius(1);
            _dockPanel.Children.Add(sep);
        }

        private void AddSlotToPanel(DockSlot slot)
        {
            _slots.Add(slot);
            _dockPanel.Children.Add(slot.Container);
        }

        private DockSlot CreateSlot(string id, string name, string launchPath, string args, string procMatch, string kind, UIElement iconContent)
        {
            DockSlot slot = new DockSlot();
            slot.Id = id;
            slot.Name = name;
            slot.LaunchPath = launchPath;
            slot.Arguments = args;
            slot.ProcessMatch = procMatch;
            slot.Kind = kind;
            slot.CurrentSize = _config.BaseIconSize;
            slot.TargetSize = _config.BaseIconSize;
            slot.BounceTransform = new TranslateTransform(0, 0);

            Grid container = new Grid();
            container.VerticalAlignment = VerticalAlignment.Bottom;
            container.Margin = new Thickness(2.5, 0, 2.5, 0);
            container.Cursor = Cursors.Hand;
            container.Background = Brushes.Transparent;

            StackPanel sp = new StackPanel();
            sp.VerticalAlignment = VerticalAlignment.Bottom;
            sp.HorizontalAlignment = HorizontalAlignment.Center;

            Border iconBox = new Border();
            iconBox.Width = _config.BaseIconSize;
            iconBox.Height = _config.BaseIconSize;
            iconBox.CornerRadius = new CornerRadius(10);
            iconBox.Child = iconContent;
            iconBox.RenderTransform = slot.BounceTransform;
            iconBox.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 9,
                ShadowDepth = 2,
                Opacity = 0.45
            };

            Border dot = new Border();
            dot.Width = 4;
            dot.Height = 4;
            dot.CornerRadius = new CornerRadius(2);
            dot.Margin = new Thickness(0, 3, 0, 0);
            dot.HorizontalAlignment = HorizontalAlignment.Center;
            dot.Background = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255));
            dot.Opacity = 0;

            sp.Children.Add(iconBox);
            sp.Children.Add(dot);
            container.Children.Add(sp);

            slot.Container = container;
            slot.IconBox = iconBox;
            slot.RunningDot = dot;

            // Drag-to-reorder support for pinned icons
            if (kind == "pinned")
            {
                container.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    _dragSlot = slot;
                    _dragStartPoint = e.GetPosition(this);
                    _didReorderDrag = false;
                };
                container.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (_dragSlot == slot && e.LeftButton == MouseButtonState.Pressed)
                    {
                        double dx = e.GetPosition(this).X - _dragStartPoint.X;
                        if (Math.Abs(dx) > 28)
                        {
                            _didReorderDrag = true;
                            _dragStartPoint = e.GetPosition(this);
                            MovePinnedApp(slot.Name, dx > 0 ? 1 : -1);
                            _dragSlot = null;
                        }
                    }
                };
            }

            container.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _dragSlot = null;
                if (_didReorderDrag)
                {
                    _didReorderDrag = false;
                    return;
                }
                HandleSlotClick(slot);
            };

            container.ContextMenu = BuildSlotContextMenu(slot);
            return slot;
        }

        private ContextMenu BuildSlotContextMenu(DockSlot slot)
        {
            if (slot.Kind == "launchpad" || slot.Kind == "controlcenter")
            {
                return BuildDockContextMenu();
            }

            ContextMenu cm = new ContextMenu();
            cm.Opened += delegate
            {
                cm.Items.Clear();

                if (slot.Kind == "trash")
                {
                    MenuItem miOpenT = new MenuItem { Header = "Çöp Kutusunu Aç" };
                    miOpenT.Click += delegate { AppCatalog.LaunchItem("shell:RecycleBinFolder", null); };
                    MenuItem miEmptyT = new MenuItem { Header = "Çöp Kutusunu Boşalt" };
                    miEmptyT.Click += delegate { NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 0); };
                    cm.Items.Add(miOpenT);
                    cm.Items.Add(miEmptyT);
                    return;
                }

                // Multi-window picker entries if app has open windows
                if (slot.OpenWindows != null && slot.OpenWindows.Count > 0)
                {
                    foreach (RunningWindowInfo rw in slot.OpenWindows)
                    {
                        RunningWindowInfo win = rw;
                        string lbl = win.Title.Length > 34 ? win.Title.Substring(0, 34) + "..." : win.Title;
                        MenuItem miW = new MenuItem { Header = "▸ " + lbl };
                        miW.Click += delegate { NativeMethods.FocusOrToggleWindow(win.Handle); };
                        cm.Items.Add(miW);
                    }
                    cm.Items.Add(new Separator());
                }

                MenuItem miNew = new MenuItem { Header = "Yeni Pencere Aç" };
                miNew.Click += delegate { AppCatalog.LaunchItem(slot.LaunchPath, slot.Arguments); };
                cm.Items.Add(miNew);

                if (slot.OpenWindows != null && slot.OpenWindows.Count == 1)
                {
                    IntPtr hClose = slot.OpenWindows[0].Handle;
                    MenuItem miCloseW = new MenuItem { Header = "Pencereyi Kapat" };
                    miCloseW.Click += delegate { NativeMethods.CloseWindowGraceful(hClose); };
                    cm.Items.Add(miCloseW);
                }

                if (slot.Kind == "pinned")
                {
                    cm.Items.Add(new Separator());

                    MenuItem miLeft = new MenuItem { Header = "◀ Sola Taşı" };
                    miLeft.Click += delegate { MovePinnedApp(slot.Name, -1); };
                    cm.Items.Add(miLeft);

                    MenuItem miRight = new MenuItem { Header = "▶ Sağa Taşı" };
                    miRight.Click += delegate { MovePinnedApp(slot.Name, 1); };
                    cm.Items.Add(miRight);

                    cm.Items.Add(new Separator());

                    MenuItem miUnpin = new MenuItem { Header = "Dock'tan Kaldır" };
                    miUnpin.Click += delegate { UnpinApp(slot.Name); };
                    cm.Items.Add(miUnpin);
                }
                else if (slot.Kind == "running")
                {
                    cm.Items.Add(new Separator());
                    MenuItem miPin = new MenuItem { Header = "Dock'a Sabitle" };
                    miPin.Click += delegate
                    {
                        _config.PinnedApps.Add(new DockItemConfig
                        {
                            Name = slot.Name,
                            LaunchPath = slot.LaunchPath,
                            ProcessMatch = slot.ProcessMatch,
                            IconPath = slot.LaunchPath,
                            Kind = "app"
                        });
                        AppCatalog.SaveConfig(_config);
                        RebuildDockSlots();
                    };
                    cm.Items.Add(miPin);
                }
            };
            return cm;
        }

        private void HandleSlotClick(DockSlot slot)
        {
            PlayBounce(slot);

            if (slot.Kind == "launchpad")
            {
                ToggleLaunchpad();
                return;
            }

            if (slot.Kind == "controlcenter")
            {
                ToggleControlCenter();
                return;
            }

            if (slot.Kind == "trash")
            {
                AppCatalog.LaunchItem("shell:RecycleBinFolder", null);
                return;
            }

            if (slot.Kind == "settings")
            {
                AppCatalog.LaunchItem("ms-settings:", null);
                return;
            }

            // If 2+ windows open for this app -> show Apple-style Glass Window Picker!
            if (slot.OpenWindows != null && slot.OpenWindows.Count > 1)
            {
                Point iconCenter = slot.IconBox.TranslatePoint(new Point(slot.IconBox.ActualWidth / 2.0, 0), this);
                double dockTopY = Top + Height - (_dockPill.Height + 12);
                _windowPicker.ShowForApp(slot.Name, slot.OpenWindows, Left + iconCenter.X, dockTopY, delegate
                {
                    AppCatalog.LaunchItem(slot.LaunchPath, slot.Arguments);
                });
                return;
            }

            if (slot.IsRunning && slot.ActiveHwnd != IntPtr.Zero)
            {
                NativeMethods.FocusOrToggleWindow(slot.ActiveHwnd);
            }
            else if (!string.IsNullOrEmpty(slot.LaunchPath))
            {
                AppCatalog.LaunchItem(slot.LaunchPath, slot.Arguments);
            }
        }

        private void PlayBounce(DockSlot slot)
        {
            DoubleAnimationUsingKeyFrames anim = new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(-12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)), new CubicEase { EasingMode = EasingMode.EaseOut }));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(240)), new BounceEase { Bounces = 1, Bounciness = 2.5 }));
            slot.BounceTransform.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        private void PollRunningApps()
        {
            if (_isClosing) return;
            _pollTick++;

            if (_config.HideWindowsTaskbar)
            {
                NativeMethods.EnsureWindowsTaskbarHidden();
            }

            if (_pollTick % 3 != 1) return;

            if (_dockClockTime != null) _dockClockTime.Text = DateTime.Now.ToString("HH:mm");
            if (_dockClockDate != null) _dockClockDate.Text = DateTime.Now.ToString("dd MMM");

            _isFullscreenActive = _config.HideOnFullscreen && NativeMethods.IsForegroundWindowFullscreen(_myPid);
            _isWindowDodging = _config.SmartDodgeWindows && NativeMethods.IsForegroundWindowOverlappingBottom(_myPid, 72);
            if (_island != null)
            {
                _island.SetFullscreenHidden(_isFullscreenActive);
            }
            if (_stageManager != null)
            {
                _stageManager.SetHiddenStates(_isFullscreenActive, _isWindowDodging);
            }

            // Periodic checks (time-of-day dynamic wallpaper & 5-min idle StandBy clock)
            if (_pollTick % 25 == 1)
            {
                if (_config.EnableDynamicWallpaper)
                {
                    string slot = MacExtras.GetCurrentTimeSlot();
                    if (slot != _lastWallpaperSlot)
                    {
                        ApplyTimeBasedWallpaper(true, slot);
                    }
                }
                if (_config.StandByIdleMinutes > 0 && !_isFullscreenActive && _standBy != null && !_standBy.IsVisible)
                {
                    if (MacExtras.GetIdleSeconds() >= _config.StandByIdleMinutes * 60)
                    {
                        ShowStandByClock();
                    }
                }
            }

            List<RunningWindowInfo> current = NativeMethods.GetOpenAppWindows(_myPid);
            if (_stageManager != null)
            {
                _stageManager.UpdateWindows(current);
            }

            HashSet<string> pinnedProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DockItemConfig p in _config.PinnedApps)
            {
                if (!string.IsNullOrEmpty(p.ProcessMatch)) pinnedProcs.Add(p.ProcessMatch);
            }

            List<string> oldDyn = _lastRunning
                .Where(delegate(RunningWindowInfo r) { return !pinnedProcs.Contains(r.ProcessName) && r.ProcessName != "applicationframehost"; })
                .Select(delegate(RunningWindowInfo r) { return r.ProcessName; })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(delegate(string s) { return s; })
                .ToList();

            List<string> newDyn = current
                .Where(delegate(RunningWindowInfo r) { return !pinnedProcs.Contains(r.ProcessName) && r.ProcessName != "applicationframehost"; })
                .Select(delegate(RunningWindowInfo r) { return r.ProcessName; })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(delegate(string s) { return s; })
                .ToList();

            _lastRunning = current;

            if (!oldDyn.SequenceEqual(newDyn, StringComparer.OrdinalIgnoreCase))
            {
                RebuildDockSlots();
            }
            else
            {
                UpdateRunningIndicators();
            }
        }

        private void UpdateRunningIndicators()
        {
            foreach (DockSlot slot in _slots)
            {
                if (slot.Kind == "launchpad" || slot.Kind == "trash" || slot.Kind == "controlcenter") continue;
                if (string.IsNullOrEmpty(slot.ProcessMatch)) continue;

                List<RunningWindowInfo> matches = _lastRunning.Where(delegate(RunningWindowInfo rw)
                {
                    return string.Equals(rw.ProcessName, slot.ProcessMatch, StringComparison.OrdinalIgnoreCase);
                }).ToList();

                slot.OpenWindows = matches;
                if (matches.Count > 0)
                {
                    slot.IsRunning = true;
                    slot.ActiveHwnd = matches[0].Handle;
                    slot.RunningDot.Opacity = 1.0;
                    // Sleek wider pill dot when 2+ windows are open!
                    slot.RunningDot.Width = matches.Count > 1 ? 11 : 4;
                }
                else
                {
                    slot.IsRunning = false;
                    slot.ActiveHwnd = IntPtr.Zero;
                    slot.RunningDot.Opacity = 0.0;
                    slot.RunningDot.Width = 4;
                }
            }
        }

        private void OnRenderFrame(object sender, EventArgs e)
        {
            if (_slots.Count == 0 || !IsLoaded) return;

            PresentationSource source = PresentationSource.FromVisual(this);
            if (source == null || source.CompositionTarget == null) return;

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            Point mouseDip = source.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y));
            Point localMouse = new Point(mouseDip.X - Left, mouseDip.Y - Top);

            double screenH = SystemParameters.PrimaryScreenHeight;
            bool atBottomEdge = mouseDip.Y >= screenH - 3;
            bool anyPopupOpen = _launchpad.IsVisible || _controlCenter.IsVisible || _windowPicker.IsVisible;

            bool nearDock = false;
            if (_dockPill.ActualWidth > 0)
            {
                Point pillPos = _dockPill.TranslatePoint(new Point(0, 0), this);
                if (localMouse.X >= pillPos.X - 30 && localMouse.X <= pillPos.X + _dockPill.ActualWidth + 30 &&
                    localMouse.Y >= pillPos.Y - 38 && localMouse.Y <= Height + 6)
                {
                    nearDock = true;
                }
            }

            // macOS-style 300ms bottom-edge dwell trigger (prevents accidental popups!)
            bool wantHiddenByContext = (_config.AutoHideDock || _isFullscreenActive || _isWindowDodging) && !anyPopupOpen;
            if (!wantHiddenByContext)
            {
                _dockRevealed = true;
                _bottomEdgeHoverSince = DateTime.MinValue;
            }
            else if (!_dockRevealed)
            {
                if (atBottomEdge)
                {
                    if (_bottomEdgeHoverSince == DateTime.MinValue)
                    {
                        _bottomEdgeHoverSince = DateTime.UtcNow;
                    }
                    else if ((DateTime.UtcNow - _bottomEdgeHoverSince).TotalMilliseconds >= 300.0)
                    {
                        _dockRevealed = true;
                    }
                }
                else
                {
                    _bottomEdgeHoverSince = DateTime.MinValue;
                }
            }
            else
            {
                if (!nearDock && !atBottomEdge)
                {
                    _dockRevealed = false;
                    _bottomEdgeHoverSince = DateTime.MinValue;
                }
            }

            double targetHide = _dockRevealed ? 0.0 : 84.0;
            double hideDiff = targetHide - _autoHideOffset;
            if (Math.Abs(hideDiff) > 0.2)
            {
                _autoHideOffset += hideDiff * 0.18;
                _dockHideTransform.Y = _autoHideOffset;
            }
            else if (_autoHideOffset != targetHide)
            {
                _autoHideOffset = targetHide;
                _dockHideTransform.Y = _autoHideOffset;
            }

            double baseSize = _config.BaseIconSize;
            double maxSize = _config.MaxIconSize;
            double radius = 112.0;
            DockSlot hoveredSlot = null;
            double minDist = double.MaxValue;

            foreach (DockSlot slot in _slots)
            {
                if (nearDock && _autoHideOffset < 8)
                {
                    Point slotPos = slot.IconBox.TranslatePoint(new Point(slot.IconBox.ActualWidth / 2.0, slot.IconBox.ActualHeight / 2.0), this);
                    double dx = Math.Abs(localMouse.X - slotPos.X);
                    if (dx < minDist)
                    {
                        minDist = dx;
                        if (dx < slot.CurrentSize * 0.65)
                        {
                            hoveredSlot = slot;
                        }
                    }

                    if (dx < radius)
                    {
                        double factor = 0.5 * (1.0 + Math.Cos(Math.PI * dx / radius));
                        slot.TargetSize = baseSize + (maxSize - baseSize) * factor;
                    }
                    else
                    {
                        slot.TargetSize = baseSize;
                    }
                }
                else
                {
                    slot.TargetSize = baseSize;
                }

                double diff = slot.TargetSize - slot.CurrentSize;
                if (Math.Abs(diff) > 0.12)
                {
                    slot.CurrentSize += diff * 0.24;
                    slot.IconBox.Width = slot.CurrentSize;
                    slot.IconBox.Height = slot.CurrentSize;
                }
                else if (slot.CurrentSize != slot.TargetSize)
                {
                    slot.CurrentSize = slot.TargetSize;
                    slot.IconBox.Width = slot.CurrentSize;
                    slot.IconBox.Height = slot.CurrentSize;
                }
            }

            SyncBackdrop();

            if (hoveredSlot != null && !anyPopupOpen && _autoHideOffset < 5)
            {
                string tip = hoveredSlot.Name;
                if (hoveredSlot.OpenWindows != null && hoveredSlot.OpenWindows.Count > 1)
                {
                    tip = string.Format("{0} ({1} pencere)", hoveredSlot.Name, hoveredSlot.OpenWindows.Count);
                }
                _tooltipText.Text = tip;
                _tooltipWrap.Visibility = Visibility.Visible;
                _tooltipWrap.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double tw = _tooltipWrap.DesiredSize.Width;
                double th = _tooltipWrap.DesiredSize.Height;

                Point iconTopCenter = hoveredSlot.IconBox.TranslatePoint(new Point(hoveredSlot.IconBox.ActualWidth / 2.0, 0), this);
                Canvas.SetLeft(_tooltipWrap, iconTopCenter.X - tw / 2.0);
                Canvas.SetTop(_tooltipWrap, Math.Max(4, iconTopCenter.Y - th - 7));
            }
            else
            {
                _tooltipWrap.Visibility = Visibility.Collapsed;
            }
        }

        private UIElement BuildFileIconVisual(string path, string fallbackName)
        {
            ImageSource src = null;
            if (!string.IsNullOrEmpty(path))
            {
                if (!_iconCache.TryGetValue(path, out src))
                {
                    src = NativeMethods.ExtractHighResIcon(path);
                    if (src != null) _iconCache[path] = src;
                }
            }

            if (src != null)
            {
                Image img = new Image();
                img.Source = src;
                img.Stretch = Stretch.Uniform;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                return img;
            }

            Border fb = new Border();
            fb.CornerRadius = new CornerRadius(10);
            fb.Background = new LinearGradientBrush(
                Color.FromRgb(64, 156, 255),
                Color.FromRgb(88, 86, 214),
                new Point(0, 0), new Point(1, 1));
            TextBlock tb = new TextBlock();
            tb.Text = string.IsNullOrEmpty(fallbackName) ? "?" : fallbackName.Substring(0, 1).ToUpperInvariant();
            tb.FontFamily = new FontFamily("Segoe UI Semibold");
            tb.FontSize = 17;
            tb.Foreground = Brushes.White;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.VerticalAlignment = VerticalAlignment.Center;
            fb.Child = tb;
            return fb;
        }

        private UIElement BuildLaunchpadVectorIcon()
        {
            Border sq = new Border();
            sq.CornerRadius = new CornerRadius(10);
            sq.Background = new LinearGradientBrush(
                Color.FromRgb(62, 68, 86),
                Color.FromRgb(30, 33, 44),
                new Point(0, 0), new Point(0, 1));
            sq.BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
            sq.BorderThickness = new Thickness(1);
            sq.Padding = new Thickness(5);

            Viewbox vb = new Viewbox();
            Grid grid = new Grid { Width = 36, Height = 36 };
            for (int i = 0; i < 3; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition());
            }

            Color[] colors = new Color[]
            {
                Color.FromRgb(255, 69, 58),  Color.FromRgb(255, 159, 10), Color.FromRgb(255, 214, 10),
                Color.FromRgb(48, 209, 88),  Color.FromRgb(100, 210, 255), Color.FromRgb(10, 132, 255),
                Color.FromRgb(94, 92, 230),  Color.FromRgb(191, 90, 242), Color.FromRgb(255, 55, 95)
            };

            int idx = 0;
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    Border tile = new Border();
                    tile.CornerRadius = new CornerRadius(2.8);
                    tile.Margin = new Thickness(1.6);
                    tile.Background = new SolidColorBrush(colors[idx++]);
                    Grid.SetRow(tile, r);
                    Grid.SetColumn(tile, c);
                    grid.Children.Add(tile);
                }
            }

            vb.Child = grid;
            sq.Child = vb;
            return sq;
        }

        private UIElement BuildControlCenterVectorIcon()
        {
            // Iconic macOS Control Center dual-capsule switches icon
            Border sq = new Border();
            sq.CornerRadius = new CornerRadius(10);
            sq.Background = new LinearGradientBrush(
                Color.FromRgb(10, 132, 255),
                Color.FromRgb(88, 86, 214),
                new Point(0, 0), new Point(1, 1));
            sq.BorderBrush = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));
            sq.BorderThickness = new Thickness(1);
            sq.Padding = new Thickness(6);

            Viewbox vb = new Viewbox();
            StackPanel sp = new StackPanel { Width = 32, Height = 26, VerticalAlignment = VerticalAlignment.Center };

            // Top toggle pill (knob on right)
            Border topPill = new Border { Height = 11, CornerRadius = new CornerRadius(5.5), Background = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), Margin = new Thickness(0, 0, 0, 4), Padding = new Thickness(1.5) };
            topPill.Child = new Ellipse { Width = 8, Height = 8, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right };

            // Bottom toggle pill (knob on left)
            Border botPill = new Border { Height = 11, CornerRadius = new CornerRadius(5.5), Background = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)), Padding = new Thickness(1.5) };
            botPill.Child = new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.FromRgb(30, 80, 220)), HorizontalAlignment = HorizontalAlignment.Left };

            sp.Children.Add(topPill);
            sp.Children.Add(botPill);
            vb.Child = sp;
            sq.Child = vb;
            return sq;
        }

        private UIElement BuildSettingsVectorIcon()
        {
            Border sq = new Border();
            sq.CornerRadius = new CornerRadius(10);
            sq.Background = new LinearGradientBrush(
                Color.FromRgb(162, 166, 178),
                Color.FromRgb(88, 92, 104),
                new Point(0, 0), new Point(0, 1));
            sq.BorderBrush = new SolidColorBrush(Color.FromArgb(100, 255, 255, 255));
            sq.BorderThickness = new Thickness(1);

            Viewbox vb = new Viewbox { Margin = new Thickness(8) };
            TextBlock gear = new TextBlock();
            gear.Text = "\uE713";
            gear.FontFamily = new FontFamily("Segoe MDL2 Assets");
            gear.FontSize = 24;
            gear.Foreground = Brushes.White;
            vb.Child = gear;
            sq.Child = vb;
            return sq;
        }

        private UIElement BuildTrashVectorIcon()
        {
            Border sq = new Border();
            sq.CornerRadius = new CornerRadius(10);
            sq.Background = new LinearGradientBrush(
                Color.FromRgb(78, 86, 104),
                Color.FromRgb(40, 44, 56),
                new Point(0, 0), new Point(0, 1));
            sq.BorderBrush = new SolidColorBrush(Color.FromArgb(85, 255, 255, 255));
            sq.BorderThickness = new Thickness(1);

            Viewbox vb = new Viewbox { Margin = new Thickness(8.5) };
            TextBlock trash = new TextBlock();
            trash.Text = "\uE74D";
            trash.FontFamily = new FontFamily("Segoe MDL2 Assets");
            trash.FontSize = 24;
            trash.Foreground = new SolidColorBrush(Color.FromArgb(240, 238, 244, 255));
            vb.Child = trash;
            sq.Child = vb;
            return sq;
        }
    }
}
