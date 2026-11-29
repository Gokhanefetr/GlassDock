using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;

namespace GlassDock
{
    public class WindowPickerWindow : Window
    {
        private Border _rootBorder;
        private TranslateTransform _showTransform;
        private TextBlock _titleText;
        private StackPanel _listPanel;
        private Action _onNewWindow;

        public string CurrentAppName { get; private set; }

        public WindowPickerWindow()
        {
            Title = "GlassDock Pencereler";
            Width = 310;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 360;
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
        }

        private void BuildUI()
        {
            _showTransform = new TranslateTransform(0, 0);
            _rootBorder = new Border();
            _rootBorder.RenderTransform = _showTransform;
            _rootBorder.Background = new LinearGradientBrush(
                Color.FromArgb(65, 28, 32, 46),
                Color.FromArgb(95, 12, 14, 22),
                new Point(0, 0), new Point(0, 1));
            _rootBorder.BorderBrush = new LinearGradientBrush(
                Color.FromArgb(90, 255, 255, 255),
                Color.FromArgb(25, 255, 255, 255),
                new Point(0, 0), new Point(0, 1));
            _rootBorder.BorderThickness = new Thickness(1);
            _rootBorder.Padding = new Thickness(10);

            StackPanel main = new StackPanel();

            _titleText = new TextBlock();
            _titleText.FontFamily = new FontFamily("Segoe UI Semibold");
            _titleText.FontSize = 12;
            _titleText.Foreground = new SolidColorBrush(Color.FromArgb(185, 255, 255, 255));
            _titleText.Margin = new Thickness(6, 2, 6, 8);
            main.Children.Add(_titleText);

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.MaxHeight = 250;
            _listPanel = new StackPanel();
            sv.Content = _listPanel;
            main.Children.Add(sv);

            Border sep = new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), Margin = new Thickness(4, 8, 4, 6) };
            main.Children.Add(sep);

            Border newBtn = new Border();
            newBtn.CornerRadius = new CornerRadius(9);
            newBtn.Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
            newBtn.Padding = new Thickness(10, 6, 10, 6);
            newBtn.Cursor = Cursors.Hand;
            newBtn.Child = new TextBlock { Text = "+ Yeni Pencere Aç", FontFamily = new FontFamily("Segoe UI Semibold"), FontSize = 11.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
            newBtn.MouseEnter += delegate { newBtn.Background = new SolidColorBrush(Color.FromArgb(60, 10, 132, 255)); };
            newBtn.MouseLeave += delegate { newBtn.Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)); };
            newBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                Hide();
                if (_onNewWindow != null) _onNewWindow();
            };
            main.Children.Add(newBtn);

            _rootBorder.Child = main;
            Content = _rootBorder;
        }

        public void ShowForApp(string appName, List<RunningWindowInfo> windows, double centerX, double dockTopY, Action onNewWindow)
        {
            CurrentAppName = appName;
            _onNewWindow = onNewWindow;
            _titleText.Text = string.Format("{0}  ({1} açık pencere)", appName, windows.Count);
            _listPanel.Children.Clear();

            foreach (RunningWindowInfo rw in windows)
            {
                RunningWindowInfo win = rw;
                Border row = new Border();
                row.CornerRadius = new CornerRadius(10);
                row.Background = Brushes.Transparent;
                row.Padding = new Thickness(8, 7, 6, 7);
                row.Margin = new Thickness(0, 1, 0, 1);
                row.Cursor = Cursors.Hand;

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock tb = new TextBlock();
                tb.Text = win.Title;
                tb.FontFamily = new FontFamily("Segoe UI");
                tb.FontSize = 12;
                tb.Foreground = Brushes.White;
                tb.TextTrimming = TextTrimming.CharacterEllipsis;
                tb.VerticalAlignment = VerticalAlignment.Center;
                tb.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(tb, 0);

                Border closeBtn = new Border();
                closeBtn.Width = 22; closeBtn.Height = 22;
                closeBtn.CornerRadius = new CornerRadius(11);
                closeBtn.Background = Brushes.Transparent;
                closeBtn.ToolTip = "Pencereyi Kapat";
                closeBtn.Child = new TextBlock { Text = "\uE711", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 9, Foreground = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                closeBtn.MouseEnter += delegate { closeBtn.Background = new SolidColorBrush(Color.FromArgb(190, 255, 69, 58)); };
                closeBtn.MouseLeave += delegate { closeBtn.Background = Brushes.Transparent; };
                closeBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    NativeMethods.CloseWindowGraceful(win.Handle);
                    _listPanel.Children.Remove(row);
                    if (_listPanel.Children.Count == 0) Hide();
                };
                Grid.SetColumn(closeBtn, 1);

                g.Children.Add(tb);
                g.Children.Add(closeBtn);
                row.Child = g;

                row.MouseEnter += delegate { row.Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)); };
                row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
                row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    Hide();
                    NativeMethods.FocusWindow(win.Handle);
                };

                _listPanel.Children.Add(row);
            }

            _rootBorder.Measure(new Size(Width, MaxHeight));
            double h = Math.Min(MaxHeight, Math.Max(80, _rootBorder.DesiredSize.Height));
            double screenW = SystemParameters.PrimaryScreenWidth;
            Left = Math.Max(12, Math.Min(screenW - Width - 12, centerX - Width / 2.0));
            Top = Math.Max(20, dockTopY - h - 8);

            WindowState = WindowState.Normal;
            _rootBorder.Opacity = 0;
            _showTransform.Y = 8;
            Show();
            Activate();

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _rootBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            _showTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
        }
    }
}
