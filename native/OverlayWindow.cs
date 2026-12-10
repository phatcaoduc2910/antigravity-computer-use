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
        private ScaleTransform _rippleScale;
        private System.Windows.Shapes.Path _cursorPointer;
        private Border _borderFrame;
        private Border _statusPill;
        private Border _pillIconWrap;
        private Ellipse _liveDot;
        private Border _pillDivider;
        private Border _escChip;
        private TextBlock _escText;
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

            // 1. Expressive Material You rounded screen frame with soft tonal breathing glow
            _borderFrame = new Border();
            _borderFrame.BorderThickness = new Thickness(5);
            _borderFrame.CornerRadius = new CornerRadius(28);
            _borderFrame.Margin = new Thickness(6);
            _borderFrame.Opacity = 0.82;
            root.Children.Add(_borderFrame);

            // 2. Top-center Material You full-pill status capsule
            _statusPill = new Border();
            _statusPill.HorizontalAlignment = HorizontalAlignment.Center;
            _statusPill.VerticalAlignment = VerticalAlignment.Top;
            _statusPill.Margin = new Thickness(0, 20, 0, 0);
            _statusPill.CornerRadius = new CornerRadius(26);
            _statusPill.Padding = new Thickness(8, 7, 10, 7);
            _statusPill.BorderThickness = new Thickness(1);

            StackPanel pillRow = new StackPanel();
            pillRow.Orientation = Orientation.Horizontal;
            pillRow.VerticalAlignment = VerticalAlignment.Center;

            _pillIconWrap = new Border();
            _pillIconWrap.Width = 30;
            _pillIconWrap.Height = 30;
            _pillIconWrap.CornerRadius = new CornerRadius(15);
            _pillIconWrap.Margin = new Thickness(0, 0, 9, 0);
            _pillIconWrap.VerticalAlignment = VerticalAlignment.Center;

            BitmapImage agyIcon = LoadEmbeddedAntigravityIcon();
            if (agyIcon != null)
            {
                Image iconImg = new Image();
                iconImg.Source = agyIcon;
                iconImg.Width = 20;
                iconImg.Height = 20;
                iconImg.HorizontalAlignment = HorizontalAlignment.Center;
                iconImg.VerticalAlignment = VerticalAlignment.Center;
                RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
                _pillIconWrap.Child = iconImg;
            }
            pillRow.Children.Add(_pillIconWrap);

            _liveDot = new Ellipse();
            _liveDot.Width = 8;
            _liveDot.Height = 8;
            _liveDot.Margin = new Thickness(0, 0, 8, 0);
            _liveDot.VerticalAlignment = VerticalAlignment.Center;
            pillRow.Children.Add(_liveDot);

            _statusText = new TextBlock();
            _statusText.Text = "Antigravity is using your computer";
            _statusText.FontFamily = new FontFamily("Segoe UI");
            _statusText.FontSize = 13;
            _statusText.FontWeight = FontWeights.SemiBold;
            _statusText.VerticalAlignment = VerticalAlignment.Center;
            pillRow.Children.Add(_statusText);

            _pillDivider = new Border();
            _pillDivider.Width = 1;
            _pillDivider.Height = 14;
            _pillDivider.Margin = new Thickness(12, 0, 10, 0);
            _pillDivider.VerticalAlignment = VerticalAlignment.Center;
            pillRow.Children.Add(_pillDivider);

            _escChip = new Border();
            _escChip.CornerRadius = new CornerRadius(14);
            _escChip.Padding = new Thickness(11, 4, 11, 4);
            _escChip.VerticalAlignment = VerticalAlignment.Center;

            _escText = new TextBlock();
            _escText.Text = "Esc · Cancel";
            _escText.FontFamily = new FontFamily("Segoe UI");
            _escText.FontSize = 11.5;
            _escText.FontWeight = FontWeights.SemiBold;
            _escChip.Child = _escText;
            pillRow.Children.Add(_escChip);

            _statusPill.Child = pillRow;
            root.Children.Add(_statusPill);

            // 3. Animated Material You rounded cursor + expanding tonal ripple
            _cursorCanvas = new Canvas();
            _cursorCanvas.IsHitTestVisible = false;

            _cursorGroup = new Canvas();
            _cursorGroup.Width = 48;
            _cursorGroup.Height = 48;
            _cursorGroup.Visibility = Visibility.Hidden;

            _rippleScale = new ScaleTransform(1.0, 1.0, 18, 18);
            _rippleRing = new Ellipse();
            _rippleRing.Width = 36;
            _rippleRing.Height = 36;
            _rippleRing.StrokeThickness = 2.5;
            _rippleRing.Opacity = 0.0;
            _rippleRing.RenderTransform = _rippleScale;
            Canvas.SetLeft(_rippleRing, -18);
            Canvas.SetTop(_rippleRing, -18);
            _cursorGroup.Children.Add(_rippleRing);

            _cursorPointer = new System.Windows.Shapes.Path();
            _cursorPointer.Data = Geometry.Parse("M 1,1 C 1,0 2.3,-0.4 3.1,0.3 L 18.5,13.5 C 19.3,14.2 18.9,15.5 17.8,15.7 L 10.6,16.9 L 13.8,23.5 C 14.2,24.3 13.8,25.3 13.0,25.7 L 11.4,26.4 C 10.6,26.8 9.6,26.4 9.2,25.6 L 6.0,19.0 L 2.7,22.5 C 1.9,23.3 1.0,22.8 1.0,21.7 Z");
            _cursorPointer.StrokeThickness = 2.0;
            _cursorPointer.StrokeLineJoin = PenLineJoin.Round;
            _cursorGroup.Children.Add(_cursorPointer);

            _cursorCanvas.Children.Add(_cursorGroup);
            root.Children.Add(_cursorCanvas);

            w.Content = root;

            ApplyPalette(MaterialTheme.LoadCurrent());

            DoubleAnimation breath = new DoubleAnimation(0.46, 0.90, new Duration(TimeSpan.FromSeconds(1.8)));
            breath.AutoReverse = true;
            breath.RepeatBehavior = RepeatBehavior.Forever;
            breath.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
            _borderFrame.BeginAnimation(UIElement.OpacityProperty, breath);

            DoubleAnimation dotPulse = new DoubleAnimation(0.45, 1.0, new Duration(TimeSpan.FromSeconds(0.95)));
            dotPulse.AutoReverse = true;
            dotPulse.RepeatBehavior = RepeatBehavior.Forever;
            dotPulse.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
            _liveDot.BeginAnimation(UIElement.OpacityProperty, dotPulse);

            w.SourceInitialized += delegate(object sender, EventArgs e)
            {
                WindowInteropHelper helper = new WindowInteropHelper(w);
                _hwnd = helper.Handle;

                long ex = Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE).ToInt64();
                ex |= Win32Native.WS_EX_TRANSPARENT | Win32Native.WS_EX_TOOLWINDOW | Win32Native.WS_EX_NOACTIVATE | Win32Native.WS_EX_LAYERED;
                Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, new IntPtr(ex));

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

        private void ApplyPalette(MaterialPalette p)
        {
            if (p == null) return;
            LinearGradientBrush frameGrad = p.CreateFrameGradient();
            _borderFrame.BorderBrush = frameGrad;
            _borderFrame.Effect = new DropShadowEffect
            {
                Color = p.Primary,
                BlurRadius = 24,
                ShadowDepth = 0,
                Opacity = p.IsLight ? 0.45 : 0.62
            };

            Color pillBg = Color.FromArgb(p.IsLight ? (byte)242 : (byte)238, p.SurfaceHigh.R, p.SurfaceHigh.G, p.SurfaceHigh.B);
            _statusPill.Background = new SolidColorBrush(pillBg);
            _statusPill.BorderBrush = p.Brush(p.OutlineVariant);
            _statusPill.Effect = new DropShadowEffect
            {
                Color = p.ShadowColor,
                BlurRadius = 24,
                ShadowDepth = 6,
                Opacity = p.ShadowOpacity
            };

            _pillIconWrap.Background = p.Brush(p.PrimaryContainer);
            _liveDot.Fill = p.Brush(p.Primary);
            _statusText.Foreground = p.Brush(p.OnSurface);
            _pillDivider.Background = p.Brush(p.OutlineVariant);
            _escChip.Background = p.Brush(p.SecondaryContainer);
            _escText.Foreground = p.Brush(p.OnSecondaryContainer);

            _rippleRing.Stroke = p.Brush(p.Primary);
            _rippleRing.Fill = new SolidColorBrush(Color.FromArgb(64, p.Primary.R, p.Primary.G, p.Primary.B));

            _cursorPointer.Fill = p.Brush(p.Primary);
            _cursorPointer.Stroke = p.Brush(p.OnPrimary);
            _cursorPointer.Effect = new DropShadowEffect
            {
                Color = p.ShadowColor,
                BlurRadius = 10,
                ShadowDepth = 2,
                Opacity = 0.55
            };
        }

        public void Show(string statusLabel)
        {
            if (_disposed || _dispatcher == null) return;
            _dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_window == null) return;
                ApplyPalette(MaterialTheme.LoadCurrent());

                if (!string.IsNullOrEmpty(statusLabel))
                {
                    _statusText.Text = statusLabel;
                }
                else
                {
                    _statusText.Text = "Antigravity is using your computer";
                }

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
                        TimeSpan delay = TimeSpan.FromMilliseconds(durationMs);
                        Duration rippleDur = new Duration(TimeSpan.FromMilliseconds(420));
                        CubicEase rippleEase = new CubicEase { EasingMode = EasingMode.EaseOut };

                        DoubleAnimation op = new DoubleAnimation(0.92, 0.0, rippleDur);
                        op.BeginTime = delay;
                        op.EasingFunction = rippleEase;
                        _rippleRing.BeginAnimation(UIElement.OpacityProperty, op);

                        DoubleAnimation sx = new DoubleAnimation(0.45, 1.85, rippleDur);
                        sx.BeginTime = delay;
                        sx.EasingFunction = rippleEase;
                        DoubleAnimation sy = new DoubleAnimation(0.45, 1.85, rippleDur);
                        sy.BeginTime = delay;
                        sy.EasingFunction = rippleEase;
                        _rippleScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
                        _rippleScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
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
