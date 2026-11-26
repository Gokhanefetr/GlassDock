using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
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
        private double _slideOffset;
        private DispatcherTimer _animTimer;
        private int _myPid;

        public Action OnDisableStageManager;

        public StageManagerWindow(int myPid)
        {
            _myPid = myPid;
            _iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
            _lastSignature = "";

            Title = "GlassDock Stage Manager";
            Width = 156;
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
            Closing += delegate { if (_animTimer != null) _animTimer.Stop(); };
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

            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            _animTimer.Tick += OnAnimTick;
            _animTimer.Start();
        }

        public void SetHiddenStates(bool fullscreen, bool maximized)
        {
            _isFullscreenHidden = fullscreen;
            _isWindowMaximized = maximized;
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src == null || src.CompositionTarget == null) return;

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;
            Point mouseDip = src.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y));

            bool nearLeft = (mouseDip.X <= 165 && mouseDip.Y >= Top && mouseDip.Y <= Top + Height);
            bool atLeftEdge = (mouseDip.X <= 4 && mouseDip.Y >= Top - 40 && mouseDip.Y <= Top + Height + 40);

            bool shouldSlideOut = _isFullscreenHidden || (_isWindowMaximized && !nearLeft && !atLeftEdge);
            double target = shouldSlideOut ? -160.0 : 0.0;

            double diff = target - _slideOffset;
            if (Math.Abs(diff) > 0.4)
            {
                _slideOffset += diff * 0.22;
                _slideTransform.X = _slideOffset;
            }
            else if (_slideOffset != target)
            {
                _slideOffset = target;
                _slideTransform.X = _slideOffset;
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
            card.Margin = new Thickness(0, 5, 0, 5);
            card.Padding = new Thickness(9, 8, 9, 8);
            card.Cursor = Cursors.Hand;
            card.Background = isActive
                ? new SolidColorBrush(Color.FromArgb(228, 28, 36, 56))
                : new SolidColorBrush(Color.FromArgb(205, 16, 18, 26));
            card.BorderThickness = new Thickness(isActive ? 1.4 : 1.0);
            card.BorderBrush = isActive
                ? new SolidColorBrush(Color.FromArgb(220, 10, 132, 255))
                : new SolidColorBrush(Color.FromArgb(55, 255, 255, 255));
            card.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 14,
                ShadowDepth = 3,
                Opacity = 0.55
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            ImageSource iconSrc;
            if (!_iconCache.TryGetValue(win.ExePath, out iconSrc))
            {
                iconSrc = NativeMethods.ExtractHighResIcon(win.ExePath);
                if (iconSrc != null) _iconCache[win.ExePath] = iconSrc;
            }

            Image img = new Image { Width = 28, Height = 28, Source = iconSrc, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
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
                card.Background = new SolidColorBrush(Color.FromArgb(240, 36, 44, 66));
            };
            card.MouseLeave += delegate
            {
                card.Background = isActive
                    ? new SolidColorBrush(Color.FromArgb(228, 28, 36, 56))
                    : new SolidColorBrush(Color.FromArgb(205, 16, 18, 26));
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
