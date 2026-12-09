using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AgyComputerUse
{
    internal static class ApprovalDialog
    {
        public static Dictionary<string, object> Show(
            Dispatcher uiDispatcher,
            string appId,
            string displayName,
            string exePath,
            string publisher,
            string riskLevel,
            bool allowPersistent)
        {
            Dictionary<string, object> result = new Dictionary<string, object>();
            result["action"] = "decline";
            result["persist"] = "session";

            if (uiDispatcher == null) return result;

            ManualResetEventSlim done = new ManualResetEventSlim(false);
            uiDispatcher.BeginInvoke(new Action(delegate()
            {
                try
                {
                    string action = "decline";
                    string persist = "session";

                    Window dlg = new Window();
                    dlg.Title = "Antigravity Computer Use - App Approval";
                    dlg.Width = 460;
                    dlg.SizeToContent = SizeToContent.Height;
                    dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    dlg.WindowStyle = WindowStyle.None;
                    dlg.AllowsTransparency = true;
                    dlg.Background = System.Windows.Media.Brushes.Transparent;
                    dlg.Topmost = true;
                    dlg.ResizeMode = ResizeMode.NoResize;

                    LinearGradientBrush accentBrush = new LinearGradientBrush();
                    accentBrush.StartPoint = new System.Windows.Point(0, 0);
                    accentBrush.EndPoint = new System.Windows.Point(1, 0);
                    accentBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(66, 133, 244), 0.0));
                    accentBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(52, 168, 83), 0.45));
                    accentBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(251, 188, 4), 0.75));
                    accentBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(234, 67, 53), 1.0));

                    Border card = new Border();
                    card.Margin = new Thickness(16);
                    card.CornerRadius = new CornerRadius(16);
                    card.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 25, 34));
                    card.BorderBrush = accentBrush;
                    card.BorderThickness = new Thickness(1.6);
                    card.Padding = new Thickness(22);
                    card.Effect = new DropShadowEffect
                    {
                        Color = Colors.Black,
                        BlurRadius = 24,
                        ShadowDepth = 6,
                        Opacity = 0.65
                    };

                    StackPanel stack = new StackPanel();

                    // Header row: Antigravity icon + title + risk badge
                    DockPanel header = new DockPanel();
                    header.Margin = new Thickness(0, 0, 0, 14);

                    BitmapImage agyIcon = OverlayController.LoadEmbeddedAntigravityIcon();
                    if (agyIcon != null)
                    {
                        System.Windows.Controls.Image logo = new System.Windows.Controls.Image();
                        logo.Source = agyIcon;
                        logo.Width = 28;
                        logo.Height = 28;
                        logo.Margin = new Thickness(0, 0, 10, 0);
                        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
                        DockPanel.SetDock(logo, Dock.Left);
                        header.Children.Add(logo);
                    }

                    bool isHighRisk = string.Equals(riskLevel, "high", StringComparison.OrdinalIgnoreCase);
                    Border badge = new Border();
                    badge.CornerRadius = new CornerRadius(8);
                    badge.Padding = new Thickness(8, 3, 8, 3);
                    badge.VerticalAlignment = VerticalAlignment.Center;
                    badge.Background = isHighRisk
                        ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(65, 234, 67, 53))
                        : new SolidColorBrush(System.Windows.Media.Color.FromArgb(55, 66, 133, 244));
                    TextBlock badgeText = new TextBlock();
                    badgeText.Text = isHighRisk ? "HIGH RISK" : "APP ACCESS";
                    badgeText.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    badgeText.FontSize = 10.5;
                    badgeText.FontWeight = FontWeights.Bold;
                    badgeText.Foreground = isHighRisk
                        ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 138, 128))
                        : new SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 180, 248));
                    badge.Child = badgeText;
                    DockPanel.SetDock(badge, Dock.Right);
                    header.Children.Add(badge);

                    TextBlock title = new TextBlock();
                    title.Text = "Allow Antigravity to control this app?";
                    title.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(244, 247, 254));
                    title.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    title.FontSize = 15.5;
                    title.FontWeight = FontWeights.SemiBold;
                    title.VerticalAlignment = VerticalAlignment.Center;
                    header.Children.Add(title);
                    stack.Children.Add(header);

                    // Target app details box
                    Border infoBox = new Border();
                    infoBox.CornerRadius = new CornerRadius(10);
                    infoBox.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 34, 46));
                    infoBox.Padding = new Thickness(14);
                    infoBox.Margin = new Thickness(0, 0, 0, 16);

                    DockPanel appRow = new DockPanel();
                    BitmapSource appIconSrc = TryExtractAppIcon(exePath);
                    if (appIconSrc != null)
                    {
                        System.Windows.Controls.Image appImg = new System.Windows.Controls.Image();
                        appImg.Source = appIconSrc;
                        appImg.Width = 36;
                        appImg.Height = 36;
                        appImg.Margin = new Thickness(0, 0, 12, 0);
                        DockPanel.SetDock(appImg, Dock.Left);
                        appRow.Children.Add(appImg);
                    }

                    StackPanel details = new StackPanel();
                    TextBlock appTitle = new TextBlock();
                    appTitle.Text = string.IsNullOrEmpty(displayName) ? appId : displayName;
                    appTitle.Foreground = System.Windows.Media.Brushes.White;
                    appTitle.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    appTitle.FontSize = 14;
                    appTitle.FontWeight = FontWeights.SemiBold;
                    details.Children.Add(appTitle);

                    TextBlock pubTxt = new TextBlock();
                    pubTxt.Text = "Publisher: " + (string.IsNullOrEmpty(publisher) ? "Unknown" : publisher);
                    pubTxt.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(166, 178, 200));
                    pubTxt.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    pubTxt.FontSize = 11.5;
                    pubTxt.Margin = new Thickness(0, 3, 0, 0);
                    details.Children.Add(pubTxt);

                    if (!string.IsNullOrEmpty(exePath))
                    {
                        TextBlock pathTxt = new TextBlock();
                        pathTxt.Text = exePath;
                        pathTxt.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(126, 138, 160));
                        pathTxt.FontFamily = new System.Windows.Media.FontFamily("Consolas");
                        pathTxt.FontSize = 10.5;
                        pathTxt.TextWrapping = TextWrapping.Wrap;
                        pathTxt.Margin = new Thickness(0, 4, 0, 0);
                        details.Children.Add(pathTxt);
                    }

                    appRow.Children.Add(details);
                    infoBox.Child = appRow;
                    stack.Children.Add(infoBox);

                    TextBlock note = new TextBlock();
                    note.Text = "Antigravity can view screenshots, read UI Automation elements, and send input to this app. Press physical Esc at any time to stop.";
                    note.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(178, 188, 208));
                    note.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    note.FontSize = 12;
                    note.TextWrapping = TextWrapping.Wrap;
                    note.Margin = new Thickness(0, 0, 0, 18);
                    stack.Children.Add(note);

                    // Action buttons
                    StackPanel btnRow = new StackPanel();
                    btnRow.Orientation = Orientation.Horizontal;
                    btnRow.HorizontalAlignment = HorizontalAlignment.Right;

                    Button denyBtn = MakeButton("Deny", ColorFromRgb(50, 56, 72), Colors.White);
                    denyBtn.Click += delegate { action = "decline"; persist = "session"; dlg.Close(); };
                    btnRow.Children.Add(denyBtn);

                    Button sessionBtn = MakeButton("Allow once", ColorFromRgb(66, 133, 244), Colors.White);
                    sessionBtn.Margin = new Thickness(8, 0, 0, 0);
                    sessionBtn.Click += delegate { action = "accept"; persist = "session"; dlg.Close(); };
                    btnRow.Children.Add(sessionBtn);

                    if (allowPersistent)
                    {
                        Button alwaysBtn = MakeButton("Always allow", ColorFromRgb(52, 168, 83), Colors.White);
                        alwaysBtn.Margin = new Thickness(8, 0, 0, 0);
                        alwaysBtn.Click += delegate { action = "accept"; persist = "always"; dlg.Close(); };
                        btnRow.Children.Add(alwaysBtn);
                    }

                    stack.Children.Add(btnRow);
                    card.Child = stack;
                    dlg.Content = card;

                    dlg.MouseLeftButtonDown += delegate { try { dlg.DragMove(); } catch { } };
                    dlg.KeyDown += delegate(object s, System.Windows.Input.KeyEventArgs ke)
                    {
                        if (ke.Key == System.Windows.Input.Key.Escape)
                        {
                            action = "decline";
                            dlg.Close();
                        }
                    };

                    dlg.ShowDialog();
                    result["action"] = action;
                    result["persist"] = persist;
                }
                catch
                {
                    result["action"] = "decline";
                    result["persist"] = "session";
                }
                finally
                {
                    done.Set();
                }
            }));

            done.Wait(300000);
            return result;
        }

        private static System.Windows.Media.Color ColorFromRgb(byte r, byte g, byte b)
        {
            return System.Windows.Media.Color.FromRgb(r, g, b);
        }

        private static Button MakeButton(string text, System.Windows.Media.Color bg, System.Windows.Media.Color fg)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.Padding = new Thickness(14, 7, 14, 7);
            btn.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
            btn.FontSize = 12.5;
            btn.FontWeight = FontWeights.SemiBold;
            btn.Background = new SolidColorBrush(bg);
            btn.Foreground = new SolidColorBrush(fg);
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = System.Windows.Input.Cursors.Hand;
            return btn;
        }

        private static BitmapSource TryExtractAppIcon(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
            try
            {
                using (Icon ic = Icon.ExtractAssociatedIcon(exePath))
                {
                    if (ic == null) return null;
                    BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(
                        ic.Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
