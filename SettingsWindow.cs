using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace GlassDock
{
    public class SettingsWindow : Window
    {
        private Border _rootBorder;
        private TranslateTransform _showTransform;
        private Grid _contentHost;
        private Dictionary<string, Border> _navItems;
        private string _activeTab;
        private DockConfig _config;
        private Dictionary<string, ImageSource> _thumbCache;

        public Action<string> OnSetTheme;
        public Action<double, double> OnSetIconSize;
        public Action OnConfigChanged;
        public Action OnToggleTaskbar;
        public Action OnToggleStageManager;
        public Action OnToggleMacCursors;
        public Action OnToggleDynamicWallpaper;
        public Action<string> OnSelectWallpaper;
        public Action OnNextWallpaper;
        public Action OnToggleDesktopIcons;
        public Action OnOpenStandBy;
        public Action OnToggleStartup;

        public SettingsWindow()
        {
            Title = "GlassDock Ayarlar & Temalar";
            Width = 800;
            Height = 560;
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

            _navItems = new Dictionary<string, Border>();
            _thumbCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
            _activeTab = "themes";

            BuildUI();

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle | NativeMethods.WS_EX_TOOLWINDOW);
                NativeMethods.EnableAcrylicGlass(hwnd, 0xD81E1713, NativeMethods.DWMWCP_ROUND);
            };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) Hide();
            };
        }

        private void BuildUI()
        {
            _showTransform = new TranslateTransform(0, 0);
            _rootBorder = new Border();
            _rootBorder.RenderTransform = _showTransform;
            _rootBorder.Background = new LinearGradientBrush(
                Color.FromArgb(95, 24, 28, 40),
                Color.FromArgb(130, 12, 14, 20),
                new Point(0, 0), new Point(0, 1));
            _rootBorder.BorderBrush = new LinearGradientBrush(
                Color.FromArgb(100, 255, 255, 255),
                Color.FromArgb(26, 255, 255, 255),
                new Point(0, 0), new Point(0, 1));
            _rootBorder.BorderThickness = new Thickness(1);

            Grid layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(206) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // === LEFT SIDEBAR ===
            Border sidebar = new Border();
            sidebar.Background = new SolidColorBrush(Color.FromArgb(48, 0, 0, 0));
            sidebar.BorderBrush = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
            sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
            sidebar.Padding = new Thickness(14, 16, 14, 16);

            DockPanel sideDock = new DockPanel();

            // Window Traffic Light + Brand Header (draggable)
            StackPanel brandHeader = new StackPanel { Margin = new Thickness(4, 0, 4, 18), Background = Brushes.Transparent };
            brandHeader.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed) { try { DragMove(); } catch { } }
            };

            StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            Ellipse closeDot = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(255, 95, 86)), Cursor = Cursors.Hand, ToolTip = "Kapat" };
            closeDot.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Hide(); };
            Ellipse minDot = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(255, 189, 46)), Margin = new Thickness(7, 0, 0, 0), Opacity = 0.55 };
            Ellipse maxDot = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(39, 201, 63)), Margin = new Thickness(7, 0, 0, 0), Opacity = 0.55 };
            dots.Children.Add(closeDot);
            dots.Children.Add(minDot);
            dots.Children.Add(maxDot);

            TextBlock brandTitle = new TextBlock
            {
                Text = "GlassDock",
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 16,
                Foreground = Brushes.White
            };
            TextBlock brandSub = new TextBlock
            {
                Text = "Görünüm & Ayarlar",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)),
                Margin = new Thickness(0, 2, 0, 0)
            };
            brandHeader.Children.Add(dots);
            brandHeader.Children.Add(brandTitle);
            brandHeader.Children.Add(brandSub);
            DockPanel.SetDock(brandHeader, Dock.Top);
            sideDock.Children.Add(brandHeader);

            // Nav Items
            StackPanel navStack = new StackPanel();
            navStack.Children.Add(CreateNavItem("themes", "\uE790", "Tema & Duvar Kağıdı", Color.FromRgb(10, 132, 255)));
            navStack.Children.Add(CreateNavItem("dock", "\uE713", "Dock Ayarları", Color.FromRgb(191, 90, 242)));
            navStack.Children.Add(CreateNavItem("desktop", "\uE7F4", "Masaüstü & Araçlar", Color.FromRgb(48, 209, 88)));
            sideDock.Children.Add(navStack);

            sidebar.Child = sideDock;
            Grid.SetColumn(sidebar, 0);

            // === RIGHT CONTENT AREA ===
            Grid rightCol = new Grid();
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Draggable top strip + close button
            Grid topBar = new Grid { Background = Brushes.Transparent, Margin = new Thickness(18, 0, 14, 0) };
            topBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed) { try { DragMove(); } catch { } }
            };
            Border closeBtn = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = "Kapat (Esc)"
            };
            closeBtn.Child = new TextBlock
            {
                Text = "\uE711",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            closeBtn.MouseEnter += delegate { closeBtn.Background = new SolidColorBrush(Color.FromArgb(190, 255, 69, 58)); };
            closeBtn.MouseLeave += delegate { closeBtn.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)); };
            closeBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Hide(); };
            topBar.Children.Add(closeBtn);
            Grid.SetRow(topBar, 0);

            _contentHost = new Grid { Margin = new Thickness(22, 0, 22, 18) };
            Grid.SetRow(_contentHost, 1);

            rightCol.Children.Add(topBar);
            rightCol.Children.Add(_contentHost);
            Grid.SetColumn(rightCol, 1);

            layout.Children.Add(sidebar);
            layout.Children.Add(rightCol);
            _rootBorder.Child = layout;
            Content = _rootBorder;
        }

        private Border CreateNavItem(string key, string glyph, string label, Color accent)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(10);
            b.Padding = new Thickness(10, 9, 10, 9);
            b.Margin = new Thickness(0, 2, 0, 2);
            b.Cursor = Cursors.Hand;

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border iconBg = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(accent),
                Margin = new Thickness(0, 0, 10, 0)
            };
            iconBg.Child = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 11.5,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            TextBlock tb = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 12.5,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(iconBg);
            row.Children.Add(tb);
            b.Child = row;

            b.MouseEnter += delegate
            {
                if (_activeTab != key) b.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            };
            b.MouseLeave += delegate
            {
                if (_activeTab != key) b.Background = Brushes.Transparent;
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                SelectTab(key);
            };

            _navItems[key] = b;
            return b;
        }

        private void SelectTab(string key)
        {
            _activeTab = key;
            foreach (KeyValuePair<string, Border> kv in _navItems)
            {
                bool active = kv.Key == key;
                kv.Value.Background = active ? new SolidColorBrush(Color.FromArgb(52, 10, 132, 255)) : Brushes.Transparent;
                kv.Value.BorderBrush = active ? new SolidColorBrush(Color.FromArgb(95, 100, 180, 255)) : Brushes.Transparent;
                kv.Value.BorderThickness = new Thickness(1);
            }
            RenderActiveTab();
        }

        public void ShowSettings(DockConfig config, string initialTab = "themes")
        {
            _config = config;
            SelectTab(string.IsNullOrEmpty(initialTab) ? "themes" : initialTab);

            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;
            Left = (screenW - Width) / 2.0;
            Top = Math.Max(24, (screenH - Height) / 2.0 - 16);

            WindowState = WindowState.Normal;
            _rootBorder.Opacity = 0;
            _showTransform.Y = 12;
            Show();
            Activate();

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _rootBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            _showTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        }

        private void RenderActiveTab()
        {
            _contentHost.Children.Clear();
            if (_config == null) return;

            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 8, 0)
            };

            StackPanel content = new StackPanel();
            if (_activeTab == "themes") BuildThemesTab(content);
            else if (_activeTab == "dock") BuildDockTab(content);
            else BuildDesktopTab(content);

            sv.Content = content;
            _contentHost.Children.Add(sv);
        }

        private void BuildThemesTab(StackPanel root)
        {
            root.Children.Add(CreateSectionTitle("Dock Teması"));

            Grid themeGrid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            for (int i = 0; i < 4; i++) themeGrid.ColumnDefinitions.Add(new ColumnDefinition());

            string curTheme = string.IsNullOrEmpty(_config.ThemeMode) ? "dark_glass" : _config.ThemeMode;
            AddThemeCard(themeGrid, 0, "dark_glass", "Liquid Glass", "Koyu Cam", Color.FromRgb(28, 34, 48), Color.FromRgb(85, 95, 118), curTheme == "dark_glass");
            AddThemeCard(themeGrid, 1, "light_glass", "Buzlu Cam", "Açık Tema", Color.FromRgb(225, 232, 242), Color.FromRgb(255, 255, 255), curTheme == "light_glass");
            AddThemeCard(themeGrid, 2, "transparent", "Şeffaf", "Kutusuz", Color.FromRgb(18, 22, 32), Color.FromRgb(42, 48, 64), curTheme == "transparent");
            AddThemeCard(themeGrid, 3, "neon_glow", "Aurora Neon", "Parlak Kenar", Color.FromRgb(24, 24, 52), Color.FromRgb(138, 92, 246), curTheme == "neon_glow");
            root.Children.Add(themeGrid);

            // Wallpaper section header + action pills
            Grid wpHeader = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            wpHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wpHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel wpTitles = new StackPanel();
            wpTitles.Children.Add(new TextBlock
            {
                Text = "Duvar Kağıdı Galerisi",
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 15,
                Foreground = Brushes.White
            });
            wpTitles.Children.Add(new TextBlock
            {
                Text = "wallpapers klasöründeki fotoğraflardan seçin veya kendi görsellerinizi ekleyin",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)),
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(wpTitles, 0);

            StackPanel wpBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            wpBtns.Children.Add(CreatePillButton("\uE8B7", "Klasörü Aç", delegate { MacExtras.OpenWallpapersFolder(); }));
            wpBtns.Children.Add(CreatePillButton("\uE72C", "Yenile", delegate { _thumbCache.Clear(); RenderActiveTab(); }));
            wpBtns.Children.Add(CreatePillButton("\uE893", "Sonraki", delegate
            {
                if (OnNextWallpaper != null) OnNextWallpaper();
                RenderActiveTab();
            }, Color.FromRgb(10, 132, 255)));
            Grid.SetColumn(wpBtns, 1);

            wpHeader.Children.Add(wpTitles);
            wpHeader.Children.Add(wpBtns);
            root.Children.Add(wpHeader);

            // Dynamic Wallpaper Switch Row
            Border dynCard = CreateSettingCard();
            dynCard.Margin = new Thickness(0, 0, 0, 12);
            dynCard.Child = CreateToggleRow(
                "Saate Göre Dinamik Duvar Kağıdı",
                "Sabah, Gündüz, Gün Batımı ve Gece fotoğrafları otomatik değişir",
                _config.EnableDynamicWallpaper,
                delegate
                {
                    if (OnToggleDynamicWallpaper != null) OnToggleDynamicWallpaper();
                    RenderActiveTab();
                });
            root.Children.Add(dynCard);

            // Wallpaper Thumbnail Grid
            List<WallpaperEntry> wallpapers = MacExtras.ListWallpapers();
            string activeWp = MacExtras.GetCurrentWallpaperPath();
            WrapPanel wpGrid = new WrapPanel { Margin = new Thickness(-5, 0, -5, 8) };

            if (wallpapers.Count == 0)
            {
                TextBlock empty = new TextBlock
                {
                    Text = "wallpapers klasöründe fotoğraf bulunamadı. 'Klasörü Aç' ile JPG/PNG ekleyebilirsiniz.",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)),
                    Margin = new Thickness(6, 12, 6, 12)
                };
                wpGrid.Children.Add(empty);
            }
            else
            {
                foreach (WallpaperEntry entry in wallpapers)
                {
                    wpGrid.Children.Add(CreateWallpaperTile(entry, string.Equals(entry.FilePath, activeWp, StringComparison.OrdinalIgnoreCase)));
                }
            }
            root.Children.Add(wpGrid);
        }

        private void AddThemeCard(Grid parent, int col, string mode, string title, string sub, Color bg, Color borderCol, bool selected)
        {
            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(10);
            card.Margin = new Thickness(col == 0 ? 0 : 4, 0, col == 3 ? 0 : 4, 0);
            card.Cursor = Cursors.Hand;
            card.Background = selected ? new SolidColorBrush(Color.FromArgb(52, 10, 132, 255)) : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            card.BorderBrush = selected ? new SolidColorBrush(Color.FromRgb(10, 132, 255)) : new SolidColorBrush(Color.FromArgb(35, 255, 255, 255));
            card.BorderThickness = new Thickness(selected ? 1.6 : 1);

            StackPanel sp = new StackPanel();
            Border preview = new Border
            {
                Height = 36,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(bg),
                BorderBrush = new SolidColorBrush(borderCol),
                BorderThickness = new Thickness(mode == "transparent" ? 0.8 : 1.3),
                Margin = new Thickness(0, 0, 0, 8)
            };

            // Mini simulated dock icons inside preview
            StackPanel miniIcons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Color[] cols = new Color[] { Color.FromRgb(10, 132, 255), Color.FromRgb(48, 209, 88), Color.FromRgb(255, 159, 10), Color.FromRgb(191, 90, 242) };
            foreach (Color c in cols)
            {
                miniIcons.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3.5), Background = new SolidColorBrush(c), Margin = new Thickness(2.5, 0, 2.5, 0) });
            }
            preview.Child = miniIcons;

            sp.Children.Add(preview);
            sp.Children.Add(new TextBlock { Text = title, FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = sub, FontFamily = new FontFamily("Segoe UI"), FontSize = 10, Foreground = new SolidColorBrush(Color.FromArgb(155, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center });
            card.Child = sp;

            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (OnSetTheme != null) OnSetTheme(mode);
                RenderActiveTab();
            };

            Grid.SetColumn(card, col);
            parent.Children.Add(card);
        }

        private Border CreateWallpaperTile(WallpaperEntry entry, bool isActive)
        {
            Border tile = new Border();
            tile.Width = 172;
            tile.Height = 116;
            tile.Margin = new Thickness(5);
            tile.CornerRadius = new CornerRadius(12);
            tile.ClipToBounds = true;
            tile.Cursor = Cursors.Hand;
            tile.BorderThickness = new Thickness(isActive ? 2.2 : 1);
            tile.BorderBrush = isActive
                ? new SolidColorBrush(Color.FromRgb(10, 132, 255))
                : new SolidColorBrush(Color.FromArgb(45, 255, 255, 255));
            tile.Background = new SolidColorBrush(Color.FromRgb(22, 25, 35));

            Grid g = new Grid();
            ImageSource thumb = LoadThumbnail(entry.FilePath);
            if (thumb != null)
            {
                Image img = new Image { Source = thumb, Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                g.Children.Add(img);
            }

            // Bottom gradient label
            Border caption = new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Padding = new Thickness(9, 14, 9, 6),
                Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(210, 8, 10, 16), new Point(0, 0), new Point(0, 1))
            };
            TextBlock lbl = new TextBlock
            {
                Text = entry.DisplayName,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 11,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            caption.Child = lbl;
            g.Children.Add(caption);

            if (isActive)
            {
                Border badge = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(6),
                    Padding = new Thickness(7, 2, 7, 2),
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Color.FromArgb(230, 10, 132, 255))
                };
                badge.Child = new TextBlock { Text = "Aktif", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 9.5, Foreground = Brushes.White };
                g.Children.Add(badge);
            }
            else if (entry.IsDynamicSlot)
            {
                Border dynBadge = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(6),
                    Padding = new Thickness(6, 2, 6, 2),
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Color.FromArgb(165, 16, 18, 26))
                };
                dynBadge.Child = new TextBlock { Text = "Dinamik", FontFamily = new FontFamily("Segoe UI"), FontSize = 9, Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)) };
                g.Children.Add(dynBadge);
            }

            tile.Child = g;
            tile.MouseEnter += delegate
            {
                if (!isActive) tile.BorderBrush = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255));
            };
            tile.MouseLeave += delegate
            {
                if (!isActive) tile.BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255));
            };
            tile.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (OnSelectWallpaper != null) OnSelectWallpaper(entry.FilePath);
                RenderActiveTab();
            };
            return tile;
        }

        private ImageSource LoadThumbnail(string path)
        {
            ImageSource cached;
            if (_thumbCache.TryGetValue(path, out cached)) return cached;
            try
            {
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 300;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                _thumbCache[path] = bmp;
                return bmp;
            }
            catch { return null; }
        }

        private void BuildDockTab(StackPanel root)
        {
            root.Children.Add(CreateSectionTitle("İkon Boyutu"));

            Border sizeCard = CreateSettingCard();
            sizeCard.Margin = new Thickness(0, 0, 0, 16);
            Grid sizeGrid = new Grid();
            for (int i = 0; i < 3; i++) sizeGrid.ColumnDefinitions.Add(new ColumnDefinition());

            AddSizePreset(sizeGrid, 0, "Kompakt (36px)", 36, 50, _config.BaseIconSize <= 38);
            AddSizePreset(sizeGrid, 1, "Dengeli (42px)", 42, 58, _config.BaseIconSize > 38 && _config.BaseIconSize <= 45);
            AddSizePreset(sizeGrid, 2, "Büyük (48px)", 48, 66, _config.BaseIconSize > 45);
            sizeCard.Child = sizeGrid;
            root.Children.Add(sizeCard);

            root.Children.Add(CreateSectionTitle("Görünüm & Davranış"));
            Border listCard = CreateSettingCard();
            StackPanel rows = new StackPanel();

            rows.Children.Add(CreateToggleRow("Dalga Büyütme Animasyonu", "Fare ikonların üzerindeyken yumuşak macOS büyütme efekti", _config.MagnificationEnabled, delegate
            {
                _config.MagnificationEnabled = !_config.MagnificationEnabled;
                if (OnConfigChanged != null) OnConfigChanged();
                RenderActiveTab();
            }));
            rows.Children.Add(CreateRowSeparator());

            rows.Children.Add(CreateToggleRow("Dock Üzerinde Saat & Tarih", "Sağ tarafta kompakt saat ve tarih göstergesi", _config.ShowMiniClock, delegate
            {
                _config.ShowMiniClock = !_config.ShowMiniClock;
                if (OnConfigChanged != null) OnConfigChanged();
                RenderActiveTab();
            }));
            rows.Children.Add(CreateRowSeparator());

            rows.Children.Add(CreateToggleRow("Akıllı Pencere Gizleme", "Tam ekran veya alt kenara değen pencerelerde Dock otomatik çekilir", _config.SmartDodgeWindows, delegate
            {
                _config.SmartDodgeWindows = !_config.SmartDodgeWindows;
                if (OnConfigChanged != null) OnConfigChanged();
                RenderActiveTab();
            }));
            rows.Children.Add(CreateRowSeparator());

            rows.Children.Add(CreateToggleRow("Tam Ekranda Gizle (Oyun / Video)", "Oyun ve tam ekran videolarda Dock tamamen gizlenir", _config.HideOnFullscreen, delegate
            {
                _config.HideOnFullscreen = !_config.HideOnFullscreen;
                if (OnConfigChanged != null) OnConfigChanged();
                RenderActiveTab();
            }));
            rows.Children.Add(CreateRowSeparator());

            rows.Children.Add(CreateToggleRow("Her Zaman Otomatik Gizle", "Dock yalnızca fare ekranın en altına gelince görünür", _config.AutoHideDock, delegate
            {
                _config.AutoHideDock = !_config.AutoHideDock;
                if (OnConfigChanged != null) OnConfigChanged();
                RenderActiveTab();
            }));
            rows.Children.Add(CreateRowSeparator());

            rows.Children.Add(CreateToggleRow("Windows Görev Çubuğunu Gizle", "Windows'un standart alt çubuğunu gizleyip tam ekran alan açar", _config.HideWindowsTaskbar, delegate
            {
                if (OnToggleTaskbar != null) OnToggleTaskbar();
                RenderActiveTab();
            }));

            listCard.Child = rows;
            root.Children.Add(listCard);
        }

        private void AddSizePreset(Grid parent, int col, string label, double baseSz, double maxSz, bool selected)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(9);
            b.Padding = new Thickness(10, 9, 10, 9);
            b.Margin = new Thickness(col == 0 ? 0 : 4, 0, col == 2 ? 0 : 4, 0);
            b.Cursor = Cursors.Hand;
            b.Background = selected ? new SolidColorBrush(Color.FromArgb(210, 10, 132, 255)) : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            b.Child = new TextBlock { Text = label, FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (OnSetIconSize != null) OnSetIconSize(baseSz, maxSz);
                RenderActiveTab();
            };
            Grid.SetColumn(b, col);
            parent.Children.Add(b);
        }

        private void BuildDesktopTab(StackPanel root)
        {
            root.Children.Add(CreateSectionTitle("Masaüstü & Ekstra Araçlar"));

            Border card = CreateSettingCard();
            card.Margin = new Thickness(0, 0, 0, 16);
            StackPanel rows = new StackPanel();

            rows.Children.Add(CreateToggleRow("Stage Manager (Sol Pencere Kartları)", "Ekranın sol kenarında açık uygulamalar için hızlı cam kartlar", _config.ShowStageManager, delegate
            {
                if (OnToggleStageManager != null) OnToggleStageManager();
                RenderActiveTab();
            }));
            rows.Children.Add(CreateRowSeparator());

            rows.Children.Add(CreateToggleRow("5 Dk Boşta StandBy OLED Saat", "Bilgisayar 5 dakika boşta kalınca büyük masa saati açılır", _config.StandByIdleMinutes > 0, delegate
            {
                _config.StandByIdleMinutes = _config.StandByIdleMinutes > 0 ? 0 : 5;
                if (OnConfigChanged != null) OnConfigChanged();
                RenderActiveTab();
            }));
            rows.Children.Add(CreateRowSeparator());

            rows.Children.Add(CreateToggleRow("macOS İmleç Stili", "Siyah-beyaz macOS ok, el ve metin imleç paketi", _config.EnableMacCursors, delegate
            {
                if (OnToggleMacCursors != null) OnToggleMacCursors();
                RenderActiveTab();
            }));
            rows.Children.Add(CreateRowSeparator());

            rows.Children.Add(CreateToggleRow("Windows Başlangıcında Çalıştır", "Bilgisayar açıldığında GlassDock otomatik başlar", AppCatalog.IsStartupEnabled(), delegate
            {
                if (OnToggleStartup != null) OnToggleStartup();
                RenderActiveTab();
            }));

            card.Child = rows;
            root.Children.Add(card);

            // Quick Actions
            root.Children.Add(CreateSectionTitle("Hızlı Eylemler & Kısayollar"));
            StackPanel quickRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            quickRow.Children.Add(CreatePillButton("\uE7F4", MacExtras.AreDesktopIconsVisible() ? "Masaüstü İkonlarını Gizle" : "Masaüstü İkonlarını Göster", delegate
            {
                if (OnToggleDesktopIcons != null) OnToggleDesktopIcons();
                RenderActiveTab();
            }));
            quickRow.Children.Add(CreatePillButton("\uE823", "StandBy Saat Ekranını Aç", delegate
            {
                Hide();
                if (OnOpenStandBy != null) OnOpenStandBy();
            }));
            root.Children.Add(quickRow);

            Border shortcutCard = CreateSettingCard();
            StackPanel scRows = new StackPanel();
            scRows.Children.Add(CreateShortcutRow("Alt + Space", "Spotlight / Başlat Uygulama Arayıcı"));
            scRows.Children.Add(CreateRowSeparator());
            scRows.Children.Add(CreateShortcutRow("Alt + H", "Masaüstü İkonlarını Gizle / Göster"));
            scRows.Children.Add(CreateRowSeparator());
            scRows.Children.Add(CreateShortcutRow("Alt + S", "StandBy Tam Ekran Saat"));
            shortcutCard.Child = scRows;
            root.Children.Add(shortcutCard);
        }

        private TextBlock CreateSectionTitle(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 15,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 10)
            };
        }

        private Border CreateSettingCard()
        {
            return new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 10, 14, 10)
            };
        }

        private Border CreateRowSeparator()
        {
            return new Border
            {
                Height = 1,
                Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)),
                Margin = new Thickness(0, 8, 0, 8)
            };
        }

        private Grid CreateToggleRow(string title, string subtitle, bool isOn, Action onToggle)
        {
            Grid g = new Grid { Cursor = Cursors.Hand, Background = Brushes.Transparent };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel txts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            txts.Children.Add(new TextBlock { Text = title, FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 12.5, Foreground = Brushes.White });
            txts.Children.Add(new TextBlock { Text = subtitle, FontFamily = new FontFamily("Segoe UI"), FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromArgb(148, 255, 255, 255)), Margin = new Thickness(0, 1, 0, 0) });
            Grid.SetColumn(txts, 0);

            Border sw = new Border
            {
                Width = 42,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Background = isOn ? new SolidColorBrush(Color.FromRgb(48, 209, 88)) : new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)),
                Padding = new Thickness(3),
                VerticalAlignment = VerticalAlignment.Center
            };
            Ellipse knob = new Ellipse
            {
                Width = 18,
                Height = 18,
                Fill = Brushes.White,
                HorizontalAlignment = isOn ? HorizontalAlignment.Right : HorizontalAlignment.Left
            };
            sw.Child = knob;
            Grid.SetColumn(sw, 1);

            g.Children.Add(txts);
            g.Children.Add(sw);
            g.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                onToggle();
            };
            return g;
        }

        private Grid CreateShortcutRow(string keyCombo, string desc)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock d = new TextBlock { Text = desc, FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center };
            Border pill = new Border { CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)), Padding = new Thickness(8, 3, 8, 3) };
            pill.Child = new TextBlock { Text = keyCombo, FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11, Foreground = Brushes.White };
            Grid.SetColumn(d, 0);
            Grid.SetColumn(pill, 1);
            g.Children.Add(d);
            g.Children.Add(pill);
            return g;
        }

        private Border CreatePillButton(string glyph, string text, Action onClick, Color? accent = null)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(9);
            b.Padding = new Thickness(10, 6, 10, 6);
            b.Margin = new Thickness(0, 0, 7, 0);
            b.Cursor = Cursors.Hand;
            b.Background = accent.HasValue
                ? new SolidColorBrush(Color.FromArgb(205, accent.Value.R, accent.Value.G, accent.Value.B))
                : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            b.BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            b.BorderThickness = new Thickness(1);

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11.5, Foreground = Brushes.White, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = text, FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            b.Child = sp;

            b.MouseEnter += delegate
            {
                b.Opacity = 0.88;
            };
            b.MouseLeave += delegate
            {
                b.Opacity = 1.0;
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                onClick();
            };
            return b;
        }
    }
}
