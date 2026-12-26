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
        public Color OnSurface;
        public Color OnSurfaceVariant;
        public Color Primary;
        public Color OnPrimary;
        public Color SecondaryContainer;
        public Color OnSecondaryContainer;
        public Color Success;
        public Color OutlineVariant;
        public Color ErrorContainer;
        public Color OnErrorContainer;
        public Color ShadowColor;
        public double ShadowOpacity;

        public SolidColorBrush Brush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        // Colors sampled from the Antigravity logo
        public LinearGradientBrush CreateFrameGradient()
        {
            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0);
            grad.EndPoint = new Point(1, 1);
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(49, 134, 255), 0.0));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(69, 179, 156), 0.25));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(232, 187, 58), 0.5));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(251, 99, 80), 0.75));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(49, 134, 255), 1.0));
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

            MaterialPalette p = new MaterialPalette();
            p.IsLight = isLight;

            if (!isLight)
            {
                p.Surface = Color.FromRgb(24, 25, 27);
                p.SurfaceHigh = Color.FromRgb(34, 35, 38);
                p.OnSurface = Color.FromRgb(236, 236, 238);
                p.OnSurfaceVariant = Color.FromRgb(162, 165, 171);

                p.Primary = HslToColor(h, 0.90, 0.73);
                p.OnPrimary = HslToColor(h, 0.65, 0.13);

                p.SecondaryContainer = Color.FromRgb(45, 47, 51);
                p.OnSecondaryContainer = Color.FromRgb(236, 236, 238);

                p.Success = Color.FromRgb(98, 201, 138);
                p.OutlineVariant = Color.FromRgb(58, 60, 65);

                p.ErrorContainer = Color.FromRgb(59, 34, 32);
                p.OnErrorContainer = Color.FromRgb(255, 138, 127);

                p.ShadowColor = Colors.Black;
                p.ShadowOpacity = 0.52;
            }
            else
            {
                p.Surface = Colors.White;
                p.SurfaceHigh = Color.FromRgb(244, 245, 246);
                p.OnSurface = Color.FromRgb(27, 28, 30);
                p.OnSurfaceVariant = Color.FromRgb(93, 97, 103);

                p.Primary = HslToColor(h, 0.80, 0.40);
                p.OnPrimary = Colors.White;

                p.SecondaryContainer = Color.FromRgb(233, 235, 237);
                p.OnSecondaryContainer = Color.FromRgb(27, 28, 30);

                p.Success = Color.FromRgb(28, 135, 71);
                p.OutlineVariant = Color.FromRgb(213, 216, 220);

                p.ErrorContainer = Color.FromRgb(253, 236, 234);
                p.OnErrorContainer = Color.FromRgb(197, 40, 28);

                p.ShadowColor = Colors.Black;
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

        public static Button CreateButton(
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
            btn.Padding = new Thickness(16, 7, 16, 7);
            btn.MinHeight = 36;
            btn.FontFamily = new FontFamily("Segoe UI");
            btn.FontSize = 13;
            btn.FontWeight = FontWeights.SemiBold;
            btn.Foreground = new SolidColorBrush(fg);
            btn.Background = new SolidColorBrush(bg);
            btn.BorderBrush = new SolidColorBrush(borderColor);
            btn.BorderThickness = new Thickness(borderThickness);
            btn.Cursor = System.Windows.Input.Cursors.Hand;
            btn.SnapsToDevicePixels = true;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));

            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "ButtonBorder";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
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
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBrush, "ButtonBorder"));
            tpl.Triggers.Add(hoverTrigger);

            SolidColorBrush pressBrush = new SolidColorBrush(pressBg);
            pressBrush.Freeze();
            Trigger pressTrigger = new Trigger();
            pressTrigger.Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty;
            pressTrigger.Value = true;
            pressTrigger.Setters.Add(new Setter(Border.BackgroundProperty, pressBrush, "ButtonBorder"));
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
