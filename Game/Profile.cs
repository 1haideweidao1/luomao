using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace HaiZhanRogue.Wpf
{
    // ===== 引航员档案（局外长线养成）=====
    // 沉银是局外资源：每局结算时入账，攒起来提升吃水等级，等级给局内开局加成。
    // 存 Store 目录下的 profile.json；文件层同样是"增强"，不可写就只留在内存。
    public static class Profile
    {
        public class Data
        {
            public int Crystal = 0;                 // 累计沉银
            public int Spent = 0;                   // 已消耗于吃水的沉银
            public List<string> Names = new List<string>();   // 船籍册：捞回来的名字
        }

        public static Data Current = new Data();

        static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        static bool _loaded;

        static string PathOf()
        {
            string root = Store.Root;
            if (string.IsNullOrEmpty(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HaiZhanRogue");
            return Path.Combine(root, "profile.json");
        }

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                string p = PathOf();
                if (File.Exists(p))
                {
                    Data d = JsonSerializer.Deserialize<Data>(File.ReadAllText(p, Encoding.UTF8), Json);
                    if (d != null) Current = d;
                }
            }
            catch { }
        }

        public static void Save()
        {
            if (!Store.Ready || Store.TestMode) return;
            try
            {
                string p = PathOf();
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                string tmp = p + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(Current, Json), new UTF8Encoding(false));
                if (File.Exists(p)) File.Replace(tmp, p, null);
                else File.Move(tmp, p);
            }
            catch { }
        }

        // 可用沉银 = 累计 - 已消耗
        public static int Available
        {
            get { Load(); return Math.Max(0, Current.Crystal - Current.Spent); }
        }

        // 吃水等级：只认"已经沉进锚里的沉银"（Spent），每 200 一级。
        // 2026-11-25 修复：旧版按累计 Crystal/200 算，导致 Attune() 扣了 200 沉银却一级都不涨
        // （档案页会显示"吃水 1 级｜沉银 80（累计 280）"这种被吞掉 200 的状态）。
        // 现在等级与 Attune 严格对应：点一次"吃水 +1"，扣 200，等级 +1。
        public static int Resonance
        {
            get { Load(); return Current.Spent / 200; }
        }

        public static void AddCrystal(int n)
        {
            if (n <= 0) return;
            Load();
            Current.Crystal += n;
            Save();
        }

        public static void AddName(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            Load();
            if (!Current.Names.Contains(name)) Current.Names.Add(name);
            Save();
        }

        // 沉没者的名字池：捞回一段记忆，就捞回一个名字
        static readonly string[] NamePool =
        {
            "「白鸥号」大副 · 陈屿", "「远山号」船长 · 林望舒", "「望澜号」轮机长 · 赵铁生",
            "「归雁号」领航员 · 苏晚", "「拾贝号」水手 · 阿禾", "「定波号」炮长 · 韩惊蛰",
            "「照夜号」医师 · 温玉", "「渡厄号」大副 · 陆知远", "「衔星号」船长 · 沈孤鸿",
            "「逐浪号」水手长 · 石头", "「枕星号」电台员 · 小满", "「破晓号」瞭望手 · 阿黎",
        };

        // 按序号取一个名字（同一局内不重复由 MemoryShards 递增保证）
        public static string NameAt(int index)
        {
            if (index < 0) index = 0;
            return NamePool[index % NamePool.Length];
        }

        // ===== 局内开局加成（随吃水等级成长）=====
        public static int BonusHp() { return Math.Min(4, Resonance / 2); }        // 初始生命 +
        public static int BonusGold() { return Math.Min(300, Resonance * 25); }   // 初始金币 +
        public static int RerouteDiscount() { return Math.Min(60, Resonance * 6); } // 改道折扣 %
        public static int StartRelicSlots() { return Resonance >= 6 ? 1 : 0; }     // 开局额外藏品

        public static string Summary()
        {
            Load();
            return "吃水 " + Resonance + " 级 ｜ 沉银 " + Available + "（累计 " + Current.Crystal + "）"
                + " ｜ 船籍册 " + Current.Names.Count + " 个名字";
        }

        // 吃水提升：把可用沉银转成"已消耗"，每级 200，返回是否升了级
        public static bool Attune()
        {
            Load();
            if (Available < 200) return false;
            Current.Spent += 200;
            Save();
            return true;
        }
    }
}
