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
        private bool _isLeftOverlapped;
        private bool _isRevealed;
        private bool _contextMenuOpen;
        private IntPtr _hwnd;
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
            Width = 172;
            Height = 480;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            BuildUI();

            SourceInitialized += delegate
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
                NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE,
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

            ContextMenu cm = new ContextMenu();
            cm.Opened += delegate { _contextMenuOpen = true; };
            cm.Closed += delegate { _contextMenuOpen = false; };
            MenuItem miOff = new MenuItem { Header = "Stage Manager'ı Kapat" };
            miOff.Click += delegate { if (OnDisableStageManager != null) OnDisableStageManager(); };
            cm.Items.Add(miOff);
            _cardsPanel.ContextMenu = cm;

            root.Children.Add(_cardsPanel);
            Content = root;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            RepositionLeftCenter();

            _hoverCheckTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            _hoverCheckTimer.Tick += OnHoverCheckTick;
            _hoverCheckTimer.Start();
        }

        public void RepositionLeftCenter()
        {
            Left = 0;
            Top = Math.Max(16, (SystemParameters.PrimaryScreenHeight - Height) / 2.0);
        }

        public void SetHiddenStates(bool fullscreen, bool leftOverlapped)
        {
            _isFullscreenHidden = fullscreen;
            _isLeftOverlapped = leftOverlapped;
        }

        private void AnimateSlide(bool reveal)
        {
            if (_isRevealed == reveal) return;
            _isRevealed = reveal;

            // Strictly click-through when hidden so left edge of maximized apps is never blocked
            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.SetClickThrough(_hwnd, !reveal);
            }

            double targetX = reveal ? 0.0 : -180.0;
            DoubleAnimation slide = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(200));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _slideTransform.BeginAnimation(TranslateTransform.XProperty, slide);

            DoubleAnimation fade = new DoubleAnimation(reveal ? 1.0 : 0.0, TimeSpan.FromMilliseconds(160));
            _cardsPanel.BeginAnimation(OpacityProperty, fade);
        }

        private void OnHoverCheckTick(object sender, EventArgs e)
        {
            if (_isFullscreenHidden || _cardsPanel.Children.Count == 0)
            {
                _leftEdgeHoverSince = DateTime.MinValue;
                AnimateSlide(false);
                return;
            }

            if (_contextMenuOpen)
            {
                AnimateSlide(true);
                return;
            }

            if (!_isLeftOverlapped)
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

            bool inBandY = (mouseDip.Y >= Top - 24 && mouseDip.Y <= Top + Height + 24);
            bool atLeftEdge = (mouseDip.X <= 6 && inBandY);
            bool insidePanel = (mouseDip.X <= 178 && inBandY);

            if (!_isRevealed)
            {
                if (atLeftEdge)
                {
                    if (_leftEdgeHoverSince == DateTime.MinValue)
                    {
                        _leftEdgeHoverSince = DateTime.UtcNow;
                    }
                    else if ((DateTime.UtcNow - _leftEdgeHoverSince).TotalMilliseconds >= 110.0)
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
                .Where(delegate(RunningWindowInfo r) { return !string.IsNullOrEmpty(r.ProcessName); })
                .GroupBy(delegate(RunningWindowInfo r)
                {
                    if (r.IsUwp)
                        return "uwp:" + (r.Title ?? "").Trim().ToLowerInvariant();
                    return r.ProcessName.ToLowerInvariant();
                }, StringComparer.OrdinalIgnoreCase)
                .Take(6)
                .ToList();

            string sig = string.Join("|", groups.Select(delegate(IGrouping<string, RunningWindowInfo> g)
            {
                bool active = g.Any(delegate(RunningWindowInfo w) { return w.Handle == fg; });
                return g.Key + ":" + g.Count() + ":" + (active ? "1" : "0") + ":" + g.First().Title;
            }).ToArray());

            if (sig == _lastSignature) return;
            _lastSignature = sig;

            _cardsPanel.Children.Clear();
            foreach (IGrouping<string, RunningWindowInfo> g in groups)
            {
                List<RunningWindowInfo> wins = g.ToList();
                bool isActive = wins.Any(delegate(RunningWindowInfo w) { return w.Handle == fg; });
                _cardsPanel.Children.Add(CreateStageCard(wins, isActive, fg));
            }
        }

        private Border CreateStageCard(List<RunningWindowInfo> wins, bool isActive, IntPtr fg)
        {
            RunningWindowInfo win = wins[0];
            bool isUwp = win.IsUwp;
            string appName = isUwp ? win.Title : Path.GetFileNameWithoutExtension(win.ExePath);
            if (!isUwp && appName.Length > 1) appName = char.ToUpper(appName[0]) + appName.Substring(1);
            if (appName.Equals("Explorer", StringComparison.OrdinalIgnoreCase)) appName = "Dosyalar";

            SolidColorBrush normalBg = isActive
                ? new SolidColorBrush(Color.FromArgb(232, 26, 36, 58))
                : new SolidColorBrush(Color.FromArgb(215, 16, 18, 26));
            SolidColorBrush hoverBg = new SolidColorBrush(Color.FromArgb(242, 36, 48, 74));

            Border card = new Border();
            card.CornerRadius = new CornerRadius(14);
            card.Margin = new Thickness(0, 4, 0, 4);
            card.Padding = new Thickness(9, 8, 7, 8);
            card.Cursor = Cursors.Hand;
            card.Background = normalBg;
            card.BorderThickness = new Thickness(isActive ? 1.4 : 1.0);
            card.BorderBrush = isActive
                ? new SolidColorBrush(Color.FromArgb(225, 10, 132, 255))
                : new SolidColorBrush(Color.FromArgb(52, 255, 255, 255));

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            ImageSource iconSrc = null;
            string iconKey = !string.IsNullOrEmpty(win.ExePath) ? win.ExePath : ("hwnd:" + win.Handle.ToInt64());
            if (!_iconCache.TryGetValue(iconKey, out iconSrc))
            {
                if (!string.IsNullOrEmpty(win.ExePath) && !win.ExePath.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                {
                    iconSrc = NativeMethods.ExtractHighResIcon(win.ExePath);
                }
                if (iconSrc == null)
                {
                    iconSrc = NativeMethods.ExtractWindowIcon(win.Handle);
                }
                if (iconSrc != null) _iconCache[iconKey] = iconSrc;
            }

            if (iconSrc != null)
            {
                Image img = new Image { Width = 26, Height = 26, Source = iconSrc, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Grid.SetColumn(img, 0);
                g.Children.Add(img);
            }
            else
            {
                Border badge = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Color.FromRgb(64, 156, 255)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                badge.Child = new TextBlock { Text = string.IsNullOrEmpty(appName) ? "?" : appName.Substring(0, 1).ToUpperInvariant(), FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(badge, 0);
                g.Children.Add(badge);
            }

            StackPanel txts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string titleLine = wins.Count > 1 ? string.Format("{0} ({1})", appName, wins.Count) : appName;
            txts.Children.Add(new TextBlock { Text = titleLine, FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            txts.Children.Add(new TextBlock { Text = win.Title, FontFamily = new FontFamily("Segoe UI"), FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(txts, 1);

            Border closeBtn = new Border();
            closeBtn.Width = 20;
            closeBtn.Height = 20;
            closeBtn.CornerRadius = new CornerRadius(10);
            closeBtn.Background = Brushes.Transparent;
            closeBtn.VerticalAlignment = VerticalAlignment.Center;
            closeBtn.Margin = new Thickness(4, 0, 0, 0);
            closeBtn.Opacity = 0;
            closeBtn.ToolTip = "Pencereyi Kapat";
            closeBtn.Child = new TextBlock { Text = "\uE711", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 8.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            closeBtn.MouseEnter += delegate { closeBtn.Background = new SolidColorBrush(Color.FromArgb(200, 255, 69, 58)); };
            closeBtn.MouseLeave += delegate { closeBtn.Background = Brushes.Transparent; };
            closeBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                NativeMethods.CloseWindowGraceful(win.Handle);
            };
            Grid.SetColumn(closeBtn, 2);

            g.Children.Add(txts);
            g.Children.Add(closeBtn);
            card.Child = g;

            card.MouseEnter += delegate
            {
                card.Background = hoverBg;
                closeBtn.Opacity = 1;
            };
            card.MouseLeave += delegate
            {
                card.Background = normalBg;
                closeBtn.Opacity = 0;
            };
            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (wins.Count > 1)
                {
                    IntPtr curFg = NativeMethods.GetForegroundWindow();
                    int idx = wins.FindIndex(delegate(RunningWindowInfo w) { return w.Handle == curFg; });
                    RunningWindowInfo next = (idx >= 0) ? wins[(idx + 1) % wins.Count] : wins[0];
                    NativeMethods.FocusWindow(next.Handle);
                }
                else
                {
                    NativeMethods.FocusOrToggleWindow(win.Handle);
                }
            };
            return card;
        }
    }
}
