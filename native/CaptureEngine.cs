using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace AgyComputerUse
{
    internal sealed class ScreenshotEntry
    {
        public string Id;
        public IntPtr Hwnd;
        public int OriginX;
        public int OriginY;
        public int PhysicalWidth;
        public int PhysicalHeight;
        public int ImageWidth;
        public int ImageHeight;
        public double ScaleX;
        public double ScaleY;
        public long Revision;
        public string DataUrl;
    }

    internal static class CaptureEngine
    {
        private const int MaxCaptureDimension = 1600;
        private const long JpegQuality = 82L;

        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, ScreenshotEntry> ScreenshotCache =
            new Dictionary<string, ScreenshotEntry>(StringComparer.Ordinal);
        private static long _revisionCounter = 0;

        public static ScreenshotEntry CaptureWindow(IntPtr hwnd)
        {
            if (!Win32Native.IsWindow(hwnd))
            {
                throw new InvalidOperationException("Target window is unavailable.");
            }
            if (Win32Native.IsIconic(hwnd))
            {
                throw new InvalidOperationException("window is minimized; call activate_window, refresh with get_window, then retry get_window_state");
            }

            Win32Native.RECT winRect;
            Win32Native.GetWindowRect(hwnd, out winRect);
            Win32Native.RECT dwmRect = Win32Native.GetAccurateWindowRect(hwnd);

            int fullW = Math.Max(1, winRect.Width);
            int fullH = Math.Max(1, winRect.Height);

            using (Bitmap raw = new Bitmap(fullW, fullH, PixelFormat.Format32bppArgb))
            {
                bool captured = false;
                using (Graphics g = Graphics.FromImage(raw))
                {
                    IntPtr hdc = g.GetHdc();
                    try
                    {
                        captured = Win32Native.PrintWindow(hwnd, hdc, Win32Native.PW_RENDERFULLCONTENT);
                        if (!captured)
                        {
                            captured = Win32Native.PrintWindow(hwnd, hdc, 0);
                        }
                    }
                    finally
                    {
                        g.ReleaseHdc(hdc);
                    }
                }

                // Crop invisible DWM shadow margins to match accurate frame bounds
                int cropX = Math.Max(0, dwmRect.Left - winRect.Left);
                int cropY = Math.Max(0, dwmRect.Top - winRect.Top);
                int cropW = Math.Min(fullW - cropX, Math.Max(1, dwmRect.Width));
                int cropH = Math.Min(fullH - cropY, Math.Max(1, dwmRect.Height));

                Bitmap cropped = raw.Clone(new Rectangle(cropX, cropY, cropW, cropH), PixelFormat.Format32bppArgb);
                try
                {
                    // Fallback to CopyFromScreen if PrintWindow returned a completely blank black image
                    if (!captured || IsMostlyBlack(cropped))
                    {
                        using (Graphics fg = Graphics.FromImage(cropped))
                        {
                            fg.CopyFromScreen(dwmRect.Left, dwmRect.Top, 0, 0, new Size(cropW, cropH), CopyPixelOperation.SourceCopy);
                        }
                    }

                    return StoreEncodedBitmap(hwnd, dwmRect.Left, dwmRect.Top, cropW, cropH, cropped);
                }
                finally
                {
                    cropped.Dispose();
                }
            }
        }

        public static ScreenshotEntry CaptureDesktop()
        {
            int vx = Win32Native.GetSystemMetrics(Win32Native.SM_XVIRTUALSCREEN);
            int vy = Win32Native.GetSystemMetrics(Win32Native.SM_YVIRTUALSCREEN);
            int vw = Win32Native.GetSystemMetrics(Win32Native.SM_CXVIRTUALSCREEN);
            int vh = Win32Native.GetSystemMetrics(Win32Native.SM_CYVIRTUALSCREEN);
            if (vw <= 0 || vh <= 0) throw new InvalidOperationException("virtual screen size is invalid");

            using (Bitmap bmp = new Bitmap(vw, vh, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(vx, vy, 0, 0, new Size(vw, vh), CopyPixelOperation.SourceCopy);
                }
                return StoreEncodedBitmap(IntPtr.Zero, vx, vy, vw, vh, bmp);
            }
        }

        private static ScreenshotEntry StoreEncodedBitmap(IntPtr hwnd, int originX, int originY, int physW, int physH, Bitmap source)
        {
            int outW = physW;
            int outH = physH;
            if (physW > MaxCaptureDimension || physH > MaxCaptureDimension)
            {
                double ratio = Math.Min((double)MaxCaptureDimension / physW, (double)MaxCaptureDimension / physH);
                outW = Math.Max(1, (int)Math.Round(physW * ratio));
                outH = Math.Max(1, (int)Math.Round(physH * ratio));
            }

            Bitmap toEncode = source;
            bool ownsResized = false;
            if (outW != physW || outH != physH)
            {
                toEncode = new Bitmap(outW, outH, PixelFormat.Format24bppRgb);
                ownsResized = true;
                using (Graphics g = Graphics.FromImage(toEncode))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.DrawImage(source, 0, 0, outW, outH);
                }
            }

            string dataUrl;
            try
            {
                byte[] jpegBytes = EncodeJpeg(toEncode, JpegQuality);
                dataUrl = "data:image/jpeg;base64," + Convert.ToBase64String(jpegBytes);
            }
            finally
            {
                if (ownsResized) toEncode.Dispose();
            }

            long rev;
            string id;
            ScreenshotEntry entry = new ScreenshotEntry();
            lock (CacheLock)
            {
                _revisionCounter++;
                rev = _revisionCounter;
                id = "screenshot-" + rev;
                if (ScreenshotCache.Count > 32)
                {
                    ScreenshotCache.Clear();
                }
                entry.Id = id;
                entry.Hwnd = hwnd;
                entry.OriginX = originX;
                entry.OriginY = originY;
                entry.PhysicalWidth = physW;
                entry.PhysicalHeight = physH;
                entry.ImageWidth = outW;
                entry.ImageHeight = outH;
                entry.ScaleX = (double)physW / (double)outW;
                entry.ScaleY = (double)physH / (double)outH;
                entry.Revision = rev;
                entry.DataUrl = dataUrl;
                ScreenshotCache[id] = entry;
            }
            return entry;
        }

        public static Win32Native.POINT MapWindowCoordsToScreen(IntPtr hwnd, double x, double y, string screenshotId)
        {
            ScreenshotEntry entry = null;
            lock (CacheLock)
            {
                if (!string.IsNullOrEmpty(screenshotId))
                {
                    ScreenshotCache.TryGetValue(screenshotId, out entry);
                }
                else
                {
                    // Pick latest screenshot for this hwnd if available
                    long bestRev = -1;
                    foreach (ScreenshotEntry candidate in ScreenshotCache.Values)
                    {
                        if (candidate.Hwnd == hwnd && candidate.Revision > bestRev)
                        {
                            bestRev = candidate.Revision;
                            entry = candidate;
                        }
                    }
                }
            }

            if (entry != null)
            {
                if (hwnd != IntPtr.Zero && entry.Hwnd != hwnd)
                {
                    throw new InvalidOperationException("screenshotId does not match the target window.");
                }
                if (hwnd != IntPtr.Zero)
                {
                    Win32Native.RECT current = Win32Native.GetAccurateWindowRect(hwnd);
                    if (Math.Abs(current.Left - entry.OriginX) > 4 ||
                        Math.Abs(current.Top - entry.OriginY) > 4 ||
                        Math.Abs(current.Width - entry.PhysicalWidth) > 4 ||
                        Math.Abs(current.Height - entry.PhysicalHeight) > 4)
                    {
                        throw new InvalidOperationException("window bounds changed; call get_window_state before issuing coordinate input");
                    }
                }
                Win32Native.POINT pt = new Win32Native.POINT();
                pt.X = entry.OriginX + (int)Math.Round(x * entry.ScaleX);
                pt.Y = entry.OriginY + (int)Math.Round(y * entry.ScaleY);
                return pt;
            }

            if (hwnd == IntPtr.Zero)
            {
                int vx = Win32Native.GetSystemMetrics(Win32Native.SM_XVIRTUALSCREEN);
                int vy = Win32Native.GetSystemMetrics(Win32Native.SM_YVIRTUALSCREEN);
                Win32Native.POINT dpt = new Win32Native.POINT();
                dpt.X = vx + (int)Math.Round(x);
                dpt.Y = vy + (int)Math.Round(y);
                return dpt;
            }

            Win32Native.RECT rect = Win32Native.GetAccurateWindowRect(hwnd);
            Win32Native.POINT fallback = new Win32Native.POINT();
            fallback.X = rect.Left + (int)Math.Round(x);
            fallback.Y = rect.Top + (int)Math.Round(y);
            return fallback;
        }

        public static Dictionary<string, object> ToDto(ScreenshotEntry e)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = e.Id;
            d["zIndex"] = 0;
            d["url"] = e.DataUrl;
            d["originX"] = e.OriginX;
            d["originY"] = e.OriginY;
            d["width"] = e.ImageWidth;
            d["height"] = e.ImageHeight;
            return d;
        }

        public static int GetCachedCount()
        {
            lock (CacheLock) { return ScreenshotCache.Count; }
        }

        private static byte[] EncodeJpeg(Bitmap bmp, long quality)
        {
            ImageCodecInfo jpegCodec = null;
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid)
                {
                    jpegCodec = codecs[i];
                    break;
                }
            }
            using (MemoryStream ms = new MemoryStream())
            {
                if (jpegCodec != null)
                {
                    EncoderParameters ep = new EncoderParameters(1);
                    ep.Param[0] = new EncoderParameter(Encoder.Quality, quality);
                    bmp.Save(ms, jpegCodec, ep);
                }
                else
                {
                    bmp.Save(ms, ImageFormat.Png);
                }
                return ms.ToArray();
            }
        }

        private static bool IsMostlyBlack(Bitmap bmp)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            if (w <= 0 || h <= 0) return true;
            int samples = 0;
            int nonZero = 0;
            int stepX = Math.Max(1, w / 8);
            int stepY = Math.Max(1, h / 8);
            for (int y = stepY / 2; y < h; y += stepY)
            {
                for (int x = stepX / 2; x < w; x += stepX)
                {
                    Color c = bmp.GetPixel(x, y);
                    samples++;
                    if (c.R > 2 || c.G > 2 || c.B > 2) nonZero++;
                }
            }
            return samples > 0 && nonZero == 0;
        }
    }
}
