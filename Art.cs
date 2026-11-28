using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HaiZhanRogue.Wpf
{
    // 美术资源加载层。
    // 约定：只从 <程序目录>\Game\Art\<相对路径> 读，例：icons/relic_iron_anchor.png
    // 找不到或解码失败一律返回 null —— 调用方必须能退回纯文字形态，绝不因为缺图崩掉。
    public static class Art
    {
        static readonly Dictionary<string, BitmapImage> Cache = new Dictionary<string, BitmapImage>();
        static readonly Dictionary<string, bool> Missing = new Dictionary<string, bool>();

        public static string RootDir { get { return Path.Combine(AppContext.BaseDirectory, "Game", "Art"); } }

        public static BitmapImage Load(string rel)
        {
            if (string.IsNullOrEmpty(rel)) return null;

            BitmapImage hit;
            if (Cache.TryGetValue(rel, out hit)) return hit;

            bool bad;
            if (Missing.TryGetValue(rel, out bad)) return null;

            try
            {
                string p = Path.Combine(RootDir, rel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(p)) { Missing[rel] = true; return null; }

                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                // OnLoad：读完就释放文件句柄，别把 Game\Art 锁住（改图不用重启程序）
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bmp.UriSource = new Uri(p, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();

                Cache[rel] = bmp;
                return bmp;
            }
            catch (Exception)
            {
                Missing[rel] = true;
                return null;
            }
        }

        public static bool Has(string rel) { return Load(rel) != null; }

        // 生成一个定尺寸的 Image；缺图返回 null，调用方据此退回文字
        public static Image Icon(string rel, double size, string tip = null)
        {
            BitmapImage bmp = Load(rel);
            if (bmp == null) return null;

            Image img = new Image
            {
                Source = bmp,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            if (tip != null) img.ToolTip = tip;
            return img;
        }

        // 生成任意宽高的图片（立绘 / 结局插画）。fill=true 时填满并裁边
        public static Image Picture(string rel, double w, double h, bool fill = false, string tip = null)
        {
            BitmapImage bmp = Load(rel);
            if (bmp == null) return null;

            Image img = new Image
            {
                Source = bmp,
                Width = w,
                Height = h,
                Stretch = fill ? Stretch.UniformToFill : Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            if (fill) img.ClipToBounds = true;
            if (tip != null) img.ToolTip = tip;
            return img;
        }

        // 自检用：命中缓存张数 / 判为缺失的张数
        public static int CachedCount { get { return Cache.Count; } }
        public static int MissingCount { get { return Missing.Count; } }

        public static void Reset()
        {
            Cache.Clear();
            Missing.Clear();
        }
    }
}
