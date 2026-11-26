using System;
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
    public class ControlCenterWindow : Window
    {
        private TextBlock _timeText;
        private TextBlock _mediaTitleText;
        private TextBlock _mediaSubText;
        private TextBlock _muteIcon;
        private TextBlock _volLabel;
        private Border _volTrack;
        private Border _volFill;
        private bool _draggingVol;
        private TextBlock _cpuText;
        private Border _cpuFill;
        private TextBlock _ramText;
        private Border _ramFill;
        private DispatcherTimer _timer;

        public Action OnOpenStandBy;
        public Action OnToggleDesktopIcons;

        public ControlCenterWindow()
        {
            Title = "GlassDock Kontrol Merkezi";
            Width = 324;
            Height = 408;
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

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle | NativeMethods.WS_EX_TOOLWINDOW);
                NativeMethods.EnableAcrylicGlass(hwnd, 0xCC1E1713, NativeMethods.DWMWCP_ROUND);
            };

            Deactivated += delegate { if (IsVisible) Hide(); };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Hide(); };

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += delegate { if (IsVisible) RefreshTelemetry(); };
            _timer.Start();
        }

        private void BuildUI()
        {
            Border root = new Border();
            root.Background = new LinearGradientBrush(
                Color.FromArgb(62, 28, 32, 46),
                Color.FromArgb(95, 12, 14, 22),
                new Point(0, 0), new Point(0, 1));
            root.BorderBrush = new LinearGradientBrush(
                Color.FromArgb(95, 255, 255, 255),
                Color.FromArgb(26, 255, 255, 255),
                new Point(0, 0), new Point(0, 1));
            root.BorderThickness = new Thickness(1);
            root.Padding = new Thickness(14);

            StackPanel main = new StackPanel();

            // Header
            Grid hdr = new Grid { Margin = new Thickness(2, 0, 2, 10) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock title = new TextBlock();
            title.Text = "Kontrol Merkezi";
            title.FontFamily = new FontFamily("Segoe UI Semibold");
            title.FontSize = 13.5;
            title.Foreground = Brushes.White;
            Grid.SetColumn(title, 0);

            _timeText = new TextBlock();
            _timeText.FontFamily = new FontFamily("Segoe UI");
            _timeText.FontSize = 12;
            _timeText.Foreground = new SolidColorBrush(Color.FromArgb(175, 255, 255, 255));
            Grid.SetColumn(_timeText, 1);

            hdr.Children.Add(title);
            hdr.Children.Add(_timeText);
            main.Children.Add(hdr);

            // Row 1: 2x2 Bento Quick Tiles
            Grid tiles = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            tiles.ColumnDefinitions.Add(new ColumnDefinition());
            tiles.ColumnDefinitions.Add(new ColumnDefinition());
            tiles.RowDefinitions.Add(new RowDefinition());
            tiles.RowDefinitions.Add(new RowDefinition());

            Border tWifi = CreateQuickTile("\uE701", "Wi-Fi", "Ağlar", Color.FromRgb(10, 132, 255), delegate { Hide(); AppCatalog.LaunchItem("ms-availablenetworks:", null); });
            Grid.SetRow(tWifi, 0); Grid.SetColumn(tWifi, 0); tWifi.Margin = new Thickness(0, 0, 5, 5);

            Border tBt = CreateQuickTile("\uE702", "Bluetooth", "Cihazlar", Color.FromRgb(94, 92, 230), delegate { Hide(); AppCatalog.LaunchItem("ms-settings:bluetooth", null); });
            Grid.SetRow(tBt, 0); Grid.SetColumn(tBt, 1); tBt.Margin = new Thickness(5, 0, 0, 5);

            Border tNight = CreateQuickTile("\uE708", "Gece Işığı", "Ekran", Color.FromRgb(255, 159, 10), delegate { Hide(); AppCatalog.LaunchItem("ms-settings:nightlight", null); });
            Grid.SetRow(tNight, 1); Grid.SetColumn(tNight, 0); tNight.Margin = new Thickness(0, 5, 5, 0);

            Border tSnip = CreateQuickTile("\uE722", "Ekran Alıntısı", "Yakala", Color.FromRgb(191, 90, 242), delegate { Hide(); AppCatalog.LaunchItem("ms-screenclip:", null); });
            Grid.SetRow(tSnip, 1); Grid.SetColumn(tSnip, 1); tSnip.Margin = new Thickness(5, 5, 0, 0);

            tiles.Children.Add(tWifi);
            tiles.Children.Add(tBt);
            tiles.Children.Add(tNight);
            tiles.Children.Add(tSnip);
            main.Children.Add(tiles);

            // Row 2: Media Controls Bento Card
            Border mediaCard = CreateBentoCard();
            mediaCard.Margin = new Thickness(0, 0, 0, 10);
            Grid mediaGrid = new Grid();
            mediaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mediaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel mediaInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            _mediaTitleText = new TextBlock { Text = "Medya Kontrolü", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 12, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
            _mediaSubText = new TextBlock { Text = "Spotify / YouTube / Sistem", FontFamily = new FontFamily("Segoe UI"), FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromArgb(155, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis };
            mediaInfo.Children.Add(_mediaTitleText);
            mediaInfo.Children.Add(_mediaSubText);
            Grid.SetColumn(mediaInfo, 0);

            StackPanel mediaBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            mediaBtns.Children.Add(CreateCircleBtn("\uE892", "Önceki", delegate { SystemControls.MediaPrev(); }));
            mediaBtns.Children.Add(CreateCircleBtn("\uE768", "Oynat / Duraklat", delegate { SystemControls.MediaPlayPause(); }, true));
            mediaBtns.Children.Add(CreateCircleBtn("\uE893", "Sonraki", delegate { SystemControls.MediaNext(); }));
            Grid.SetColumn(mediaBtns, 1);

            mediaGrid.Children.Add(mediaInfo);
            mediaGrid.Children.Add(mediaBtns);
            mediaCard.Child = mediaGrid;
            main.Children.Add(mediaCard);

            // Row 3: Live Master Volume Slider Bento Card
            Border volCard = CreateBentoCard();
            volCard.Margin = new Thickness(0, 0, 0, 10);
            StackPanel volStack = new StackPanel();

            Grid volHdr = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            volHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            volHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock volTitle = new TextBlock { Text = "Ses Seviyesi", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 12, Foreground = Brushes.White };
            _volLabel = new TextBlock { Text = "%50", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)) };
            Grid.SetColumn(volTitle, 0); Grid.SetColumn(_volLabel, 1);
            volHdr.Children.Add(volTitle); volHdr.Children.Add(_volLabel);
            volStack.Children.Add(volHdr);

            Grid volRow = new Grid();
            volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border muteBtn = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 10, 0) };
            _muteIcon = new TextBlock { Text = "\uE767", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            muteBtn.Child = _muteIcon;
            muteBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                bool cur = SystemControls.GetMasterMute();
                SystemControls.SetMasterMute(!cur);
                RefreshVolumeUI();
            };
            Grid.SetColumn(muteBtn, 0);

            // Apple-style capsule volume bar
            _volTrack = new Border();
            _volTrack.Height = 22;
            _volTrack.CornerRadius = new CornerRadius(11);
            _volTrack.Background = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255));
            _volTrack.ClipToBounds = true;
            _volTrack.Cursor = Cursors.Hand;
            _volTrack.VerticalAlignment = VerticalAlignment.Center;

            _volFill = new Border();
            _volFill.HorizontalAlignment = HorizontalAlignment.Left;
            _volFill.CornerRadius = new CornerRadius(11);
            _volFill.Background = new LinearGradientBrush(
                Color.FromRgb(255, 255, 255),
                Color.FromRgb(215, 232, 255),
                new Point(0, 0), new Point(1, 0));
            _volFill.Width = 100;
            _volTrack.Child = _volFill;

            _volTrack.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                _draggingVol = true;
                _volTrack.CaptureMouse();
                ApplyVolumeFromMouse(e.GetPosition(_volTrack).X);
            };
            _volTrack.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (_draggingVol) ApplyVolumeFromMouse(e.GetPosition(_volTrack).X);
            };
            _volTrack.MouseLeftButtonUp += delegate
            {
                _draggingVol = false;
                _volTrack.ReleaseMouseCapture();
            };
            Grid.SetColumn(_volTrack, 1);

            volRow.Children.Add(muteBtn);
            volRow.Children.Add(_volTrack);
            volStack.Children.Add(volRow);
            volCard.Child = volStack;
            main.Children.Add(volCard);

            // Row 4: Live CPU & RAM Bento Card
            Border sysCard = CreateBentoCard();
            sysCard.Margin = new Thickness(0, 0, 0, 10);
            Grid sysGrid = new Grid();
            sysGrid.ColumnDefinitions.Add(new ColumnDefinition());
            sysGrid.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel cpuBox = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            _cpuText = new TextBlock { Text = "CPU  %0", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 5) };
            Border cpuBg = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)) };
            _cpuFill = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 10, Background = new SolidColorBrush(Color.FromRgb(100, 210, 255)) };
            cpuBg.Child = _cpuFill;
            cpuBox.Children.Add(_cpuText); cpuBox.Children.Add(cpuBg);
            Grid.SetColumn(cpuBox, 0);

            StackPanel ramBox = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            _ramText = new TextBlock { Text = "RAM  %0", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 5) };
            Border ramBg = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)) };
            _ramFill = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 10, Background = new SolidColorBrush(Color.FromRgb(48, 209, 88)) };
            ramBg.Child = _ramFill;
            ramBox.Children.Add(_ramText); ramBox.Children.Add(ramBg);
            Grid.SetColumn(ramBox, 1);

            sysGrid.Children.Add(cpuBox);
            sysGrid.Children.Add(ramBox);
            sysCard.Child = sysGrid;
            main.Children.Add(sysCard);

            // Row 5: Quick Action Strip
            Grid actions = new Grid();
            actions.ColumnDefinitions.Add(new ColumnDefinition());
            actions.ColumnDefinitions.Add(new ColumnDefinition());
            actions.ColumnDefinitions.Add(new ColumnDefinition());
            actions.ColumnDefinitions.Add(new ColumnDefinition());

            Border aSet = CreateMiniAction("\uE823", "Saat", delegate { Hide(); if (OnOpenStandBy != null) OnOpenStandBy(); });
            Border aDesk = CreateMiniAction("\uE7F4", "İkonlar", delegate { Hide(); if (OnToggleDesktopIcons != null) OnToggleDesktopIcons(); });
            Border aLock = CreateMiniAction("\uE72E", "Kilitle", delegate { Hide(); NativeMethods.LockWorkStation(); });
            Border aTrash = CreateMiniAction("\uE74D", "Çöp Sil", delegate { Hide(); NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 0); });
            Grid.SetColumn(aSet, 0); Grid.SetColumn(aDesk, 1); Grid.SetColumn(aLock, 2); Grid.SetColumn(aTrash, 3);
            actions.Children.Add(aSet); actions.Children.Add(aDesk); actions.Children.Add(aLock); actions.Children.Add(aTrash);
            main.Children.Add(actions);

            root.Child = main;
            Content = root;
        }

        private Border CreateBentoCard()
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(14);
            b.Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
            b.BorderBrush = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255));
            b.BorderThickness = new Thickness(1);
            b.Padding = new Thickness(12, 10, 12, 10);
            return b;
        }

        private Border CreateQuickTile(string glyph, string title, string subtitle, Color accent, Action onClick)
        {
            Border card = CreateBentoCard();
            card.Padding = new Thickness(10, 9, 10, 9);
            card.Cursor = Cursors.Hand;

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border circle = new Border();
            circle.Width = 30; circle.Height = 30; circle.CornerRadius = new CornerRadius(15);
            circle.Background = new SolidColorBrush(accent);
            circle.Margin = new Thickness(0, 0, 9, 0);
            circle.Child = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            StackPanel txts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txts.Children.Add(new TextBlock { Text = title, FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White });
            txts.Children.Add(new TextBlock { Text = subtitle, FontFamily = new FontFamily("Segoe UI"), FontSize = 10, Foreground = new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)) });

            row.Children.Add(circle); row.Children.Add(txts);
            card.Child = row;

            card.MouseEnter += delegate { card.Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)); };
            card.MouseLeave += delegate { card.Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)); };
            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; onClick(); };
            return card;
        }

        private Border CreateCircleBtn(string glyph, string tip, Action onClick, bool primary = false)
        {
            Border b = new Border();
            b.Width = primary ? 32 : 28;
            b.Height = primary ? 32 : 28;
            b.CornerRadius = new CornerRadius(primary ? 16 : 14);
            b.Background = primary ? new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)) : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            b.Margin = new Thickness(4, 0, 0, 0);
            b.Cursor = Cursors.Hand;
            b.ToolTip = tip;
            b.Child = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            b.MouseEnter += delegate { b.Background = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)); };
            b.MouseLeave += delegate { b.Background = primary ? new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)) : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; onClick(); };
            return b;
        }

        private Border CreateMiniAction(string glyph, string label, Action onClick)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(11);
            b.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            b.Margin = new Thickness(3, 0, 3, 0);
            b.Padding = new Thickness(4, 7, 4, 7);
            b.Cursor = Cursors.Hand;
            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 3) });
            sp.Children.Add(new TextBlock { Text = label, FontFamily = new FontFamily("Segoe UI"), FontSize = 10, Foreground = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center });
            b.Child = sp;
            b.MouseEnter += delegate { b.Background = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)); };
            b.MouseLeave += delegate { b.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; onClick(); };
            return b;
        }

        private void ApplyVolumeFromMouse(double x)
        {
            double w = _volTrack.ActualWidth;
            if (w <= 0) return;
            double pct = Math.Max(0, Math.Min(100, (x / w) * 100.0));
            SystemControls.SetMasterMute(false);
            SystemControls.SetMasterVolumePercent((int)Math.Round(pct));
            RefreshVolumeUI();
        }

        private void RefreshVolumeUI()
        {
            int vol = SystemControls.GetMasterVolumePercent();
            bool muted = SystemControls.GetMasterMute();
            _muteIcon.Text = muted || vol == 0 ? "\uE74F" : "\uE767";
            _volLabel.Text = muted ? "Sessiz" : string.Format("%{0}", vol);
            double w = _volTrack.ActualWidth > 0 ? _volTrack.ActualWidth : 225.0;
            _volFill.Width = muted ? 0 : Math.Max(14, (vol / 100.0) * w);
        }

        private void RefreshTelemetry()
        {
            _timeText.Text = DateTime.Now.ToString("dd MMM ddd  HH:mm");
            int cpu = SystemControls.GetCpuPercent();
            int ram = SystemControls.GetRamPercent();
            _cpuText.Text = string.Format("CPU  %{0}", cpu);
            _ramText.Text = string.Format("RAM  %{0}", ram);
            _cpuFill.Width = Math.Max(4, (cpu / 100.0) * 124.0);
            _ramFill.Width = Math.Max(4, (ram / 100.0) * 124.0);
            LiveMediaInfo lm = SystemControls.LatestMedia;
            if (lm != null && lm.HasSession && !string.IsNullOrWhiteSpace(lm.Title))
            {
                _mediaTitleText.Text = lm.Title;
                _mediaSubText.Text = string.IsNullOrWhiteSpace(lm.Artist) ? (lm.IsPlaying ? "Çalıyor" : "Duraklatıldı") : lm.Artist;
            }
            else
            {
                _mediaTitleText.Text = "Medya Kontrolü";
                _mediaSubText.Text = "Spotify / YouTube / Sistem";
            }
            if (!_draggingVol) RefreshVolumeUI();
        }

        public void ShowNearRightOfDock(double dockRightX, double dockTopY)
        {
            double screenW = SystemParameters.PrimaryScreenWidth;
            Left = Math.Max(16, Math.Min(screenW - Width - 16, dockRightX - Width));
            Top = Math.Max(20, dockTopY - Height - 8);

            WindowState = WindowState.Normal;
            Opacity = 0;
            Show();
            Activate();
            RefreshTelemetry();

            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, fade);
        }
    }
}
