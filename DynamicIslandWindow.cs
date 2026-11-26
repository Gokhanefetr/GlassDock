using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace GlassDock
{
    public class DynamicIslandWindow : Window
    {
        private Border _pill;
        private Grid _compactIdleView;
        private Grid _compactMusicView;
        private Grid _volumeToastView;
        private Grid _systemToastView;
        private Grid _expandedView;

        // System toast widgets (USB, Charger, Battery, Toggles)
        private Border _sysToastBadge;
        private TextBlock _sysToastIcon;
        private TextBlock _sysToastTitle;
        private TextBlock _sysToastSub;
        private HashSet<string> _knownDrives;
        private System.Windows.Forms.PowerLineStatus _lastPowerLine;
        private bool _powerInit;
        private bool _lowBatWarned;

        // Compact idle widgets
        private TextBlock _compactTime;
        private TextBlock _compactSub;

        // Compact live music widgets
        private Border _miniArtBorder;
        private Image _miniArtImage;
        private TextBlock _miniTrackTitle;
        private Border[] _eqBars;
        private Random _rng;

        // Volume toast widgets
        private TextBlock _toastIcon;
        private Border _toastFill;
        private TextBlock _toastPct;

        // Expanded widgets
        private Image _expArtImage;
        private TextBlock _expArtFallback;
        private TextBlock _expTrackTitle;
        private TextBlock _expTrackArtist;
        private TextBlock _expClockMeta;
        private TextBlock _expPlayIcon;
        private TextBlock _expMuteIcon;
        private Border _expVolTrack;
        private Border _expVolFill;
        private bool _draggingVol;

        private DispatcherTimer _pollTimer;
        private DispatcherTimer _eqTimer;
        private DispatcherTimer _collapseTimer;
        private DispatcherTimer _toastTimer;

        private int _lastVol;
        private bool _lastMute;
        private bool _volInitialized;
        private string _mode; // "compact", "music", "volume", "expanded"
        private bool _isHiddenFullscreen;
        private int _tickCount;

        public Action OnOpenSpotlight;
        public Action OnOpenControlCenter;
        public Action OnToggleIslandOff;

        public DynamicIslandWindow()
        {
            Title = "GlassDock Dynamic Island";
            Width = 380;
            Height = 152;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            _mode = "compact";
            _volInitialized = false;
            _powerInit = false;
            _lowBatWarned = false;
            _knownDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _rng = new Random();

            BuildUI();

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle | NativeMethods.WS_EX_TOOLWINDOW);
            };

            Loaded += OnLoaded;
            Closing += OnClosing;
        }

        private void BuildUI()
        {
            Grid root = new Grid();
            root.Background = null;

            _pill = new Border();
            _pill.Width = 132;
            _pill.Height = 28;
            _pill.CornerRadius = new CornerRadius(14);
            _pill.HorizontalAlignment = HorizontalAlignment.Center;
            _pill.VerticalAlignment = VerticalAlignment.Top;
            _pill.Margin = new Thickness(0, 10, 0, 0);
            _pill.Background = new LinearGradientBrush(
                Color.FromArgb(245, 14, 15, 20),
                Color.FromArgb(250, 6, 7, 10),
                new Point(0, 0), new Point(0, 1));
            _pill.BorderBrush = new LinearGradientBrush(
                Color.FromArgb(75, 255, 255, 255),
                Color.FromArgb(22, 255, 255, 255),
                new Point(0, 0), new Point(0, 1));
            _pill.BorderThickness = new Thickness(1);
            _pill.ClipToBounds = true;
            _pill.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 4,
                Opacity = 0.65
            };

            Grid inner = new Grid();

            // === 1. COMPACT IDLE VIEW (Clock + Volume %) ===
            _compactIdleView = new Grid { Margin = new Thickness(11, 0, 11, 0) };
            _compactIdleView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _compactIdleView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _compactIdleView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Ellipse dot = new Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(Color.FromRgb(48, 209, 88)), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(dot, 0);

            _compactTime = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_compactTime, 1);

            _compactSub = new TextBlock { Text = "%50", FontFamily = new FontFamily("Segoe UI"), FontSize = 10, Foreground = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_compactSub, 2);

            _compactIdleView.Children.Add(dot);
            _compactIdleView.Children.Add(_compactTime);
            _compactIdleView.Children.Add(_compactSub);

            // === 2. COMPACT LIVE MUSIC VIEW (Album Art + Track Title + Animated Equalizer Bars!) ===
            _compactMusicView = new Grid { Margin = new Thickness(8, 0, 10, 0), Visibility = Visibility.Collapsed };
            _compactMusicView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _compactMusicView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _compactMusicView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _miniArtBorder = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(5), ClipToBounds = true, Background = new SolidColorBrush(Color.FromRgb(94, 92, 230)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            _miniArtImage = new Image { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(_miniArtImage, BitmapScalingMode.HighQuality);
            _miniArtBorder.Child = _miniArtImage;
            Grid.SetColumn(_miniArtBorder, 0);

            _miniTrackTitle = new TextBlock
            {
                Text = "Müzik Çalıyor",
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 11,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(_miniTrackTitle, 1);

            // 4 Animated Apple Equalizer Bars
            StackPanel eqPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Height = 14 };
            Color[] eqColors = new Color[]
            {
                Color.FromRgb(100, 210, 255),
                Color.FromRgb(48, 209, 88),
                Color.FromRgb(191, 90, 242),
                Color.FromRgb(255, 55, 95)
            };
            _eqBars = new Border[4];
            for (int i = 0; i < 4; i++)
            {
                Border bar = new Border();
                bar.Width = 2.5;
                bar.Height = 6 + (i % 2) * 5;
                bar.CornerRadius = new CornerRadius(1.2);
                bar.Margin = new Thickness(1, 0, 1, 0);
                bar.VerticalAlignment = VerticalAlignment.Bottom;
                bar.Background = new SolidColorBrush(eqColors[i]);
                _eqBars[i] = bar;
                eqPanel.Children.Add(bar);
            }
            Grid.SetColumn(eqPanel, 2);

            _compactMusicView.Children.Add(_miniArtBorder);
            _compactMusicView.Children.Add(_miniTrackTitle);
            _compactMusicView.Children.Add(eqPanel);

            // === 3. LIVE VOLUME TOAST VIEW ===
            _volumeToastView = new Grid { Margin = new Thickness(14, 0, 14, 0), Visibility = Visibility.Collapsed };
            _volumeToastView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _volumeToastView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _volumeToastView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _toastIcon = new TextBlock { Text = "\uE767", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            Grid.SetColumn(_toastIcon, 0);

            Border toastTrack = new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
            _toastFill = new Border { Height = 7, CornerRadius = new CornerRadius(3.5), HorizontalAlignment = HorizontalAlignment.Left, Width = 60, Background = new LinearGradientBrush(Color.FromRgb(100, 210, 255), Color.FromRgb(10, 132, 255), new Point(0, 0), new Point(1, 0)) };
            toastTrack.Child = _toastFill;
            Grid.SetColumn(toastTrack, 1);

            _toastPct = new TextBlock { Text = "%50", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            Grid.SetColumn(_toastPct, 2);

            _volumeToastView.Children.Add(_toastIcon);
            _volumeToastView.Children.Add(toastTrack);
            _volumeToastView.Children.Add(_toastPct);

            // === 3B. SYSTEM NOTIFICATION TOAST VIEW (USB / Charger / Battery / Alerts) ===
            _systemToastView = new Grid { Margin = new Thickness(12, 0, 14, 0), Visibility = Visibility.Collapsed };
            _systemToastView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _systemToastView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _sysToastBadge = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = new SolidColorBrush(Color.FromRgb(48, 209, 88)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            _sysToastIcon = new TextBlock { Text = "\uE88E", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _sysToastBadge.Child = _sysToastIcon;
            Grid.SetColumn(_sysToastBadge, 0);

            StackPanel sysTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _sysToastTitle = new TextBlock { Text = "Bildirim", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 12, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
            _sysToastSub = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe UI"), FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis };
            sysTexts.Children.Add(_sysToastTitle);
            sysTexts.Children.Add(_sysToastSub);
            Grid.SetColumn(sysTexts, 1);

            _systemToastView.Children.Add(_sysToastBadge);
            _systemToastView.Children.Add(sysTexts);

            // === 4. EXPANDED INTERACTIVE MUSIC + CONTROL ISLAND ===
            _expandedView = new Grid { Margin = new Thickness(14, 12, 14, 12), Visibility = Visibility.Collapsed };
            _expandedView.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _expandedView.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top section: Album Art + Track Title/Artist + Quick Buttons
            Grid topSec = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            topSec.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topSec.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topSec.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border artCard = new Border();
            artCard.Width = 52;
            artCard.Height = 52;
            artCard.CornerRadius = new CornerRadius(12);
            artCard.ClipToBounds = true;
            artCard.Margin = new Thickness(0, 0, 11, 0);
            artCard.Background = new LinearGradientBrush(
                Color.FromRgb(94, 92, 230),
                Color.FromRgb(191, 90, 242),
                new Point(0, 0), new Point(1, 1));

            Grid artGrid = new Grid();
            _expArtFallback = new TextBlock { Text = "\uE8D6", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 22, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _expArtImage = new Image { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(_expArtImage, BitmapScalingMode.HighQuality);
            artGrid.Children.Add(_expArtFallback);
            artGrid.Children.Add(_expArtImage);
            artCard.Child = artGrid;
            Grid.SetColumn(artCard, 0);

            StackPanel trackInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            _expTrackTitle = new TextBlock { Text = "Müzik Açık Değil", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 12.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
            _expTrackArtist = new TextBlock { Text = "Spotify / YouTube hazır", FontFamily = new FontFamily("Segoe UI"), FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(175, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 2) };
            _expClockMeta = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 10, Foreground = new SolidColorBrush(Color.FromArgb(135, 255, 255, 255)) };
            trackInfo.Children.Add(_expTrackTitle);
            trackInfo.Children.Add(_expTrackArtist);
            trackInfo.Children.Add(_expClockMeta);
            Grid.SetColumn(trackInfo, 1);

            StackPanel topBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            topBtns.Children.Add(CreateIslandBtn("\uE721", "Spotlight Ara (Alt+Space)", delegate { if (OnOpenSpotlight != null) OnOpenSpotlight(); }));
            topBtns.Children.Add(CreateIslandBtn("\uE9E9", "Kontrol Merkezi", delegate { if (OnOpenControlCenter != null) OnOpenControlCenter(); }));
            Grid.SetColumn(topBtns, 2);

            topSec.Children.Add(artCard);
            topSec.Children.Add(trackInfo);
            topSec.Children.Add(topBtns);
            Grid.SetRow(topSec, 0);

            // Bottom section: Media Controls + Volume Slider
            Grid botSec = new Grid();
            botSec.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            botSec.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel media = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            media.Children.Add(CreateIslandBtn("\uE892", "Önceki Parça", delegate { SystemControls.MediaPrev(); }));

            Border playBtn = new Border();
            playBtn.Width = 32; playBtn.Height = 32; playBtn.CornerRadius = new CornerRadius(16);
            playBtn.Background = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255));
            playBtn.Margin = new Thickness(3, 0, 3, 0);
            playBtn.Cursor = Cursors.Hand;
            playBtn.ToolTip = "Oynat / Duraklat";
            _expPlayIcon = new TextBlock { Text = "\uE768", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            playBtn.Child = _expPlayIcon;
            playBtn.MouseEnter += delegate { playBtn.Background = new SolidColorBrush(Color.FromArgb(95, 255, 255, 255)); };
            playBtn.MouseLeave += delegate { playBtn.Background = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)); };
            playBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; SystemControls.MediaPlayPause(); };
            media.Children.Add(playBtn);

            media.Children.Add(CreateIslandBtn("\uE893", "Sonraki Parça", delegate { SystemControls.MediaNext(); }));
            Grid.SetColumn(media, 0);

            Grid volBox = new Grid { VerticalAlignment = VerticalAlignment.Center };
            volBox.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            volBox.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border muteBtn = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 7, 0) };
            _expMuteIcon = new TextBlock { Text = "\uE767", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            muteBtn.Child = _expMuteIcon;
            muteBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                SystemControls.SetMasterMute(!SystemControls.GetMasterMute());
                SyncVolumeBars();
            };
            Grid.SetColumn(muteBtn, 0);

            _expVolTrack = new Border { Height = 14, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)), ClipToBounds = true, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            _expVolFill = new Border { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(7), Width = 60, Background = Brushes.White };
            _expVolTrack.Child = _expVolFill;
            _expVolTrack.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                _draggingVol = true;
                _expVolTrack.CaptureMouse();
                ApplyExpVolume(e.GetPosition(_expVolTrack).X);
            };
            _expVolTrack.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (_draggingVol) ApplyExpVolume(e.GetPosition(_expVolTrack).X);
            };
            _expVolTrack.MouseLeftButtonUp += delegate
            {
                _draggingVol = false;
                _expVolTrack.ReleaseMouseCapture();
            };
            Grid.SetColumn(_expVolTrack, 1);

            volBox.Children.Add(muteBtn);
            volBox.Children.Add(_expVolTrack);
            Grid.SetColumn(volBox, 1);

            botSec.Children.Add(media);
            botSec.Children.Add(volBox);
            Grid.SetRow(botSec, 1);

            _expandedView.Children.Add(topSec);
            _expandedView.Children.Add(botSec);

            inner.Children.Add(_compactIdleView);
            inner.Children.Add(_compactMusicView);
            inner.Children.Add(_volumeToastView);
            inner.Children.Add(_systemToastView);
            inner.Children.Add(_expandedView);
            _pill.Child = inner;

            _pill.MouseEnter += delegate
            {
                _collapseTimer.Stop();
                _toastTimer.Stop();
                SetMode("expanded");
            };
            _pill.MouseLeave += delegate
            {
                if (!_draggingVol)
                {
                    _collapseTimer.Stop();
                    _collapseTimer.Start();
                }
            };

            ContextMenu cm = new ContextMenu();
            MenuItem miSpot = new MenuItem { Header = "Spotlight / Başlat Aç" };
            miSpot.Click += delegate { if (OnOpenSpotlight != null) OnOpenSpotlight(); };
            MenuItem miCtrl = new MenuItem { Header = "Kontrol Merkezini Aç" };
            miCtrl.Click += delegate { if (OnOpenControlCenter != null) OnOpenControlCenter(); };
            MenuItem miHide = new MenuItem { Header = "Dynamic Island'ı Kapat" };
            miHide.Click += delegate { if (OnToggleIslandOff != null) OnToggleIslandOff(); };
            cm.Items.Add(miSpot);
            cm.Items.Add(miCtrl);
            cm.Items.Add(new Separator());
            cm.Items.Add(miHide);
            _pill.ContextMenu = cm;

            root.Children.Add(_pill);
            Content = root;
        }

        private Border CreateIslandBtn(string glyph, string tip, Action onClick)
        {
            Border b = new Border();
            b.Width = 26; b.Height = 26; b.CornerRadius = new CornerRadius(13);
            b.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            b.Margin = new Thickness(2.5, 0, 2.5, 0);
            b.Cursor = Cursors.Hand;
            b.ToolTip = tip;
            b.Child = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            b.MouseEnter += delegate { b.Background = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)); };
            b.MouseLeave += delegate { b.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; onClick(); };
            return b;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            RepositionTopCenter();

            _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
            _collapseTimer.Tick += delegate
            {
                _collapseTimer.Stop();
                if (!_pill.IsMouseOver && !_draggingVol)
                {
                    ReturnToIdleMode();
                }
            };

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2400) };
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                if ((_mode == "volume" || _mode == "toast") && !_pill.IsMouseOver)
                {
                    ReturnToIdleMode();
                }
            };

            InitDeviceWatchers();

            _eqTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
            _eqTimer.Tick += delegate
            {
                if (_mode == "music" && SystemControls.LatestMedia != null && SystemControls.LatestMedia.IsPlaying)
                {
                    for (int i = 0; i < _eqBars.Length; i++)
                    {
                        _eqBars[i].Height = _rng.Next(4, 15);
                    }
                }
            };
            _eqTimer.Start();

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            _pollTimer.Tick += OnPollTick;
            _pollTimer.Start();

            RefreshMediaAndClock();
            SyncVolumeBars();
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_pollTimer != null) _pollTimer.Stop();
            if (_eqTimer != null) _eqTimer.Stop();
            if (_collapseTimer != null) _collapseTimer.Stop();
            if (_toastTimer != null) _toastTimer.Stop();
        }

        public void RepositionTopCenter()
        {
            double screenW = SystemParameters.PrimaryScreenWidth;
            Left = (screenW - Width) / 2.0;
            Top = 0;
        }

        public void SetFullscreenHidden(bool hidden)
        {
            if (_isHiddenFullscreen == hidden) return;
            _isHiddenFullscreen = hidden;
            IsHitTestVisible = !hidden;
            DoubleAnimation fade = new DoubleAnimation(hidden ? 0.0 : 1.0, TimeSpan.FromMilliseconds(180));
            BeginAnimation(OpacityProperty, fade);
        }

        private void ReturnToIdleMode()
        {
            bool playing = SystemControls.LatestMedia != null && SystemControls.LatestMedia.HasSession && SystemControls.LatestMedia.IsPlaying;
            SetMode(playing ? "music" : "compact");
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            _tickCount++;

            // Volume change detection
            int vol = SystemControls.GetMasterVolumePercent();
            bool mute = SystemControls.GetMasterMute();

            if (!_volInitialized)
            {
                _lastVol = vol;
                _lastMute = mute;
                _volInitialized = true;
                _compactSub.Text = mute ? "Sessiz" : string.Format("%{0}", vol);
            }
            else if (vol != _lastVol || mute != _lastMute)
            {
                _lastVol = vol;
                _lastMute = mute;
                SyncVolumeBars();
                if (_mode != "expanded")
                {
                    SetMode("volume");
                    _toastTimer.Stop();
                    _toastTimer.Start();
                }
            }

            // Poll live media & clock every ~0.9s
            if (_tickCount % 5 == 0)
            {
                RefreshMediaAndClock();
                CheckUsbAndPowerEvents();
            }
        }

        private void InitDeviceWatchers()
        {
            try
            {
                _knownDrives.Clear();
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (d.IsReady) _knownDrives.Add(d.Name);
                }
            }
            catch { }
            try
            {
                _lastPowerLine = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus;
                _powerInit = true;
            }
            catch { }
        }

        private void CheckUsbAndPowerEvents()
        {
            // 1. Check USB / Removable / External Drive plug & unplug
            try
            {
                HashSet<string> cur = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (d.IsReady)
                    {
                        cur.Add(d.Name);
                        if (!_knownDrives.Contains(d.Name))
                        {
                            string lbl = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Harici Sürücü" : d.VolumeLabel;
                            ShowSystemToast("\uE88E", "USB / Disk Bağlandı", string.Format("{0} ({1})", d.Name, lbl), Color.FromRgb(48, 209, 88));
                        }
                    }
                }
                foreach (string old in _knownDrives)
                {
                    if (!cur.Contains(old))
                    {
                        ShowSystemToast("\uE88E", "USB / Disk Çıkarıldı", old + " bağlantısı kesildi", Color.FromRgb(255, 159, 10));
                    }
                }
                _knownDrives = cur;
            }
            catch { }

            // 2. Check Charger & Battery Status
            try
            {
                System.Windows.Forms.PowerStatus ps = System.Windows.Forms.SystemInformation.PowerStatus;
                if (ps.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)
                {
                    int pct = (int)Math.Round(ps.BatteryLifePercent * 100);
                    if (_powerInit && ps.PowerLineStatus != _lastPowerLine)
                    {
                        _lastPowerLine = ps.PowerLineStatus;
                        if (ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online)
                        {
                            _lowBatWarned = false;
                            ShowSystemToast("\uEBAB", "Şarj Oluyor", string.Format("Pil seviyesi %{0}", pct), Color.FromRgb(48, 209, 88));
                        }
                        else
                        {
                            ShowSystemToast("\uE83F", "Pil Moduna Geçildi", string.Format("Kalan pil %{0}", pct), Color.FromRgb(10, 132, 255));
                        }
                    }
                    else if (ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline && pct <= 20 && !_lowBatWarned)
                    {
                        _lowBatWarned = true;
                        ShowSystemToast("\uE851", "Pil Düşük!", string.Format("Kalan pil %{0} — şarja takın", pct), Color.FromRgb(255, 69, 58));
                    }
                }
            }
            catch { }
        }

        public void ShowSystemToast(string glyph, string title, string subtitle, Color accent)
        {
            _sysToastIcon.Text = glyph;
            _sysToastTitle.Text = title;
            _sysToastSub.Text = subtitle ?? "";
            _sysToastBadge.Background = new SolidColorBrush(accent);
            if (_mode != "expanded")
            {
                SetMode("toast");
                _toastTimer.Stop();
                _toastTimer.Interval = TimeSpan.FromMilliseconds(2800);
                _toastTimer.Start();
            }
        }

        private void RefreshMediaAndClock()
        {
            DateTime now = DateTime.Now;
            _compactTime.Text = now.ToString("HH:mm");

            LiveMediaInfo m = SystemControls.PollLiveMedia();
            if (m != null && m.HasSession && !string.IsNullOrWhiteSpace(m.Title))
            {
                _miniTrackTitle.Text = m.Title;
                _expTrackTitle.Text = m.Title;
                _expTrackArtist.Text = string.IsNullOrWhiteSpace(m.Artist) ? (m.IsPlaying ? "Çalıyor" : "Duraklatıldı") : m.Artist;
                _expPlayIcon.Text = m.IsPlaying ? "\uE769" : "\uE768"; // Pause vs Play glyph

                if (m.ThumbnailImage != null)
                {
                    _miniArtImage.Source = m.ThumbnailImage;
                    _expArtImage.Source = m.ThumbnailImage;
                    _expArtFallback.Visibility = Visibility.Collapsed;
                }
                else
                {
                    _miniArtImage.Source = null;
                    _expArtImage.Source = null;
                    _expArtFallback.Visibility = Visibility.Visible;
                }

                // Auto-switch between compact idle pill & live music pill when not hovered or showing volume toast
                if (_mode == "compact" && m.IsPlaying)
                {
                    SetMode("music");
                }
                else if (_mode == "music" && !m.IsPlaying)
                {
                    SetMode("compact");
                }
            }
            else
            {
                _expTrackTitle.Text = "Müzik Açık Değil";
                _expTrackArtist.Text = "Spotify / YouTube hazır";
                _expPlayIcon.Text = "\uE768";
                _miniArtImage.Source = null;
                _expArtImage.Source = null;
                _expArtFallback.Visibility = Visibility.Visible;
                if (_mode == "music") SetMode("compact");
            }

            if (_mode == "expanded")
            {
                int cpu = SystemControls.GetCpuPercent();
                int ram = SystemControls.GetRamPercent();
                _expClockMeta.Text = string.Format("{0}  •  CPU %{1}  •  RAM %{2}", now.ToString("HH:mm, dd MMM"), cpu, ram);
            }
        }

        private void ApplyExpVolume(double x)
        {
            double w = _expVolTrack.ActualWidth;
            if (w <= 0) return;
            int pct = (int)Math.Round(Math.Max(0, Math.Min(100, (x / w) * 100.0)));
            SystemControls.SetMasterMute(false);
            SystemControls.SetMasterVolumePercent(pct);
            _lastVol = pct;
            _lastMute = false;
            SyncVolumeBars();
        }

        private void SyncVolumeBars()
        {
            int vol = SystemControls.GetMasterVolumePercent();
            bool mute = SystemControls.GetMasterMute();
            string glyph = (mute || vol == 0) ? "\uE74F" : "\uE767";

            _compactSub.Text = mute ? "Sessiz" : string.Format("%{0}", vol);
            _toastIcon.Text = glyph;
            _toastPct.Text = mute ? "Sessiz" : string.Format("%{0}", vol);
            _toastFill.Width = mute ? 0 : Math.Max(6, (vol / 100.0) * 136.0);

            _expMuteIcon.Text = glyph;
            double ew = _expVolTrack.ActualWidth > 0 ? _expVolTrack.ActualWidth : 120.0;
            _expVolFill.Width = mute ? 0 : Math.Max(8, (vol / 100.0) * ew);
        }

        private void SetMode(string newMode)
        {
            if (_mode == newMode) return;
            _mode = newMode;

            double targetW = 132;
            double targetH = 28;
            double targetR = 14;

            _compactIdleView.Visibility = Visibility.Collapsed;
            _compactMusicView.Visibility = Visibility.Collapsed;
            _volumeToastView.Visibility = Visibility.Collapsed;
            _systemToastView.Visibility = Visibility.Collapsed;
            _expandedView.Visibility = Visibility.Collapsed;

            if (newMode == "music")
            {
                targetW = 248;
                targetH = 30;
                targetR = 15;
                _compactMusicView.Visibility = Visibility.Visible;
            }
            else if (newMode == "volume")
            {
                targetW = 242;
                targetH = 38;
                targetR = 19;
                _volumeToastView.Visibility = Visibility.Visible;
                SyncVolumeBars();
            }
            else if (newMode == "toast")
            {
                targetW = 286;
                targetH = 48;
                targetR = 24;
                _systemToastView.Visibility = Visibility.Visible;
            }
            else if (newMode == "expanded")
            {
                targetW = 352;
                targetH = 122;
                targetR = 26;
                _expandedView.Visibility = Visibility.Visible;
                RefreshMediaAndClock();
                SyncVolumeBars();
            }
            else
            {
                _compactIdleView.Visibility = Visibility.Visible;
            }

            _pill.CornerRadius = new CornerRadius(targetR);

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            TimeSpan dur = TimeSpan.FromMilliseconds(220);

            _pill.BeginAnimation(WidthProperty, new DoubleAnimation(targetW, dur) { EasingFunction = ease });
            _pill.BeginAnimation(HeightProperty, new DoubleAnimation(targetH, dur) { EasingFunction = ease });
        }
    }
}
