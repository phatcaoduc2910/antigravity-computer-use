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
using System.Windows.Shapes;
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
                    dlg.Width = 504;
                    dlg.SizeToContent = SizeToContent.Height;
                    dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    dlg.WindowStyle = WindowStyle.None;
                    dlg.AllowsTransparency = true;
                    dlg.Background = System.Windows.Media.Brushes.Transparent;
                    dlg.Topmost = true;
                    dlg.ResizeMode = ResizeMode.NoResize;

                    Border card = new Border();
                    card.Margin = new Thickness(20);
                    card.CornerRadius = new CornerRadius(32);
                    card.Background = p.Brush(p.Surface);
                    card.BorderBrush = p.Brush(p.OutlineVariant);
                    card.BorderThickness = new Thickness(1);
                    card.Padding = new Thickness(26);
                    card.Effect = new DropShadowEffect
                    {
                        Color = p.ShadowColor,
                        BlurRadius = 32,
                        ShadowDepth = 10,
                        Opacity = p.ShadowOpacity
                    };

                    StackPanel stack = new StackPanel();

                    // Header row: circular Antigravity icon badge + title/subtitle + tonal risk pill
                    DockPanel header = new DockPanel();
                    header.Margin = new Thickness(0, 0, 0, 18);

                    Border logoWrap = new Border();
                    logoWrap.Width = 44;
                    logoWrap.Height = 44;
                    logoWrap.CornerRadius = new CornerRadius(22);
                    logoWrap.Background = p.Brush(p.PrimaryContainer);
                    logoWrap.Margin = new Thickness(0, 0, 12, 0);
                    logoWrap.VerticalAlignment = VerticalAlignment.Center;

                    BitmapImage agyIcon = OverlayController.LoadEmbeddedAntigravityIcon();
                    if (agyIcon != null)
                    {
                        System.Windows.Controls.Image logo = new System.Windows.Controls.Image();
                        logo.Source = agyIcon;
                        logo.Width = 24;
                        logo.Height = 24;
                        logo.HorizontalAlignment = HorizontalAlignment.Center;
                        logo.VerticalAlignment = VerticalAlignment.Center;
                        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
                        logoWrap.Child = logo;
                    }
                    DockPanel.SetDock(logoWrap, Dock.Left);
                    header.Children.Add(logoWrap);

                    bool isHighRisk = string.Equals(riskLevel, "high", StringComparison.OrdinalIgnoreCase);
                    Border badge = new Border();
                    badge.CornerRadius = new CornerRadius(14);
                    badge.Padding = new Thickness(11, 5, 11, 5);
                    badge.VerticalAlignment = VerticalAlignment.Top;
                    badge.Background = p.Brush(isHighRisk ? p.ErrorContainer : p.SecondaryContainer);

                    StackPanel badgeRow = new StackPanel();
                    badgeRow.Orientation = Orientation.Horizontal;
                    badgeRow.VerticalAlignment = VerticalAlignment.Center;

                    Ellipse riskDot = new Ellipse();
                    riskDot.Width = 6;
                    riskDot.Height = 6;
                    riskDot.Margin = new Thickness(0, 0, 6, 0);
                    riskDot.VerticalAlignment = VerticalAlignment.Center;
                    riskDot.Fill = p.Brush(isHighRisk ? p.ErrorDot : p.Primary);
                    badgeRow.Children.Add(riskDot);

                    TextBlock badgeText = new TextBlock();
                    badgeText.Text = isHighRisk ? "High risk" : "App access";
                    badgeText.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    badgeText.FontSize = 11.5;
                    badgeText.FontWeight = FontWeights.SemiBold;
                    badgeText.Foreground = p.Brush(isHighRisk ? p.OnErrorContainer : p.OnSecondaryContainer);
                    badgeRow.Children.Add(badgeText);

                    badge.Child = badgeRow;
                    DockPanel.SetDock(badge, Dock.Right);
                    header.Children.Add(badge);

                    StackPanel titleCol = new StackPanel();
                    titleCol.VerticalAlignment = VerticalAlignment.Center;
                    titleCol.Margin = new Thickness(0, 0, 10, 0);

                    TextBlock title = new TextBlock();
                    title.Text = "Allow Antigravity to control this app?";
                    title.Foreground = p.Brush(p.OnSurface);
                    title.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    title.FontSize = 15.5;
                    title.FontWeight = FontWeights.SemiBold;
                    title.TextWrapping = TextWrapping.Wrap;
                    titleCol.Children.Add(title);

                    TextBlock subtitle = new TextBlock();
                    subtitle.Text = "Per-application access request";
                    subtitle.Foreground = p.Brush(p.OnSurfaceVariant);
                    subtitle.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    subtitle.FontSize = 12;
                    subtitle.Margin = new Thickness(0, 2, 0, 0);
                    titleCol.Children.Add(subtitle);

                    header.Children.Add(titleCol);
                    stack.Children.Add(header);

                    // Nested Material You App Info Card (CornerRadius 24)
                    Border infoBox = new Border();
                    infoBox.CornerRadius = new CornerRadius(24);
                    infoBox.Background = p.Brush(p.SurfaceHigh);
                    infoBox.BorderBrush = p.Brush(p.OutlineVariant);
                    infoBox.BorderThickness = new Thickness(1);
                    infoBox.Padding = new Thickness(16);
                    infoBox.Margin = new Thickness(0, 0, 0, 14);

                    DockPanel appRow = new DockPanel();
                    Border appIconTile = new Border();
                    appIconTile.Width = 48;
                    appIconTile.Height = 48;
                    appIconTile.CornerRadius = new CornerRadius(16);
                    appIconTile.Background = p.Brush(p.SurfaceNested);
                    appIconTile.Margin = new Thickness(0, 0, 14, 0);
                    appIconTile.VerticalAlignment = VerticalAlignment.Top;

                    BitmapSource appIconSrc = TryExtractAppIcon(exePath);
                    if (appIconSrc != null)
                    {
                        System.Windows.Controls.Image appImg = new System.Windows.Controls.Image();
                        appImg.Source = appIconSrc;
                        appImg.Width = 30;
                        appImg.Height = 30;
                        appImg.HorizontalAlignment = HorizontalAlignment.Center;
                        appImg.VerticalAlignment = VerticalAlignment.Center;
                        RenderOptions.SetBitmapScalingMode(appImg, BitmapScalingMode.HighQuality);
                        appIconTile.Child = appImg;
                    }
                    DockPanel.SetDock(appIconTile, Dock.Left);
                    appRow.Children.Add(appIconTile);

                    StackPanel details = new StackPanel();
                    WrapPanel nameRow = new WrapPanel();
                    nameRow.VerticalAlignment = VerticalAlignment.Center;

                    TextBlock appTitle = new TextBlock();
                    appTitle.Text = string.IsNullOrEmpty(displayName) ? appId : displayName;
                    appTitle.Foreground = p.Brush(p.OnSurface);
                    appTitle.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    appTitle.FontSize = 14.5;
                    appTitle.FontWeight = FontWeights.SemiBold;
                    appTitle.VerticalAlignment = VerticalAlignment.Center;
                    nameRow.Children.Add(appTitle);

                    string rawPub = string.IsNullOrEmpty(publisher) ? "Unknown" : publisher;
                    bool isVerified = rawPub.IndexOf("(Verified)", StringComparison.OrdinalIgnoreCase) >= 0;
                    string cleanPub = rawPub.Replace("(Verified)", "").Trim();
                    if (string.IsNullOrEmpty(cleanPub)) cleanPub = rawPub;

                    if (isVerified)
                    {
                        Border verChip = new Border();
                        verChip.CornerRadius = new CornerRadius(10);
                        verChip.Padding = new Thickness(8, 2, 8, 2);
                        verChip.Margin = new Thickness(8, 0, 0, 0);
                        verChip.Background = p.Brush(p.PrimaryContainer);
                        verChip.VerticalAlignment = VerticalAlignment.Center;
                        TextBlock verTxt = new TextBlock();
                        verTxt.Text = "Verified";
                        verTxt.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                        verTxt.FontSize = 11;
                        verTxt.FontWeight = FontWeights.SemiBold;
                        verTxt.Foreground = p.Brush(p.OnPrimaryContainer);
                        verChip.Child = verTxt;
                        nameRow.Children.Add(verChip);
                    }
                    details.Children.Add(nameRow);

                    TextBlock pubTxt = new TextBlock();
                    pubTxt.Text = "Publisher: " + cleanPub;
                    pubTxt.Foreground = p.Brush(p.OnSurfaceVariant);
                    pubTxt.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    pubTxt.FontSize = 12;
                    pubTxt.Margin = new Thickness(0, 4, 0, 0);
                    details.Children.Add(pubTxt);

                    if (!string.IsNullOrEmpty(exePath))
                    {
                        Border pathChip = new Border();
                        pathChip.CornerRadius = new CornerRadius(12);
                        pathChip.Background = p.Brush(p.SurfaceNested);
                        pathChip.Padding = new Thickness(10, 6, 10, 6);
                        pathChip.Margin = new Thickness(0, 8, 0, 0);

                        TextBlock pathTxt = new TextBlock();
                        pathTxt.Text = exePath;
                        pathTxt.Foreground = p.Brush(p.OnSurfaceVariant);
                        pathTxt.FontFamily = new System.Windows.Media.FontFamily("Consolas");
                        pathTxt.FontSize = 11;
                        pathTxt.TextWrapping = TextWrapping.Wrap;
                        pathChip.Child = pathTxt;
                        details.Children.Add(pathChip);
                    }

                    appRow.Children.Add(details);
                    infoBox.Child = appRow;
                    stack.Children.Add(infoBox);

                    // Rounded permission callout (CornerRadius 18) with inline Esc pill
                    Border noteCard = new Border();
                    noteCard.CornerRadius = new CornerRadius(18);
                    noteCard.Background = p.Brush(p.SurfaceNested);
                    noteCard.Padding = new Thickness(14, 11, 14, 11);
                    noteCard.Margin = new Thickness(0, 0, 0, 20);

                    TextBlock note = new TextBlock();
                    note.Foreground = p.Brush(p.OnSurfaceVariant);
                    note.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
                    note.FontSize = 12;
                    note.LineHeight = 18;
                    note.TextWrapping = TextWrapping.Wrap;
                    note.Inlines.Add(new Run("Antigravity can view screenshots, read UI Automation elements, and send input to this app. Press physical "));

                    Border escInline = new Border();
                    escInline.CornerRadius = new CornerRadius(9);
                    escInline.Background = p.Brush(p.SecondaryContainer);
                    escInline.Padding = new Thickness(7, 1, 7, 1);
                    escInline.Margin = new Thickness(2, 0, 2, -2);
                    TextBlock escInlineTxt = new TextBlock();
                    escInlineTxt.Text = "Esc";
                    escInlineTxt.FontFamily = new System.Windows.Media.FontFamily("Consolas");
                    escInlineTxt.FontSize = 11;
                    escInlineTxt.FontWeight = FontWeights.Bold;
                    escInlineTxt.Foreground = p.Brush(p.OnSecondaryContainer);
                    escInline.Child = escInlineTxt;
                    note.Inlines.Add(new InlineUIContainer(escInline));

                    note.Inlines.Add(new Run(" at any time to stop immediately."));
                    noteCard.Child = note;
                    stack.Children.Add(noteCard);

                    // Action Buttons Row: M3 Stadium Pill Buttons (Outlined -> Filled Tonal -> Filled Primary)
                    StackPanel btnRow = new StackPanel();
                    btnRow.Orientation = Orientation.Horizontal;
                    btnRow.HorizontalAlignment = HorizontalAlignment.Right;

                    System.Windows.Media.Color tint = p.IsLight ? Colors.Black : Colors.White;

                    Button denyBtn = MaterialTheme.CreatePillButton(
                        "Deny",
                        p.Surface,
                        p.OnSurface,
                        p.OutlineVariant,
                        1.0,
                        MaterialTheme.Blend(p.Surface, p.OnSurface, 0.08),
                        MaterialTheme.Blend(p.Surface, p.OnSurface, 0.14));
                    denyBtn.Click += delegate { action = "decline"; persist = "session"; dlg.Close(); };
                    btnRow.Children.Add(denyBtn);

                    Button sessionBtn = MaterialTheme.CreatePillButton(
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
                        Button alwaysBtn = MaterialTheme.CreatePillButton(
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
