using System;
using System.IO;
using System.Windows.Media;

namespace HaiZhanRogue.Wpf
{
    // 演出字体加载层（与 Art 同一套路）：只从 <程序目录>\Game\Font\ 读，
    // 找不到或读不进就返回 null —— 调用方必须保持原字体，绝不因为缺字体崩掉或抛异常。
    public static class DisplayFont
    {
        // 字体文件内部的字族名（不是文件名）。Game\Font 里放的就是思源宋体 Heavy。
        public const string FamilyName = "Source Han Serif CN";

        static bool _tried;
        static FontFamily _family;

        public static string RootDir { get { return Path.Combine(AppContext.BaseDirectory, "Game", "Font"); } }

        public static FontFamily Family
        {
            get
            {
                if (_tried) return _family;
                _tried = true;

                try
                {
                    if (!Directory.Exists(RootDir)) return null;
                    if (Directory.GetFiles(RootDir, "*.otf").Length == 0
                        && Directory.GetFiles(RootDir, "*.ttf").Length == 0) return null;

                    string dir = RootDir.Replace('\\', '/');
                    if (!dir.EndsWith("/")) dir += "/";
                    Uri uri = new Uri("file:///" + dir, UriKind.Absolute);

                    foreach (FontFamily f in Fonts.GetFontFamilies(uri))
                    {
                        string src = f.Source ?? "";
                        if (src.Equals("./#" + FamilyName, StringComparison.OrdinalIgnoreCase)
                            || src.Equals(FamilyName, StringComparison.OrdinalIgnoreCase))
                        {
                            // 只是拿着名字不够：真取一次字型，确认字库里有人脸
                            foreach (Typeface tf in f.GetTypefaces())
                            {
                                if (tf.TryGetGlyphTypeface(out GlyphTypeface gt) && gt != null) { _family = f; break; }
                            }
                            if (_family != null) break;
                        }
                    }
                }
                catch (Exception)
                {
                    _family = null;
                }

                return _family;
            }
        }

        public static bool Ready { get { return Family != null; } }
    }
}
