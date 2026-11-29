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
using Microsoft.Win32;

namespace GlassDock
{
    public class DockBackdropWindow : Window
    {
        private uint _tint;
        private IntPtr _hwnd;

        public IntPtr Hwnd { get { return _hwnd; } }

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
                _hwnd = new WindowInteropHelper(this).Handle;
                int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
                NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE,
                    exStyle | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE);

                NativeMethods.EnableAcrylicGlass(_hwnd, _tint, NativeMethods.DWMWCP_ROUND);
            };
        }

        public void SetAcrylicTint(uint abgrTint)
        {
            _tint = abgrTint;
            try
            {
                if (_hwnd == IntPtr.Zero) _hwnd = new WindowInteropHelper(this).Handle;
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.EnableAcrylicGlass(_hwnd, _tint, NativeMethods.DWMWCP_ROUND);
                }
            }
            catch { }
        }

        public void MoveResizeBehindAtomic(IntPtr dockHwnd, int pxLeft, int pxTop, int pxWidth, int pxHeight)
        {
            if (_hwnd == IntPtr.Zero) _hwnd = new WindowInteropHelper(this).Handle;
            if (_hwnd == IntPtr.Zero) return;

            IntPtr insertAfter = (dockHwnd != IntPtr.Zero) ? dockHwnd : NativeMethods.HWND_TOPMOST;
            NativeMethods.SetWindowPos(_hwnd, insertAfter, pxLeft, pxTop, pxWidth, pxHeight,
                NativeMethods.SWP_NOACTIVATE);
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
        private StageManagerWindow _stageManager;
        private StandByWindow _standBy;
        private LaunchpadWindow _launchpad;
        private ControlCenterWindow _controlCenter;
        private WindowPickerWindow _windowPicker;
        private SettingsWindow _settingsWindow;
        private string _lastWallpaperSlot;
        private IntPtr _lastForegroundHwnd;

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
        private IntPtr _myHwnd;
        private int _myPid;
        private int _pollTick;
        private bool _isClosing;
        private bool _isFullscreenActive;
        private bool _isWindowDodging;
        private bool _isLeftOverlapped;
        private bool _isStandByActive;
        private bool _dockRevealed;
        private bool _isClickThrough;
        private int _openContextMenuCount;
        private DateTime _bottomEdgeHoverSince;
        private double _autoHideOffset;
        private int _lastBgX, _lastBgY, _lastBgW, _lastBgH;

        // Drag-to-reorder state for pinned icons
        private DockSlot _dragSlot;
        private Point _dragStartPoint;
        private bool _didDragReorder;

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
            Height = 128;

            _launchpad = new LaunchpadWindow();
            _launchpad.OnPinRequested = HandlePinFromLaunchpad;
            _launchpad.OnPinFolderRequested = HandlePinDroppedPath;
            _launchpad.OnOpenControlCenter = ToggleControlCenter;
            _launchpad.OnOpenSettings = delegate { OpenSettings("themes"); };
            _launchpad.OnNextWallpaper = CycleNextWallpaper;
            _launchpad.OnOpenStandBy = ShowStandByClock;
            _launchpad.OnToggleDesktopIcons = HandleToggleDesktopIcons;
            _launchpad.OnToggleStageManager = ToggleStageManager;
            _launchpad.OnToggleMacCursors = ToggleMacCursors;
            _launchpad.OnToggleDynamicWallpaper = ToggleDynamicWallpaper;

            _controlCenter = new ControlCenterWindow();
            _controlCenter.OnOpenStandBy = ShowStandByClock;
            _controlCenter.OnToggleDesktopIcons = HandleToggleDesktopIcons;
            _controlCenter.OnOpenSettings = delegate { OpenSettings("themes"); };
            _controlCenter.OnNextWallpaper = CycleNextWallpaper;

            _settingsWindow = new SettingsWindow();
            _settingsWindow.OnSetTheme = SetTheme;
            _settingsWindow.OnSetIconSize = SetIconSizePreset;
            _settingsWindow.OnConfigChanged = HandleConfigChangedFromSettings;
            _settingsWindow.OnToggleTaskbar = ToggleWindowsTaskbar;
            _settingsWindow.OnToggleStageManager = ToggleStageManager;
            _settingsWindow.OnToggleMacCursors = ToggleMacCursors;
            _settingsWindow.OnToggleDynamicWallpaper = ToggleDynamicWallpaper;
            _settingsWindow.OnSelectWallpaper = SelectCustomWallpaper;
            _settingsWindow.OnNextWallpaper = CycleNextWallpaper;
            _settingsWindow.OnToggleDesktopIcons = HandleToggleDesktopIcons;
            _settingsWindow.OnOpenStandBy = ShowStandByClock;
            _settingsWindow.OnToggleStartup = ToggleStartup;

            _windowPicker = new WindowPickerWindow();
            _standBy = new StandByWindow();
            _standBy.OnVisibilityChanged = HandleStandByVisibilityChanged;

            BuildUI();
            SetupTrayIcon();

            DragEnter += OnExternalDragEnter;
            DragLeave += OnExternalDragLeave;
            Drop += OnExternalDrop;

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += OnClosing;
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_isClosing) return;
                RepositionDock();
                _lastBgW = 0;
                SyncBackdrop();
                if (_stageManager != null) _stageManager.RepositionLeftCenter();
            }));
        }

        private void HandleStandByVisibilityChanged(bool visible)
        {
            _isStandByActive = visible;
            if (visible)
            {
                if (_launchpad.IsVisible) _launchpad.Hide();
                if (_controlCenter.IsVisible) _controlCenter.Hide();
                if (_windowPicker.IsVisible) _windowPicker.Hide();
                if (_settingsWindow != null && _settingsWindow.IsVisible) _settingsWindow.Hide();
                if (_backdrop != null && _backdrop.IsVisible) _backdrop.Hide();
                Visibility = Visibility.Hidden;
                if (_stageManager != null) _stageManager.Visibility = Visibility.Hidden;
            }
            else
            {
                Visibility = Visibility.Visible;
                if (_stageManager != null) _stageManager.Visibility = Visibility.Visible;
                _lastBgW = 0;
                SyncBackdrop();
            }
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
            tipPill.Background = new SolidColorBrush(Color.FromArgb(240, 20, 22, 32));
            tipPill.BorderBrush = new SolidColorBrush(Color.FromArgb(68, 255, 255, 255));
            tipPill.BorderThickness = new Thickness(1);
            tipPill.Padding = new Thickness(11, 4, 11, 4);
            tipPill.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 10,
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
            arrow.Fill = new SolidColorBrush(Color.FromArgb(240, 20, 22, 32));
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

            // Liquid Glass Pill Rim (aligned cleanly with Windows 11 DWMWCP_ROUND hardware acrylic backdrop)
            _dockPill = new Border();
            _dockPill.Height = GetPillHeightForBaseSize(_config.BaseIconSize);
            _dockPill.MinWidth = 100;
            _dockPill.VerticalAlignment = VerticalAlignment.Bottom;
            _dockPill.CornerRadius = new CornerRadius(10);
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
            if (theme == "light_glass") return 0x9CF4F2EE;
            if (theme == "transparent") return 0x01181614;
            if (theme == "neon_glow") return 0xC6201410;
            return 0xB8201814; // dark_glass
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
                    Color.FromArgb(115, 255, 255, 255),
                    Color.FromArgb(58, 228, 234, 245),
                    new Point(0, 0), new Point(0, 1));
                _dockPill.BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(205, 255, 255, 255),
                    Color.FromArgb(85, 195, 208, 226),
                    new Point(0, 0), new Point(0, 1));
                _dockPill.BorderThickness = new Thickness(1);
            }
            else if (t == "transparent")
            {
                _dockPill.Background = Brushes.Transparent;
                _dockPill.BorderBrush = Brushes.Transparent;
                _dockPill.BorderThickness = new Thickness(0);
                if (_backdrop != null && _backdrop.IsVisible) _backdrop.Hide();
            }
            else if (t == "neon_glow")
            {
                _dockPill.Background = new LinearGradientBrush(
                    Color.FromArgb(68, 24, 28, 48),
                    Color.FromArgb(42, 10, 12, 22),
                    new Point(0, 0), new Point(0, 1));
                LinearGradientBrush neon = new LinearGradientBrush();
                neon.StartPoint = new Point(0, 0);
                neon.EndPoint = new Point(1, 1);
                neon.GradientStops.Add(new GradientStop(Color.FromArgb(230, 10, 132, 255), 0.0));
                neon.GradientStops.Add(new GradientStop(Color.FromArgb(230, 191, 90, 242), 0.5));
                neon.GradientStops.Add(new GradientStop(Color.FromArgb(230, 100, 210, 255), 1.0));
                _dockPill.BorderBrush = neon;
                _dockPill.BorderThickness = new Thickness(1.4);
            }
            else // dark_glass
            {
                _dockPill.Background = new LinearGradientBrush(
                    Color.FromArgb(52, 255, 255, 255),
                    Color.FromArgb(22, 12, 16, 26),
                    new Point(0, 0), new Point(0, 1));
                _dockPill.BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(115, 255, 255, 255),
                    Color.FromArgb(30, 255, 255, 255),
                    new Point(0, 0), new Point(0, 1));
                _dockPill.BorderThickness = new Thickness(1);
            }

            bool isLight = (t == "light_glass");
            if (_dockClockTime != null) _dockClockTime.Foreground = isLight ? new SolidColorBrush(Color.FromRgb(20, 22, 28)) : Brushes.White;
            if (_dockClockDate != null) _dockClockDate.Foreground = isLight ? new SolidColorBrush(Color.FromArgb(195, 30, 34, 44)) : new SolidColorBrush(Color.FromArgb(205, 255, 255, 255));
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
            _myHwnd = new WindowInteropHelper(this).Handle;
            int exStyle = NativeMethods.GetWindowLong(_myHwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(_myHwnd, NativeMethods.GWL_EXSTYLE,
                exStyle | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);

            _hwndSource = HwndSource.FromHwnd(_myHwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
                NativeMethods.RegisterHotKey(_myHwnd, HOTKEY_ID, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_SPACE);
                NativeMethods.RegisterHotKey(_myHwnd, HOTKEY_STANDBY, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x53); // Alt + S
                NativeMethods.RegisterHotKey(_myHwnd, HOTKEY_DESKICONS, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x48); // Alt + H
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

            if (_config.ShowStageManager)
            {
                InitStageManager();
            }

            if (_config.EnableMacCursors)
            {
                MacExtras.ApplyMacCursors(true);
            }
            else
            {
                MacExtras.ApplyMacCursors(false);
            }

            if (_config.EnableDynamicWallpaper)
            {
                ApplyTimeBasedWallpaper();
            }
            else if (!string.IsNullOrEmpty(_config.CustomWallpaperPath) && File.Exists(_config.CustomWallpaperPath))
            {
                MacExtras.SetWallpaperPath(_config.CustomWallpaperPath);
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
                if (_myHwnd == IntPtr.Zero) _myHwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.ShowWindow(_myHwnd, NativeMethods.SW_SHOW);
                NativeMethods.SetWindowPos(_myHwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                string logFile = System.IO.Path.Combine(AppCatalog.AppDir, "glassdock.log");
                File.AppendAllText(logFile, string.Format("{0:s} GlassDock v6 LOADED! Visible={1} Theme={2} FullscreenHide={3} Pos=({4},{5}) Slots={6}{7}",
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
                _stageManager.UpdateWindows(_lastRunning);
            }
            else if (_stageManager != null)
            {
                _stageManager.Close();
                _stageManager = null;
            }
            AppCatalog.SaveConfig(_config);
        }

        private void ToggleMacCursors()
        {
            _config.EnableMacCursors = !_config.EnableMacCursors;
            MacExtras.ApplyMacCursors(_config.EnableMacCursors);
            AppCatalog.SaveConfig(_config);
        }

        private void HandleToggleDesktopIcons()
        {
            MacExtras.ToggleDesktopIcons();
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
                _config.CustomWallpaperPath = "";
                ApplyTimeBasedWallpaper();
            }
            else if (!string.IsNullOrEmpty(_config.OriginalWallpaper) && File.Exists(_config.OriginalWallpaper))
            {
                MacExtras.SetWallpaperPath(_config.OriginalWallpaper);
            }
            AppCatalog.SaveConfig(_config);
        }

        private void SelectCustomWallpaper(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
            EnsureOriginalWallpaperSaved();
            _config.EnableDynamicWallpaper = false;
            _config.CustomWallpaperPath = filePath;
            AppCatalog.SaveConfig(_config);
            MacExtras.SetWallpaperPath(filePath);
        }

        private void CycleNextWallpaper()
        {
            EnsureOriginalWallpaperSaved();
            string cur = MacExtras.GetCurrentWallpaperPath();
            string next = MacExtras.CycleNextWallpaper(cur);
            if (!string.IsNullOrEmpty(next))
            {
                _config.EnableDynamicWallpaper = false;
                _config.CustomWallpaperPath = next;
                AppCatalog.SaveConfig(_config);
            }
        }

        private void EnsureOriginalWallpaperSaved()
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
        }

        private void OpenSettings(string tab = "themes")
        {
            if (_launchpad.IsVisible) _launchpad.Hide();
            if (_controlCenter.IsVisible) _controlCenter.Hide();
            if (_windowPicker.IsVisible) _windowPicker.Hide();
            if (_settingsWindow != null)
            {
                _settingsWindow.ShowSettings(_config, tab);
            }
        }

        private void HandleConfigChangedFromSettings()
        {
            AppCatalog.SaveConfig(_config);
            RebuildDockSlots();
            ApplyThemeVisuals();
            _lastBgW = 0;
            SyncBackdrop();
        }

        private void ApplyTimeBasedWallpaper(string forcedSlot = null)
        {
            try
            {
                EnsureOriginalWallpaperSaved();
                string slot = string.IsNullOrEmpty(forcedSlot) ? MacExtras.GetCurrentTimeSlot() : forcedSlot;
                _lastWallpaperSlot = slot;
                MacExtras.ApplyDynamicWallpaper(slot);
            }
            catch { }
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _isClosing = true;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            CompositionTarget.Rendering -= OnRenderFrame;
            if (_pollTimer != null) _pollTimer.Stop();

            try
            {
                if (_myHwnd == IntPtr.Zero) _myHwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.UnregisterHotKey(_myHwnd, HOTKEY_ID);
                NativeMethods.UnregisterHotKey(_myHwnd, HOTKEY_STANDBY);
                NativeMethods.UnregisterHotKey(_myHwnd, HOTKEY_DESKICONS);
            }
            catch { }

            if (_config.HideWindowsTaskbar)
            {
                NativeMethods.SetWindowsTaskbarVisible(true);
            }

            if (_stageManager != null) try { _stageManager.Close(); } catch { }
            if (_standBy != null) try { _standBy.Close(); } catch { }
            if (_launchpad != null) try { _launchpad.Close(); } catch { }
            if (_controlCenter != null) try { _controlCenter.Close(); } catch { }
            if (_windowPicker != null) try { _windowPicker.Close(); } catch { }
            if (_settingsWindow != null) try { _settingsWindow.Close(); } catch { }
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
            if (_backdrop == null || _isClosing || _isStandByActive || _dockPill.ActualWidth <= 0) return;

            if (_config.ThemeMode == "transparent" || _autoHideOffset > 68)
            {
                if (_backdrop.IsVisible) _backdrop.Hide();
                return;
            }

            if (!_backdrop.IsVisible)
            {
                _backdrop.Show();
                if (_myHwnd != IntPtr.Zero)
                {
                    NativeMethods.SetWindowPos(_myHwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                        NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                }
            }

            try
            {
                PresentationSource source = PresentationSource.FromVisual(this);
                if (source == null || source.CompositionTarget == null) return;
                Matrix toDevice = source.CompositionTarget.TransformToDevice;

                Point pillPos = _dockPill.TranslatePoint(new Point(0, 0), this);
                Point topLeftPx = toDevice.Transform(new Point(Left + pillPos.X, Top + pillPos.Y));
                Point botRightPx = toDevice.Transform(new Point(Left + pillPos.X + _dockPill.ActualWidth, Top + pillPos.Y + _dockPill.ActualHeight));

                int pxX = (int)Math.Round(topLeftPx.X);
                int pxY = (int)Math.Round(topLeftPx.Y);
                int pxW = Math.Max(40, (int)Math.Round(botRightPx.X - topLeftPx.X));
                int pxH = Math.Max(36, (int)Math.Round(botRightPx.Y - topLeftPx.Y));

                if (pxX != _lastBgX || pxY != _lastBgY || pxW != _lastBgW || pxH != _lastBgH)
                {
                    _backdrop.MoveResizeBehindAtomic(_myHwnd, pxX, pxY, pxW, pxH);
                    _lastBgX = pxX;
                    _lastBgY = pxY;
                    _lastBgW = pxW;
                    _lastBgH = pxH;
                }
            }
            catch { }
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new System.Windows.Forms.NotifyIcon();
            _trayIcon.Text = "GlassDock — Apple Masaüstü (Alt+Space)";
            _trayIcon.Icon = CreateTrayIconGraphic();
            _trayIcon.Visible = true;

            System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Tema & Duvar Kağıdı Galerisi...", null, delegate { Dispatcher.Invoke(new Action(delegate { OpenSettings("themes"); })); });
            menu.Items.Add("Sonraki Duvar Kağıdı", null, delegate { Dispatcher.Invoke(new Action(CycleNextWallpaper)); });
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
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
                try
                {
                    return (System.Drawing.Icon)System.Drawing.Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        private void AttachContextMenuTracking(ContextMenu cm)
        {
            cm.Opened += delegate { _openContextMenuCount++; };
            cm.Closed += delegate { if (_openContextMenuCount > 0) _openContextMenuCount--; };
        }

        private ContextMenu BuildDockContextMenu()
        {
            ContextMenu cm = new ContextMenu();
            AttachContextMenuTracking(cm);

            cm.Opened += delegate
            {
                cm.Items.Clear();

                cm.Items.Add(CreateMenuItem("Tema & Duvar Kağıdı Galerisi...", delegate { OpenSettings("themes"); }));
                cm.Items.Add(CreateMenuItem("Sonraki Duvar Kağıdı", delegate { CycleNextWallpaper(); }));
                cm.Items.Add(CreateMenuItem("GlassDock Ayarları...", delegate { OpenSettings("dock"); }));
                cm.Items.Add(new Separator());

                MenuItem miLaunch = new MenuItem { Header = "Başlat / Spotlight (Alt+Space)" };
                miLaunch.Click += delegate { ToggleLaunchpad(); };
                cm.Items.Add(miLaunch);

                MenuItem miCtrl = new MenuItem { Header = "Kontrol Merkezi" };
                miCtrl.Click += delegate { ToggleControlCenter(); };
                cm.Items.Add(miCtrl);

                cm.Items.Add(new Separator());

                // Submenu 1: Theme
                string t = string.IsNullOrEmpty(_config.ThemeMode) ? "dark_glass" : _config.ThemeMode;
                MenuItem subTheme = new MenuItem { Header = "Tema" };
                subTheme.Items.Add(CreateMenuItem((t == "dark_glass" ? "✓ " : "   ") + "Koyu Liquid Glass", delegate { SetTheme("dark_glass"); }));
                subTheme.Items.Add(CreateMenuItem((t == "light_glass" ? "✓ " : "   ") + "Açık Buzlu Cam", delegate { SetTheme("light_glass"); }));
                subTheme.Items.Add(CreateMenuItem((t == "transparent" ? "✓ " : "   ") + "Komple Şeffaf (Kutusuz)", delegate { SetTheme("transparent"); }));
                subTheme.Items.Add(CreateMenuItem((t == "neon_glow" ? "✓ " : "   ") + "Neon Parlak Kenar", delegate { SetTheme("neon_glow"); }));
                cm.Items.Add(subTheme);

                // Submenu 2: Size
                MenuItem subSize = new MenuItem { Header = "İkon Boyutu" };
                subSize.Items.Add(CreateMenuItem((_config.BaseIconSize <= 35 ? "✓ " : "   ") + "Küçük (34px)", delegate { SetIconSizePreset(34, 48); }));
                subSize.Items.Add(CreateMenuItem((_config.BaseIconSize > 35 && _config.BaseIconSize <= 40 ? "✓ " : "   ") + "Orta (38px)", delegate { SetIconSizePreset(38, 54); }));
                subSize.Items.Add(CreateMenuItem((_config.BaseIconSize > 40 ? "✓ " : "   ") + "Büyük (44px)", delegate { SetIconSizePreset(44, 62); }));
                cm.Items.Add(subSize);

                // Submenu 3: Behavior
                MenuItem subBehavior = new MenuItem { Header = "Dock Davranışı" };
                subBehavior.Items.Add(CreateMenuItem((_config.SmartDodgeWindows ? "✓ " : "   ") + "Akıllı Gizleme (Pencere Altında Çekil)", delegate
                {
                    _config.SmartDodgeWindows = !_config.SmartDodgeWindows;
                    AppCatalog.SaveConfig(_config);
                }));
                subBehavior.Items.Add(CreateMenuItem((_config.HideOnFullscreen ? "✓ " : "   ") + "Tam Ekranda Gizle (Oyun/Video)", delegate
                {
                    _config.HideOnFullscreen = !_config.HideOnFullscreen;
                    AppCatalog.SaveConfig(_config);
                }));
                subBehavior.Items.Add(CreateMenuItem((_config.AutoHideDock ? "✓ " : "   ") + "Her Zaman Otomatik Gizle", delegate { ToggleAutoHideDock(); }));
                subBehavior.Items.Add(new Separator());
                subBehavior.Items.Add(CreateMenuItem(_config.HideWindowsTaskbar ? "✓ Windows Görev Çubuğu Gizli" : "   Windows Görev Çubuğunu Gizle", delegate { ToggleWindowsTaskbar(); }));
                cm.Items.Add(subBehavior);

                // Submenu 4: Extras
                MenuItem subExtras = new MenuItem { Header = "Masaüstü & Araçlar" };
                subExtras.Items.Add(CreateMenuItem((_config.ShowStageManager ? "✓ " : "   ") + "Stage Manager (Sol Kartlar)", delegate { ToggleStageManager(); }));
                subExtras.Items.Add(CreateMenuItem((_config.EnableMacCursors ? "✓ " : "   ") + "macOS İmleç Stili", delegate { ToggleMacCursors(); }));
                subExtras.Items.Add(CreateMenuItem((_config.EnableDynamicWallpaper ? "✓ " : "   ") + "Dinamik Duvar Kağıdı", delegate { ToggleDynamicWallpaper(); }));
                subExtras.Items.Add(CreateMenuItem((MacExtras.AreDesktopIconsVisible() ? "   Masaüstü İkonlarını Gizle (Alt+H)" : "✓ Masaüstü İkonlarını Göster (Alt+H)"), delegate { HandleToggleDesktopIcons(); }));
                subExtras.Items.Add(new Separator());
                subExtras.Items.Add(CreateMenuItem("   StandBy Saat Ekranını Aç (Alt+S)", delegate { ShowStandByClock(); }));
                subExtras.Items.Add(CreateMenuItem((_config.StandByIdleMinutes > 0 ? "✓ " : "   ") + "5 Dk Boşta StandBy Saat", delegate
                {
                    _config.StandByIdleMinutes = _config.StandByIdleMinutes > 0 ? 0 : 5;
                    AppCatalog.SaveConfig(_config);
                }));
                subExtras.Items.Add(new Separator());
                subExtras.Items.Add(CreateMenuItem((AppCatalog.IsStartupEnabled() ? "✓ " : "   ") + "Windows Başlangıcında Çalıştır", delegate { ToggleStartup(); }));
                cm.Items.Add(subExtras);

                cm.Items.Add(new Separator());

                cm.Items.Add(CreateMenuItem("GlassDock'u Kapat", delegate { Close(); }));
            };
            return cm;
        }

        private MenuItem CreateMenuItem(string header, Action onClick)
        {
            MenuItem mi = new MenuItem { Header = header };
            mi.Click += delegate { onClick(); };
            return mi;
        }

        private void SetTheme(string mode)
        {
            _config.ThemeMode = mode;
            AppCatalog.SaveConfig(_config);
            ApplyThemeVisuals();
            _lastBgW = 0;
            SyncBackdrop();
        }

        private void ToggleWindowsTaskbar()
        {
            _config.HideWindowsTaskbar = !_config.HideWindowsTaskbar;
            NativeMethods.SetWindowsTaskbarVisible(!_config.HideWindowsTaskbar);
            AppCatalog.SaveConfig(_config);
            RepositionDock();
            _lastBgW = 0;
            SyncBackdrop();
        }

        private void SetIconSizePreset(double baseSz, double maxSz)
        {
            _config.BaseIconSize = baseSz;
            _config.MaxIconSize = maxSz;
            _dockPill.Height = GetPillHeightForBaseSize(baseSz);
            AppCatalog.SaveConfig(_config);
            RebuildDockSlots();
            _lastBgW = 0;
            SyncBackdrop();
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

        private static string GetDynamicWindowKey(RunningWindowInfo rw)
        {
            if (string.Equals(rw.ProcessName, "applicationframehost", StringComparison.OrdinalIgnoreCase))
            {
                return "uwp:" + (rw.Title ?? "").Trim().ToLowerInvariant();
            }
            return (rw.ProcessName ?? "").ToLowerInvariant();
        }

        private static bool IsSettingsWindow(RunningWindowInfo rw)
        {
            if (string.Equals(rw.ProcessName, "systemsettings", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(rw.ProcessName, "applicationframehost", StringComparison.OrdinalIgnoreCase))
            {
                string t = (rw.Title ?? "").Trim();
                return t.Equals("Ayarlar", StringComparison.OrdinalIgnoreCase) || t.Equals("Settings", StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        private void RebuildDockSlots()
        {
            Dictionary<string, double> prevSizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (DockSlot existing in _slots)
            {
                if (!string.IsNullOrEmpty(existing.Id)) prevSizes[existing.Id] = existing.CurrentSize;
            }

            _dockPanel.Children.Clear();
            _slots.Clear();

            // 1. Apple Launchpad / Spotlight Button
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

            // 3. Dynamic Open Apps (not pinned, including UWP apps with real icons)
            List<RunningWindowInfo> unpinnedRunning = new List<RunningWindowInfo>();
            HashSet<string> seenRunning = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RunningWindowInfo rw in _lastRunning)
            {
                if (string.IsNullOrEmpty(rw.ProcessName)) continue;
                if (pinnedProcs.Contains(rw.ProcessName)) continue;
                if (IsSettingsWindow(rw)) continue;

                string key = GetDynamicWindowKey(rw);
                if (seenRunning.Contains(key)) continue;

                seenRunning.Add(key);
                unpinnedRunning.Add(rw);
            }

            if (unpinnedRunning.Count > 0)
            {
                AddDivider();
                foreach (RunningWindowInfo rw in unpinnedRunning)
                {
                    bool isUwp = rw.IsUwp;
                    string displayName = isUwp ? rw.Title : System.IO.Path.GetFileNameWithoutExtension(rw.ExePath);
                    if (!isUwp && displayName.Length > 1) displayName = char.ToUpper(displayName[0]) + displayName.Substring(1);
                    if (displayName.Length > 24) displayName = displayName.Substring(0, 24) + "...";

                    UIElement visual = BuildRunningWindowIconVisual(rw, displayName);
                    string matchKey = isUwp ? GetDynamicWindowKey(rw) : rw.ProcessName;
                    string launchTarget = (isUwp && rw.ExePath != null && rw.ExePath.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) ? null : rw.ExePath;
                    DockSlot slot = CreateSlot(
                        "run_" + matchKey, displayName, launchTarget, null, matchKey, "running", visual);
                    AddSlotToPanel(slot);
                }
            }

            // 4. Right System Section (Themes/Settings + Trash + Control Center + Optional Mini Clock)
            AddDivider();
            DockSlot settingsSlot = CreateSlot(
                "sys_settings", "Tema & Ayarlar", null, null, null, "glasssettings",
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

            if (_config.ShowMiniClock)
            {
                AddDivider();
                _dockPanel.Children.Add(BuildMiniClockWidget());
            }
            else
            {
                _dockClockTime = null;
                _dockClockDate = null;
            }

            foreach (DockSlot s in _slots)
            {
                double savedSz;
                if (prevSizes.TryGetValue(s.Id, out savedSz) && savedSz >= _config.BaseIconSize && savedSz <= _config.MaxIconSize)
                {
                    s.CurrentSize = savedSz;
                    s.IconBox.Width = savedSz;
                    s.IconBox.Height = savedSz;
                }
            }

            UpdateRunningIndicators();
            ApplyThemeVisuals();
            _lastBgW = 0;
        }

        private UIElement BuildRunningWindowIconVisual(RunningWindowInfo rw, string fallbackName)
        {
            ImageSource src = null;
            if (!string.IsNullOrEmpty(rw.ExePath) && !rw.ExePath.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                if (!_iconCache.TryGetValue(rw.ExePath, out src))
                {
                    src = NativeMethods.ExtractHighResIcon(rw.ExePath);
                    if (src != null) _iconCache[rw.ExePath] = src;
                }
            }
            if (src == null && rw.Handle != IntPtr.Zero)
            {
                string hwndKey = "uwp_icon:" + GetDynamicWindowKey(rw);
                if (!_iconCache.TryGetValue(hwndKey, out src))
                {
                    src = NativeMethods.ExtractWindowIcon(rw.Handle);
                    if (src != null) _iconCache[hwndKey] = src;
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
            return BuildFallbackIcon(fallbackName);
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
            DropShadowEffect textShadow = new DropShadowEffect { Color = Colors.Black, BlurRadius = 5, ShadowDepth = 1, Opacity = 0.65 };

            _dockClockTime = new TextBlock();
            _dockClockTime.Text = DateTime.Now.ToString("HH:mm");
            _dockClockTime.FontFamily = new FontFamily("Segoe UI Semibold");
            _dockClockTime.FontSize = 12.5;
            _dockClockTime.Foreground = Brushes.White;
            _dockClockTime.HorizontalAlignment = HorizontalAlignment.Center;
            _dockClockTime.Effect = textShadow;

            _dockClockDate = new TextBlock();
            _dockClockDate.Text = DateTime.Now.ToString("dd MMM");
            _dockClockDate.FontFamily = new FontFamily("Segoe UI");
            _dockClockDate.FontSize = 10;
            _dockClockDate.Foreground = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255));
            _dockClockDate.HorizontalAlignment = HorizontalAlignment.Center;
            _dockClockDate.Effect = textShadow;

            sp.Children.Add(_dockClockTime);
            sp.Children.Add(_dockClockDate);
            b.Child = sp;

            b.MouseEnter += delegate { b.Background = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)); };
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
                BlurRadius = 10,
                ShadowDepth = 2.5,
                Opacity = 0.45
            };

            Border dot = new Border();
            dot.Width = 5;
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

            // Smooth Drag-to-Reorder support for pinned icons (guarded so dragging never triggers app launch!)
            if (kind == "pinned")
            {
                container.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    _dragSlot = slot;
                    _didDragReorder = false;
                    _dragStartPoint = e.GetPosition(this);
                };
                container.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (_dragSlot == slot && e.LeftButton == MouseButtonState.Pressed)
                    {
                        double dx = e.GetPosition(this).X - _dragStartPoint.X;
                        if (Math.Abs(dx) > 26)
                        {
                            _dragSlot = null;
                            _didDragReorder = true;
                            MovePinnedApp(slot.Name, dx > 0 ? 1 : -1);
                        }
                    }
                };
            }

            container.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _dragSlot = null;
                if (_didDragReorder)
                {
                    _didDragReorder = false;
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
            AttachContextMenuTracking(cm);

            cm.Opened += delegate
            {
                cm.Items.Clear();

                if (slot.Kind == "glasssettings")
                {
                    cm.Items.Add(CreateMenuItem("Tema & Duvar Kağıdı Galerisi", delegate { OpenSettings("themes"); }));
                    cm.Items.Add(CreateMenuItem("Dock Ayarları", delegate { OpenSettings("dock"); }));
                    cm.Items.Add(CreateMenuItem("Sonraki Duvar Kağıdı", delegate { CycleNextWallpaper(); }));
                    cm.Items.Add(new Separator());
                    cm.Items.Add(CreateMenuItem("Windows Sistem Ayarları", delegate { AppCatalog.LaunchItem("ms-settings:", null); }));
                    return;
                }

                if (slot.Kind == "trash")
                {
                    cm.Items.Add(CreateMenuItem("Çöp Kutusunu Aç", delegate { AppCatalog.LaunchItem("shell:RecycleBinFolder", null); }));
                    cm.Items.Add(CreateMenuItem("Çöp Kutusunu Boşalt", delegate { NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 0); }));
                    return;
                }

                if (slot.OpenWindows != null && slot.OpenWindows.Count > 0)
                {
                    foreach (RunningWindowInfo rw in slot.OpenWindows)
                    {
                        RunningWindowInfo win = rw;
                        string lbl = win.Title.Length > 34 ? win.Title.Substring(0, 34) + "..." : win.Title;
                        cm.Items.Add(CreateMenuItem("▸ " + lbl, delegate { NativeMethods.FocusWindow(win.Handle); }));
                    }
                    cm.Items.Add(new Separator());
                }

                if (!string.IsNullOrEmpty(slot.LaunchPath))
                {
                    cm.Items.Add(CreateMenuItem("Yeni Pencere Aç", delegate { AppCatalog.LaunchItem(slot.LaunchPath, slot.Arguments); }));
                }

                if (slot.OpenWindows != null && slot.OpenWindows.Count == 1)
                {
                    IntPtr hClose = slot.OpenWindows[0].Handle;
                    cm.Items.Add(CreateMenuItem("Pencereyi Kapat", delegate { NativeMethods.CloseWindowGraceful(hClose); }));
                }
                else if (slot.OpenWindows != null && slot.OpenWindows.Count > 1)
                {
                    List<IntPtr> handles = slot.OpenWindows.Select(delegate(RunningWindowInfo w) { return w.Handle; }).ToList();
                    cm.Items.Add(CreateMenuItem("Tüm Pencereleri Kapat", delegate
                    {
                        foreach (IntPtr h in handles) NativeMethods.CloseWindowGraceful(h);
                    }));
                }

                if (slot.Kind == "pinned")
                {
                    cm.Items.Add(new Separator());
                    cm.Items.Add(CreateMenuItem("◀ Sola Taşı", delegate { MovePinnedApp(slot.Name, -1); }));
                    cm.Items.Add(CreateMenuItem("▶ Sağa Taşı", delegate { MovePinnedApp(slot.Name, 1); }));
                    cm.Items.Add(new Separator());
                    cm.Items.Add(CreateMenuItem("Dock'tan Kaldır", delegate { UnpinApp(slot.Name); }));
                }
                else if (slot.Kind == "running" && !string.IsNullOrEmpty(slot.LaunchPath))
                {
                    cm.Items.Add(new Separator());
                    cm.Items.Add(CreateMenuItem("Dock'a Sabitle", delegate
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
                    }));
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

            if (_launchpad.IsVisible) _launchpad.Hide();
            if (_controlCenter.IsVisible) _controlCenter.Hide();

            if (slot.Kind == "trash")
            {
                if (_windowPicker.IsVisible) _windowPicker.Hide();
                AppCatalog.LaunchItem("shell:RecycleBinFolder", null);
                return;
            }

            if (slot.Kind == "glasssettings")
            {
                OpenSettings("themes");
                return;
            }

            if (slot.Kind == "settings")
            {
                if (_windowPicker.IsVisible) _windowPicker.Hide();
                if (slot.IsRunning && slot.ActiveHwnd != IntPtr.Zero)
                {
                    NativeMethods.FocusOrToggleWindow(slot.ActiveHwnd);
                }
                else
                {
                    AppCatalog.LaunchItem("ms-settings:", null);
                }
                return;
            }

            // If 2+ windows open for this app -> toggle Apple-style Glass Window Picker!
            if (slot.OpenWindows != null && slot.OpenWindows.Count > 1)
            {
                if (_windowPicker.IsVisible && string.Equals(_windowPicker.CurrentAppName, slot.Name, StringComparison.OrdinalIgnoreCase))
                {
                    _windowPicker.Hide();
                    return;
                }
                Point iconCenter = slot.IconBox.TranslatePoint(new Point(slot.IconBox.ActualWidth / 2.0, 0), this);
                double dockTopY = Top + Height - (_dockPill.Height + 12);
                _windowPicker.ShowForApp(slot.Name, slot.OpenWindows, Left + iconCenter.X, dockTopY, delegate
                {
                    AppCatalog.LaunchItem(slot.LaunchPath, slot.Arguments);
                });
                return;
            }

            if (_windowPicker.IsVisible) _windowPicker.Hide();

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
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(-11, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100)), new CubicEase { EasingMode = EasingMode.EaseOut }));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)), new BounceEase { Bounces = 1, Bounciness = 2.4 }));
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

            // Responsive context detection every 220ms
            _isFullscreenActive = _config.HideOnFullscreen && NativeMethods.IsForegroundWindowFullscreen(_myPid);
            _isWindowDodging = _config.SmartDodgeWindows && NativeMethods.IsForegroundWindowOverlappingBottom(_myPid, 72);
            _isLeftOverlapped = NativeMethods.IsForegroundWindowOverlappingLeft(_myPid, 172);

            if (_stageManager != null)
            {
                _stageManager.SetHiddenStates(_isFullscreenActive || _isStandByActive, _isLeftOverlapped);
            }

            IntPtr fgNow = NativeMethods.GetForegroundWindow();
            if (fgNow != _lastForegroundHwnd)
            {
                _lastForegroundHwnd = fgNow;
                UpdateRunningIndicators();
            }

            // Window enumeration & clock update every ~660ms
            if (_pollTick % 3 != 1) return;

            if (_dockClockTime != null) _dockClockTime.Text = DateTime.Now.ToString("HH:mm");
            if (_dockClockDate != null) _dockClockDate.Text = DateTime.Now.ToString("dd MMM");

            // Periodic checks (dynamic wallpaper & idle StandBy clock)
            if (_pollTick % 25 == 1)
            {
                if (_config.EnableDynamicWallpaper)
                {
                    string slot = MacExtras.GetCurrentTimeSlot();
                    if (slot != _lastWallpaperSlot)
                    {
                        ApplyTimeBasedWallpaper(slot);
                    }
                }
                if (_config.StandByIdleMinutes > 0 && !_isFullscreenActive && !_isStandByActive && _standBy != null && !_standBy.IsVisible)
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
                .Where(delegate(RunningWindowInfo r) { return !pinnedProcs.Contains(r.ProcessName) && !IsSettingsWindow(r); })
                .Select(delegate(RunningWindowInfo r) { return GetDynamicWindowKey(r); })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(delegate(string s) { return s; })
                .ToList();

            List<string> newDyn = current
                .Where(delegate(RunningWindowInfo r) { return !pinnedProcs.Contains(r.ProcessName) && !IsSettingsWindow(r); })
                .Select(delegate(RunningWindowInfo r) { return GetDynamicWindowKey(r); })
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
            IntPtr fg = NativeMethods.GetForegroundWindow();
            bool isLightTheme = string.Equals(_config.ThemeMode, "light_glass", StringComparison.OrdinalIgnoreCase);

            foreach (DockSlot slot in _slots)
            {
                if (slot.Kind == "launchpad" || slot.Kind == "trash" || slot.Kind == "controlcenter" || slot.Kind == "glasssettings") continue;
                if (string.IsNullOrEmpty(slot.ProcessMatch)) continue;

                List<RunningWindowInfo> matches;
                if (slot.Kind == "settings")
                {
                    matches = _lastRunning.Where(IsSettingsWindow).ToList();
                }
                else if (slot.ProcessMatch.StartsWith("uwp:", StringComparison.OrdinalIgnoreCase))
                {
                    matches = _lastRunning.Where(delegate(RunningWindowInfo rw)
                    {
                        return string.Equals(GetDynamicWindowKey(rw), slot.ProcessMatch, StringComparison.OrdinalIgnoreCase);
                    }).ToList();
                }
                else
                {
                    matches = _lastRunning.Where(delegate(RunningWindowInfo rw)
                    {
                        return string.Equals(rw.ProcessName, slot.ProcessMatch, StringComparison.OrdinalIgnoreCase);
                    }).ToList();
                }

                slot.OpenWindows = matches;
                if (matches.Count > 0)
                {
                    bool isFocused = matches.Any(delegate(RunningWindowInfo w) { return w.Handle == fg; });
                    slot.IsRunning = true;
                    slot.ActiveHwnd = matches[0].Handle;
                    slot.RunningDot.Opacity = 1.0;
                    slot.RunningDot.Width = isFocused ? 14 : (matches.Count > 1 ? 10 : 5);
                    slot.RunningDot.Background = isFocused
                        ? new SolidColorBrush(Color.FromRgb(10, 132, 255))
                        : (isLightTheme ? new SolidColorBrush(Color.FromArgb(220, 32, 36, 46)) : new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)));
                }
                else
                {
                    slot.IsRunning = false;
                    slot.ActiveHwnd = IntPtr.Zero;
                    slot.RunningDot.Opacity = 0.0;
                    slot.RunningDot.Width = 5;
                }
            }
        }

        private void OnRenderFrame(object sender, EventArgs e)
        {
            if (_slots.Count == 0 || !IsLoaded || _isStandByActive) return;

            PresentationSource source = PresentationSource.FromVisual(this);
            if (source == null || source.CompositionTarget == null) return;

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            Point mouseDip = source.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y));
            Point localMouse = new Point(mouseDip.X - Left, mouseDip.Y - Top);

            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;
            bool onPrimaryX = (mouseDip.X >= 0 && mouseDip.X <= screenW);
            bool atBottomEdge = onPrimaryX && mouseDip.Y >= screenH - 5;
            bool anyPopupOpen = _launchpad.IsVisible || _controlCenter.IsVisible || _windowPicker.IsVisible ||
                                (_settingsWindow != null && _settingsWindow.IsVisible) || _openContextMenuCount > 0;

            bool nearDock = false;
            if (_dockPill.ActualWidth > 0)
            {
                Point pillPos = _dockPill.TranslatePoint(new Point(0, 0), this);
                if (localMouse.X >= pillPos.X - 28 && localMouse.X <= pillPos.X + _dockPill.ActualWidth + 28 &&
                    localMouse.Y >= pillPos.Y - 36 && localMouse.Y <= Height + 6)
                {
                    nearDock = true;
                }
            }

            // Crisp 110ms bottom-edge reveal trigger (responsive yet avoids accidental pops)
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
                    else if ((DateTime.UtcNow - _bottomEdgeHoverSince).TotalMilliseconds >= 110.0)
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

            double targetHide = _dockRevealed ? 0.0 : 96.0;
            double hideDiff = targetHide - _autoHideOffset;
            if (Math.Abs(hideDiff) > 0.25)
            {
                _autoHideOffset += hideDiff * 0.22;
                _dockHideTransform.Y = _autoHideOffset;
            }
            else if (_autoHideOffset != targetHide)
            {
                _autoHideOffset = targetHide;
                _dockHideTransform.Y = _autoHideOffset;
            }

            // Make dock strictly click-through when fully hidden so it never blocks bottom UI of apps
            bool shouldClickThrough = (_autoHideOffset >= 84.0);
            if (shouldClickThrough != _isClickThrough && _myHwnd != IntPtr.Zero)
            {
                _isClickThrough = shouldClickThrough;
                NativeMethods.SetClickThrough(_myHwnd, shouldClickThrough);
            }

            double baseSize = _config.BaseIconSize;
            double maxSize = _config.MaxIconSize;
            double radius = 108.0;
            DockSlot hoveredSlot = null;
            double minDist = double.MaxValue;

            foreach (DockSlot slot in _slots)
            {
                if (nearDock && _autoHideOffset < 8 && !anyPopupOpen)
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

                    if (_config.MagnificationEnabled && dx < radius)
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
                if (Math.Abs(diff) > 0.15)
                {
                    slot.CurrentSize += diff * 0.25;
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
                if (_tooltipText.Text != tip) _tooltipText.Text = tip;
                _tooltipWrap.Visibility = Visibility.Visible;
                _tooltipWrap.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double tw = _tooltipWrap.DesiredSize.Width;
                double th = _tooltipWrap.DesiredSize.Height;

                Point iconTopCenter = hoveredSlot.IconBox.TranslatePoint(new Point(hoveredSlot.IconBox.ActualWidth / 2.0, 0), this);
                double clampedLeft = Math.Max(8, Math.Min(ActualWidth - tw - 8, iconTopCenter.X - tw / 2.0));
                Canvas.SetLeft(_tooltipWrap, clampedLeft);
                Canvas.SetTop(_tooltipWrap, Math.Max(4, iconTopCenter.Y - th - 7));
            }
            else if (_tooltipWrap.Visibility == Visibility.Visible)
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

            return BuildFallbackIcon(fallbackName);
        }

        private UIElement BuildFallbackIcon(string fallbackName)
        {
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

            Border topPill = new Border { Height = 11, CornerRadius = new CornerRadius(5.5), Background = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), Margin = new Thickness(0, 0, 0, 4), Padding = new Thickness(1.5) };
            topPill.Child = new Ellipse { Width = 8, Height = 8, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right };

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
