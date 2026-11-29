using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace GlassDock
{
    public class StandByWindow : Window
    {
        private Grid _rootGrid;
        private TextBlock _hourText;
        private TextBlock _minText;
        private TextBlock _secText;
        private TextBlock _dateText;
        private Border _musicPill;
        private Image _musicArt;
        private TextBlock _musicTitle;
        private TextBlock _musicArtist;
        private DispatcherTimer _timer;
        private DateTime _openedAt;
        private Point _initialMouse;
        private bool _hasInitialMouse;
        private int _tickCount;

        public Action<bool> OnVisibilityChanged;

        public StandByWindow()
        {
            Title = "GlassDock StandBy Saat";
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            AllowsTransparency = false;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Cursor = Cursors.None;
            Background = new RadialGradientBrush(
                Color.FromRgb(16, 18, 28),
                Color.FromRgb(5, 6, 9));

            BuildUI();

            KeyDown += delegate { Dismiss(); };
            MouseDown += delegate { Dismiss(); };
            Closing += delegate { if (_timer != null) _timer.Stop(); };
            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if ((DateTime.UtcNow - _openedAt).TotalMilliseconds < 900) return;
                Point cur = e.GetPosition(this);
                if (!_hasInitialMouse)
                {
                    _initialMouse = cur;
                    _hasInitialMouse = true;
                    return;
                }
                double dist = Math.Sqrt(Math.Pow(cur.X - _initialMouse.X, 2) + Math.Pow(cur.Y - _initialMouse.Y, 2));
                if (dist > 28)
                {
                    Dismiss();
                }
            };

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _timer.Tick += delegate { if (IsVisible) UpdateClock(); };
        }

        private void BuildUI()
        {
            _rootGrid = new Grid();

            StackPanel center = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            // Flip Clock Row
            StackPanel clockRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            clockRow.Children.Add(CreateFlipCard(out _hourText));

            TextBlock colon = new TextBlock();
            colon.Text = ":";
            colon.FontFamily = new FontFamily("Segoe UI Semibold");
            colon.FontSize = 110;
            colon.Foreground = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255));
            colon.VerticalAlignment = VerticalAlignment.Center;
            colon.Margin = new Thickness(14, -18, 14, 0);
            clockRow.Children.Add(colon);

            clockRow.Children.Add(CreateFlipCard(out _minText));

            // Compact Seconds Pill
            Border secCard = new Border();
            secCard.Width = 62;
            secCard.Height = 56;
            secCard.CornerRadius = new CornerRadius(14);
            secCard.VerticalAlignment = VerticalAlignment.Bottom;
            secCard.Margin = new Thickness(16, 0, 0, 12);
            secCard.Background = new SolidColorBrush(Color.FromArgb(255, 20, 22, 30));
            secCard.BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            secCard.BorderThickness = new Thickness(1);
            _secText = new TextBlock
            {
                Text = "00",
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 26,
                Foreground = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            secCard.Child = _secText;
            clockRow.Children.Add(secCard);

            center.Children.Add(clockRow);

            // Date Line
            _dateText = new TextBlock();
            _dateText.FontFamily = new FontFamily("Segoe UI Semibold");
            _dateText.FontSize = 20;
            _dateText.Foreground = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255));
            _dateText.HorizontalAlignment = HorizontalAlignment.Center;
            _dateText.Margin = new Thickness(0, 28, 0, 0);
            center.Children.Add(_dateText);

            // Live Now Playing Pill
            _musicPill = new Border();
            _musicPill.CornerRadius = new CornerRadius(18);
            _musicPill.Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            _musicPill.BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255));
            _musicPill.BorderThickness = new Thickness(1);
            _musicPill.Padding = new Thickness(12, 8, 18, 8);
            _musicPill.Margin = new Thickness(0, 26, 0, 0);
            _musicPill.HorizontalAlignment = HorizontalAlignment.Center;
            _musicPill.Visibility = Visibility.Collapsed;

            StackPanel mRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border artWrap = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(9), ClipToBounds = true, Margin = new Thickness(0, 0, 12, 0), Background = new SolidColorBrush(Color.FromRgb(94, 92, 230)) };
            _musicArt = new Image { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(_musicArt, BitmapScalingMode.HighQuality);
            artWrap.Child = _musicArt;

            StackPanel mTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _musicTitle = new TextBlock { FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 13.5, Foreground = Brushes.White, MaxWidth = 340, TextTrimming = TextTrimming.CharacterEllipsis };
            _musicArtist = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromArgb(175, 255, 255, 255)), MaxWidth = 340, TextTrimming = TextTrimming.CharacterEllipsis };
            mTxt.Children.Add(_musicTitle);
            mTxt.Children.Add(_musicArtist);

            mRow.Children.Add(artWrap);
            mRow.Children.Add(mTxt);
            _musicPill.Child = mRow;
            center.Children.Add(_musicPill);

            _rootGrid.Children.Add(center);

            // Subtle Exit Hint
            TextBlock hint = new TextBlock();
            hint.Text = "Çıkmak için tıklayın veya bir tuşa basın";
            hint.FontFamily = new FontFamily("Segoe UI");
            hint.FontSize = 12;
            hint.Foreground = new SolidColorBrush(Color.FromArgb(75, 255, 255, 255));
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            hint.VerticalAlignment = VerticalAlignment.Bottom;
            hint.Margin = new Thickness(0, 0, 0, 26);
            _rootGrid.Children.Add(hint);

            Content = _rootGrid;
        }

        private Border CreateFlipCard(out TextBlock digitText)
        {
            Border card = new Border();
            card.Width = 230;
            card.Height = 240;
            card.CornerRadius = new CornerRadius(30);
            card.Background = new LinearGradientBrush(
                Color.FromRgb(26, 28, 36),
                Color.FromRgb(16, 18, 24),
                new Point(0, 0), new Point(0, 1));
            card.BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
            card.BorderThickness = new Thickness(1.2);
            card.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 32,
                ShadowDepth = 10,
                Opacity = 0.7
            };

            Grid g = new Grid();
            digitText = new TextBlock();
            digitText.Text = "00";
            digitText.FontFamily = new FontFamily("Segoe UI Bold");
            digitText.FontSize = 148;
            digitText.Foreground = new SolidColorBrush(Color.FromArgb(245, 248, 250, 255));
            digitText.HorizontalAlignment = HorizontalAlignment.Center;
            digitText.VerticalAlignment = VerticalAlignment.Center;
            digitText.Margin = new Thickness(0, -10, 0, 0);

            Border split = new Border();
            split.Height = 3;
            split.Background = new SolidColorBrush(Color.FromArgb(215, 6, 7, 10));
            split.VerticalAlignment = VerticalAlignment.Center;

            g.Children.Add(digitText);
            g.Children.Add(split);
            card.Child = g;
            return card;
        }

        public void ShowStandBy()
        {
            _openedAt = DateTime.UtcNow;
            _hasInitialMouse = false;
            _tickCount = 0;

            if (OnVisibilityChanged != null) OnVisibilityChanged(true);

            UpdateClock();
            _timer.Start();

            _rootGrid.Opacity = 0;
            Show();
            Activate();

            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300));
            _rootGrid.BeginAnimation(OpacityProperty, fade);
        }

        private void Dismiss()
        {
            if (_timer != null) _timer.Stop();
            if (IsVisible)
            {
                Hide();
                if (OnVisibilityChanged != null) OnVisibilityChanged(false);
            }
        }

        private void UpdateClock()
        {
            _tickCount++;
            DateTime now = DateTime.Now;
            _hourText.Text = now.ToString("HH");
            _minText.Text = now.ToString("mm");
            _secText.Text = now.ToString("ss");
            _dateText.Text = now.ToString("dd MMMM yyyy  •  dddd").ToUpper();

            LiveMediaInfo m = (_tickCount % 4 == 1) ? SystemControls.PollLiveMedia() : SystemControls.LatestMedia;
            if (m != null && m.HasSession && !string.IsNullOrWhiteSpace(m.Title))
            {
                _musicTitle.Text = m.Title;
                _musicArtist.Text = string.IsNullOrWhiteSpace(m.Artist) ? (m.IsPlaying ? "Çalıyor" : "Duraklatıldı") : m.Artist;
                _musicArt.Source = m.ThumbnailImage;
                _musicPill.Visibility = Visibility.Visible;
            }
            else
            {
                _musicPill.Visibility = Visibility.Collapsed;
            }
        }
    }
}
