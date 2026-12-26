using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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
                    MaterialPalette p = MaterialTheme.LoadCurrent();
                    string action = "decline";
                    string persist = "session";

                    Window dlg = new Window();
                    dlg.Title = "Antigravity Computer Use - App Approval";
                    dlg.Width = 480;
                    dlg.SizeToContent = SizeToContent.Height;
                    dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    dlg.WindowStyle = WindowStyle.None;
                    dlg.AllowsTransparency = true;
                    dlg.Background = System.Windows.Media.Brushes.Transparent;
                    dlg.Topmost = true;
                    dlg.ResizeMode = ResizeMode.NoResize;

                    Border card = new Border();
                    card.Margin = new Thickness(20);
                    card.CornerRadius = new CornerRadius(14);
                    card.Background = p.Brush(p.Surface);
                    card.BorderBrush = p.Brush(p.OutlineVariant);
                    card.BorderThickness = new Thickness(1);
                    card.Padding = new Thickness(24);
                    card.Effect = new DropShadowEffect
                    {
                        Color = p.ShadowColor,
                        BlurRadius = 24,
                        ShadowDepth = 5,
                        Opacity = p.ShadowOpacity
                    };

                    StackPanel stack = new StackPanel();

                    // Header row: Antigravity icon + title, with a badge for high-risk apps
                    DockPanel header = new DockPanel();
                    header.Margin = new Thickness(0, 0, 0, 18);

                    BitmapImage agyIcon = OverlayController.LoadEmbeddedAntigravityIcon();
                    if (agyIcon != null)
                    {
                        System.Windows.Controls.Image logo = new System.Windows.Controls.Image();
                        logo.Source = agyIcon;
                        logo.Width = 28;
                        logo.Height = 28;
                        logo.Margin = new Thickness(0, 0, 12, 0);
                        logo.VerticalAlignment = VerticalAlignment.Center;
                        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
                        DockPanel.SetDock(logo, Dock.Left);
                        header.Children.Add(logo);
                    }

                    bool isHighRisk = string.Equals(riskLevel, "high", StringComparison.OrdinalIgnoreCase);
                    if (isHighRisk)
                    {
                        Border badge = new Border();
                        badge.CornerRadius = new CornerRadius(6);
                        badge.Padding = new Thickness(8, 3, 8, 3);
                        badge.Margin = new Thickness(10, 0, 0, 0);
                        badge.VerticalAlignment = VerticalAlignment.Center;
                        badge.Background = p.Brush(p.ErrorContainer);

                        TextBlock badgeText = new TextBlock();
                        badgeText.Text = "High risk";
                        badgeText.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                        badgeText.FontSize = 12;
                        badgeText.FontWeight = FontWeights.SemiBold;
                        badgeText.Foreground = p.Brush(p.OnErrorContainer);
                        badge.Child = badgeText;
                        DockPanel.SetDock(badge, Dock.Right);
                        header.Children.Add(badge);
                    }

                    string appName = string.IsNullOrEmpty(displayName) ? appId : displayName;
                    TextBlock title = new TextBlock();
                    title.Text = "Let Antigravity control " + appName + "?";
                    title.Foreground = p.Brush(p.OnSurface);
                    title.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    title.FontSize = 17;
                    title.FontWeight = FontWeights.SemiBold;
                    title.TextWrapping = TextWrapping.Wrap;
                    title.VerticalAlignment = VerticalAlignment.Center;

                    header.Children.Add(title);
                    stack.Children.Add(header);

                    // App identity: icon, publisher and executable path
                    Border infoBox = new Border();
                    infoBox.CornerRadius = new CornerRadius(10);
                    infoBox.Background = p.Brush(p.SurfaceHigh);
                    infoBox.Padding = new Thickness(14);
                    infoBox.Margin = new Thickness(0, 0, 0, 14);

                    DockPanel appRow = new DockPanel();
                    Border appIconTile = new Border();
                    appIconTile.Width = 36;
                    appIconTile.Height = 36;
                    appIconTile.Margin = new Thickness(0, 0, 14, 0);
                    appIconTile.VerticalAlignment = VerticalAlignment.Top;

                    BitmapSource appIconSrc = TryExtractAppIcon(exePath);
                    if (appIconSrc != null)
                    {
                        System.Windows.Controls.Image appImg = new System.Windows.Controls.Image();
                        appImg.Source = appIconSrc;
                        appImg.Width = 32;
                        appImg.Height = 32;
                        appImg.HorizontalAlignment = HorizontalAlignment.Center;
                        appImg.VerticalAlignment = VerticalAlignment.Center;
                        RenderOptions.SetBitmapScalingMode(appImg, BitmapScalingMode.HighQuality);
                        appIconTile.Child = appImg;
                    }
                    DockPanel.SetDock(appIconTile, Dock.Left);
                    appRow.Children.Add(appIconTile);

                    StackPanel details = new StackPanel();
                    TextBlock appTitle = new TextBlock();
                    appTitle.Text = appName;
                    appTitle.Foreground = p.Brush(p.OnSurface);
                    appTitle.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    appTitle.FontSize = 14.5;
                    appTitle.FontWeight = FontWeights.SemiBold;
                    details.Children.Add(appTitle);

                    string rawPub = string.IsNullOrEmpty(publisher) ? "Unknown" : publisher;
                    bool isVerified = rawPub.IndexOf("(Verified)", StringComparison.OrdinalIgnoreCase) >= 0;
                    string cleanPub = rawPub.Replace("(Verified)", "").Trim();
                    if (string.IsNullOrEmpty(cleanPub)) cleanPub = rawPub;

                    TextBlock pubTxt = new TextBlock();
                    pubTxt.Text = isVerified ? cleanPub + ", verified publisher" : "Publisher: " + cleanPub;
                    pubTxt.Foreground = p.Brush(p.OnSurfaceVariant);
                    pubTxt.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    pubTxt.FontSize = 12;
                    pubTxt.Margin = new Thickness(0, 4, 0, 0);
                    details.Children.Add(pubTxt);

                    if (!string.IsNullOrEmpty(exePath))
                    {
                        TextBlock pathTxt = new TextBlock();
                        pathTxt.Text = exePath;
                        pathTxt.Foreground = p.Brush(p.OnSurfaceVariant);
                        pathTxt.FontFamily = new System.Windows.Media.FontFamily("Consolas");
                        pathTxt.FontSize = 11;
                        pathTxt.TextWrapping = TextWrapping.Wrap;
                        pathTxt.Margin = new Thickness(0, 6, 0, 0);
                        details.Children.Add(pathTxt);
                    }

                    appRow.Children.Add(details);
                    infoBox.Child = appRow;
                    stack.Children.Add(infoBox);

                    // What the permission covers and how to stop
                    TextBlock note = new TextBlock();
                    note.Foreground = p.Brush(p.OnSurfaceVariant);
                    note.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    note.FontSize = 13;
                    note.LineHeight = 20;
                    note.Margin = new Thickness(0, 0, 0, 22);
                    note.TextWrapping = TextWrapping.Wrap;
                    note.Inlines.Add(new Run("It will be able to take screenshots of this app, read its interface, and send mouse and keyboard input. Press "));

                    Run escRun = new Run("Esc");
                    escRun.FontWeight = FontWeights.SemiBold;
                    escRun.Foreground = p.Brush(p.OnSurface);
                    note.Inlines.Add(escRun);
                    note.Inlines.Add(new Run(" on your keyboard at any time to stop."));
                    stack.Children.Add(note);

                    // Action buttons, from least to most permission
                    StackPanel btnRow = new StackPanel();
                    btnRow.Orientation = Orientation.Horizontal;
                    btnRow.HorizontalAlignment = HorizontalAlignment.Right;

                    System.Windows.Media.Color tint = p.IsLight ? Colors.Black : Colors.White;

                    Button denyBtn = MaterialTheme.CreateButton(
                        "Deny",
                        p.Surface,
                        p.OnSurface,
                        p.OutlineVariant,
                        1.0,
                        MaterialTheme.Blend(p.Surface, p.OnSurface, 0.08),
                        MaterialTheme.Blend(p.Surface, p.OnSurface, 0.14));
                    denyBtn.Click += delegate { action = "decline"; persist = "session"; dlg.Close(); };
                    btnRow.Children.Add(denyBtn);

                    Button sessionBtn = MaterialTheme.CreateButton(
                        "Allow once",
                        p.SecondaryContainer,
                        p.OnSecondaryContainer,
                        Colors.Transparent,
                        0.0,
                        MaterialTheme.Blend(p.SecondaryContainer, tint, 0.09),
                        MaterialTheme.Blend(p.SecondaryContainer, tint, 0.16));
                    sessionBtn.Margin = new Thickness(10, 0, 0, 0);
                    sessionBtn.Click += delegate { action = "accept"; persist = "session"; dlg.Close(); };
                    btnRow.Children.Add(sessionBtn);

                    if (allowPersistent)
                    {
                        Button alwaysBtn = MaterialTheme.CreateButton(
                            "Always allow",
                            p.Primary,
                            p.OnPrimary,
                            Colors.Transparent,
                            0.0,
                            MaterialTheme.Blend(p.Primary, tint, 0.10),
                            MaterialTheme.Blend(p.Primary, tint, 0.18));
                        alwaysBtn.Margin = new Thickness(10, 0, 0, 0);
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
