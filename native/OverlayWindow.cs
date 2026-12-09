using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AgyComputerUse
{
    internal sealed class OverlayController : IDisposable
    {
        private Thread _uiThread;
        private Dispatcher _dispatcher;
        private Window _window;
        private Canvas _cursorCanvas;
        private Canvas _cursorGroup;
        private Ellipse _rippleRing;
        private Border _borderFrame;
        private Border _statusPill;
        private TextBlock _statusText;
        private IntPtr _hwnd = IntPtr.Zero;
        private int _virtualLeft;
        private int _virtualTop;
        private double _dpiScaleX = 1.0;
        private double _dpiScaleY = 1.0;
        private double _curX = 300;
        private double _curY = 300;
        private volatile bool _visible = false;
        private volatile bool _disposed = false;

        public IntPtr Hwnd { get { return _hwnd; } }
        public Dispatcher UiDispatcher { get { return _dispatcher; } }

        public OverlayController()
        {
            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            _uiThread = new Thread(delegate()
            {
                try
                {
                    _dispatcher = Dispatcher.CurrentDispatcher;
                    BuildOverlayWindow();
                }
                catch { }
                finally
                {
                    ready.Set();
                }
                Dispatcher.Run();
            });
            _uiThread.SetApartmentState(ApartmentState.STA);
            _uiThread.IsBackground = true;
            _uiThread.Name = "AgyOverlayUiThread";
            _uiThread.Start();
            ready.Wait(4000);
        }

        public static BitmapImage LoadEmbeddedAntigravityIcon()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("AGY_ICON_PNG"))
                {
                    if (s == null) return null;
                    BitmapImage img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.StreamSource = s;
                    img.EndInit();
                    img.Freeze();
                    return img;
                }
            }
            catch
            {
                return null;
            }
        }

        private void BuildOverlayWindow()
        {
            _virtualLeft = Win32Native.GetSystemMetrics(Win32Native.SM_XVIRTUALSCREEN);
            _virtualTop = Win32Native.GetSystemMetrics(Win32Native.SM_YVIRTUALSCREEN);
            int vw = Math.Max(800, Win32Native.GetSystemMetrics(Win32Native.SM_CXVIRTUALSCREEN));
            int vh = Math.Max(600, Win32Native.GetSystemMetrics(Win32Native.SM_CYVIRTUALSCREEN));

            Window w = new Window();
            w.Title = "Antigravity Computer Use Overlay";
            w.WindowStyle = WindowStyle.None;
            w.AllowsTransparency = true;
            w.Background = Brushes.Transparent;
            w.Topmost = true;
            w.ShowInTaskbar = false;
            w.ShowActivated = false;
            w.ResizeMode = ResizeMode.NoResize;
            w.IsHitTestVisible = false;

            Grid root = new Grid();
            root.IsHitTestVisible = false;

            // 1. Breathing Antigravity multicolor border glow
            LinearGradientBrush borderBrush = new LinearGradientBrush();
            borderBrush.StartPoint = new Point(0, 0);
            borderBrush.EndPoint = new Point(1, 1);
            borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(66, 133, 244), 0.00));  // Google Blue
            borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(36, 193, 224), 0.25));  // Cyan
            borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(52, 168, 83), 0.50));   // Green
            borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(251, 188, 4), 0.75));   // Amber
            borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(234, 67, 53), 1.00));   // Coral Red

            _borderFrame = new Border();
            _borderFrame.BorderBrush = borderBrush;
            _borderFrame.BorderThickness = new Thickness(5);
            _borderFrame.CornerRadius = new CornerRadius(10);
            _borderFrame.Margin = new Thickness(2);
            _borderFrame.Opacity = 0.85;
            _borderFrame.Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(66, 133, 244),
                BlurRadius = 22,
                ShadowDepth = 0,
                Opacity = 0.75
            };
            root.Children.Add(_borderFrame);

            // 2. Top-center frosted dark glass Status Pill with new Antigravity icon
            _statusPill = new Border();
            _statusPill.HorizontalAlignment = HorizontalAlignment.Center;
            _statusPill.VerticalAlignment = VerticalAlignment.Top;
            _statusPill.Margin = new Thickness(0, 18, 0, 0);
            _statusPill.CornerRadius = new CornerRadius(22);
            _statusPill.Padding = new Thickness(14, 8, 16, 8);
            _statusPill.Background = new SolidColorBrush(Color.FromArgb(232, 18, 20, 26));
            _statusPill.BorderBrush = borderBrush;
            _statusPill.BorderThickness = new Thickness(1.5);
            _statusPill.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 4,
                Opacity = 0.55
            };

            StackPanel pillRow = new StackPanel();
            pillRow.Orientation = Orientation.Horizontal;
            pillRow.VerticalAlignment = VerticalAlignment.Center;

            BitmapImage agyIcon = LoadEmbeddedAntigravityIcon();
            if (agyIcon != null)
            {
                Image iconImg = new Image();
                iconImg.Source = agyIcon;
                iconImg.Width = 22;
                iconImg.Height = 22;
                iconImg.Margin = new Thickness(0, 0, 10, 0);
                RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
                pillRow.Children.Add(iconImg);
            }

            _statusText = new TextBlock();
            _statusText.Text = "Antigravity is using your computer";
            _statusText.Foreground = new SolidColorBrush(Color.FromRgb(243, 246, 252));
            _statusText.FontFamily = new FontFamily("Segoe UI");
            _statusText.FontSize = 13.5;
            _statusText.FontWeight = FontWeights.SemiBold;
            _statusText.VerticalAlignment = VerticalAlignment.Center;
            pillRow.Children.Add(_statusText);

            Border sep = new Border();
            sep.Width = 1;
            sep.Height = 14;
            sep.Margin = new Thickness(12, 0, 12, 0);
            sep.Background = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
            pillRow.Children.Add(sep);

            Border escBadge = new Border();
            escBadge.CornerRadius = new CornerRadius(6);
            escBadge.Padding = new Thickness(7, 2, 7, 2);
            escBadge.Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255));
            escBadge.VerticalAlignment = VerticalAlignment.Center;
            TextBlock escTxt = new TextBlock();
            escTxt.Text = "Esc to cancel";
            escTxt.Foreground = new SolidColorBrush(Color.FromRgb(200, 212, 232));
            escTxt.FontFamily = new FontFamily("Segoe UI");
            escTxt.FontSize = 11.5;
            escTxt.FontWeight = FontWeights.Medium;
            escBadge.Child = escTxt;
            pillRow.Children.Add(escBadge);

            _statusPill.Child = pillRow;
            root.Children.Add(_statusPill);

            // 3. Animated AI Vector Cursor + click ripple canvas
            _cursorCanvas = new Canvas();
            _cursorCanvas.IsHitTestVisible = false;

            _cursorGroup = new Canvas();
            _cursorGroup.Width = 48;
            _cursorGroup.Height = 48;
            _cursorGroup.Visibility = Visibility.Hidden;

            _rippleRing = new Ellipse();
            _rippleRing.Width = 34;
            _rippleRing.Height = 34;
            _rippleRing.Stroke = borderBrush;
            _rippleRing.StrokeThickness = 2.5;
            _rippleRing.Opacity = 0.0;
            Canvas.SetLeft(_rippleRing, -17);
            Canvas.SetTop(_rippleRing, -17);
            _cursorGroup.Children.Add(_rippleRing);

            System.Windows.Shapes.Path pointer = new System.Windows.Shapes.Path();
            pointer.Data = Geometry.Parse("M 0,0 L 0,21 L 5.5,16.5 L 10,25 L 13,23.5 L 8.5,15 L 15.5,14.5 Z");
            pointer.Fill = new SolidColorBrush(Color.FromRgb(24, 28, 38));
            pointer.Stroke = borderBrush;
            pointer.StrokeThickness = 1.8;
            pointer.StrokeLineJoin = PenLineJoin.Round;
            pointer.Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(66, 133, 244),
                BlurRadius = 10,
                ShadowDepth = 1,
                Opacity = 0.85
            };
            _cursorGroup.Children.Add(pointer);

            _cursorCanvas.Children.Add(_cursorGroup);
            root.Children.Add(_cursorCanvas);

            w.Content = root;

            // Start breathing opacity animation on the border
            DoubleAnimation breath = new DoubleAnimation(0.45, 0.95, new Duration(TimeSpan.FromSeconds(1.4)));
            breath.AutoReverse = true;
            breath.RepeatBehavior = RepeatBehavior.Forever;
            breath.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
            _borderFrame.BeginAnimation(UIElement.OpacityProperty, breath);

            w.SourceInitialized += delegate(object sender, EventArgs e)
            {
                WindowInteropHelper helper = new WindowInteropHelper(w);
                _hwnd = helper.Handle;

                // Click-through + tool window + no-activate
                long ex = Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE).ToInt64();
                ex |= Win32Native.WS_EX_TRANSPARENT | Win32Native.WS_EX_TOOLWINDOW | Win32Native.WS_EX_NOACTIVATE | Win32Native.WS_EX_LAYERED;
                Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, new IntPtr(ex));

                // CRITICAL: exclude overlay completely from WGC / BitBlt / PrintWindow screenshots
                Win32Native.SetWindowDisplayAffinity(_hwnd, Win32Native.WDA_EXCLUDEFROMCAPTURE);

                PresentationSource ps = PresentationSource.FromVisual(w);
                if (ps != null && ps.CompositionTarget != null)
                {
                    _dpiScaleX = ps.CompositionTarget.TransformToDevice.M11;
                    _dpiScaleY = ps.CompositionTarget.TransformToDevice.M22;
                }
                w.Left = _virtualLeft / _dpiScaleX;
                w.Top = _virtualTop / _dpiScaleY;
                w.Width = vw / _dpiScaleX;
                w.Height = vh / _dpiScaleY;
            };

            w.Left = 0;
            w.Top = 0;
            w.Width = 100;
            w.Height = 100;
            w.Opacity = 0;
            w.Show();
            w.Hide();
            _window = w;
        }

        public void Show(string statusLabel)
        {
            if (_disposed || _dispatcher == null) return;
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_window == null) return;
                if (!string.IsNullOrEmpty(statusLabel))
                {
                    _statusText.Text = statusLabel;
                }
                else
                {
                    _statusText.Text = "Antigravity is using your computer";
                }

                // Cover active primary/target monitor neatly
                Win32Native.POINT pt;
                Win32Native.GetCursorPos(out pt);
                IntPtr hMon = Win32Native.MonitorFromPoint(pt, 2);
                Win32Native.MONITORINFO mi = new Win32Native.MONITORINFO();
                mi.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Win32Native.MONITORINFO));
                if (hMon != IntPtr.Zero && Win32Native.GetMonitorInfoW(hMon, ref mi))
                {
                    _virtualLeft = mi.rcMonitor.Left;
                    _virtualTop = mi.rcMonitor.Top;
                    _window.Left = _virtualLeft / _dpiScaleX;
                    _window.Top = _virtualTop / _dpiScaleY;
                    _window.Width = mi.rcMonitor.Width / _dpiScaleX;
                    _window.Height = mi.rcMonitor.Height / _dpiScaleY;
                }

                if (!_visible)
                {
                    _visible = true;
                    _window.Opacity = 1.0;
                    _window.Show();
                    if (_hwnd != IntPtr.Zero)
                    {
                        Win32Native.SetWindowDisplayAffinity(_hwnd, Win32Native.WDA_EXCLUDEFROMCAPTURE);
                        Win32Native.SetWindowPos(_hwnd, Win32Native.HWND_TOPMOST, 0, 0, 0, 0,
                            Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE);
                    }
                }
            }));
        }

        public void Hide()
        {
            if (_disposed || _dispatcher == null) return;
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_window == null) return;
                _visible = false;
                _cursorGroup.Visibility = Visibility.Hidden;
                _window.Hide();
            }));
        }

        public void SetCursorImmediate(int screenX, int screenY)
        {
            if (_disposed || _dispatcher == null) return;
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_window == null || !_visible) return;
                double lx = (screenX - _virtualLeft) / _dpiScaleX;
                double ly = (screenY - _virtualTop) / _dpiScaleY;
                _curX = lx;
                _curY = ly;
                _cursorGroup.Visibility = Visibility.Visible;
                Canvas.SetLeft(_cursorGroup, lx);
                Canvas.SetTop(_cursorGroup, ly);
            }));
        }

        public void AnimateCursorTo(int screenX, int screenY, bool pulseClick)
        {
            if (_disposed || _dispatcher == null) return;
            ManualResetEventSlim done = new ManualResetEventSlim(false);
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                try
                {
                    if (_window == null || !_visible) return;
                    double targetX = (screenX - _virtualLeft) / _dpiScaleX;
                    double targetY = (screenY - _virtualTop) / _dpiScaleY;

                    _cursorGroup.Visibility = Visibility.Visible;
                    double startX = _curX;
                    double startY = _curY;
                    if (double.IsNaN(startX) || double.IsNaN(startY))
                    {
                        startX = targetX;
                        startY = targetY;
                    }

                    double dist = Math.Sqrt(Math.Pow(targetX - startX, 2) + Math.Pow(targetY - startY, 2));
                    int durationMs = (int)Math.Max(90, Math.Min(260, dist * 0.35));

                    CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    DoubleAnimation ax = new DoubleAnimation(startX, targetX, new Duration(TimeSpan.FromMilliseconds(durationMs))) { EasingFunction = ease };
                    DoubleAnimation ay = new DoubleAnimation(startY, targetY, new Duration(TimeSpan.FromMilliseconds(durationMs))) { EasingFunction = ease };
                    _cursorGroup.BeginAnimation(Canvas.LeftProperty, ax);
                    _cursorGroup.BeginAnimation(Canvas.TopProperty, ay);
                    _curX = targetX;
                    _curY = targetY;

                    if (pulseClick)
                    {
                        DoubleAnimation op = new DoubleAnimation(0.95, 0.0, new Duration(TimeSpan.FromMilliseconds(360)));
                        op.BeginTime = TimeSpan.FromMilliseconds(durationMs);
                        _rippleRing.BeginAnimation(UIElement.OpacityProperty, op);
                    }
                }
                finally
                {
                    done.Set();
                }
            }));
            done.Wait(400);
            Thread.Sleep(110);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_dispatcher != null)
            {
                try
                {
                    _dispatcher.Invoke(new Action(delegate()
                    {
                        if (_window != null) _window.Close();
                    }));
                    _dispatcher.InvokeShutdown();
                }
                catch { }
            }
        }
    }
}
