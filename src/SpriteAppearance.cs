using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainbowDashDesktop
{
    internal sealed class AppearanceProfile
    {
        public double Scale = 1;
        public double AnchorX = 256, AnchorY = 480;
        public double OffsetX, OffsetY;
    }

    // A display calibration, not an asset rewrite. Original PNGs and alpha stay
    // intact. Every pose uses the same virtual source-pixel ruler; cloud, tail
    // and wing bounds never determine a new fit on individual animation frames.
    internal sealed class SpriteAppearance
    {
        public const int CanvasWidth = 448, CanvasHeight = 400;
        private const double PixelScale = 400.0 / 512;
        private const int MaxPreparedFrames = 96;

        private sealed class PreparedEntry
        {
            public BitmapSource Bitmap;
            public LinkedListNode<PreparedKey> Node;
        }

        private readonly Dictionary<string, AppearanceProfile> profiles = new Dictionary<string, AppearanceProfile>(StringComparer.Ordinal);
        private readonly Dictionary<PreparedKey, PreparedEntry> prepared = new Dictionary<PreparedKey, PreparedEntry>();
        private readonly LinkedList<PreparedKey> preparedOrder = new LinkedList<PreparedKey>();
        private readonly Dictionary<PreparedKey, BitmapSource> colored = new Dictionary<PreparedKey, BitmapSource>();
        private readonly Queue<PreparedKey> colorOrder = new Queue<PreparedKey>();
        private readonly int[] referenceCoat = { 142, 216, 252 };

        public SpriteAppearance(string assets)
        {
            string file = Path.Combine(assets ?? "", "presentation.json");
            if (!File.Exists(file)) return;
            Dictionary<string, object> root = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("Invalid presentation calibration.");
            object value;
            if (root.TryGetValue("referenceCoat", out value) && value is string)
            {
                string rgb = ((string)value).TrimStart('#'); int packed;
                if (rgb.Length != 6 || !Int32.TryParse(rgb, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out packed))
                    throw new InvalidDataException("Invalid coat reference color.");
                referenceCoat[0] = (packed >> 16) & 255; referenceCoat[1] = (packed >> 8) & 255; referenceCoat[2] = packed & 255;
            }
            Dictionary<string, object> entries = root.TryGetValue("profiles", out value) ? value as Dictionary<string, object> : null;
            if (entries == null) return;
            foreach (KeyValuePair<string, object> pair in entries)
            {
                Dictionary<string, object> entry = pair.Value as Dictionary<string, object>;
                if (entry == null) continue;
                AppearanceProfile p = new AppearanceProfile();
                p.Scale = Number(entry, "scale", 1, .75, 1.25);
                p.AnchorX = Number(entry, "anchorX", 256, 0, 512); p.AnchorY = Number(entry, "anchorY", 480, 0, 512);
                p.OffsetX = Number(entry, "offsetX", 0, -80, 80); p.OffsetY = Number(entry, "offsetY", 0, -80, 80);
                profiles[pair.Key] = p;
            }
        }

        private static double Number(Dictionary<string, object> entry, string name, double fallback, double min, double max)
        {
            object value; if (!entry.TryGetValue(name, out value)) return fallback;
            double n = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            if (Double.IsNaN(n) || Double.IsInfinity(n) || n < min || n > max)
                throw new InvalidDataException("Presentation value outside safe bounds: " + name);
            return n;
        }

        internal AppearanceProfile Profile(string family)
        {
            AppearanceProfile p;
            if (profiles.TryGetValue(family ?? "", out p)) return p;
            return new AppearanceProfile();
        }

        internal BitmapSource Colorize(BitmapSource source, string family)
        {
            if (source == null) return null;
            PreparedKey key = new PreparedKey(source, family ?? "", false);
            BitmapSource value;
            if (colored.TryGetValue(key, out value)) return value;
            value = ColorizeCore(source, family);
            // Edge and docking clips need source-sized images. Keep this cache
            // bounded; prepared normal poses have their own immutable cache.
            colored[key] = value; colorOrder.Enqueue(key);
            while (colorOrder.Count > 18) colored.Remove(colorOrder.Dequeue());
            return value;
        }

        internal BitmapSource Prepare(BitmapSource source, string family, bool mirror)
        {
            if (source == null) return null;
            PreparedKey key = new PreparedKey(source, family ?? "", mirror);
            PreparedEntry entry;
            if (prepared.TryGetValue(key, out entry))
            {
                preparedOrder.Remove(entry.Node);
                preparedOrder.AddLast(entry.Node);
                return entry.Bitmap;
            }
            AppearanceProfile p = Profile(family);
            BitmapSource display = ColorizeCore(source, family);
            BitmapSource frame = RenderCanvasWithFallback(display, p, mirror);
            while (prepared.Count >= MaxPreparedFrames && preparedOrder.First != null)
            {
                prepared.Remove(preparedOrder.First.Value);
                preparedOrder.RemoveFirst();
            }
            LinkedListNode<PreparedKey> node = preparedOrder.AddLast(key);
            prepared[key] = new PreparedEntry { Bitmap = frame, Node = node };
            return frame;
        }

        private static BitmapSource RenderCanvasWithFallback(BitmapSource display, AppearanceProfile p, bool mirror)
        {
            double scale = Double.IsNaN(p.Scale) || Double.IsInfinity(p.Scale) || p.Scale <= 0 ? 1.0 : p.Scale;
            double virtualHeight = 512.0 * display.PixelHeight / Math.Max(1, display.PixelWidth);
            double virtualTop = 512 - virtualHeight;
            double sx = (mirror ? -1 : 1) * scale * PixelScale;
            double sy = scale * PixelScale;
            double tx = 24 + (p.AnchorX * (1 - scale) + p.OffsetX + (mirror ? 512 * scale : 0)) * PixelScale;
            double ty = (p.AnchorY * (1 - scale) + p.OffsetY) * PixelScale;

            try
            {
                DrawingVisual visual = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
                using (DrawingContext dc = visual.RenderOpen())
                {
                    dc.PushTransform(new MatrixTransform(new Matrix(sx, 0, 0, sy, tx, ty)));
                    dc.DrawImage(display, new Rect(0, virtualTop, 512, virtualHeight));
                    dc.Pop();
                }
                RenderTargetBitmap frame = new RenderTargetBitmap(CanvasWidth, CanvasHeight, 96, 96, PixelFormats.Pbgra32);
                frame.Render(visual);
                frame.Freeze();
                if (HasOpaquePixels(frame) || !HasOpaquePixels(display))
                    return frame;
            }
            catch (Exception ex)
            {
                if (App.IsFatalRenderFailure(ex)) throw;
                App.Log("SpriteAppearance", ex);
            }

            return RenderCanvasCpu(display, p, mirror);
        }

        internal static BitmapSource RenderCanvasCpu(BitmapSource display, AppearanceProfile p, bool mirror)
        {
            double scale = p == null || Double.IsNaN(p.Scale) || Double.IsInfinity(p.Scale) || p.Scale <= 0 ? 1.0 : p.Scale;
            double anchorX = p == null ? 256.0 : p.AnchorX;
            double anchorY = p == null ? 480.0 : p.AnchorY;
            double offsetX = p == null ? 0.0 : p.OffsetX;
            double offsetY = p == null ? 0.0 : p.OffsetY;

            FormatConvertedBitmap srcBgra = display.Format == PixelFormats.Pbgra32
                ? null
                : new FormatConvertedBitmap(display, PixelFormats.Pbgra32, null, 0);
            BitmapSource src = srcBgra ?? display;
            int sw = Math.Max(1, src.PixelWidth), sh = Math.Max(1, src.PixelHeight);
            int srcStride = sw * 4;
            byte[] srcPx = new byte[srcStride * sh];
            src.CopyPixels(srcPx, srcStride, 0);

            double virtualHeight = 512.0 * sh / sw;
            double virtualTop = 512.0 - virtualHeight;
            double sx = (mirror ? -1.0 : 1.0) * scale * PixelScale;
            double sy = scale * PixelScale;
            double tx = 24.0 + (anchorX * (1.0 - scale) + offsetX + (mirror ? 512.0 * scale : 0.0)) * PixelScale;
            double ty = (anchorY * (1.0 - scale) + offsetY) * PixelScale;

            int dstStride = CanvasWidth * 4;
            byte[] dstPx = new byte[dstStride * CanvasHeight];
            double invSx = 1.0 / sx;
            double invSy = 1.0 / sy;
            double vToSrcX = sw / 512.0;
            double vToSrcY = sh / virtualHeight;

            for (int y = 0; y < CanvasHeight; y++)
            {
                double vy = (y + 0.5 - ty) * invSy;
                double srcYf = (vy - virtualTop) * vToSrcY - 0.5;
                if (srcYf < -0.5 || srcYf > sh - 0.5) continue;
                int y0 = Math.Max(0, Math.Min(sh - 1, (int)Math.Floor(srcYf)));
                int y1 = Math.Min(sh - 1, y0 + 1);
                double fy = Math.Max(0.0, Math.Min(1.0, srcYf - y0));
                int rowDst = y * dstStride;
                int row0 = y0 * srcStride;
                int row1 = y1 * srcStride;

                for (int x = 0; x < CanvasWidth; x++)
                {
                    double vx = (x + 0.5 - tx) * invSx;
                    double srcXf = vx * vToSrcX - 0.5;
                    if (srcXf < -0.5 || srcXf > sw - 0.5) continue;
                    int x0 = Math.Max(0, Math.Min(sw - 1, (int)Math.Floor(srcXf)));
                    int x1 = Math.Min(sw - 1, x0 + 1);
                    double fx = Math.Max(0.0, Math.Min(1.0, srcXf - x0));

                    int i00 = row0 + x0 * 4;
                    int i10 = row0 + x1 * 4;
                    int i01 = row1 + x0 * 4;
                    int i11 = row1 + x1 * 4;
                    double w00 = (1.0 - fx) * (1.0 - fy);
                    double w10 = fx * (1.0 - fy);
                    double w01 = (1.0 - fx) * fy;
                    double w11 = fx * fy;

                    int d = rowDst + x * 4;
                    dstPx[d]     = Clamp(srcPx[i00]     * w00 + srcPx[i10]     * w10 + srcPx[i01]     * w01 + srcPx[i11]     * w11);
                    dstPx[d + 1] = Clamp(srcPx[i00 + 1] * w00 + srcPx[i10 + 1] * w10 + srcPx[i01 + 1] * w01 + srcPx[i11 + 1] * w11);
                    dstPx[d + 2] = Clamp(srcPx[i00 + 2] * w00 + srcPx[i10 + 2] * w10 + srcPx[i01 + 2] * w01 + srcPx[i11 + 2] * w11);
                    dstPx[d + 3] = Clamp(srcPx[i00 + 3] * w00 + srcPx[i10 + 3] * w10 + srcPx[i01 + 3] * w01 + srcPx[i11 + 3] * w11);
                }
            }

            BitmapSource cpu = BitmapSource.Create(CanvasWidth, CanvasHeight, 96, 96, PixelFormats.Pbgra32, null, dstPx, dstStride);
            cpu.Freeze();
            return cpu;
        }

        internal static bool HasOpaquePixels(BitmapSource bitmap)
        {
            if (bitmap == null || bitmap.PixelWidth <= 0 || bitmap.PixelHeight <= 0) return false;
            BitmapSource bgra = bitmap.Format == PixelFormats.Pbgra32 || bitmap.Format == PixelFormats.Bgra32
                ? bitmap
                : new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
            int stride = bgra.PixelWidth * 4;
            byte[] pixels = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(pixels, stride, 0);
            for (int i = 3; i < pixels.Length; i += 16)
                if (pixels[i] > 8) return true;
            for (int i = 3; i < pixels.Length; i += 4)
                if (pixels[i] > 8) return true;
            return false;
        }

        private BitmapSource ColorizeCore(BitmapSource source, string family)
        {
            FormatConvertedBitmap bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int width = source.PixelWidth, height = source.PixelHeight, stride = width * 4;
            byte[] pixels = new byte[stride * height]; bgra.CopyPixels(pixels, stride, 0);
            bool[] cloud = CloudProtection(pixels, width, height, family);
            Dictionary<int, int> histogram = new Dictionary<int, int>();
            int mode = 0, largest = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                if (pixels[i + 3] < 230 || cloud != null && cloud[i / 4] || !TrainingCoat(r, g, b)) continue;
                int key = r << 16 | g << 8 | b, count;
                histogram.TryGetValue(key, out count); histogram[key] = ++count;
                if (count > largest) { largest = count; mode = key; }
            }
            if (largest > 0)
            {
                int dr = referenceCoat[0] - ((mode >> 16) & 255), dg = referenceCoat[1] - ((mode >> 8) & 255), db = referenceCoat[2] - (mode & 255);
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    if (pixels[i + 3] == 0 || cloud != null && cloud[i / 4]) continue;
                    int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                    if (!DisplayCoat(r, g, b)) continue;
                    // Feather only the color-range boundary; alpha is never
                    // changed. White clouds, dark outlines, eyes and rainbow
                    // colors stay outside the body-fill calibration range.
                    double weight = 1;
                    if (r < 55) weight *= (r - 40) / 15.0;
                    if (r > 190) weight *= (205 - r) / 15.0;
                    if (g < 145) weight *= (g - 130) / 15.0;
                    if (b < 175) weight *= (b - 160) / 15.0;
                    if (b - r < 35) weight *= (b - r - 20) / 15.0;
                    if (g - r < 25) weight *= (g - r - 15) / 10.0;
                    if (b - g > 50) weight *= (65 - (b - g)) / 15.0;
                    weight = Math.Max(0, Math.Min(1, weight));
                    pixels[i] = Clamp(b + db * weight); pixels[i + 1] = Clamp(g + dg * weight); pixels[i + 2] = Clamp(r + dr * weight);
                }
            }
            BitmapSource result = BitmapSource.Create(width, height, PositiveDpi(source.DpiX), PositiveDpi(source.DpiY), PixelFormats.Bgra32, null, pixels, stride);
            result.Freeze(); return result;
        }

        private static bool TrainingCoat(int r, int g, int b)
        { return r >= 55 && r <= 190 && g >= 145 && g <= 240 && b >= 175 && b > r + 25 && g > r + 20 && b >= g - 3 && b - g < 65; }
        private static bool DisplayCoat(int r, int g, int b)
        { return r > 40 && r < 205 && g > 130 && g <= 245 && b > 160 && b > r + 20 && g > r + 15 && b >= g - 3 && b - g < 65; }

        private static bool[] CloudProtection(byte[] pixels, int width, int height, string family)
        {
            bool hasCloud = family == "state:working" || family == "state:waiting" || family == "state:idle" ||
                family == "rest:fall-asleep" || family == "rest:wake-up" || family == "enhanced:gaze-working" ||
                family == "enhanced:close-book" || family == "enhanced:interrupt-book" ||
                family == "enhanced:sleep-roll" ||
                family == "sit:sunscreen" || family == "sit:newspaper";
            if (!hasCloud) return null;
            int count = width * height, minimum = Math.Max(32, count / 300);
            bool[] seen = new bool[count], cloud = new bool[count]; int[] queue = new int[count];
            for (int seed = 0; seed < count; seed++)
            {
                if (seen[seed] || !WhiteCore(pixels, seed)) continue;
                int take = 0, put = 0; long sumY = 0;
                queue[put++] = seed; seen[seed] = true;
                while (take < put)
                {
                    int index = queue[take++], x = index % width, y = index / width; sumY += y;
                    if (x > 0) CloudVisit(pixels, index - 1, seen, queue, ref put);
                    if (x + 1 < width) CloudVisit(pixels, index + 1, seen, queue, ref put);
                    if (y > 0) CloudVisit(pixels, index - width, seen, queue, ref put);
                    if (y + 1 < height) CloudVisit(pixels, index + width, seen, queue, ref put);
                }
                if (put >= minimum && sumY / (double)put >= height * .64)
                    for (int i = 0; i < put; i++) cloud[queue[i]] = true;
            }
            // The surrounding blue ink belongs to the cloud as well. A small
            // source-resolution halo protects that ink without including the
            // character's separate head/torso fill or any frame-dependent fit.
            int span = width + 1; int[] integral = new int[span * (height + 1)];
            for (int y = 0; y < height; y++)
            {
                int row = 0;
                for (int x = 0; x < width; x++)
                { if (cloud[y * width + x]) row++; integral[(y + 1) * span + x + 1] = integral[y * span + x + 1] + row; }
            }
            int radius = Math.Max(2, (int)Math.Round(width * 5.0 / 512));
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                int left = Math.Max(0, x - radius), right = Math.Min(width, x + radius + 1);
                int top = Math.Max(0, y - radius), bottom = Math.Min(height, y + radius + 1);
                cloud[y * width + x] = integral[bottom * span + right] - integral[top * span + right] -
                    integral[bottom * span + left] + integral[top * span + left] > 0;
            }
            return cloud;
        }
        private static bool WhiteCore(byte[] pixels, int index)
        { int p = index * 4; return pixels[p + 3] >= 224 && pixels[p] >= 224 && pixels[p + 1] >= 224 && pixels[p + 2] >= 224; }
        private static void CloudVisit(byte[] pixels, int index, bool[] seen, int[] queue, ref int put)
        { if (!seen[index] && WhiteCore(pixels, index)) { seen[index] = true; queue[put++] = index; } }
        private static byte Clamp(double n) { return (byte)Math.Max(0, Math.Min(255, Math.Round(n))); }
        private static double PositiveDpi(double dpi) { return Double.IsNaN(dpi) || dpi <= 0 ? 96 : dpi; }

        private struct PreparedKey : IEquatable<PreparedKey>
        {
            private readonly BitmapSource source; private readonly string family; private readonly bool mirror;
            public PreparedKey(BitmapSource s, string f, bool m) { source = s; family = f; mirror = m; }
            public bool Equals(PreparedKey other) { return Object.ReferenceEquals(source, other.source) && family == other.family && mirror == other.mirror; }
            public override bool Equals(object obj) { return obj is PreparedKey && Equals((PreparedKey)obj); }
            public override int GetHashCode() { return RuntimeHelpers.GetHashCode(source) ^ family.GetHashCode() ^ (mirror ? 0x421 : 0); }
        }
    }
}
