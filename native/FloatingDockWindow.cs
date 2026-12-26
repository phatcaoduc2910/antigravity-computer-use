using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AgyComputerUse
{
    internal sealed class FloatingDockWindow
    {
        private const double DockWidth = 356.0;
        private const double CompactHeight = 64.0;
        private const double ExpandedHeight = 222.0;
        private const double ScreenMargin = 20.0;
        private const int MaxFeedEntries = 5;
        private const int DefaultIdleHoldMs = 8000;

        private readonly Window _window;
        private readonly Border _card;
        private readonly Ellipse _statusDot;
        private readonly TextBlock _titleText;
        private readonly TextBlock _subtitleText;
        private readonly Button _expandButton;
        private readonly TextBlock _expandIcon;
        private readonly Button _stopButton;
        private readonly Button _dismissButton;
        private readonly Grid _drawerPanel;
        private readonly Border _drawerDivider;
        private readonly StackPanel _feedStack;
        private readonly Button _yieldToggleBtn;
        private readonly Border _yieldTrack;
        private readonly Ellipse _yieldThumb;
        private readonly TextBlock _yieldLabel;
        private readonly TextBlock _captureNote;

        private readonly DispatcherTimer _repinTimer;
        private readonly DispatcherTimer _idleHideTimer;
        private readonly List<string> _recentActions = new List<string>();
        private readonly Action _onStopRequested;
        private readonly Action<bool> _onMouseYieldToggled;

        private IntPtr _hwnd = IntPtr.Zero;
        private double _dpiScaleX = 1.0;
        private double _dpiScaleY = 1.0;
        private bool _visible = false;
        private bool _expanded = false;
        private bool _hiddenByUser = false;
        private bool _isIdleCompleted = false;
        private bool _isPausedWarning = false;
        private bool _hasCustomPosition = false;
        private bool _isDragging = false;
        private Point _dragStartMouseScreen;
        private double _dragStartLeft;
        private double _dragStartTop;
        private int _actionCount = 0;
        private int _repinCount = 0;
        private bool _passThroughActive = false;
        private MaterialPalette _palette;

        public IntPtr Hwnd { get { return _hwnd; } }
        public bool IsVisible { get { return _visible; } }
        public int RepinCount { get { return _repinCount; } }
        public string Mode
        {
            get
            {
                if (_hiddenByUser || !_visible) return "hidden";
                return _expanded ? "expanded" : "compact";
            }
        }

        public FloatingDockWindow(Action onStopRequested, Action<bool> onMouseYieldToggled)
        {
            _onStopRequested = onStopRequested;
            _onMouseYieldToggled = onMouseYieldToggled;

            _window = new Window();
            _window.Title = "Antigravity Computer Use Dock";
            _window.WindowStyle = WindowStyle.None;
            _window.AllowsTransparency = true;
            _window.Background = Brushes.Transparent;
            _window.Topmost = true;
            _window.ShowInTaskbar = false;
            _window.ShowActivated = false;
            _window.ResizeMode = ResizeMode.NoResize;
            _window.Width = DockWidth + 28;
            _window.Height = CompactHeight + 28;

            Grid outer = new Grid();
            outer.Margin = new Thickness(14);

            _card = new Border();
            _card.CornerRadius = new CornerRadius(14);
            _card.BorderThickness = new Thickness(1);
            _card.Padding = new Thickness(14, 5, 10, 10);
            _card.SnapsToDevicePixels = true;

            DockPanel layout = new DockPanel();
            layout.LastChildFill = true;
            layout.ClipToBounds = true;

            // Header row (always visible in both compact and expanded states)
            Grid header = new Grid();
            header.Height = 52;
            header.Background = Brushes.Transparent;
            header.Cursor = Cursors.SizeAll;
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            DockPanel.SetDock(header, Dock.Top);

            header.MouseLeftButtonDown += OnHeaderMouseDown;
            header.MouseMove += OnHeaderMouseMove;
            header.MouseLeftButtonUp += OnHeaderMouseUp;

            // Brand icon + live indicator dot
            Grid iconHost = new Grid();
            iconHost.Width = 32;
            iconHost.Height = 30;
            iconHost.Margin = new Thickness(0, 0, 10, 0);
            iconHost.VerticalAlignment = VerticalAlignment.Center;

            BitmapImage agyIcon = OverlayController.LoadEmbeddedAntigravityIcon();
            if (agyIcon != null)
            {
                Image img = new Image();
                img.Source = agyIcon;
                img.Width = 26;
                img.Height = 26;
                img.HorizontalAlignment = HorizontalAlignment.Left;
                img.VerticalAlignment = VerticalAlignment.Center;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconHost.Children.Add(img);
            }
            _statusDot = new Ellipse();
            _statusDot.Width = 10;
            _statusDot.Height = 10;
            _statusDot.StrokeThickness = 1.8;
            _statusDot.HorizontalAlignment = HorizontalAlignment.Right;
            _statusDot.VerticalAlignment = VerticalAlignment.Bottom;
            _statusDot.Margin = new Thickness(0, 0, 1, 1);
            iconHost.Children.Add(_statusDot);

            Grid.SetColumn(iconHost, 0);
            header.Children.Add(iconHost);

            // Title & live action subtitle
            StackPanel titleCol = new StackPanel();
            titleCol.VerticalAlignment = VerticalAlignment.Center;
            titleCol.Margin = new Thickness(0, 0, 8, 0);

            _titleText = new TextBlock();
            _titleText.Text = "Antigravity";
            _titleText.FontFamily = new FontFamily("Segoe UI");
            _titleText.FontSize = 13;
            _titleText.FontWeight = FontWeights.SemiBold;
            _titleText.TextTrimming = TextTrimming.CharacterEllipsis;
            titleCol.Children.Add(_titleText);

            _subtitleText = new TextBlock();
            _subtitleText.Text = "Controlling Windows desktop";
            _subtitleText.FontFamily = new FontFamily("Segoe UI");
            _subtitleText.FontSize = 12;
            _subtitleText.Margin = new Thickness(0, 1, 0, 0);
            _subtitleText.TextTrimming = TextTrimming.CharacterEllipsis;
            titleCol.Children.Add(_subtitleText);

            Grid.SetColumn(titleCol, 1);
            header.Children.Add(titleCol);

            // Action controls (Expand/Collapse + Stop or Dismiss)
            StackPanel controls = new StackPanel();
            controls.Orientation = Orientation.Horizontal;
            controls.VerticalAlignment = VerticalAlignment.Center;

            _expandIcon = new TextBlock();
            _expandIcon.Text = "\uE70D";
            _expandIcon.FontFamily = new FontFamily("Segoe MDL2 Assets");
            _expandIcon.FontSize = 10;
            _expandIcon.VerticalAlignment = VerticalAlignment.Center;
            _expandIcon.HorizontalAlignment = HorizontalAlignment.Center;

            _expandButton = CreateSmallIconButton(_expandIcon, "Expand / Collapse");
            _expandButton.Margin = new Thickness(0, 0, 6, 0);
            _expandButton.Click += delegate
            {
                SetExpanded(!_expanded, true);
            };
            controls.Children.Add(_expandButton);

            _stopButton = CreateCompactButton("Stop", "Stop immediately (Esc)");
            _stopButton.Click += delegate
            {
                if (_onStopRequested != null) _onStopRequested();
            };
            controls.Children.Add(_stopButton);

            TextBlock dismissGlyph = new TextBlock();
            dismissGlyph.Text = "\uE711";
            dismissGlyph.FontFamily = new FontFamily("Segoe MDL2 Assets");
            dismissGlyph.FontSize = 11;
            _dismissButton = CreateSmallIconButton(dismissGlyph, "Dismiss");
            _dismissButton.Visibility = Visibility.Collapsed;
            _dismissButton.Click += delegate
            {
                HideImmediate();
            };
            controls.Children.Add(_dismissButton);

            Grid.SetColumn(controls, 2);
            header.Children.Add(controls);

            layout.Children.Add(header);

            // Expandable drawer with live action feed and mouse-yield toggle
            _drawerPanel = new Grid();
            _drawerPanel.Visibility = Visibility.Collapsed;
            _drawerPanel.Margin = new Thickness(0, 6, 0, 0);
            _drawerPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _drawerPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _drawerPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _drawerDivider = new Border();
            _drawerDivider.Height = 1;
            _drawerDivider.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(_drawerDivider, 0);
            _drawerPanel.Children.Add(_drawerDivider);

            _feedStack = new StackPanel();
            _feedStack.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetRow(_feedStack, 1);
            _drawerPanel.Children.Add(_feedStack);

            Grid footer = new Grid();
            footer.Margin = new Thickness(0, 8, 0, 0);
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _yieldTrack = new Border();
            _yieldTrack.Width = 28;
            _yieldTrack.Height = 16;
            _yieldTrack.CornerRadius = new CornerRadius(8);
            _yieldTrack.BorderThickness = new Thickness(1);
            _yieldTrack.Margin = new Thickness(0, 0, 8, 0);
            _yieldThumb = new Ellipse();
            _yieldThumb.Width = 8;
            _yieldThumb.Height = 8;
            _yieldThumb.Margin = new Thickness(3, 0, 3, 0);
            _yieldTrack.Child = _yieldThumb;

            _yieldLabel = new TextBlock();
            _yieldLabel.Text = "Yield mouse";
            _yieldLabel.VerticalAlignment = VerticalAlignment.Center;

            StackPanel yieldRow = new StackPanel();
            yieldRow.Orientation = Orientation.Horizontal;
            yieldRow.Children.Add(_yieldTrack);
            yieldRow.Children.Add(_yieldLabel);

            _yieldToggleBtn = CreateCompactButton(yieldRow, "Pause AI automatically when you move the mouse");
            _yieldToggleBtn.Background = Brushes.Transparent;
            _yieldToggleBtn.FontWeight = FontWeights.Normal;
            _yieldToggleBtn.Padding = new Thickness(0, 4, 8, 4);
            _yieldToggleBtn.MinHeight = 24;
            _yieldToggleBtn.Click += delegate
            {
                bool next = !InputMonitor.IsMouseYieldEnabled;
                if (_onMouseYieldToggled != null) _onMouseYieldToggled(next);
                RefreshYieldBadge();
            };
            Grid.SetColumn(_yieldToggleBtn, 0);
            footer.Children.Add(_yieldToggleBtn);

            _captureNote = new TextBlock();
            _captureNote.Text = "Hidden from capture";
            _captureNote.FontFamily = new FontFamily("Segoe UI");
            _captureNote.FontSize = 11;
            _captureNote.Margin = new Thickness(0, 0, 4, 0);
            _captureNote.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_captureNote, 2);
            footer.Children.Add(_captureNote);

            Grid.SetRow(footer, 2);
            _drawerPanel.Children.Add(footer);

            layout.Children.Add(_drawerPanel);
            _card.Child = layout;
            outer.Children.Add(_card);
            _window.Content = outer;

            ApplyPalette(MaterialTheme.LoadCurrent());
            StartStatusDotPulse();

            _repinTimer = new DispatcherTimer();
            _repinTimer.Interval = TimeSpan.FromMilliseconds(750);
            _repinTimer.Tick += delegate
            {
                if (_visible && !_passThroughActive)
                {
                    RepinIfNeeded(IntPtr.Zero);
                }
            };

            _idleHideTimer = new DispatcherTimer();
            _idleHideTimer.Tick += delegate
            {
                _idleHideTimer.Stop();
                if (_isIdleCompleted && !_window.IsMouseOver)
                {
                    HideImmediate();
                }
                else if (_isIdleCompleted)
                {
                    // Keep visible while hovered; re-check shortly after mouse leaves
                    _idleHideTimer.Interval = TimeSpan.FromMilliseconds(2500);
                    _idleHideTimer.Start();
                }
            };

            _window.MouseEnter += delegate
            {
                if (_isIdleCompleted && _idleHideTimer.IsEnabled)
                {
                    _idleHideTimer.Stop();
                }
            };

            _window.MouseLeave += delegate
            {
                if (_isIdleCompleted && _visible && !_idleHideTimer.IsEnabled)
                {
                    int holdMs = ReadIdleHoldMs();
                    if (holdMs > 0)
                    {
                        _idleHideTimer.Interval = TimeSpan.FromMilliseconds(Math.Min(holdMs, 4000));
                        _idleHideTimer.Start();
                    }
                }
            };

            _window.LocationChanged += delegate { PublishBoundsToInputMonitor(); };
            _window.SizeChanged += delegate { PublishBoundsToInputMonitor(); };

            _window.SourceInitialized += delegate
            {
                WindowInteropHelper helper = new WindowInteropHelper(_window);
                _hwnd = helper.Handle;

                long ex = Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE).ToInt64();
                ex |= Win32Native.WS_EX_TOOLWINDOW | Win32Native.WS_EX_NOACTIVATE | Win32Native.WS_EX_LAYERED;
                Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, new IntPtr(ex));
                Win32Native.SetWindowDisplayAffinity(_hwnd, Win32Native.WDA_EXCLUDEFROMCAPTURE);

                UpdateDpiScale();
                PositionDefaultOnActiveMonitor();
            };

            // Initialize Win32 handle silently without flashing
            _window.Left = -32000;
            _window.Top = -32000;
            _window.Opacity = 0;
            _window.Show();
            _window.Hide();
            _window.Opacity = 1.0;
        }

        private static int ReadIdleHoldMs()
        {
            string raw = Environment.GetEnvironmentVariable("AGY_CUA_DOCK_IDLE_MS");
            int val;
            if (!string.IsNullOrEmpty(raw) && int.TryParse(raw.Trim(), out val))
            {
                return Math.Max(0, Math.Min(600000, val));
            }
            return DefaultIdleHoldMs;
        }

        private static Button CreateSmallIconButton(UIElement content, string tooltip)
        {
            Button btn = new Button();
            btn.Content = content;
            btn.Width = 28;
            btn.Height = 28;
            btn.ToolTip = tooltip;
            btn.Cursor = Cursors.Hand;
            btn.BorderThickness = new Thickness(0);
            btn.Focusable = false;
            btn.SnapsToDevicePixels = true;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "ButtonBg";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            return btn;
        }

        private static Button CreateCompactButton(object content, string tooltip)
        {
            Button btn = new Button();
            btn.Content = content;
            btn.ToolTip = tooltip;
            btn.Padding = new Thickness(12, 5, 12, 5);
            btn.MinHeight = 28;
            btn.FontFamily = new FontFamily("Segoe UI");
            btn.FontSize = 12;
            btn.FontWeight = FontWeights.SemiBold;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;
            btn.SnapsToDevicePixels = true;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "ButtonBg";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            return btn;
        }

        private void StartStatusDotPulse()
        {
            DoubleAnimation pulse = new DoubleAnimation(0.45, 1.0, new Duration(TimeSpan.FromSeconds(0.95)));
            pulse.AutoReverse = true;
            pulse.RepeatBehavior = RepeatBehavior.Forever;
            pulse.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
            _statusDot.BeginAnimation(UIElement.OpacityProperty, pulse);
        }

        private void StopStatusDotPulse()
        {
            _statusDot.BeginAnimation(UIElement.OpacityProperty, null);
            _statusDot.Opacity = 1.0;
        }

        public void ApplyPalette(MaterialPalette p)
        {
            if (p == null) return;
            _palette = p;

            Color cardBg = Color.FromArgb(p.IsLight ? (byte)250 : (byte)248, p.Surface.R, p.Surface.G, p.Surface.B);
            _card.Background = new SolidColorBrush(cardBg);
            _card.BorderBrush = p.Brush(p.OutlineVariant);
            _card.Effect = new DropShadowEffect
            {
                Color = p.ShadowColor,
                BlurRadius = 14,
                ShadowDepth = 2,
                Opacity = p.ShadowOpacity
            };

            _statusDot.Stroke = new SolidColorBrush(cardBg);
            UpdateStatusDotColor();

            _titleText.Foreground = p.Brush(p.OnSurface);
            _subtitleText.Foreground = p.Brush(p.OnSurfaceVariant);

            _expandButton.Background = Brushes.Transparent;
            _expandIcon.Foreground = p.Brush(p.OnSurfaceVariant);

            _stopButton.Background = p.Brush(p.ErrorContainer);
            _stopButton.Foreground = p.Brush(p.OnErrorContainer);

            _dismissButton.Background = Brushes.Transparent;
            _dismissButton.Foreground = p.Brush(p.OnSurfaceVariant);

            _drawerDivider.Background = p.Brush(p.OutlineVariant);
            _captureNote.Foreground = p.Brush(p.OnSurfaceVariant);

            RefreshYieldBadge();
            RenderFeed();
        }

        private void UpdateStatusDotColor()
        {
            if (_palette == null) return;
            if (_isPausedWarning)
            {
                _statusDot.Fill = new SolidColorBrush(Color.FromRgb(245, 166, 35));
            }
            else if (_isIdleCompleted)
            {
                _statusDot.Fill = _palette.Brush(_palette.Success);
            }
            else
            {
                _statusDot.Fill = _palette.Brush(_palette.Primary);
            }
        }

        public void RefreshYieldBadge()
        {
            if (_palette == null) return;
            bool on = InputMonitor.IsMouseYieldEnabled;
            _yieldTrack.Background = on ? _palette.Brush(_palette.Primary) : Brushes.Transparent;
            _yieldTrack.BorderBrush = _palette.Brush(on ? _palette.Primary : _palette.OnSurfaceVariant);
            _yieldThumb.Fill = _palette.Brush(on ? _palette.OnPrimary : _palette.OnSurfaceVariant);
            _yieldThumb.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            _yieldToggleBtn.Foreground = _palette.Brush(_palette.OnSurface);
            System.Windows.Automation.AutomationProperties.SetName(_yieldToggleBtn, on ? "Yield mouse: on" : "Yield mouse: off");
        }

        public void ShowActive(string targetLabel, MaterialPalette palette)
        {
            _idleHideTimer.Stop();
            _isIdleCompleted = false;
            _isPausedWarning = false;
            _hiddenByUser = false;

            ApplyPalette(palette ?? MaterialTheme.LoadCurrent());
            StartStatusDotPulse();

            string heading = string.IsNullOrEmpty(targetLabel)
                ? "Antigravity Computer Use"
                : targetLabel;
            _titleText.Text = heading;

            _stopButton.Visibility = Visibility.Visible;
            _dismissButton.Visibility = Visibility.Collapsed;

            UpdateDpiScale();
            if (!_hasCustomPosition)
            {
                PositionDefaultOnActiveMonitor();
            }

            if (!_visible)
            {
                _visible = true;
                _window.Opacity = 1.0;
                _window.Show();
                _repinTimer.Start();
            }

            bool repinned;
            Win32Native.EnsureTopmostAndExcluded(_hwnd, IntPtr.Zero, out repinned);
            if (repinned) _repinCount++;
            PublishBoundsToInputMonitor();
        }

        public void RecordAction(string actionSummary)
        {
            if (string.IsNullOrEmpty(actionSummary)) return;
            _actionCount++;
            _isPausedWarning = false;
            UpdateStatusDotColor();

            string clean = actionSummary.Replace("\r", " ").Replace("\n", " ").Trim();
            if (clean.Length > 68) clean = clean.Substring(0, 65) + "...";
            _subtitleText.Text = clean;

            string stamped = DateTime.Now.ToString("HH:mm:ss") + "  " + clean;
            _recentActions.Insert(0, stamped);
            while (_recentActions.Count > MaxFeedEntries)
            {
                _recentActions.RemoveAt(_recentActions.Count - 1);
            }
            RenderFeed();
        }

        public void ShowPausedWarning(string reason)
        {
            if (!_visible) return;
            _isPausedWarning = true;
            UpdateStatusDotColor();
            if (string.Equals(reason, "person_moved_the_pointer", StringComparison.Ordinal))
            {
                _subtitleText.Text = "Paused · You moved the mouse";
            }
            else
            {
                _subtitleText.Text = "Paused · User input detected";
            }
        }

        public void EnterIdleHold()
        {
            if (!_visible) return;
            int holdMs = ReadIdleHoldMs();
            if (holdMs <= 0)
            {
                HideImmediate();
                return;
            }

            _isIdleCompleted = true;
            _isPausedWarning = false;
            StopStatusDotPulse();
            UpdateStatusDotColor();

            _titleText.Text = "Antigravity · Done";
            _subtitleText.Text = _actionCount > 0
                ? ("Completed (" + _actionCount + " action" + (_actionCount == 1 ? "" : "s") + ")")
                : "Ready";

            _stopButton.Visibility = Visibility.Collapsed;
            _dismissButton.Visibility = Visibility.Visible;

            _idleHideTimer.Stop();
            _idleHideTimer.Interval = TimeSpan.FromMilliseconds(holdMs);
            _idleHideTimer.Start();
        }

        public void HideImmediate()
        {
            _idleHideTimer.Stop();
            _repinTimer.Stop();
            _visible = false;
            _isIdleCompleted = false;
            _isPausedWarning = false;
            _actionCount = 0;
            _recentActions.Clear();
            SetPassThrough(false);
            _window.Hide();
            InputMonitor.SetDockBounds(false, 0, 0, 0, 0);
        }

        public void SetMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "hidden" || m == "hide")
            {
                _hiddenByUser = true;
                HideImmediate();
                return;
            }
            _hiddenByUser = false;
            if (m == "expanded" || m == "grown")
            {
                SetExpanded(true, true);
            }
            else
            {
                SetExpanded(false, true);
            }
        }

        public void SetExpanded(bool expanded, bool animate)
        {
            _expanded = expanded;
            _expandIcon.Text = expanded ? "\uE70E" : "\uE70D";
            _drawerPanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            if (expanded) RenderFeed();

            double targetHeight = (expanded ? ExpandedHeight : CompactHeight) + 28;
            if (!animate || !_visible)
            {
                _window.BeginAnimation(FrameworkElement.HeightProperty, null);
                _window.Height = targetHeight;
                ClampInsideWorkArea(targetHeight);
                PublishBoundsToInputMonitor();
                return;
            }

            double curHeight = _window.ActualHeight > 10 ? _window.ActualHeight : _window.Height;
            ClampInsideWorkArea(targetHeight);
            DoubleAnimation anim = new DoubleAnimation(curHeight, targetHeight, new Duration(TimeSpan.FromMilliseconds(220)));
            anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut };
            anim.Completed += delegate
            {
                _window.BeginAnimation(FrameworkElement.HeightProperty, null);
                _window.Height = targetHeight;
                PublishBoundsToInputMonitor();
            };
            _window.BeginAnimation(FrameworkElement.HeightProperty, anim);
        }

        public bool RepinIfNeeded(IntPtr overlayHwnd)
        {
            if (_hwnd == IntPtr.Zero || !_visible) return false;
            bool repinned;
            Win32Native.EnsureTopmostAndExcluded(_hwnd, overlayHwnd, out repinned);
            if (repinned) _repinCount++;
            return repinned;
        }

        public bool IsExcludedFromCapture()
        {
            return _hwnd != IntPtr.Zero && Win32Native.IsWindowExcludedFromCapture(_hwnd);
        }

        public void EnsureExcludedBeforeCapture()
        {
            if (_hwnd == IntPtr.Zero) return;
            Win32Native.SetWindowDisplayAffinity(_hwnd, Win32Native.WDA_EXCLUDEFROMCAPTURE);
        }

        public bool ContainsPhysicalPoint(int screenX, int screenY)
        {
            if (!_visible || _hwnd == IntPtr.Zero) return false;
            Win32Native.RECT r;
            if (!Win32Native.GetWindowRect(_hwnd, out r)) return false;
            return screenX >= r.Left && screenX <= r.Right && screenY >= r.Top && screenY <= r.Bottom;
        }

        public void SetPassThrough(bool enabled)
        {
            if (_hwnd == IntPtr.Zero || _passThroughActive == enabled) return;
            _passThroughActive = enabled;
            long ex = Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE).ToInt64();
            if (enabled)
            {
                ex |= Win32Native.WS_EX_TRANSPARENT;
                Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, new IntPtr(ex));
                if (_visible) _window.Opacity = 0.30;
            }
            else
            {
                ex &= ~((long)Win32Native.WS_EX_TRANSPARENT);
                Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, new IntPtr(ex));
                if (_visible) _window.Opacity = 1.0;
            }
        }

        public void Close()
        {
            _idleHideTimer.Stop();
            _repinTimer.Stop();
            InputMonitor.SetDockBounds(false, 0, 0, 0, 0);
            _window.Close();
        }

        private void RenderFeed()
        {
            if (_feedStack == null || _palette == null) return;
            _feedStack.Children.Clear();

            if (_recentActions.Count == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = "No actions recorded in this turn yet.";
                empty.FontFamily = new FontFamily("Segoe UI");
                empty.FontSize = 12;
                empty.Foreground = _palette.Brush(_palette.OnSurfaceVariant);
                empty.Margin = new Thickness(2, 4, 2, 4);
                _feedStack.Children.Add(empty);
                return;
            }

            for (int i = 0; i < _recentActions.Count; i++)
            {
                TextBlock row = new TextBlock();
                row.Text = _recentActions[i];
                row.FontFamily = new FontFamily("Consolas");
                row.FontSize = 11;
                row.Margin = new Thickness(2, 2, 2, 2);
                row.TextTrimming = TextTrimming.CharacterEllipsis;
                row.Foreground = i == 0 ? _palette.Brush(_palette.OnSurface) : _palette.Brush(_palette.OnSurfaceVariant);
                _feedStack.Children.Add(row);
            }
        }

        private void UpdateDpiScale()
        {
            PresentationSource ps = PresentationSource.FromVisual(_window);
            if (ps != null && ps.CompositionTarget != null)
            {
                _dpiScaleX = ps.CompositionTarget.TransformToDevice.M11;
                _dpiScaleY = ps.CompositionTarget.TransformToDevice.M22;
            }
        }

        private Win32Native.RECT GetActiveMonitorWorkArea()
        {
            Win32Native.POINT pt;
            Win32Native.GetCursorPos(out pt);
            IntPtr hMon = Win32Native.MonitorFromPoint(pt, 2);
            Win32Native.MONITORINFO mi = new Win32Native.MONITORINFO();
            mi.cbSize = (uint)Marshal.SizeOf(typeof(Win32Native.MONITORINFO));
            if (hMon != IntPtr.Zero && Win32Native.GetMonitorInfoW(hMon, ref mi))
            {
                return mi.rcWork;
            }
            Win32Native.RECT fallback = new Win32Native.RECT();
            fallback.Left = 0;
            fallback.Top = 0;
            fallback.Right = Math.Max(800, Win32Native.GetSystemMetrics(Win32Native.SM_CXVIRTUALSCREEN));
            fallback.Bottom = Math.Max(600, Win32Native.GetSystemMetrics(Win32Native.SM_CYVIRTUALSCREEN));
            return fallback;
        }

        private void PositionDefaultOnActiveMonitor()
        {
            Win32Native.RECT work = GetActiveMonitorWorkArea();
            double workRightDip = work.Right / _dpiScaleX;
            double workTopDip = work.Top / _dpiScaleY;
            _window.Left = workRightDip - _window.Width - (ScreenMargin - 14);
            _window.Top = workTopDip + (ScreenMargin - 14);
        }

        private void ClampInsideWorkArea(double targetHeight)
        {
            Win32Native.RECT work = GetActiveMonitorWorkArea();
            double minLeft = work.Left / _dpiScaleX - 10;
            double maxLeft = work.Right / _dpiScaleX - _window.Width + 10;
            double minTop = work.Top / _dpiScaleY - 10;
            double maxTop = work.Bottom / _dpiScaleY - targetHeight + 10;

            if (_window.Left < minLeft) _window.Left = minLeft;
            if (_window.Left > maxLeft) _window.Left = maxLeft;
            if (_window.Top < minTop) _window.Top = minTop;
            if (_window.Top > maxTop) _window.Top = maxTop;
        }

        private void PublishBoundsToInputMonitor()
        {
            if (!_visible || _hwnd == IntPtr.Zero)
            {
                InputMonitor.SetDockBounds(false, 0, 0, 0, 0);
                return;
            }
            Win32Native.RECT r;
            if (Win32Native.GetWindowRect(_hwnd, out r))
            {
                InputMonitor.SetDockBounds(true, r.Left, r.Top, r.Right, r.Bottom);
            }
        }

        private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            Win32Native.POINT pt;
            if (!Win32Native.GetCursorPos(out pt)) return;
            _isDragging = true;
            InputMonitor.SetDockDragging(true);
            _dragStartMouseScreen = new Point(pt.X, pt.Y);
            _dragStartLeft = _window.Left;
            _dragStartTop = _window.Top;
            ((UIElement)sender).CaptureMouse();
            e.Handled = true;
        }

        private void OnHeaderMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;
            Win32Native.POINT pt;
            if (!Win32Native.GetCursorPos(out pt)) return;
            double dx = (pt.X - _dragStartMouseScreen.X) / _dpiScaleX;
            double dy = (pt.Y - _dragStartMouseScreen.Y) / _dpiScaleY;
            _window.Left = _dragStartLeft + dx;
            _window.Top = _dragStartTop + dy;
            _hasCustomPosition = true;
            PublishBoundsToInputMonitor();
        }

        private void OnHeaderMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            ((UIElement)sender).ReleaseMouseCapture();
            PublishBoundsToInputMonitor();
            InputMonitor.SetDockDragging(false);
            e.Handled = true;
        }
    }
}
