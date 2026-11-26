using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GlassDock
{
    public class StageManagerWindow : Window
    {
        private StackPanel _cardsPanel;
        private TranslateTransform _slideTransform;
        private Dictionary<string, ImageSource> _iconCache;
        private string _lastSignature;
        private bool _isFullscreenHidden;
        private bool _isWindowMaximized;
        private bool _isRevealed;
        private DateTime _leftEdgeHoverSince;
        private DispatcherTimer _hoverCheckTimer;
        private int _myPid;

        public Action OnDisableStageManager;

        public StageManagerWindow(int myPid)
        {
            _myPid = myPid;
            _iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
            _lastSignature = "";
            _isRevealed = true;
            _leftEdgeHoverSince = DateTime.MinValue;

            Title = "GlassDock Stage Manager";
            Width = 160;
            Height = 460;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            BuildUI();

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
                    exStyle | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);
            };

            Loaded += OnLoaded;
            Closing += delegate { if (_hoverCheckTimer != null) _hoverCheckTimer.Stop(); };
        }

        private void BuildUI()
        {
            Grid root = new Grid();
            root.Background = null;

            _slideTransform = new TranslateTransform(0, 0);
            _cardsPanel = new StackPanel();
            _cardsPanel.VerticalAlignment = VerticalAlignment.Center;
            _cardsPanel.Margin = new Thickness(8, 0, 8, 0);
            _cardsPanel.RenderTransform = _slideTransform;
            // Cache the card stack as a GPU bitmap so sliding is silky 60-144 FPS with 0% CPU stutter
            _cardsPanel.CacheMode = new BitmapCache();

            ContextMenu cm = new ContextMenu();
            MenuItem miOff = new MenuItem { Header = "Stage Manager'ı Kapat" };
            miOff.Click += delegate { if (OnDisableStageManager != null) OnDisableStageManager(); };
            cm.Items.Add(miOff);
            _cardsPanel.ContextMenu = cm;

            root.Children.Add(_cardsPanel);
            Content = root;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Left = 0;
            Top = (SystemParameters.PrimaryScreenHeight - Height) / 2.0;

            _hoverCheckTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
            _hoverCheckTimer.Tick += OnHoverCheckTick;
            _hoverCheckTimer.Start();
        }

        public void SetHiddenStates(bool fullscreen, bool maximized)
        {
            _isFullscreenHidden = fullscreen;
            _isWindowMaximized = maximized;
        }

        private void AnimateSlide(bool reveal)
        {
            if (_isRevealed == reveal) return;
            _isRevealed = reveal;

            double targetX = reveal ? 0.0 : -168.0;
            DoubleAnimation slide = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(220));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _slideTransform.BeginAnimation(TranslateTransform.XProperty, slide);

            DoubleAnimation fade = new DoubleAnimation(reveal ? 1.0 : 0.0, TimeSpan.FromMilliseconds(180));
            _cardsPanel.BeginAnimation(OpacityProperty, fade);
        }

        private void OnHoverCheckTick(object sender, EventArgs e)
        {
            if (_isFullscreenHidden)
            {
                _leftEdgeHoverSince = DateTime.MinValue;
                AnimateSlide(false);
                return;
            }

            if (!_isWindowMaximized)
            {
                _leftEdgeHoverSince = DateTime.MinValue;
                AnimateSlide(true);
                return;
            }

            PresentationSource src = PresentationSource.FromVisual(this);
            if (src == null || src.CompositionTarget == null) return;

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;
            Point mouseDip = src.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y));

            bool inBandY = (mouseDip.Y >= Top - 20 && mouseDip.Y <= Top + Height + 20);
            bool atLeftEdge = (mouseDip.X <= 4 && inBandY);
            bool insidePanel = (mouseDip.X <= 165 && inBandY);

            if (!_isRevealed)
            {
                if (atLeftEdge)
                {
                    if (_leftEdgeHoverSince == DateTime.MinValue)
                    {
                        _leftEdgeHoverSince = DateTime.UtcNow;
                    }
                    else if ((DateTime.UtcNow - _leftEdgeHoverSince).TotalMilliseconds >= 220.0)
                    {
                        AnimateSlide(true);
                    }
                }
                else
                {
                    _leftEdgeHoverSince = DateTime.MinValue;
                }
            }
            else
            {
                if (!insidePanel)
                {
                    _leftEdgeHoverSince = DateTime.MinValue;
                    AnimateSlide(false);
                }
            }
        }

        public void UpdateWindows(List<RunningWindowInfo> openWindows)
        {
            if (openWindows == null) return;

            IntPtr fg = NativeMethods.GetForegroundWindow();
            var groups = openWindows
                .Where(delegate(RunningWindowInfo r) { return !string.IsNullOrEmpty(r.ProcessName) && r.ProcessName != "applicationframehost"; })
                .GroupBy(delegate(RunningWindowInfo r) { return r.ProcessName; }, StringComparer.OrdinalIgnoreCase)
                .Take(5)
                .ToList();

            string sig = string.Join("|", groups.Select(delegate(IGrouping<string, RunningWindowInfo> g)
            {
                bool active = g.Any(delegate(RunningWindowInfo w) { return w.Handle == fg; });
                return g.Key + ":" + g.Count() + ":" + (active ? "1" : "0");
            }).ToArray());

            if (sig == _lastSignature) return;
            _lastSignature = sig;

            _cardsPanel.Children.Clear();
            foreach (IGrouping<string, RunningWindowInfo> g in groups)
            {
                RunningWindowInfo first = g.First();
                bool isActive = g.Any(delegate(RunningWindowInfo w) { return w.Handle == fg; });
                int count = g.Count();
                _cardsPanel.Children.Add(CreateStageCard(first, count, isActive));
            }
        }

        private Border CreateStageCard(RunningWindowInfo win, int count, bool isActive)
        {
            string appName = Path.GetFileNameWithoutExtension(win.ExePath);
            if (appName.Length > 1) appName = char.ToUpper(appName[0]) + appName.Substring(1);
            if (appName.Equals("Explorer", StringComparison.OrdinalIgnoreCase)) appName = "Dosyalar";

            Border card = new Border();
            card.CornerRadius = new CornerRadius(14);
            card.Margin = new Thickness(0, 4, 0, 4);
            card.Padding = new Thickness(9, 8, 9, 8);
            card.Cursor = Cursors.Hand;
            card.Background = isActive
                ? new SolidColorBrush(Color.FromArgb(232, 26, 35, 56))
                : new SolidColorBrush(Color.FromArgb(215, 16, 18, 26));
            card.BorderThickness = new Thickness(isActive ? 1.4 : 1.0);
            card.BorderBrush = isActive
                ? new SolidColorBrush(Color.FromArgb(225, 10, 132, 255))
                : new SolidColorBrush(Color.FromArgb(52, 255, 255, 255));

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            ImageSource iconSrc;
            if (!_iconCache.TryGetValue(win.ExePath, out iconSrc))
            {
                iconSrc = NativeMethods.ExtractHighResIcon(win.ExePath);
                if (iconSrc != null) _iconCache[win.ExePath] = iconSrc;
            }

            Image img = new Image { Width = 26, Height = 26, Source = iconSrc, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Grid.SetColumn(img, 0);

            StackPanel txts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string titleLine = count > 1 ? string.Format("{0} ({1})", appName, count) : appName;
            txts.Children.Add(new TextBlock { Text = titleLine, FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            txts.Children.Add(new TextBlock { Text = win.Title, FontFamily = new FontFamily("Segoe UI"), FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(txts, 1);

            g.Children.Add(img);
            g.Children.Add(txts);
            card.Child = g;

            IntPtr targetHwnd = win.Handle;
            card.MouseEnter += delegate
            {
                card.Background = new SolidColorBrush(Color.FromArgb(242, 36, 46, 70));
            };
            card.MouseLeave += delegate
            {
                card.Background = isActive
                    ? new SolidColorBrush(Color.FromArgb(232, 26, 35, 56))
                    : new SolidColorBrush(Color.FromArgb(215, 16, 18, 26));
            };
            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                NativeMethods.FocusOrToggleWindow(targetHwnd);
            };
            return card;
        }
    }
}
