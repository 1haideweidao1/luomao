using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Media;

namespace 海战棋肉鸽
{
    // ===== 音效播放层 =====
    // 只负责播放，不含任何玩法逻辑。
    // 四条硬约束：
    //   1) 文件缺失时静默跳过、不抛异常，绝不影响游戏流程；
    //   2) 每个音效 3 个独立 voice 轮换，避免连击时后一声把前一声掐断（单实例必然掐断）；
    //   3) Init 时 Load() 预载，消除第一次播放的加载延迟；
    //   4) 环境变量 DSH_NO_AUDIO=1 可整体关闭，供 SelfTest / DSH_UI_SNAP 截图使用。
    // 只支持 PCM WAV（SoundPlayer 不支持 MP3 / 24bit / 浮点）。
    public static class Sfx
    {
        public const string Fire = "fire";
        public const string Hit = "hit";
        public const string Miss = "miss";
        public const string Sink = "sink";
        public const string Click = "click";
        public const string EnemyFire = "enemy_fire";
        public const string Damage = "damage";
        public const string Skill = "skill";
        public const string Buy = "buy";
        public const string Relic = "relic";
        public const string Warning = "warning";

        const int VoicesPerSound = 3;

        static readonly string[] All =
        {
            Fire, Hit, Miss, Sink, Click, EnemyFire, Damage, Skill, Buy, Relic, Warning
        };

        static Dictionary<string, SoundPlayer[]> _pools;
        static Dictionary<string, int> _next;
        static bool _ready;

        public static bool Enabled = true;
        public static string LastError = "";
        public static int LoadedCount = 0;

        public static void Init()
        {
            if (_ready) return;
            _ready = true;
            _pools = new Dictionary<string, SoundPlayer[]>();
            _next = new Dictionary<string, int>();

            string flag = Environment.GetEnvironmentVariable("DSH_NO_AUDIO");
            if (flag == "1" || string.Equals(flag, "true", StringComparison.OrdinalIgnoreCase))
                Enabled = false;

            string dir = Path.Combine(AppContext.BaseDirectory, "Game", "Audio");
            if (!Directory.Exists(dir))
            {
                string alt = Path.Combine(AppContext.BaseDirectory, "Audio");
                if (Directory.Exists(alt)) dir = alt;
            }

            for (int i = 0; i < All.Length; i++)
            {
                string id = All[i];
                string path = Path.Combine(dir, id + ".wav");
                if (!File.Exists(path)) continue;
                try
                {
                    SoundPlayer[] pool = new SoundPlayer[VoicesPerSound];
                    for (int v = 0; v < VoicesPerSound; v++)
                    {
                        pool[v] = new SoundPlayer(path);
                        pool[v].Load();
                    }
                    _pools[id] = pool;
                    _next[id] = 0;
                    LoadedCount++;
                }
                catch (Exception ex)
                {
                    LastError = id + " 载入失败：" + ex.Message;
                }
            }
            Debug.WriteLine("[Sfx] 已载入 " + LoadedCount + "/" + All.Length + " 个音效，目录 " + dir);
        }

        public static bool Has(string id)
        {
            if (!_ready) Init();
            return _pools.ContainsKey(id);
        }

        public static void Play(string id)
        {
            if (!Enabled) return;
            if (!_ready) Init();
            SoundPlayer[] pool;
            if (!_pools.TryGetValue(id, out pool)) return;
            int i = _next[id];
            _next[id] = (i + 1) % pool.Length;
            try
            {
                pool[i].Play();
            }
            catch (Exception ex)
            {
                LastError = id + " 播放失败：" + ex.Message;
            }
        }

        // 结果码约定与 MainWindow.ResultText 一致：-1 已打过 / 0 未中 / 1 命中 / 2 击沉
        // -1 不发声（那一炮根本没打出去）
        public static void PlayResult(int r)
        {
            if (r == 0) Play(Miss);
            else if (r == 1) Play(Hit);
            else if (r == 2) Play(Sink);
        }

        public static void PlayIf(bool cond, string id)
        {
            if (cond) Play(id);
        }
    }
}
