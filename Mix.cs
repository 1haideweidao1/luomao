using System;
using System.IO;
using System.Text;

namespace HaiZhanRogue.Wpf
{
    // 打击音的"调度层"：音效文件本身已按层合成好（起手/低频体/共振/碎屑/水花），
    // 这里负责把它们排到时间轴上，并负责连杀递进 —— 也就是一局里越打越"上头"的那条线。
    //
    // 一发我方炮弹的时间线（跟 MainWindow 的抛物线动画共用一个 240ms 飞行）：
    //   0ms        炮口 fire
    //   240ms      炮弹落地 → hit / sink / miss（画面上也是这一刻炸）
    //   240+110    击沉的重音（sink 骨架）
    //   240+150    命中余响 / 连杀 sting
    //
    // 连杀规则（对标"五杀"的递进感）：
    //   击沉第 2 艘 → stk1（轻）
    //   第 3 → stk2，第 4 → stk3，第 5 → stk4，第 6 及以后 → stk5（满档，带弦垫+长尾）
    //   打空一发即清零 —— 这样"连续击沉"才有代价，才值得追。
    public static class Mix
    {
        static int _sinkStreak;
        public static int SinkStreak { get { return _sinkStreak; } }

        // 每场战斗开始时清零（BeginBattle 里调）
        public static void ResetStreak() { _sinkStreak = 0; }

        // 命中一格：升调阶梯沿用原有 hit / hit2 / hit3（已由新 hit 派生，同一个音色家族）
        public static void Hit(int hitStreak, int atMs, double bump)
        {
            string n = hitStreak >= 5 ? "hit3" : (hitStreak >= 3 ? "hit2" : "hit");
            Sfx.PlayAfter(n, atMs + 85, bump);
        }

        // 击沉一艘：骨架重音 + 碎片余响 +（第 2 艘起）连杀 sting
        public static void Sink(int atMs, double bump)
        {
            _sinkStreak++;
            Sfx.PlayAfter(_sinkStreak >= 4 ? "sink2" : "sink", atMs + 110, bump);
            Sfx.PlayAfter("hit", atMs + 150, 0.55);
            int level = LevelOf(_sinkStreak);
            if (level > 0) Stinger(level, atMs + 150);
        }

        // 打空：这里断连
        public static void Miss(int atMs)
        {
            _sinkStreak = 0;
            Sfx.PlayAfter("miss", atMs + 70, 0.85);
        }

        // 击沉艘数 → sting 档位；0 = 不响（第一艘保持干净，别抢骨架重音）
        public static int LevelOf(int sinkStreak)
        {
            if (sinkStreak < 2) return 0;
            return sinkStreak >= 6 ? 5 : sinkStreak - 1;
        }

        static void Stinger(int level, int atMs)
        {
            Sfx.PlayAfter("stk" + level, atMs, 1.0);
            // 高两档开始压一下 BGM：低频让位给 sting，听起来才"顶"
            if (level >= 3) Bgm.Duck(level >= 5 ? 900 : 600, level >= 5 ? 0.35 : 0.55);
        }

        // 自检：确认文件在、档位映射对
        public static string Report()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("mix sinkStreak=" + _sinkStreak
                + " level(1..6)=" + LevelOf(1) + "," + LevelOf(2) + "," + LevelOf(3) + ","
                + LevelOf(4) + "," + LevelOf(5) + "," + LevelOf(6));
            for (int i = 1; i <= 5; i++)
            {
                string p = Sfx.PathOfPublic("stk" + i);
                bool f = File.Exists(p);
                sb.AppendLine("mix stk" + i + " file=" + f + (f ? " bytes=" + new FileInfo(p).Length : ""));
            }
            return sb.ToString();
        }
    }
}
