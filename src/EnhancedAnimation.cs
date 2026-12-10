using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainbowDashDesktop
{
    internal sealed class EnhancedArt
    {
        internal static readonly string[] Names = {
            "dock-side", "dock-top", "dock-bottom", "close-book", "interrupt-book",
            "hair", "preen", "proud", "gaze-idle", "gaze-working",
            "wing-stretch", "impatient", "hover-kick", "sneak-read", "yawn",
            "cider", "salute", "ear-tail", "sleep-roll", "brohoof"
        };
        private const int MaxCachedClips = 4;
        private readonly Dictionary<string, string[]> clipFiles = new Dictionary<string, string[]>();
        private readonly Dictionary<string, BitmapSource[]> clips = new Dictionary<string, BitmapSource[]>();
        private readonly LinkedList<string> cacheOrder = new LinkedList<string>();
        private readonly Dictionary<string, LinkedListNode<string>> cacheNodes = new Dictionary<string, LinkedListNode<string>>();
        private readonly Dictionary<string, Rect> endpoints = new Dictionary<string, Rect>();
        public bool Complete { get; private set; }
        public EnhancedArt(string assets)
        {
            Complete = true;
            foreach (string name in Names)
            {
                string folder = Path.Combine(assets, "enhanced", name);
                List<string> loaded = new List<string>();
                for (int i = 0; i < 64; i++)
                {
                    string file = Path.Combine(folder, i.ToString("000") + ".png");
                    if (!File.Exists(file)) break;
                    if (new FileInfo(file).Length <= 0) { Complete = false; break; }
                    loaded.Add(Path.GetFullPath(file));
                }
                if (loaded.Count < 6) Complete = false;
                clipFiles[name] = loaded.ToArray();
            }
        }
        public bool Has(string name)
        { string[] files; return clipFiles.TryGetValue(name ?? "", out files) && files.Length >= 6; }
        public int FrameCount(string name)
        { string[] files; return clipFiles.TryGetValue(name ?? "", out files) ? files.Length : 0; }
        public BitmapSource Get(string name, int frame)
        {
            string key = name ?? "";
            string[] files;
            if (!clipFiles.TryGetValue(key, out files) || files.Length == 0) return null;
            int index = Math.Max(0, Math.Min(files.Length - 1, frame));
            BitmapSource[] frames = GetOrCreateClipCache(key, files.Length);
            BitmapSource bitmap = frames[index];
            if (bitmap == null)
            {
                try
                {
                    BitmapImage decoded = new BitmapImage();
                    decoded.BeginInit();
                    decoded.CacheOption = BitmapCacheOption.OnLoad;
                    decoded.UriSource = new Uri(files[index], UriKind.Absolute);
                    decoded.EndInit();
                    decoded.Freeze();
                    frames[index] = decoded;
                    bitmap = decoded;
                }
                catch (Exception ex)
                {
                    if (App.IsFatalRenderFailure(ex)) throw;
                    App.Log("EnhancedArt " + key, ex);
                    return null;
                }
            }
            return bitmap;
        }
        public Rect Endpoint(string name)
        {
            string key = name ?? "";
            Rect value;
            if (endpoints.TryGetValue(key, out value)) return value;
            int count = FrameCount(key);
            if (count > 0)
            {
                BitmapSource last = Get(key, count - 1);
                if (last != null)
                {
                    value = OpaqueBounds(last);
                    endpoints[key] = value;
                    return value;
                }
            }
            return new Rect(0, 0, 512, 512);
        }
        internal int CachedClipCount { get { return clips.Count; } }
        private BitmapSource[] GetOrCreateClipCache(string name, int length)
        {
            BitmapSource[] frames;
            LinkedListNode<string> node;
            if (clips.TryGetValue(name, out frames))
            {
                if (cacheNodes.TryGetValue(name, out node))
                {
                    cacheOrder.Remove(node);
                    cacheOrder.AddLast(node);
                }
                return frames;
            }
            while (clips.Count >= MaxCachedClips && cacheOrder.First != null)
            {
                string oldest = cacheOrder.First.Value;
                cacheOrder.RemoveFirst();
                cacheNodes.Remove(oldest);
                clips.Remove(oldest);
            }
            frames = new BitmapSource[length];
            clips[name] = frames;
            cacheNodes[name] = cacheOrder.AddLast(name);
            return frames;
        }
        public static Rect OpaqueBounds(BitmapSource source)
        {
            FormatConvertedBitmap rgba = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int width = rgba.PixelWidth, height = rgba.PixelHeight, stride = width * 4;
            byte[] pixels = new byte[stride * height]; rgba.CopyPixels(pixels, stride, 0);
            int x0 = width, y0 = height, x1 = -1, y1 = -1;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                if (pixels[y * stride + x * 4 + 3] > 24)
                { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
            return x1 < x0 ? new Rect(0, 0, width, height) : new Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }
    }

    internal sealed class EnhancedAction
    {
        public string Name { get; private set; }
        public string PendingState { get; private set; }
        public long StartedAt { get; private set; }
        public long Duration { get; private set; }
        public int FrameCount { get; private set; }
        public bool Reverse { get; private set; }
        public bool IsBridge { get { return PendingState != null; } }
        public bool Active { get { return Name != null; } }
        public void Start(string name, long now, long duration, string pendingState, bool reverse)
        { Start(name, now, duration, pendingState, reverse, 6); }
        public void Start(string name, long now, long duration, string pendingState, bool reverse, int frameCount)
        { Name = name; StartedAt = now; Duration = Math.Max(1, duration); PendingState = pendingState; Reverse = reverse; FrameCount = Math.Max(1, frameCount); }
        public int Frame(long now)
        {
            int count = Math.Max(1, FrameCount);
            int[] weights = WeightsFor(Name, count);
            int total = 0; foreach (int weight in weights) total += weight;
            double time = Math.Max(0, now - StartedAt) * (double)total / Duration;
            int last = count - 1;
            int frame = last;
            for (int i = 0; i < count; i++) { if (time < weights[i]) { frame = i; break; } time -= weights[i]; }
            return Reverse ? last - frame : frame;
        }
        private static int[] WeightsFor(string name, int count)
        {
            if (count == 6) return Weights(name);
            int[] result = new int[count];
            for (int i = 0; i < count; i++) result[i] = 100;
            if (count == 24)
            {
                if (name == "salute") { result[8] = 135; result[12] = 175; result[13] = 140; }
                else if (name == "wing-stretch") { result[7] = 140; result[11] = 140; }
                else if (name == "yawn") { result[7] = 160; result[8] = 145; result[15] = 75; result[16] = 75; result[17] = 75; }
                else if (name == "cider") { result[7] = 130; result[11] = 160; result[16] = 130; }
                else if (name == "sneak-read") { result[6] = 130; result[12] = 150; result[16] = 120; result[17] = 150; }
                else if (name == "hover-kick") { result[11] = 125; result[12] = 145; }
                else if (name == "brohoof") { result[6] = 120; result[7] = 75; result[8] = 145; result[9] = 155; result[11] = 135; }
            }
            return result;
        }
        private static int[] Weights(string name)
        {
            if (name == "hair") return new int[] { 220, 100, 100, 130, 180, 470 };
            if (name == "proud") return new int[] { 140, 160, 160, 500, 120, 120 };
            if (name == "preen") return new int[] { 180, 230, 300, 300, 260, 230 };
            if (name == "close-book") return new int[] { 80, 110, 180, 180, 150, 140 };
            if (name == "interrupt-book") return new int[] { 45, 55, 80, 110, 85, 45 };
            if (name == "wing-stretch") return new int[] { 140, 180, 260, 220, 140, 100 };
            if (name == "impatient") return new int[] { 140, 180, 240, 200, 140, 100 };
            if (name == "hover-kick") return new int[] { 140, 160, 200, 220, 160, 120 };
            if (name == "sneak-read") return new int[] { 140, 180, 240, 240, 160, 120 };
            if (name == "yawn") return new int[] { 120, 160, 280, 200, 140, 100 };
            if (name == "cider") return new int[] { 140, 160, 220, 240, 140, 100 };
            if (name == "salute") return new int[] { 120, 160, 220, 260, 140, 100 };
            if (name == "ear-tail") return new int[] { 160, 180, 180, 180, 160, 140 };
            if (name == "sleep-roll") return new int[] { 160, 180, 240, 180, 140, 100 };
            return new int[] { 100, 90, 100, 110, 110, 90 };
        }
        public void JumpToFrame(int frameIndex, long now)
        {
            if (!Active) return;
            int count = Math.Max(1, FrameCount);
            int last = count - 1;
            int target = Math.Max(0, Math.Min(last, Reverse ? last - frameIndex : frameIndex));
            int[] weights = WeightsFor(Name, count);
            int total = 0;
            int before = 0;
            for (int i = 0; i < count; i++)
            {
                if (i < target) before += weights[i];
                total += weights[i];
            }
            long offset = total > 0 ? (long)Math.Ceiling((double)before * Duration / total) : 0;
            StartedAt = now - offset;
        }
        public bool Finished(long now) { return Active && now - StartedAt >= Duration; }
        public void Cancel() { Name = null; PendingState = null; }
    }

    internal sealed class FocusReturnPosition
    {
        public Point ScreenPosition;
        public EdgeDockTarget Dock;
    }
}
