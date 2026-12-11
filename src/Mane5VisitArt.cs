using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace RainbowDashDesktop
{
    // Bounded, lazy PNG asset loader for Mane 5 visits. Keeps at most one active
    // visitor group plus the small shared prop/RD pose subset in memory at once.
    internal sealed class Mane5VisitArt
    {
        private const int MaxLoopFrames = 12;
        private readonly string rootDir;
        private readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private string activeVisitorGroup;

        public bool Complete { get; private set; }
        internal int CachedFrameCount { get { return cache.Values.Count(frame => frame != null); } }

        public Mane5VisitArt(string assetsDir)
        {
            rootDir = Path.Combine(assetsDir ?? "", "visits");
            Complete = VerifyRequiredAssets();
        }

        public bool HasVisitor(Mane5Visitor visitor)
        {
            if (!Complete) return false;
            string sample = SamplePathFor(visitor);
            return !String.IsNullOrEmpty(sample) && File.Exists(sample);
        }

        public void PrepareForVisitor(Mane5Visitor visitor)
        {
            string group = VisitorFolder(visitor);
            if (String.Equals(activeVisitorGroup, group, StringComparison.OrdinalIgnoreCase))
                return;
            // Evict previous visitor's frames so idle memory stays flat!
            cache.Clear();
            activeVisitorGroup = group;
        }

        public void ReleaseCachedFrames()
        {
            cache.Clear();
            activeVisitorGroup = null;
        }

        public BitmapSource GetRdPose(string poseKey)
        {
            if (String.IsNullOrEmpty(poseKey)) return null;
            return LoadCached("rd/" + poseKey);
        }

        public BitmapSource GetVisitorSprite(string spriteKey)
        {
            if (String.IsNullOrEmpty(spriteKey)) return null;
            BitmapSource frame = LoadCached(spriteKey);
            if (frame != null) return frame;

            int suffix = spriteKey.LastIndexOf('_') + 1;
            int index;
            if (suffix == 0 || spriteKey.Length - suffix != 2 ||
                !Int32.TryParse(spriteKey.Substring(suffix), NumberStyles.None, CultureInfo.InvariantCulture, out index) ||
                index >= MaxLoopFrames) return null;

            string prefix = spriteKey.Substring(0, suffix);
            for (int distance = 1; distance < MaxLoopFrames; distance++)
            {
                int previous = index - distance;
                int next = index + distance;
                if (previous < 0 && next >= MaxLoopFrames) break;
                if (previous >= 0) frame = LoadCached(prefix + previous.ToString("00", CultureInfo.InvariantCulture));
                if (frame == null && next < MaxLoopFrames) frame = LoadCached(prefix + next.ToString("00", CultureInfo.InvariantCulture));
                if (frame != null) return frame;
            }
            return null;
        }

        public BitmapSource GetProp(string propKey)
        {
            if (String.IsNullOrEmpty(propKey)) return null;
            return LoadCached("props/" + propKey);
        }

        private BitmapSource LoadCached(string relNoExt)
        {
            BitmapSource cached;
            if (cache.TryGetValue(relNoExt, out cached)) return cached;
            string full = Path.Combine(rootDir, relNoExt.Replace('/', Path.DirectorySeparatorChar) + ".png");
            if (!File.Exists(full))
            {
                cache[relNoExt] = null;
                return null;
            }
            try
            {
                BitmapImage bmp = new BitmapImage();
                using (FileStream stream = File.OpenRead(full))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = stream;
                    bmp.EndInit();
                    bmp.Freeze();
                }
                cache[relNoExt] = bmp;
                return bmp;
            }
            catch (Exception ex)
            {
                if (App.IsFatalRenderFailure(ex)) throw;
                App.Log("Mane5VisitArt", ex);
                cache[relNoExt] = null;
                return null;
            }
        }

        private bool VerifyRequiredAssets()
        {
            if (!Directory.Exists(rootDir)) return false;
            string[] required = {
                "rd/aj_0_catch_ready", "rd/aj_1_mug_caught", "rd/aj_2_chug_back", "rd/aj_3_foam_toast",
                "rd/pk_0_shock_jump", "rd/pk_1_belly_laugh", "rd/pk_2_high_hoof",
                "rd/fs_0_facehoof", "rd/fs_1_ear_cup", "rd/fs_2_cheer_pump", "rd/fs_3_tender_pat",
                "rd/tw_0_book_snatch", "rd/tw_1_hide_flust", "rd/tw_2_hide_stand", "rd/tw_3_peek_book",
                "rd/rr_0_mane_flinch", "rd/rr_1_curious", "rd/rr_1_curious_shades", "rd/rr_2_tip_shades", "rd/rr_3_hover_cool",
                "applejack/walk_mug_00", "applejack/walk_exit_00", "applejack/act_03", "applejack/act_04", "applejack/act_05",
                "pinkie/walk_push_00", "pinkie/act_01", "pinkie/act_02", "pinkie/act_03", "pinkie/act_04", "pinkie/leap", "pinkie/cannon_00",
                "fluttershy/fly_00", "fluttershy/fly_11", "fluttershy/shy_00", "fluttershy/shy_11", "fluttershy/yay_00", "fluttershy/yay_11", "fluttershy/land",
                "twilight/walk_magic_00", "twilight/walk_exit_00", "twilight/act_03", "twilight/act_04", "twilight/act_05",
                "rarity/walk_00", "rarity/act_03", "rarity/act_04", "rarity/act_05",
                "props/cider_mug", "props/daring_do_book", "props/star_shades_fly"
            };
            for (int i = 0; i < required.Length; i++)
            {
                string fp = Path.Combine(rootDir, required[i].Replace('/', Path.DirectorySeparatorChar) + ".png");
                if (!File.Exists(fp) || new FileInfo(fp).Length <= 0) return false;
            }
            return true;
        }

        private string SamplePathFor(Mane5Visitor visitor)
        {
            return Path.Combine(rootDir, VisitorFolder(visitor), visitor == Mane5Visitor.Fluttershy ? "shy_00.png" : (visitor == Mane5Visitor.Applejack ? "walk_mug_00.png" : (visitor == Mane5Visitor.PinkiePie ? "walk_push_00.png" : (visitor == Mane5Visitor.TwilightSparkle ? "walk_magic_00.png" : "walk_00.png"))));
        }

        private static string VisitorFolder(Mane5Visitor visitor)
        {
            switch (visitor)
            {
                case Mane5Visitor.Applejack: return "applejack";
                case Mane5Visitor.PinkiePie: return "pinkie";
                case Mane5Visitor.Fluttershy: return "fluttershy";
                case Mane5Visitor.TwilightSparkle: return "twilight";
                case Mane5Visitor.Rarity: return "rarity";
                default: return "applejack";
            }
        }
    }
}
