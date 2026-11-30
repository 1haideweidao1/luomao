using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using 海战棋肉鸽;

namespace HaiZhanRogue.Wpf
{
    // ===== 本机文件存档（不连数据库）=====
    // 三个 JSON 文件，全部放在 %LOCALAPPDATA%\HaiZhanRogue\ 下：
    //   records.json   战绩（一局一条，最多留 200 条，满了先淘汰最低分）
    //   settings.json  设置键值（音效音量/音乐音量/静音）
    //   run.json       航程存档（RunState + 本层选项 + 摘要）
    // 三条原则：
    //   1) 文件层只是"增强"：目录不可写就 Ready=false，游戏照常能玩，只是不存；
    //   2) 写文件先写 .tmp 再替换，避免断电/崩溃留下半截 JSON；
    //   3) 自检/截图模式（DSH_UI_SMOKE / DSH_UI_SNAP）默认不写盘，测试不污染玩家存档。
    public static class Store
    {
        public static bool Ready;
        public static string LastError = "";
        public static string Root = "";
        public static string Server = "本机文件";

        // DSH_STORE_WRITE=1 可强制放开写入，专门用来验证真实落盘链路
        public static bool TestMode =
            (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DSH_UI_SMOKE"))
             || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DSH_UI_SNAP")))
            && Environment.GetEnvironmentVariable("DSH_STORE_WRITE") != "1";

        public struct Record
        {
            public int Score, Floors, Floor, Hp, Gold, RelicCount;
            public bool Win;
            public string Faction;
            public string Ending;      // 归航 / 驻守 / 起锚 / 失联
            public DateTime At;

            public string Line()
            {
                string when = At == default(DateTime) ? "" : At.ToLocalTime().ToString("MM-dd HH:mm");
                return Score + " 分　" + Floors + " 层航程 · 第 " + Floor + " 层　"
                    + (Win ? "通关" : "沉没") + "　" + (Faction ?? "") + "　" + when;
            }
        }

        public class Snapshot
        {
            public int Version = 1;
            public RunState Run;
            public int[] Nodes = new int[0];
            public string Faction = "";
            public DateTime SavedAt;
        }

        class RunFile
        {
            public string Summary = "";
            public DateTime SavedAt;
            public Snapshot Snap;
        }

        static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        static Dictionary<string, string> _cfg = new Dictionary<string, string>();
        static bool _cfgLoaded;

        // ===== 初始化 =====
        // 依次试几个目录，第一个能真写文件的就用它：优先 exe 同级的工程文件夹（存档与程序放在一起），
        // 该处不可写（例如装在 Program Files、从只读盘运行）时自动降级到用户配置目录，保证仍能存。
        public static void Init()
        {
            Ready = false;
            LastError = "";
            StringBuilder errs = new StringBuilder();
            foreach (string cand in Candidates())
            {
                if (string.IsNullOrEmpty(cand)) continue;
                try
                {
                    Root = Path.GetFullPath(cand);
                    Directory.CreateDirectory(Root);
                    // 探针：真的写一个文件再删掉，比只判断目录存在可靠。
                    // 用固定名（覆盖写），个别环境删不掉也只是留一个 2 字节的文件，不会每次启动越积越多
                    string probe = Path.Combine(Root, "_probe.tmp");
                    File.WriteAllText(probe, "ok", new UTF8Encoding(false));
                    try { File.Delete(probe); } catch { }
                    Ready = true;
                    LastError = "";
                    return;
                }
                catch (Exception ex)
                {
                    errs.Append((errs.Length == 0 ? "" : " | ") + cand + " → " + ex.GetType().Name + ": " + ex.Message);
                }
            }
            Root = DefaultRoot();
            LastError = "没有可写的存档目录：" + errs;
        }

        static List<string> Candidates()
        {
            List<string> list = new List<string>();
            string envRoot = Environment.GetEnvironmentVariable("DSH_STORE_ROOT");
            if (!string.IsNullOrEmpty(envRoot))
            {
                list.Add(envRoot);   // 显式指定：只试这一个，失败就认失败，方便排查
                return list;
            }
            // 第一优先：exe 同级。存档、设置、档案都在程序旁边，整个文件夹可以直接拷走；
            // 交付包里 exe 与 config.ini 在顶层，读起来也是一处。
            string exeDir = Path.GetDirectoryName(Environment.ProcessPath ?? "");
            if (!string.IsNullOrEmpty(exeDir)) list.Add(exeDir);
            // 兜底：exe 同级不可写时退回用户配置目录
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrEmpty(local)) list.Add(Path.Combine(local, "HaiZhanRogue"));
            if (!string.IsNullOrEmpty(roaming)) list.Add(Path.Combine(roaming, "HaiZhanRogue"));
            return list;
        }

        // 默认取第一个候选（exe 同级）；DSH_STORE_ROOT 可整体改目录（自检用）
        static string DefaultRoot()
        {
            List<string> c = Candidates();
            return c.Count > 0 ? c[0] : Path.Combine(Path.GetTempPath(), "HaiZhanRogue");
        }

        static string PathOf(string name)
        {
            if (string.IsNullOrEmpty(Root)) Root = DefaultRoot();
            return Path.Combine(Root, name);
        }

        // ===== 通用文件读写 =====
        static T ReadJson<T>(string path)
        {
            if (!File.Exists(path)) return default(T);
            try
            {
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path, Encoding.UTF8), Json);
            }
            catch (Exception ex)
            {
                // 半截/损坏的 JSON 不能让游戏起不来：记下来，当没有
                LastError = "read " + Path.GetFileName(path) + ": " + ex.Message;
                return default(T);
            }
        }

        static bool WriteJson<T>(string path, T obj)
        {
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(obj, Json), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return true;
            }
            catch (Exception ex)
            {
                LastError = "write " + Path.GetFileName(path) + ": " + ex.Message;
                return false;
            }
        }

        // ===== 设置 =====
        static void EnsureCfg()
        {
            if (_cfgLoaded) return;
            _cfgLoaded = true;
            Dictionary<string, string> d = ReadJson<Dictionary<string, string>>(PathOf("settings.json"));
            _cfg = d ?? new Dictionary<string, string>();
        }

        public static string GetSetting(string key, string fallback)
        {
            EnsureCfg();
            string v;
            return _cfg.TryGetValue(key, out v) && v != null ? v : fallback;
        }

        public static void SetSetting(string key, string value)
        {
            if (!Ready) return;
            EnsureCfg();
            _cfg[key] = value ?? "";
            if (TestMode) return;      // 自检只改内存，不碰玩家的 settings.json
            WriteJson(PathOf("settings.json"), _cfg);
        }

        // 移除一个键（自检清理用）
        static void DropSetting(string key)
        {
            EnsureCfg();
            _cfg.Remove(key);
            if (Ready && !TestMode) WriteJson(PathOf("settings.json"), _cfg);
        }

        // ===== 战绩 =====
        const int RecordCap = 200;

        static List<Record> LoadRecords()
        {
            List<Record> list = ReadJson<List<Record>>(PathOf("records.json"));
            return list ?? new List<Record>();
        }

        public static void AddRecord(Record r)
        {
            if (!Ready || TestMode) return;
            List<Record> list = LoadRecords();
            if (r.At == default(DateTime)) r.At = DateTime.Now;
            list.Add(r);
            if (list.Count > RecordCap)
            {
                // 满了先淘汰最低分（同分淘汰更早的），保证榜上永远是强的
                list.Sort((a, b) => a.Score == b.Score ? a.At.CompareTo(b.At) : b.Score.CompareTo(a.Score));
                list.RemoveRange(RecordCap, list.Count - RecordCap);
            }
            WriteJson(PathOf("records.json"), list);
        }

        public static Record? Best()
        {
            List<Record> list = LoadRecords();
            if (list.Count == 0) return null;
            Record best = list[0];
            for (int i = 1; i < list.Count; i++) if (list[i].Score > best.Score) best = list[i];
            return best;
        }

        public static List<Record> Top(int n)
        {
            List<Record> list = LoadRecords();
            list.Sort((a, b) => a.Score == b.Score ? a.At.CompareTo(b.At) : b.Score.CompareTo(a.Score));
            if (n < list.Count) list.RemoveRange(Math.Max(0, n), list.Count - Math.Max(0, n));
            return list;
        }

        public static int RecordCount()
        {
            return LoadRecords().Count;
        }

        // ===== 航程存档 =====
        public static void SaveRun(Snapshot snap, string summary)
        {
            if (!Ready || snap == null || TestMode) return;
            RunFile f = new RunFile
            {
                Summary = summary ?? "",
                SavedAt = DateTime.Now,
                Snap = snap
            };
            WriteJson(PathOf("run.json"), f);
        }

        public static Snapshot LoadRun(out string summary)
        {
            summary = "";
            if (!Ready) return null;
            RunFile f = ReadJson<RunFile>(PathOf("run.json"));
            if (f == null || f.Snap == null) return null;
            summary = f.Summary ?? "";
            f.Snap.SavedAt = f.SavedAt;
            return f.Snap;
        }

        public static void ClearRun()
        {
            if (!Ready || TestMode) return;
            try
            {
                if (File.Exists(PathOf("run.json"))) File.Delete(PathOf("run.json"));
            }
            catch (Exception ex) { LastError = ex.Message; }
        }

        // ===== 自检：真实写读一个临时文件 + 序列化往返 + 设置内存往返 =====
        public static string SelfTest()
        {
            Init();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("store ready=" + Ready + " root='" + Root + "' err='" + LastError + "'");
            if (!Ready) return sb.ToString();

            // 设置（只在内存里走一遍，测试键随后删掉）
            SetSetting("_selftest", "v1");
            string got = GetSetting("_selftest", "");
            DropSetting("_selftest");
            sb.AppendLine("store setting roundtrip=" + (got == "v1") + " got='" + got + "'");

            // 存档结构往返（不落盘）
            Snapshot s = new Snapshot { Faction = "自检", Nodes = new int[] { 0, 2, 4 } };
            s.Run = new RunState { HP = 4, MaxHP = 5, Gold = 233, Floor = 7, TotalFloors = 12 };
            s.Run.Fleet.Add(2);
            s.Run.Relics.Add(RelicType.GoldCompass);
            s.Run.Shells.Add(ShellPool.Make(ShellType.Cross));
            string payload = JsonSerializer.Serialize(s, Json);
            Snapshot s2 = JsonSerializer.Deserialize<Snapshot>(payload, Json);
            bool ok = s2 != null && s2.Run != null && s2.Run.HP == 4 && s2.Run.Gold == 233
                && s2.Run.Floor == 7 && s2.Run.TotalFloors == 12
                && s2.Run.Fleet.Count == 1 && s2.Run.Relics.Count == 1
                && s2.Run.Relics[0] == RelicType.GoldCompass
                && s2.Run.Shells.Count == 1 && s2.Run.Shells[0].Type == ShellType.Cross
                && s2.Nodes != null && s2.Nodes.Length == 3 && s2.Nodes[2] == 4;
            sb.AppendLine("store snapshot roundtrip=" + ok + " bytes=" + payload.Length);

            // 文件写读探针（临时文件名，写完删掉）
            string tmp = PathOf("_selftest_records.json");
            List<Record> probe = new List<Record>();
            probe.Add(new Record { Score = -1, Floors = 1, Floor = 1, Faction = "自检", At = DateTime.Now });
            bool wrote = WriteJson(tmp, probe);
            List<Record> back = ReadJson<List<Record>>(tmp);
            bool readOk = back != null && back.Count == 1 && back[0].Score == -1;
            try { File.Delete(tmp); } catch { }
            sb.AppendLine("store file write=" + wrote + " read=" + readOk + " records=" + RecordCount());

            if (Environment.GetEnvironmentVariable("DSH_STORE_SEED_SAVE") == "1")
            {
                Snapshot demo = new Snapshot();
                demo.Faction = "后勤补给";
                demo.Nodes = new int[] { 0, 2, 3 };
                demo.Run = new RunState { HP = 4, MaxHP = 5, Gold = 420, Floor = 5, TotalFloors = 12 };
                demo.Run.Fleet.Add(3);
                demo.Run.Fleet.Add(2);
                demo.Run.Relics.Add(RelicType.Telescope);
                RunFile f = new RunFile { Summary = "第 5/12 层 · 4/5 血 · 420 金 · 藏品 1 件 · 后勤补给", SavedAt = DateTime.Now, Snap = demo };
                WriteJson(PathOf("run.json"), f);
                sb.AppendLine("store demo save seeded=True");
            }

            // 演示用：直接落到归墟海沟第 3 场（岑）之前。DSH_STORE_SEED_TRENCH=3
            // 载入后 ContinueRun 看到 TrenchStage>0 会进 ShowTrenchRest，点任一整顿项即开打岑。
            if (Environment.GetEnvironmentVariable("DSH_STORE_SEED_TRENCH") == "3")
            {
                Snapshot cen = new Snapshot { Version = 1, Faction = "后勤补给" };
                cen.Nodes = new int[0];
                cen.Run = new RunState
                {
                    HP = 9, MaxHP = 9, Gold = 1200,
                    Floor = GameConfig.Floors,                 // 第 24 层已打穿（归墟是通关之后的追加航程）
                    TotalFloors = GameConfig.Floors,
                    DeployLimit = 5,
                    CapBonus = 0,
                    AmmoBonus = 0,
                    FreeRefresh = 0,
                    MiniBossBonus = GameConfig.MiniBossScoreBonus,
                    TrenchStage = 3,                           // 关键：3 = 第 3 场（岑）之前
                    MapSeed = 20261126,
                    CurrentNode = -1,
                    MapPath = "",
                    MemoryShards = 3,
                    LanternClue = 1,
                    OldZhouClue = 0,
                    TideCrystal = 0,
                    SunkCellsTotal = 96,
                    ClearCount = 13,
                    StarCount = 27,
                    BattleCount = 20,
                    WipeCount = 1
                };
                // 五艘 23 格：第 24 层编制上限 24 格，留一格余量
                cen.Run.Fleet.Add(5); cen.Run.Fleet.Add(5); cen.Run.Fleet.Add(5);
                cen.Run.Fleet.Add(4); cen.Run.Fleet.Add(4);
                cen.Run.Skills.Add(SkillType.Scout);
                cen.Run.Skills.Add(SkillType.Sonar);
                cen.Run.Skills.Add(SkillType.Airstrike);
                // 归墟之锚必须还在身上：岑战胜利后由它净化成「起锚」并判 Awaken 结局
                cen.Run.Relics.Add(RelicType.CursedAnchor);
                cen.Run.Relics.Add(RelicType.IronAnchor);
                cen.Run.Relics.Add(RelicType.TwinCannon);
                cen.Run.Relics.Add(RelicType.TacticalManual);
                cen.Run.Relics.Add(RelicType.BattleCommand);
                for (int i = 0; i < cen.Run.Relics.Count; i++) cen.Run.RelicPaidPrice.Add(0);
                cen.Run.Shells.Add(ShellPool.Make(ShellType.Torpedo));
                cen.Run.Shells.Add(ShellPool.Make(ShellType.Cross));
                cen.Run.Shells.Add(ShellPool.Make(ShellType.DepthCharge));
                RunFile cf = new RunFile
                {
                    Summary = "第 24/24 层 · 归墟海沟 第 3 场之前 · 9/9 血 · 岑在下面",
                    SavedAt = DateTime.Now,
                    Snap = cen
                };
                bool cenSeeded = WriteJson(PathOf("run.json"), cf);
                sb.AppendLine("store trench save seeded=" + cenSeeded + " path='" + PathOf("run.json")
                    + "' trenchStage=" + cen.Run.TrenchStage + " fleetCells=" + cen.Run.FleetCells());
            }
            return sb.ToString();
        }
    }
}
