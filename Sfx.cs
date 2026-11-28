using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Media;

namespace HaiZhanRogue.Wpf
{
    // 音效层：每个音效开一池 MediaPlayer（轮的用），短音效连打不会互相截断。
    // 四条原则：
    //   1) 文件缺了就静默跳过，音频问题不能拖垮游戏；
    //   2) MediaPlayer 在 MediaOpened 之前 Play 会被丢掉 —— 先记账，打开后补播；
    //   3) 打开是异步且串行的（实测并发开 11 个要 7 秒以上），所以只预载常用音效，其余首次用到再开；
    //   4) 每次播放的音量带一点随机抖动 —— 同一发炮弹重复 30 遍才不会像机器在敲。
    public static class Sfx
    {
        // 与 Game\Audio\ 下的文件名一一对应；顺序 = 预载优先级
        // 前 5 个是开局 5 秒内就要用的：按钮、两种 UI 基调、开炮、命中
        public static readonly string[] Names =
        {
            "click", "ui_confirm", "ui_back", "fire", "hit",
            "miss", "sink", "enemy_fire",
            "damage", "skill", "buy", "relic",
            // 预警音：零号起锚与绝活预告原本用它，现已分别换成 anchor_chain / anchor_bell。
            // 条目保留——它是唯一一条通用「要注意了」的声，后面新机制可以直接接。
            "warning",
            // 锚音层：BOSS 的钟、阶段爆发的锣、零号起锚的铁（全部来自外部 CC0 素材）
            "anchor_bell", "anchor_gong", "anchor_chain",
            // 结局收束
            "win",
            // 连击用的升调变体（由 hit/sink 重采样生成，不用新素材）
            "hit2", "hit3", "sink2",
            // 连杀 sting：击沉第二艘起逐级往上，第 5 档是满档
            "stk1", "stk2", "stk3", "stk4", "stk5"
        };

        const int PreloadCount = 5;

        // 炮声、命中声最容易连打，多备两个实例；UI 音会被连点，再宽一档
        const int PoolDefault = 2;
        const int PoolHeavy = 3;
        const int PoolUi = 4;

        public static bool Muted;          // 自检/截图时置 true，只加载不出声
        public static double Volume = 0.7; // 0..1

        static readonly Dictionary<string, List<MediaPlayer>> _players = new Dictionary<string, List<MediaPlayer>>();
        static readonly Dictionary<string, int> _cursor = new Dictionary<string, int>();
        static readonly HashSet<string> _opened = new HashSet<string>();
        static readonly HashSet<string> _pending = new HashSet<string>();
        static readonly Random _jitter = new Random();
        static bool _inited;
        static string _dir;

        // 自检用
        public static int PlayCount;
        public static string LastError = "";
        public static int OpenedCount { get { return _opened.Count; } }

        static int PoolOf(string name)
        {
            if (name == "fire" || name == "hit" || name == "miss" || name == "enemy_fire") return PoolHeavy;
            if (name == "click" || name == "ui_confirm" || name == "ui_back") return PoolUi;
            return PoolDefault;
        }

        public static void Init()
        {
            if (_inited) return;
            _inited = true;

            string vol = Environment.GetEnvironmentVariable("DSH_VOLUME");
            int v;
            if (int.TryParse(vol, out v))
            {
                if (v < 0) v = 0;
                if (v > 100) v = 100;
                Volume = v / 100.0;
            }

            _dir = Path.Combine(AppContext.BaseDirectory, "Game", "Audio");
            for (int i = 0; i < Names.Length && i < PreloadCount; i++) EnsureOpen(Names[i]);
            StartWarmup();
            StartProbe();
        }

        // 温机：开局先开 3 个保命，其余每 160ms 开一个排进队列。
        // 原因：MediaPlayer 在 MediaOpened 之前 Play 会被丢弃，而"打开后补播"会把音排到几秒之后 ——
        // 打击音一共二十来个，等玩到才开，第一次命中就是哑的。这是"层次感"必须付的启动成本。
        static void StartWarmup()
        {
            if (Muted) return;      // 自检/截图不出声，也没必要开这一堆播放器
            int i = 0;
            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(160);
            t.Tick += (s, e) =>
            {
                if (i >= Names.Length) { t.Stop(); return; }
                string n = Names[i++];
                if (!_players.ContainsKey(n)) EnsureOpen(n);
                else if (_players[n].Count < PoolOf(n)) Grow(n);
            };
            t.Start();
        }

        static string PathOf(string name)
        {
            if (_dir == null) _dir = Path.Combine(AppContext.BaseDirectory, "Game", "Audio");
            return Path.Combine(_dir, name + ".wav");
        }

        static void EnsureOpen(string name)
        {
            if (_players.ContainsKey(name)) return;
            string path = PathOf(name);
            if (!File.Exists(path)) return;

            _players[name] = new List<MediaPlayer>(PoolOf(name));
            _cursor[name] = 0;
            Grow(name);
        }

        // 池子是"用起来才长大"的：开局只开 1 个实例（打开是串行且慢的，
        // 一次开 11 个会把首次点击的音吃掉），之后每播一次补一个，很快长到目标数量
        static void Grow(string name)
        {
            List<MediaPlayer> pool = _players[name];
            int want = PoolOf(name);
            if (pool.Count >= want) return;
            string path = PathOf(name);
            if (!File.Exists(path)) return;
            try
            {
                MediaPlayer mp = new MediaPlayer();
                mp.Volume = 0;                       // 未起播前静音，避免实例互相漏音
                string n = name;
                mp.MediaOpened += (s, e) =>
                {
                    if (_opened.Add(n) && _pending.Remove(n)) PlayNow(n, 1.0, false);
                };
                mp.MediaFailed += (s, e) =>
                {
                    LastError = n + ": " + (e.ErrorException != null ? e.ErrorException.Message : "unknown");
                };
                mp.Open(new Uri(path, UriKind.Absolute));
                pool.Add(mp);
            }
            catch
            {
                // 打不开就当没有这个音效
            }
        }

        static void PlayNow(string name, double volScale)
        {
            PlayNow(name, volScale, true);
        }

        static void PlayNow(string name, double volScale, bool grow)
        {
            List<MediaPlayer> pool;
            if (!_players.TryGetValue(name, out pool) || pool.Count == 0) return;

            int idx = _cursor[name];
            _cursor[name] = (idx + 1) % pool.Count;
            MediaPlayer mp = pool[idx];
            try
            {
                // ±7% 的音量抖动：同一种炮声连着响也不会像复读
                double jit = 0.93 + _jitter.NextDouble() * 0.14;
                double v = Volume * volScale * jit;
                if (v < 0) v = 0;
                if (v > 1) v = 1;
                mp.Position = TimeSpan.Zero;
                mp.Volume = v;
                mp.Play();
                PlayCount++;
            }
            catch
            {
                // 播放失败不影响游戏
            }
            if (grow) Grow(name);     // 播过就补一个实例，连打时才不会互相截断
        }

        public static bool Has(string name) { return File.Exists(PathOf(name)); }

        // 给 Mix.Report 之类的自检用
        public static string PathOfPublic(string name) { return PathOf(name); }

        public static void Play(string name) { Play(name, 1.0); }

        public static void Play(string name, double volScale)
        {
            if (Muted) return;
            Init();
            if (!File.Exists(PathOf(name))) return;
            if (!_players.ContainsKey(name)) EnsureOpen(name);
            if (!_opened.Contains(name)) { _pending.Add(name); return; }
            PlayNow(name, volScale);
        }

        // 延后播放：给"炮响 → 一顿 → 命中"的节拍用（音画用同一个 Delay）
        public static void PlayAfter(string name, int delayMs) { PlayAfter(name, delayMs, 1.0); }

        public static void PlayAfter(string name, int delayMs, double volScale)
        {
            if (Muted) return;
            if (delayMs <= 0) { Play(name, volScale); return; }
            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(delayMs);
            t.Tick += (s, e) =>
            {
                t.Stop();
                double vol = volScale;
                Play(name, vol);
            };
            t.Start();
        }

        public static double PositionOf(string name)
        {
            List<MediaPlayer> pool;
            if (!_players.TryGetValue(name, out pool)) return -1;
            if (pool.Count == 0) return -1;
            try { return pool[0].Position.TotalSeconds; } catch { return -1; }
        }

        // 真机探针：DSH_AUDIO_PROBE=1 时把播放头写进 DSH_AUDIO_LOG。
        // 无头自检里消息泵不推进 WPF 媒体管线，只能开真窗口验证"确实在出声"。
        static bool _probeStarted, _probePlayed;
        static void StartProbe()
        {
            if (_probeStarted) return;
            _probeStarted = true;
            string logPath = Environment.GetEnvironmentVariable("DSH_AUDIO_LOG");
            if (string.IsNullOrEmpty(logPath)) return;
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DSH_UI_SMOKE"))) return;

            Muted = false;
            System.Windows.Threading.DispatcherTimer timer = new System.Windows.Threading.DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(400);
            int tick = 0;
            timer.Tick += (s, e) =>
            {
                tick++;
                // 打开是异步的：等 sink 真的 Opened 之后再起播
                if (!_probePlayed && _opened.Contains("fire")) { _probePlayed = true; PlayNow("fire", 1.0); }
                StringBuilder one = new StringBuilder();
                one.Append("tick=" + tick + " opened=" + _opened.Count + "/" + Names.Length + " plays=" + PlayCount
                    + " fire=" + PositionOf("fire").ToString("0.000")
                    + " err='" + LastError + "'" + Environment.NewLine);
                try { File.AppendAllText(logPath, one.ToString()); } catch { }
                if (tick >= 30) timer.Stop();
            };
            timer.Start();
        }

        // 自检用：逐个报告文件、格式、时长（不依赖 MediaPlayer 的异步加载）
        public static string Report()
        {
            Init();
            StringBuilder sb = new StringBuilder();
            int ok = 0, missing = 0, badFormat = 0;
            for (int i = 0; i < Names.Length; i++)
            {
                string name = Names[i];
                string path = PathOf(name);
                bool file = File.Exists(path);
                if (file) ok++; else missing++;

                int rate = 0, ch = 0, bits = 0;
                double sec = -1;
                if (file) WavInfo(path, out rate, out ch, out bits, out sec);
                if (file && (rate != 44100 || bits != 16)) badFormat++;

                int pool = 0;
                List<MediaPlayer> pl;
                if (_players.TryGetValue(name, out pl)) pool = pl.Count;

                sb.AppendLine("sfx " + name + " file=" + file
                    + " bytes=" + (file ? new FileInfo(path).Length.ToString() : "0")
                    + " hz=" + rate + " ch=" + ch + " bits=" + bits
                    + " sec=" + (sec >= 0 ? sec.ToString("0.00") : "?")
                    + " pool=" + pool + "/" + PoolOf(name));
            }
            sb.AppendLine("sfx total ok=" + ok + " missing=" + missing + " not44k16bit=" + badFormat
                + " muted=" + Muted + " volume=" + Volume.ToString("0.00"));
            return sb.ToString();
        }

        // 直接读 RIFF 头：自检里能立刻拿到采样率与时长，不受异步加载影响
        static bool WavInfo(string path, out int rate, out int channels, out int bits, out double seconds)
        {
            rate = 0; channels = 0; bits = 0; seconds = -1;
            try
            {
                using (FileStream fs = File.OpenRead(path))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (new string(br.ReadChars(4)) != "RIFF") return false;
                    br.ReadInt32();
                    if (new string(br.ReadChars(4)) != "WAVE") return false;
                    while (fs.Position + 8 <= fs.Length)
                    {
                        string id = new string(br.ReadChars(4));
                        int size = br.ReadInt32();
                        if (id == "fmt ")
                        {
                            br.ReadInt16();                 // audio format
                            channels = br.ReadInt16();
                            rate = br.ReadInt32();
                            br.ReadInt32();                 // byte rate
                            br.ReadInt16();                 // block align
                            bits = br.ReadInt16();
                            if (size > 16) fs.Position += size - 16;
                        }
                        else if (id == "data")
                        {
                            if (rate > 0 && channels > 0 && bits > 0)
                                seconds = (double)size / (rate * channels * (bits / 8));
                            return true;
                        }
                        else
                        {
                            fs.Position += size;
                        }
                        if (size % 2 == 1) fs.Position++;       // RIFF 块按偶数字节对齐
                    }
                }
            }
            catch { }
            return false;
        }
    }
}
