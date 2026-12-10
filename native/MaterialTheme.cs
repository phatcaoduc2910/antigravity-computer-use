using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace AgyComputerUse
{
    internal sealed class MaterialPalette
    {
        public bool IsLight;
        public Color Surface;
        public Color SurfaceHigh;
        public Color SurfaceNested;
        public Color OnSurface;
        public Color OnSurfaceVariant;
        public Color Primary;
        public Color OnPrimary;
        public Color PrimaryContainer;
        public Color OnPrimaryContainer;
        public Color SecondaryContainer;
        public Color OnSecondaryContainer;
        public Color Tertiary;
        public Color OutlineVariant;
        public Color ErrorContainer;
        public Color OnErrorContainer;
        public Color ErrorDot;
        public Color FrameStart;
        public Color FrameMid;
        public Color FrameEnd;
        public Color FrameGlow;
        public Color ShadowColor;
        public double ShadowOpacity;

        public SolidColorBrush Brush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public LinearGradientBrush CreateFrameGradient()
        {
            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0);
            grad.EndPoint = new Point(1, 1);
            grad.GradientStops.Add(new GradientStop(FrameStart, 0.0));
            grad.GradientStops.Add(new GradientStop(FrameMid, 0.52));
            grad.GradientStops.Add(new GradientStop(FrameEnd, 1.0));
            grad.Freeze();
            return grad;
        }
    }

    internal static class MaterialTheme
    {
        public static MaterialPalette LoadCurrent()
        {
            bool isLight = ReadWindowsLightMode();
            double hue = ReadWindowsAccentHue(217.0);
            return BuildFromHue(hue, isLight);
        }

        private static bool ReadWindowsLightMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                        {
                            return ((int)val) != 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static double ReadWindowsAccentHue(double fallbackHue)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    if (key != null)
                    {
                        object raw = key.GetValue("AccentColor");
                        if (raw is int)
                        {
                            uint abgr = unchecked((uint)(int)raw);
                            byte r = (byte)(abgr & 0xFF);
                            byte g = (byte)((abgr >> 8) & 0xFF);
                            byte b = (byte)((abgr >> 16) & 0xFF);
                            double h, s, l;
                            RgbToHsl(r, g, b, out h, out s, out l);
                            if (s >= 0.16 && l >= 0.12 && l <= 0.88)
                            {
                                return h;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return fallbackHue;
        }

        public static MaterialPalette BuildFromHue(double hue, bool isLight)
        {
            double h = ((hue % 360.0) + 360.0) % 360.0;
            double hMid = (h - 20.0 + 360.0) % 360.0;
            double hTert = (h + 44.0) % 360.0;

            MaterialPalette p = new MaterialPalette();
            p.IsLight = isLight;

            if (!isLight)
            {
                p.Surface = HslToColor(h, 0.18, 0.14);
                p.SurfaceHigh = HslToColor(h, 0.18, 0.18);
                p.SurfaceNested = HslToColor(h, 0.20, 0.11);
                p.OnSurface = HslToColor(h, 0.30, 0.92);
                p.OnSurfaceVariant = HslToColor(h, 0.22, 0.77);

                p.Primary = HslToColor(h, 0.82, 0.80);
                p.OnPrimary = HslToColor(h, 0.78, 0.20);
                p.PrimaryContainer = HslToColor(h, 0.56, 0.28);
                p.OnPrimaryContainer = HslToColor(h, 0.85, 0.91);

                p.SecondaryContainer = HslToColor(h, 0.22, 0.26);
                p.OnSecondaryContainer = HslToColor(h, 0.48, 0.90);

                p.Tertiary = HslToColor(hTert, 0.70, 0.82);
                p.OutlineVariant = HslToColor(h, 0.16, 0.30);

                p.ErrorContainer = Color.FromRgb(96, 20, 16);
                p.OnErrorContainer = Color.FromRgb(249, 222, 220);
                p.ErrorDot = Color.FromRgb(242, 184, 181);

                p.FrameStart = p.Primary;
                p.FrameMid = HslToColor(hMid, 0.82, 0.76);
                p.FrameEnd = p.Tertiary;
                p.FrameGlow = Color.FromArgb(120, p.Primary.R, p.Primary.G, p.Primary.B);
                p.ShadowColor = Colors.Black;
                p.ShadowOpacity = 0.52;
            }
            else
            {
                p.Surface = HslToColor(h, 0.42, 0.965);
                p.SurfaceHigh = HslToColor(h, 0.40, 0.935);
                p.SurfaceNested = Colors.White;
                p.OnSurface = HslToColor(h, 0.16, 0.12);
                p.OnSurfaceVariant = HslToColor(h, 0.14, 0.32);

                p.Primary = HslToColor(h, 0.72, 0.43);
                p.OnPrimary = Colors.White;
                p.PrimaryContainer = HslToColor(h, 0.82, 0.90);
                p.OnPrimaryContainer = HslToColor(h, 0.78, 0.16);

                p.SecondaryContainer = HslToColor(h, 0.44, 0.90);
                p.OnSecondaryContainer = HslToColor(h, 0.40, 0.20);

                p.Tertiary = HslToColor(hTert, 0.56, 0.42);
                p.OutlineVariant = HslToColor(h, 0.24, 0.81);

                p.ErrorContainer = Color.FromRgb(249, 222, 220);
                p.OnErrorContainer = Color.FromRgb(140, 29, 24);
                p.ErrorDot = Color.FromRgb(179, 38, 30);

                p.FrameStart = p.Primary;
                p.FrameMid = HslToColor(hMid, 0.72, 0.48);
                p.FrameEnd = p.Tertiary;
                p.FrameGlow = Color.FromArgb(95, p.Primary.R, p.Primary.G, p.Primary.B);
                p.ShadowColor = HslToColor(h, 0.35, 0.14);
                p.ShadowOpacity = 0.24;
            }

            return p;
        }

        public static Color Blend(Color baseColor, Color overlay, double alpha)
        {
            double a = Math.Max(0.0, Math.Min(1.0, alpha));
            byte r = (byte)Math.Round(baseColor.R * (1.0 - a) + overlay.R * a);
            byte g = (byte)Math.Round(baseColor.G * (1.0 - a) + overlay.G * a);
            byte b = (byte)Math.Round(baseColor.B * (1.0 - a) + overlay.B * a);
            return Color.FromRgb(r, g, b);
        }

        public static Button CreatePillButton(
            string text,
            Color bg,
            Color fg,
            Color borderColor,
            double borderThickness,
            Color hoverBg,
            Color pressBg)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.Padding = new Thickness(18, 9, 18, 9);
            btn.MinHeight = 38;
            btn.FontFamily = new FontFamily("Segoe UI");
            btn.FontSize = 12.5;
            btn.FontWeight = FontWeights.SemiBold;
            btn.Foreground = new SolidColorBrush(fg);
            btn.Background = new SolidColorBrush(bg);
            btn.BorderBrush = new SolidColorBrush(borderColor);
            btn.BorderThickness = new Thickness(borderThickness);
            btn.Cursor = System.Windows.Input.Cursors.Hand;
            btn.SnapsToDevicePixels = true;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));

            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "PillBorder";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(20));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            tpl.VisualTree = bd;

            SolidColorBrush hoverBrush = new SolidColorBrush(hoverBg);
            hoverBrush.Freeze();
            Trigger hoverTrigger = new Trigger();
            hoverTrigger.Property = UIElement.IsMouseOverProperty;
            hoverTrigger.Value = true;
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBrush, "PillBorder"));
            tpl.Triggers.Add(hoverTrigger);

            SolidColorBrush pressBrush = new SolidColorBrush(pressBg);
            pressBrush.Freeze();
            Trigger pressTrigger = new Trigger();
            pressTrigger.Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty;
            pressTrigger.Value = true;
            pressTrigger.Setters.Add(new Setter(Border.BackgroundProperty, pressBrush, "PillBorder"));
            tpl.Triggers.Add(pressTrigger);

            btn.Template = tpl;
            return btn;
        }

        private static void RgbToHsl(byte rb, byte gb, byte bb, out double h, out double s, out double l)
        {
            double r = rb / 255.0;
            double g = gb / 255.0;
            double b = bb / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2.0;

            if (Math.Abs(max - min) < 0.0001)
            {
                h = 0;
                s = 0;
                return;
            }

            double d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);

            if (Math.Abs(max - r) < 0.0001)
            {
                h = ((g - b) / d) + (g < b ? 6.0 : 0.0);
            }
            else if (Math.Abs(max - g) < 0.0001)
            {
                h = ((b - r) / d) + 2.0;
            }
            else
            {
                h = ((r - g) / d) + 4.0;
            }
            h *= 60.0;
        }

        private static Color HslToColor(double h, double s, double l)
        {
            double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
            double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
            double m = l - c / 2.0;
            double r1 = 0, g1 = 0, b1 = 0;

            if (h < 60) { r1 = c; g1 = x; }
            else if (h < 120) { r1 = x; g1 = c; }
            else if (h < 180) { g1 = c; b1 = x; }
            else if (h < 240) { g1 = x; b1 = c; }
            else if (h < 300) { r1 = x; b1 = c; }
            else { r1 = c; b1 = x; }

            byte r = (byte)Math.Max(0, Math.Min(255, Math.Round((r1 + m) * 255.0)));
            byte g = (byte)Math.Max(0, Math.Min(255, Math.Round((g1 + m) * 255.0)));
            byte b = (byte)Math.Max(0, Math.Min(255, Math.Round((b1 + m) * 255.0)));
            return Color.FromRgb(r, g, b);
        }
    }
}
