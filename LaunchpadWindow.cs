using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;

namespace GlassDock
{
    public class SpotlightActionItem
    {
        public string Name { get; set; }
        public string Keywords { get; set; }
        public string Glyph { get; set; }
        public Color Accent { get; set; }
        public string Category { get; set; } // "Komutlar" or "Klasörler"
        public string FolderPath { get; set; }
        public Action Run { get; set; }
    }

    public class LaunchpadWindow : Window
    {
        private Border _mainCard;
        private TranslateTransform _showTransform;
        private TextBox _searchBox;
        private TextBlock _placeholder;
        private Border _calcBanner;
        private TextBlock _calcResultText;
        private string _lastCalcValue;
        private WrapPanel _appGrid;
        private TextBlock _clockText;
        private TextBlock _countText;
        private List<InstalledAppInfo> _allApps;
        private List<InstalledAppInfo> _filteredApps;
        private List<SpotlightActionItem> _quickActions;
        private List<SpotlightActionItem> _filteredActions;
        private List<Border> _renderedTiles;
        private int _selectedIndex;
        private DispatcherTimer _clockTimer;
        private bool _appsLoaded;
        private bool _appsLoading;
        private string _activeCategory;
        private Dictionary<string, Border> _catPills;

        public Action<InstalledAppInfo> OnPinRequested;
        public Action<string> OnPinFolderRequested;
        public Action OnOpenControlCenter;
        public Action OnOpenSettings;
        public Action OnNextWallpaper;
        public Action OnOpenStandBy;
        public Action OnToggleDesktopIcons;
        public Action OnToggleStageManager;
        public Action OnToggleMacCursors;
        public Action OnToggleDynamicWallpaper;

        public LaunchpadWindow()
        {
            Title = "GlassDock Başlat";
            Width = 720;
            Height = 540;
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

            _allApps = new List<InstalledAppInfo>();
            _filteredApps = new List<InstalledAppInfo>();
            _quickActions = new List<SpotlightActionItem>();
            _filteredActions = new List<SpotlightActionItem>();
            _renderedTiles = new List<Border>();
            _selectedIndex = 0;
            _catPills = new Dictionary<string, Border>();
            _activeCategory = "Tümü";
            _appsLoaded = false;
            _appsLoading = false;

            InitQuickActions();
            BuildUI();

            SourceInitialized += OnSourceInitialized;
            Closing += delegate { if (_clockTimer != null) _clockTimer.Stop(); };

            Deactivated += delegate
            {
                if (IsVisible) HideLauncher();
            };

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    HideLauncher();
                    return;
                }
                int total = _renderedTiles.Count;
                if (total > 0 && (e.Key == Key.Right || e.Key == Key.Left || e.Key == Key.Down || e.Key == Key.Up))
                {
                    int cols = Math.Max(1, (int)Math.Floor((Width - 40.0) / 136.0));
                    int next = _selectedIndex;
                    if (e.Key == Key.Right) next = Math.Min(total - 1, _selectedIndex + 1);
                    else if (e.Key == Key.Left) next = Math.Max(0, _selectedIndex - 1);
                    else if (e.Key == Key.Down) next = Math.Min(total - 1, _selectedIndex + cols);
                    else if (e.Key == Key.Up) next = Math.Max(0, _selectedIndex - cols);
                    if (next != _selectedIndex)
                    {
                        _selectedIndex = next;
                        UpdateSelectedTileHighlight();
                        e.Handled = true;
                    }
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    if (!string.IsNullOrEmpty(_lastCalcValue))
                    {
                        try { Clipboard.SetText(_lastCalcValue); } catch { }
                        HideLauncher();
                    }
                    else if (total > 0)
                    {
                        int idx = Math.Max(0, Math.Min(total - 1, _selectedIndex));
                        if (idx < _filteredActions.Count)
                        {
                            SpotlightActionItem act = _filteredActions[idx];
                            HideLauncher();
                            if (act.Run != null) act.Run();
                        }
                        else
                        {
                            int appIdx = idx - _filteredActions.Count;
                            if (appIdx >= 0 && appIdx < _filteredApps.Count)
                            {
                                LaunchApp(_filteredApps[appIdx]);
                            }
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(_searchBox.Text))
                    {
                        string q = Uri.EscapeDataString(_searchBox.Text.Trim());
                        HideLauncher();
                        AppCatalog.LaunchItem("https://www.google.com/search?q=" + q, null);
                    }
                }
            };

            _clockTimer = new DispatcherTimer();
            _clockTimer.Interval = TimeSpan.FromSeconds(1);
            _clockTimer.Tick += delegate { if (IsVisible) UpdateClock(); };
        }

        private void HideLauncher()
        {
            if (_clockTimer != null) _clockTimer.Stop();
            Hide();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle | NativeMethods.WS_EX_TOOLWINDOW);

            NativeMethods.EnableAcrylicGlass(hwnd, 0xCC1E1612, NativeMethods.DWMWCP_ROUND);
        }

        private void BuildUI()
        {
            _showTransform = new TranslateTransform(0, 0);
            _mainCard = new Border();
            _mainCard.RenderTransform = _showTransform;
            _mainCard.Background = new LinearGradientBrush(
                Color.FromArgb(65, 28, 32, 46),
                Color.FromArgb(95, 12, 14, 22),
                new Point(0, 0),
                new Point(0, 1));
            _mainCard.BorderThickness = new Thickness(1);
            _mainCard.BorderBrush = new LinearGradientBrush(
                Color.FromArgb(95, 255, 255, 255),
                Color.FromArgb(26, 255, 255, 255),
                new Point(0, 0),
                new Point(0, 1));

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Search + Categories
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Spotlight calc banner
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // App grid
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // === 1. TOP SPOTLIGHT SEARCH BAR + CATEGORY PILLS ===
            StackPanel topArea = new StackPanel();
            topArea.Margin = new Thickness(22, 20, 22, 10);

            Border searchBorder = new Border();
            searchBorder.CornerRadius = new CornerRadius(14);
            searchBorder.Background = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            searchBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255));
            searchBorder.BorderThickness = new Thickness(1);
            searchBorder.Padding = new Thickness(14, 10, 14, 10);

            Grid searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock magIcon = new TextBlock();
            magIcon.Text = "\uE721";
            magIcon.FontFamily = new FontFamily("Segoe MDL2 Assets");
            magIcon.FontSize = 15;
            magIcon.Foreground = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));
            magIcon.VerticalAlignment = VerticalAlignment.Center;
            magIcon.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(magIcon, 0);

            Grid inputHolder = new Grid();
            Grid.SetColumn(inputHolder, 1);

            _placeholder = new TextBlock();
            _placeholder.Text = "Spotlight: Uygulama ara, hesap yap (25*4) veya web'de ara...";
            _placeholder.FontFamily = new FontFamily("Segoe UI");
            _placeholder.FontSize = 13.5;
            _placeholder.Foreground = new SolidColorBrush(Color.FromArgb(135, 255, 255, 255));
            _placeholder.VerticalAlignment = VerticalAlignment.Center;
            _placeholder.IsHitTestVisible = false;

            _searchBox = new TextBox();
            _searchBox.FontFamily = new FontFamily("Segoe UI");
            _searchBox.FontSize = 14.5;
            _searchBox.Foreground = Brushes.White;
            _searchBox.CaretBrush = new SolidColorBrush(Color.FromRgb(10, 132, 255));
            _searchBox.Background = Brushes.Transparent;
            _searchBox.BorderThickness = new Thickness(0);
            _searchBox.VerticalContentAlignment = VerticalAlignment.Center;
            _searchBox.TextChanged += delegate
            {
                _placeholder.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                EvaluateSpotlightCalc(_searchBox.Text);
                RenderApps(_searchBox.Text);
            };

            inputHolder.Children.Add(_placeholder);
            inputHolder.Children.Add(_searchBox);

            _countText = new TextBlock();
            _countText.FontFamily = new FontFamily("Segoe UI");
            _countText.FontSize = 11.5;
            _countText.Foreground = new SolidColorBrush(Color.FromArgb(135, 255, 255, 255));
            _countText.VerticalAlignment = VerticalAlignment.Center;
            _countText.Margin = new Thickness(8, 0, 6, 0);
            Grid.SetColumn(_countText, 2);

            Border refreshBtn = new Border();
            refreshBtn.Width = 26;
            refreshBtn.Height = 26;
            refreshBtn.CornerRadius = new CornerRadius(13);
            refreshBtn.Background = Brushes.Transparent;
            refreshBtn.Cursor = Cursors.Hand;
            refreshBtn.ToolTip = "Uygulama Listesini Yenile";
            refreshBtn.Child = new TextBlock { Text = "\uE72C", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            refreshBtn.MouseEnter += delegate { refreshBtn.Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)); };
            refreshBtn.MouseLeave += delegate { refreshBtn.Background = Brushes.Transparent; };
            refreshBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                RefreshAppsAsync();
            };
            Grid.SetColumn(refreshBtn, 3);

            searchGrid.Children.Add(magIcon);
            searchGrid.Children.Add(inputHolder);
            searchGrid.Children.Add(_countText);
            searchGrid.Children.Add(refreshBtn);
            searchBorder.Child = searchGrid;
            topArea.Children.Add(searchBorder);

            // Category Pills Row
            StackPanel catRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 12, 0, 0) };
            string[] cats = new string[] { "Tümü", "Geliştirme", "Tarayıcı", "Klasörler", "Komutlar", "Sistem" };
            foreach (string c in cats)
            {
                Border pill = CreateCategoryPill(c);
                _catPills[c] = pill;
                catRow.Children.Add(pill);
            }
            UpdateCategoryPillStyles();
            topArea.Children.Add(catRow);

            Grid.SetRow(topArea, 0);
            layout.Children.Add(topArea);

            // === 2. SPOTLIGHT LIVE CALCULATOR BANNER ===
            _calcBanner = new Border();
            _calcBanner.Margin = new Thickness(22, 0, 22, 8);
            _calcBanner.Padding = new Thickness(14, 9, 14, 9);
            _calcBanner.CornerRadius = new CornerRadius(12);
            _calcBanner.Background = new SolidColorBrush(Color.FromArgb(65, 10, 132, 255));
            _calcBanner.BorderBrush = new SolidColorBrush(Color.FromArgb(110, 100, 185, 255));
            _calcBanner.BorderThickness = new Thickness(1);
            _calcBanner.Visibility = Visibility.Collapsed;
            _calcBanner.Cursor = Cursors.Hand;
            _calcBanner.MouseLeftButtonUp += delegate
            {
                if (!string.IsNullOrEmpty(_lastCalcValue))
                {
                    try { Clipboard.SetText(_lastCalcValue); } catch { }
                    HideLauncher();
                }
            };

            _calcResultText = new TextBlock();
            _calcResultText.FontFamily = new FontFamily("Segoe UI Semibold");
            _calcResultText.FontSize = 15;
            _calcResultText.Foreground = Brushes.White;
            _calcBanner.Child = _calcResultText;
            Grid.SetRow(_calcBanner, 1);
            layout.Children.Add(_calcBanner);

            // === 3. SCROLLABLE APP GRID ===
            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.Margin = new Thickness(16, 0, 12, 8);
            scroll.Padding = new Thickness(4, 2, 4, 8);

            _appGrid = new WrapPanel();
            _appGrid.HorizontalAlignment = HorizontalAlignment.Left;
            scroll.Content = _appGrid;
            Grid.SetRow(scroll, 2);
            layout.Children.Add(scroll);

            // === 4. BOTTOM APPLE FOOTER BAR ===
            Border footer = new Border();
            footer.BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            footer.BorderThickness = new Thickness(0, 1, 0, 0);
            footer.Background = new SolidColorBrush(Color.FromArgb(32, 0, 0, 0));
            footer.Padding = new Thickness(22, 11, 22, 11);

            Grid footerGrid = new Grid();
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border avatar = new Border();
            avatar.Width = 30;
            avatar.Height = 30;
            avatar.CornerRadius = new CornerRadius(15);
            avatar.Background = new LinearGradientBrush(
                Color.FromRgb(10, 132, 255),
                Color.FromRgb(94, 92, 230),
                new Point(0, 0), new Point(1, 1));
            avatar.Margin = new Thickness(0, 0, 10, 0);

            string user = string.IsNullOrEmpty(Environment.UserName) ? "U" : Environment.UserName;
            TextBlock avatarInitial = new TextBlock();
            avatarInitial.Text = user.Substring(0, 1).ToUpperInvariant();
            avatarInitial.FontFamily = new FontFamily("Segoe UI Semibold");
            avatarInitial.FontSize = 13;
            avatarInitial.Foreground = Brushes.White;
            avatarInitial.HorizontalAlignment = HorizontalAlignment.Center;
            avatarInitial.VerticalAlignment = VerticalAlignment.Center;
            avatar.Child = avatarInitial;

            StackPanel userTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock userName = new TextBlock();
            userName.Text = user;
            userName.FontFamily = new FontFamily("Segoe UI Semibold");
            userName.FontSize = 13;
            userName.Foreground = Brushes.White;

            _clockText = new TextBlock();
            _clockText.FontFamily = new FontFamily("Segoe UI");
            _clockText.FontSize = 11;
            _clockText.Foreground = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255));

            userTexts.Children.Add(userName);
            userTexts.Children.Add(_clockText);
            leftInfo.Children.Add(avatar);
            leftInfo.Children.Add(userTexts);
            Grid.SetColumn(leftInfo, 0);

            StackPanel powerBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            powerBar.Children.Add(CreateFooterButton("\uE8B7", "Dosyalar", delegate { HideLauncher(); AppCatalog.LaunchItem("explorer.exe", null); }));
            powerBar.Children.Add(CreateFooterButton("\uE713", "Ayarlar", delegate { HideLauncher(); AppCatalog.LaunchItem("ms-settings:", null); }));
            powerBar.Children.Add(CreateFooterButton("\uE72E", "Kilitle", delegate { HideLauncher(); NativeMethods.LockWorkStation(); }));
            powerBar.Children.Add(CreateFooterButton("\uE708", "Uyku", delegate
            {
                HideLauncher();
                System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false);
            }));
            powerBar.Children.Add(CreateFooterButton("\uE777", "Yeniden Başlat", delegate
            {
                HideLauncher();
                if (MessageBox.Show("Bilgisayarı yeniden başlatmak istiyor musunuz?", "GlassDock", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    Process.Start("shutdown", "/r /t 0");
                }
            }));
            powerBar.Children.Add(CreateFooterButton("\uE7E8", "Kapat", delegate
            {
                HideLauncher();
                if (MessageBox.Show("Bilgisayarı kapatmak istiyor musunuz?", "GlassDock", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    Process.Start("shutdown", "/s /t 0");
                }
            }, Color.FromRgb(255, 69, 58)));

            Grid.SetColumn(powerBar, 1);

            footerGrid.Children.Add(leftInfo);
            footerGrid.Children.Add(powerBar);
            footer.Child = footerGrid;
            Grid.SetRow(footer, 3);
            layout.Children.Add(footer);

            _mainCard.Child = layout;
            Content = _mainCard;
        }

        private Border CreateCategoryPill(string catName)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(12);
            b.Padding = new Thickness(12, 4, 12, 4);
            b.Margin = new Thickness(0, 0, 6, 0);
            b.Cursor = Cursors.Hand;

            TextBlock tb = new TextBlock();
            tb.Text = catName;
            tb.FontFamily = new FontFamily("Segoe UI Semibold");
            tb.FontSize = 11.5;
            tb.Foreground = Brushes.White;
            b.Child = tb;

            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _activeCategory = catName;
                UpdateCategoryPillStyles();
                RenderApps(_searchBox.Text);
            };
            return b;
        }

        private void UpdateCategoryPillStyles()
        {
            foreach (KeyValuePair<string, Border> kv in _catPills)
            {
                bool active = kv.Key == _activeCategory;
                kv.Value.Background = active
                    ? new SolidColorBrush(Color.FromArgb(210, 10, 132, 255))
                    : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
                kv.Value.BorderBrush = active
                    ? new SolidColorBrush(Color.FromArgb(140, 120, 195, 255))
                    : new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
                kv.Value.BorderThickness = new Thickness(1);
            }
        }

        private void EvaluateSpotlightCalc(string input)
        {
            _lastCalcValue = null;
            _calcBanner.Visibility = Visibility.Collapsed;
            if (string.IsNullOrWhiteSpace(input)) return;

            string expr = input.Trim().Replace(',', '.');
            if (!Regex.IsMatch(expr, @"^[0-9\.\+\-\*\/\(\)\s]+$")) return;
            if (!Regex.IsMatch(expr, @"[\+\-\*\/]")) return;

            try
            {
                using (DataTable dt = new DataTable())
                {
                    dt.Locale = CultureInfo.InvariantCulture;
                    object val = dt.Compute(expr, "");
                    if (val != null && val != DBNull.Value)
                    {
                        double num = Convert.ToDouble(val, CultureInfo.InvariantCulture);
                        if (!double.IsNaN(num) && !double.IsInfinity(num))
                        {
                            _lastCalcValue = num.ToString("0.######", CultureInfo.CurrentCulture);
                            _calcResultText.Text = string.Format("Hesaplama:  {0}  =  {1}   (Enter veya tıkla → kopyala)", expr, _lastCalcValue);
                            _calcBanner.Visibility = Visibility.Visible;
                        }
                    }
                }
            }
            catch { }
        }

        private Border CreateFooterButton(string glyph, string tooltip, Action onClick, Color? accent = null)
        {
            Border btn = new Border();
            btn.Width = 34;
            btn.Height = 34;
            btn.CornerRadius = new CornerRadius(17);
            btn.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            btn.Margin = new Thickness(6, 0, 0, 0);
            btn.Cursor = Cursors.Hand;
            btn.ToolTip = tooltip;

            TextBlock icon = new TextBlock();
            icon.Text = glyph;
            icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
            icon.FontSize = 14;
            icon.Foreground = accent.HasValue ? new SolidColorBrush(accent.Value) : new SolidColorBrush(Color.FromArgb(230, 255, 255, 255));
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            btn.Child = icon;

            btn.MouseEnter += delegate
            {
                btn.Background = accent.HasValue
                    ? new SolidColorBrush(Color.FromArgb(75, accent.Value.R, accent.Value.G, accent.Value.B))
                    : new SolidColorBrush(Color.FromArgb(55, 255, 255, 255));
            };
            btn.MouseLeave += delegate
            {
                btn.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            };
            btn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                onClick();
            };
            return btn;
        }

        private void UpdateClock()
        {
            if (_clockText != null)
            {
                _clockText.Text = DateTime.Now.ToString("dd MMMM yyyy, dddd  HH:mm");
            }
        }

        private void RefreshAppsAsync()
        {
            if (_appsLoading) return;
            _appsLoading = true;
            _appsLoaded = false;
            RenderApps(_searchBox != null ? _searchBox.Text : "");

            Thread t = new Thread(new ThreadStart(delegate
            {
                List<InstalledAppInfo> scanned = new List<InstalledAppInfo>();
                try
                {
                    scanned = AppCatalog.ScanStartMenuShortcuts(true);
                }
                catch { }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _allApps = scanned;
                    _appsLoaded = true;
                    _appsLoading = false;
                    RenderApps(_searchBox != null ? _searchBox.Text : "");
                }));
            }));
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public void ShowAboveDock(double dockTopY)
        {
            if (!_appsLoaded && !_appsLoading)
            {
                RefreshAppsAsync();
            }

            _activeCategory = "Tümü";
            UpdateCategoryPillStyles();
            _searchBox.Text = "";
            RenderApps("");
            UpdateClock();
            _clockTimer.Start();

            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;
            Width = Math.Min(720, screenW - 32);
            Height = Math.Min(540, Math.Max(340, screenH - 110));
            Left = (screenW - Width) / 2.0;
            Top = Math.Max(20, dockTopY - Height - 8);

            WindowState = WindowState.Normal;
            _mainCard.Opacity = 0;
            _showTransform.Y = 10;
            Show();
            Activate();
            _searchBox.Focus();

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _mainCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            _showTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        }

        private bool MatchesCategory(InstalledAppInfo app)
        {
            if (_activeCategory == "Tümü") return true;
            string n = app.Name.ToLowerInvariant();
            if (_activeCategory == "Tarayıcı")
            {
                return n.Contains("chrome") || n.Contains("brave") || n.Contains("edge") || n.Contains("firefox") || n.Contains("opera") || n.Contains("vivaldi");
            }
            if (_activeCategory == "Geliştirme")
            {
                return n.Contains("code") || n.Contains("cursor") || n.Contains("antigravity") || n.Contains("python") ||
                       n.Contains("git") || n.Contains("android") || n.Contains("powershell") || n.Contains("terminal") ||
                       n.Contains("command") || n.Contains("copilot") || n.Contains("gemini") || n.Contains("studio") ||
                       n.Contains("idle") || n.Contains("docker") || n.Contains("node") || n.Contains("jetbrains");
            }
            if (_activeCategory == "Sistem")
            {
                return n.Contains("control") || n.Contains("denetim") || n.Contains("disk") || n.Contains("explorer") ||
                       n.Contains("management") || n.Contains("run") || n.Contains("task") || n.Contains("görev") ||
                       n.Contains("remote") || n.Contains("registry") || n.Contains("character") ||
                       n.Contains("administrative") || n.Contains("winrar") || n.Contains("7-zip") || n.Contains("ayar");
            }
            return true;
        }

        private void InitQuickActions()
        {
            _quickActions.Clear();
            string u = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            // Quick Folders
            AddFolderAction("İndirilenler", "indirilenler downloads", Path.Combine(u, "Downloads"), Color.FromRgb(10, 132, 255));
            AddFolderAction("Masaüstü", "masaustu masaüstü desktop", Environment.GetFolderPath(Environment.SpecialFolder.Desktop), Color.FromRgb(94, 92, 230));
            AddFolderAction("Belgeler", "belgeler documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Color.FromRgb(48, 209, 88));
            AddFolderAction("Resimler", "resimler pictures fotograflar", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Color.FromRgb(255, 159, 10));

            try
            {
                Color[] driveColors = new Color[] { Color.FromRgb(100, 210, 255), Color.FromRgb(191, 90, 242), Color.FromRgb(48, 209, 88), Color.FromRgb(255, 159, 10) };
                int idx = 0;
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (d.DriveType == DriveType.Fixed && d.IsReady)
                    {
                        string letter = d.Name.Substring(0, 1).ToLowerInvariant();
                        AddFolderAction(d.Name + " Diski", letter + " diski disk surucu", d.Name, driveColors[idx % driveColors.Length]);
                        idx++;
                    }
                }
            }
            catch { }

            // Quick Commands
            _quickActions.Add(new SpotlightActionItem { Name = "Tema & Duvar Kağıdı", Keywords = "tema duvar kagidi kağıdı wallpaper galeri gorunum ayar", Glyph = "\uE790", Accent = Color.FromRgb(10, 132, 255), Category = "Komutlar", Run = delegate { if (OnOpenSettings != null) OnOpenSettings(); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Sonraki Duvar Kağıdı", Keywords = "sonraki duvar kagidi wallpaper degistir foto", Glyph = "\uEB9F", Accent = Color.FromRgb(255, 159, 10), Category = "Komutlar", Run = delegate { if (OnNextWallpaper != null) OnNextWallpaper(); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Ekran Görüntüsü", Keywords = "ekran goruntusu ss snip yakala", Glyph = "\uE722", Accent = Color.FromRgb(191, 90, 242), Category = "Komutlar", Run = delegate { AppCatalog.LaunchItem("ms-screenclip:", null); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Çöp Boşalt", Keywords = "cop bosalt çöp temizle recycle", Glyph = "\uE74D", Accent = Color.FromRgb(255, 69, 58), Category = "Komutlar", Run = delegate { NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 0); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Kontrol Merkezi", Keywords = "kontrol merkezi ses wifi bluetooth cpu ram", Glyph = "\uE9E9", Accent = Color.FromRgb(10, 132, 255), Category = "Komutlar", Run = delegate { if (OnOpenControlCenter != null) OnOpenControlCenter(); } });
            _quickActions.Add(new SpotlightActionItem { Name = "StandBy Saat Ekranı", Keywords = "standby saat ekran koruyucu fliqlo", Glyph = "\uE823", Accent = Color.FromRgb(100, 210, 255), Category = "Komutlar", Run = delegate { if (OnOpenStandBy != null) OnOpenStandBy(); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Masaüstü İkonları", Keywords = "masaustu masaüstü ikonlari gizle goster temizle", Glyph = "\uE7F4", Accent = Color.FromRgb(48, 209, 88), Category = "Komutlar", Run = delegate { if (OnToggleDesktopIcons != null) OnToggleDesktopIcons(); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Stage Manager", Keywords = "stage manager sol kartlar pencere", Glyph = "\uE737", Accent = Color.FromRgb(94, 92, 230), Category = "Komutlar", Run = delegate { if (OnToggleStageManager != null) OnToggleStageManager(); } });
            _quickActions.Add(new SpotlightActionItem { Name = "macOS İmleç Stili", Keywords = "imlec imleç cursor fare ok", Glyph = "\uE8B0", Accent = Color.FromRgb(142, 142, 147), Category = "Komutlar", Run = delegate { if (OnToggleMacCursors != null) OnToggleMacCursors(); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Dinamik Duvar Kağıdı", Keywords = "duvar kagidi kağıdı wallpaper dinamik", Glyph = "\uEB9F", Accent = Color.FromRgb(255, 159, 10), Category = "Komutlar", Run = delegate { if (OnToggleDynamicWallpaper != null) OnToggleDynamicWallpaper(); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Ekranı Kilitle", Keywords = "kilitle lock kilit", Glyph = "\uE72E", Accent = Color.FromRgb(255, 159, 10), Category = "Komutlar", Run = delegate { NativeMethods.LockWorkStation(); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Bilgisayarı Uyut", Keywords = "uyku uyut sleep", Glyph = "\uE708", Accent = Color.FromRgb(94, 92, 230), Category = "Komutlar", Run = delegate { System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Görev Yöneticisi", Keywords = "gorev yoneticisi görev taskmgr cpu ram", Glyph = "\uE9D9", Accent = Color.FromRgb(48, 209, 88), Category = "Komutlar", Run = delegate { AppCatalog.LaunchItem("taskmgr.exe", null); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Sistem Ayarları", Keywords = "ayarlar settings sistem", Glyph = "\uE713", Accent = Color.FromRgb(142, 142, 147), Category = "Komutlar", Run = delegate { AppCatalog.LaunchItem("ms-settings:", null); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Yeniden Başlat", Keywords = "yeniden baslat başlat restart reboot", Glyph = "\uE777", Accent = Color.FromRgb(255, 159, 10), Category = "Komutlar", Run = delegate { if (MessageBox.Show("Bilgisayarı yeniden başlatmak istiyor musunuz?", "GlassDock", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) Process.Start("shutdown", "/r /t 0"); } });
            _quickActions.Add(new SpotlightActionItem { Name = "Sistemi Kapat", Keywords = "kapat shutdown bilgisayari kapat", Glyph = "\uE7E8", Accent = Color.FromRgb(255, 69, 58), Category = "Komutlar", Run = delegate { if (MessageBox.Show("Bilgisayarı kapatmak istiyor musunuz?", "GlassDock", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) Process.Start("shutdown", "/s /t 0"); } });
        }

        private void AddFolderAction(string name, string keywords, string folderPath, Color accent)
        {
            if (!Directory.Exists(folderPath)) return;
            _quickActions.Add(new SpotlightActionItem
            {
                Name = name,
                Keywords = keywords,
                Glyph = "\uE8B7",
                Accent = accent,
                Category = "Klasörler",
                FolderPath = folderPath,
                Run = delegate { AppCatalog.LaunchItem(folderPath, null); }
            });
        }

        private void RenderApps(string filter)
        {
            _appGrid.Children.Clear();
            _renderedTiles.Clear();
            _selectedIndex = 0;
            string q = (filter ?? "").Trim().ToLowerInvariant();
            bool hasQuery = !string.IsNullOrEmpty(q);

            _filteredActions = new List<SpotlightActionItem>();
            if (hasQuery)
            {
                _filteredActions = _quickActions.Where(delegate(SpotlightActionItem a)
                {
                    return a.Name.ToLowerInvariant().Contains(q) || a.Keywords.ToLowerInvariant().Contains(q);
                }).ToList();
            }
            else if (_activeCategory == "Klasörler" || _activeCategory == "Komutlar")
            {
                _filteredActions = _quickActions.Where(delegate(SpotlightActionItem a) { return a.Category == _activeCategory; }).ToList();
            }

            // When typing a query, search across ALL apps regardless of selected category tab!
            if (!hasQuery && (_activeCategory == "Klasörler" || _activeCategory == "Komutlar"))
            {
                _filteredApps = new List<InstalledAppInfo>();
            }
            else
            {
                _filteredApps = _allApps.Where(delegate(InstalledAppInfo a)
                {
                    if (hasQuery) return a.Name.ToLowerInvariant().Contains(q);
                    return MatchesCategory(a);
                }).ToList();
            }

            int totalCount = _filteredActions.Count + _filteredApps.Count;
            _countText.Text = _appsLoading ? "Taranıyor..." : string.Format("{0} sonuç", totalCount);

            if (_appsLoading && totalCount == 0)
            {
                TextBlock loading = new TextBlock();
                loading.Text = "Yüklü uygulamalar taranıyor...";
                loading.FontFamily = new FontFamily("Segoe UI");
                loading.FontSize = 13.5;
                loading.Foreground = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255));
                loading.Margin = new Thickness(14, 24, 14, 14);
                _appGrid.Children.Add(loading);
                return;
            }

            if (totalCount == 0 && hasQuery)
            {
                TextBlock hint = new TextBlock();
                hint.Text = string.Format("\"{0}\" için sonuç bulunamadı — Google'da aramak için Enter'a basın.", filter.Trim());
                hint.FontFamily = new FontFamily("Segoe UI");
                hint.FontSize = 13.5;
                hint.Foreground = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255));
                hint.Margin = new Thickness(14, 24, 14, 14);
                _appGrid.Children.Add(hint);
                return;
            }

            foreach (SpotlightActionItem act in _filteredActions)
            {
                Border tile = CreateActionTile(act, false);
                _renderedTiles.Add(tile);
                _appGrid.Children.Add(tile);
            }
            foreach (InstalledAppInfo app in _filteredApps)
            {
                Border tile = CreateAppTile(app, false);
                _renderedTiles.Add(tile);
                _appGrid.Children.Add(tile);
            }

            if (_renderedTiles.Count > 0 && (hasQuery || _activeCategory != "Tümü"))
            {
                UpdateSelectedTileHighlight();
            }
        }

        private void UpdateSelectedTileHighlight()
        {
            for (int i = 0; i < _renderedTiles.Count; i++)
            {
                Border b = _renderedTiles[i];
                bool sel = (i == _selectedIndex && string.IsNullOrEmpty(_lastCalcValue));
                b.Background = sel ? new SolidColorBrush(Color.FromArgb(56, 10, 132, 255)) : Brushes.Transparent;
                b.BorderBrush = sel ? new SolidColorBrush(Color.FromArgb(165, 100, 185, 255)) : Brushes.Transparent;
                if (sel)
                {
                    try { b.BringIntoView(); } catch { }
                }
            }
        }

        private Border CreateActionTile(SpotlightActionItem act, bool highlightDefault)
        {
            SolidColorBrush defaultBg = highlightDefault ? new SolidColorBrush(Color.FromArgb(46, 10, 132, 255)) : Brushes.Transparent;

            Border tile = new Border();
            tile.Width = 128;
            tile.Height = 104;
            tile.Margin = new Thickness(4);
            tile.CornerRadius = new CornerRadius(16);
            tile.Background = defaultBg;
            tile.BorderBrush = highlightDefault ? new SolidColorBrush(Color.FromArgb(130, 10, 132, 255)) : Brushes.Transparent;
            tile.BorderThickness = new Thickness(1);
            tile.Cursor = Cursors.Hand;
            tile.Padding = new Thickness(6, 10, 6, 8);

            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            Border badge = new Border();
            badge.Width = 48; badge.Height = 48; badge.CornerRadius = new CornerRadius(13);
            badge.Background = new LinearGradientBrush(act.Accent, Color.FromArgb(220, (byte)(act.Accent.R * 0.7), (byte)(act.Accent.G * 0.7), (byte)(act.Accent.B * 0.7)), new Point(0, 0), new Point(1, 1));
            badge.Margin = new Thickness(0, 0, 0, 8);
            badge.Child = new TextBlock { Text = act.Glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 22, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            TextBlock lbl = new TextBlock();
            lbl.Text = act.Name;
            lbl.FontFamily = new FontFamily("Segoe UI Semibold");
            lbl.FontSize = 11.5;
            lbl.Foreground = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255));
            lbl.TextAlignment = TextAlignment.Center;
            lbl.TextTrimming = TextTrimming.CharacterEllipsis;
            lbl.Width = 112;

            sp.Children.Add(badge);
            sp.Children.Add(lbl);
            tile.Child = sp;

            tile.MouseEnter += delegate { tile.Background = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)); };
            tile.MouseLeave += delegate { UpdateSelectedTileHighlight(); };
            tile.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HideLauncher();
                if (act.Run != null) act.Run();
            };

            if (!string.IsNullOrEmpty(act.FolderPath))
            {
                ContextMenu cm = new ContextMenu();
                MenuItem miPin = new MenuItem { Header = "Klasörü Dock'a Sabitle" };
                miPin.Click += delegate { if (OnPinFolderRequested != null) OnPinFolderRequested(act.FolderPath); };
                cm.Items.Add(miPin);
                tile.ContextMenu = cm;
            }
            return tile;
        }

        private Border CreateAppTile(InstalledAppInfo app, bool highlightDefault)
        {
            SolidColorBrush defaultBg = highlightDefault ? new SolidColorBrush(Color.FromArgb(46, 10, 132, 255)) : Brushes.Transparent;

            Border tile = new Border();
            tile.Width = 128;
            tile.Height = 104;
            tile.Margin = new Thickness(4);
            tile.CornerRadius = new CornerRadius(16);
            tile.Background = defaultBg;
            tile.BorderBrush = highlightDefault ? new SolidColorBrush(Color.FromArgb(130, 10, 132, 255)) : Brushes.Transparent;
            tile.BorderThickness = new Thickness(1);
            tile.Cursor = Cursors.Hand;
            tile.Padding = new Thickness(6, 10, 6, 8);

            StackPanel sp = new StackPanel();
            sp.HorizontalAlignment = HorizontalAlignment.Center;
            sp.VerticalAlignment = VerticalAlignment.Center;

            if (app.Icon != null)
            {
                Image img = new Image();
                img.Width = 48;
                img.Height = 48;
                img.Source = app.Icon;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                img.Margin = new Thickness(0, 0, 0, 8);
                sp.Children.Add(img);
            }
            else
            {
                Border fb = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(64, 156, 255)), Margin = new Thickness(0, 0, 0, 8) };
                fb.Child = new TextBlock { Text = string.IsNullOrEmpty(app.Name) ? "?" : app.Name.Substring(0, 1).ToUpperInvariant(), FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(fb);
            }

            TextBlock lbl = new TextBlock();
            lbl.Text = app.Name;
            lbl.FontFamily = new FontFamily("Segoe UI");
            lbl.FontSize = 11.5;
            lbl.Foreground = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255));
            lbl.TextAlignment = TextAlignment.Center;
            lbl.TextTrimming = TextTrimming.CharacterEllipsis;
            lbl.TextWrapping = TextWrapping.Wrap;
            lbl.MaxHeight = 32;
            lbl.Width = 112;

            sp.Children.Add(lbl);
            tile.Child = sp;

            tile.MouseEnter += delegate { tile.Background = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)); };
            tile.MouseLeave += delegate { UpdateSelectedTileHighlight(); };
            tile.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                LaunchApp(app);
            };

            ContextMenu cm = new ContextMenu();
            MenuItem miOpen = new MenuItem { Header = "Aç" };
            miOpen.Click += delegate { LaunchApp(app); };
            MenuItem miPin = new MenuItem { Header = "Dock'a Sabitle" };
            miPin.Click += delegate
            {
                if (OnPinRequested != null) OnPinRequested(app);
            };
            cm.Items.Add(miOpen);
            cm.Items.Add(miPin);
            tile.ContextMenu = cm;

            return tile;
        }

        private void LaunchApp(InstalledAppInfo app)
        {
            HideLauncher();
            AppCatalog.LaunchItem(app.ShortcutPath, null);
        }
    }
}
