using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HaiZhanRogue.Wpf
{
    // 设置项：音效音量 / 音乐音量 / 静音。
    // 优先读写 exe 同目录的 config.ini（便携、看得见、可手改）；
    // 文件不存在或不可写时，回退到本机存档目录里的 settings.json，程序照常能玩。
    // 优先级：命令行环境变量 > config.ini > settings.json > 代码默认值。
    public static class Cfg
    {
        public const string KeySfx = "sfx_volume";
        public const string KeyBgm = "bgm_volume";
        public const string KeyMuted = "muted";
        public const string FileName = "config.ini";

        public static int SfxVol = 70;     // 0..100
        public static int BgmVol = 45;     // 0..100
        public static bool Muted;

        static bool _loaded;
        static string _iniPath;

        // 配置文件位置：先找 exe 同目录，再找上一级目录（交付包顶层放 exe 与 config.ini、
        // 程序本体在 app\ 子目录，就是靠这一级回退找到顶层的 config.ini）。
        // 都找不到时，写回 exe 同目录。
        public static string IniPath()
        {
            if (_iniPath != null) return _iniPath.Length == 0 ? null : _iniPath;
            try
            {
                string dir = Path.GetDirectoryName(Environment.ProcessPath ?? "");
                if (string.IsNullOrEmpty(dir)) { _iniPath = ""; return null; }
                string own = Path.Combine(dir, FileName);
                string parentDir = Path.GetDirectoryName(dir.TrimEnd(System.IO.Path.DirectorySeparatorChar));
                string upper = string.IsNullOrEmpty(parentDir) ? "" : Path.Combine(parentDir, FileName);
                if (File.Exists(own)) _iniPath = own;
                else if (upper.Length > 0 && File.Exists(upper)) _iniPath = upper;
                else _iniPath = own;
            }
            catch { _iniPath = ""; }
            return _iniPath.Length == 0 ? null : _iniPath;
        }

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            Dictionary<string, string> ini = Read();
            if (ini != null)
            {
                SfxVol = Clamp(Parse(ini.ContainsKey(KeySfx) ? ini[KeySfx] : null, 70));
                BgmVol = Clamp(Parse(ini.ContainsKey(KeyBgm) ? ini[KeyBgm] : null, 45));
                Muted = (ini.ContainsKey(KeyMuted) ? ini[KeyMuted] : "0") == "1";
                return;
            }
            // 没有 config.ini：沿用旧版存在 settings.json 里的值，保证老存档不丢设置
            SfxVol = Clamp(Parse(Store.GetSetting(KeySfx, "70"), 70));
            BgmVol = Clamp(Parse(Store.GetSetting(KeyBgm, "45"), 45));
            Muted = Store.GetSetting(KeyMuted, "0") == "1";
        }

        public static void Save()
        {
            string path = IniPath();
            if (path != null)
            {
                try
                {
                    File.WriteAllText(path, Text(), new UTF8Encoding(false));
                    return;
                }
                catch { }
            }
            Store.SetSetting(KeySfx, SfxVol.ToString(CultureInfo.InvariantCulture));
            Store.SetSetting(KeyBgm, BgmVol.ToString(CultureInfo.InvariantCulture));
            Store.SetSetting(KeyMuted, Muted ? "1" : "0");
        }

        public static string Text()
        {
            return "; 《落锚》配置文件：改完保存，下次启动生效。\r\n"
                + "; sfx_volume 音效音量 0-100；bgm_volume 音乐音量 0-100；muted 0=有声 1=静音。\r\n"
                + KeySfx + "=" + SfxVol.ToString(CultureInfo.InvariantCulture) + "\r\n"
                + KeyBgm + "=" + BgmVol.ToString(CultureInfo.InvariantCulture) + "\r\n"
                + KeyMuted + "=" + (Muted ? "1" : "0") + "\r\n";
        }

        // 读 ini；文件不存在返回 null（区别于"存在但为空"）
        static Dictionary<string, string> Read()
        {
            string path = IniPath();
            if (path == null || !File.Exists(path)) return null;
            Dictionary<string, string> map = new Dictionary<string, string>();
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = line.Substring(eq + 1).Trim();
                    if (val.StartsWith("\"") && val.EndsWith("\"") && val.Length >= 2)
                        val = val.Substring(1, val.Length - 2);
                    map[key] = val;
                }
            }
            catch { return null; }
            return map;
        }

        // 把设置落到实际发声层。环境变量存在时，音量仍以环境变量为准（截图/自检要能强制静音）
        public static void Apply()
        {
            string envVol = Environment.GetEnvironmentVariable("DSH_VOLUME");
            if (string.IsNullOrEmpty(envVol)) Sfx.Volume = SfxVol / 100.0;
            // 自检/截图的静音由环境变量强制，设置面板的"静音"只做叠加，不能反过来把测试环境吵醒
            bool envMute = Environment.GetEnvironmentVariable("DSH_NO_AUDIO") == "1"
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DSH_UI_SMOKE"))
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DSH_UI_SNAP"));
            Sfx.Muted = envMute || Muted;
            Bgm.Volume = BgmVol / 100.0;
            Bgm.Muted = Sfx.Muted;
            Bgm.Apply();
        }

        public static int Clamp(int v)
        {
            if (v < 0) return 0;
            if (v > 100) return 100;
            return v;
        }

        static int Parse(string s, int fallback)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }
}
