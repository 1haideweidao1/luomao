using System;
using System.IO;
using System.Windows.Media;

namespace HaiZhanRogue.Wpf
{
    // BGM 占位层：先只放"菜单一条循环曲"，文件名固定 Game\Audio\bgm_menu.wav。
    // 现在目录里还没有成品曲子，所以这里的行为是：文件在就循环播，文件不在就彻底静默。
    // 之后把 wav 丢进目录即可，不用改代码；Bgm.Volume 已经接进设置面板。
    public static class Bgm
    {
        public static bool Muted;
        public static double Volume = 0.45;      // 0..1，比音效低一档
        public static string TrackName = "bgm_menu";

        static MediaPlayer _player;
        static System.Windows.Threading.DispatcherTimer _duckTimer;
        static System.Windows.Threading.DispatcherTimer _fadeTimer;
        static System.Windows.Threading.DispatcherTimer _restoreTimer;
        static string _pending;                 // 淡出期间的目标曲目；连续切曲只认最后一次
        static bool _opening, _failed;
        static bool _wantPlay;
        static bool _playing;
        static string _dir;
        public static string LastError = "";

        // 四槽实测 RMS（单声道口径）:menu 0.061 / map 0.120 / battle 0.132 / boss 0.129 / boss_cen 0.191。
        // 统一音量会让菜单曲明显偏轻（只有战斗曲的一半不到），这里按槽位补偿，把有效响度拉齐到 ~0.132。
        // boss_cen 是录像里提取的整段（混着战斗音效），能量天然偏高，所以这次是往下压而不是往上补。
        // 数值随曲目更换而变：换曲后必须重测，否则某一条会压过另一条。
        static double GainOf(string track)
        {
            if (track == "bgm_menu") return 2.15;
            if (track == "bgm_map") return 1.10;
            if (track == "bgm_boss_cen") return 0.69;
            return 1.0;
        }

        static double TargetVolume()
        {
            if (Muted) return 0;
            double v = Volume * GainOf(TrackName);
            return v > 1.0 ? 1.0 : v;
        }

        // 换曲/开播时淡入约 400ms，避免硬切那一下"砰"
        static void FadeIn()
        {
            if (_fadeTimer != null) { _fadeTimer.Stop(); _fadeTimer = null; }
            if (_player == null || Muted) return;
            double target = TargetVolume();
            if (target <= 0) return;
            int steps = 10, i = 0;
            try { _player.Volume = 0; } catch { }
            _fadeTimer = new System.Windows.Threading.DispatcherTimer();
            _fadeTimer.Interval = TimeSpan.FromMilliseconds(40);
            _fadeTimer.Tick += (s, e) =>
            {
                i++;
                try
                {
                    if (_player != null) _player.Volume = Muted ? 0 : target * i / steps;
                }
                catch { }
                if (i >= steps) { _fadeTimer.Stop(); _fadeTimer = null; }
            };
            _fadeTimer.Start();
        }

        public static string PathOf()
        {
            if (_dir == null) _dir = Path.Combine(AppContext.BaseDirectory, "Game", "Audio");
            return Path.Combine(_dir, TrackName + ".wav");
        }

        // 切换曲目：bgm_map / bgm_battle / bgm_boss。文件缺失就静默，丢进 wav 即生效。
        // 切曲淡出：约 250ms 把旧曲音量压到 0 再换文件。
        // 原来 Switch 直接 Pause，换场景时旧曲是"啪"一下断掉，听感最差的就是这一下。
        static void FadeOut(Action then)
        {
            if (_fadeTimer != null) { _fadeTimer.Stop(); _fadeTimer = null; }
            if (_player == null || Muted) { if (then != null) then(); return; }
            double from;
            try { from = _player.Volume; } catch { from = 0; }
            if (from <= 0) { if (then != null) then(); return; }
            int steps = 8, i = 0;
            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(32);
            t.Tick += (s, e) =>
            {
                i++;
                try { if (_player != null) _player.Volume = from * (1.0 - (double)i / steps); } catch { }
                if (i < steps) return;
                t.Stop();
                if (ReferenceEquals(_fadeTimer, t)) _fadeTimer = null;
                if (then != null) then();
            };
            _fadeTimer = t;
            t.Start();
        }

        // 切换曲目：bgm_map / bgm_battle / bgm_boss。文件缺失就静默，丢进 wav 即生效。
        public static void Switch(string track)
        {
            if (TrackName == track && _pending == null) { Play(); return; }
            _pending = track;
            _wantPlay = false;      // 淡出期间不要被 MediaEnded 拉回零重播
            if (_player == null || Muted) { ApplyPending(); return; }
            FadeOut(ApplyPending);
        }

        static void ApplyPending()
        {
            string track = _pending;
            _pending = null;
            if (track == null || track == TrackName)
            {
                // 淡出到一半又被切回原曲：播放没停，但音量已经被压到 0，必须重新淡入，
                // 否则 Start() 因为 _playing==true 直接返回，曲子在静音状态下继续跑。
                if (_player != null && !_opening) FadeIn();
                Play();
                return;
            }
            Release();
            TrackName = track;
            // 换曲要重建播放器：_player 绑的是旧文件
            _failed = false;
            _opening = false;
            Play();
        }

        // 战斗开始/结束时用的便捷入口
        public static void Battle(bool boss) { Switch(boss ? "bgm_boss" : "bgm_battle"); }

        public static bool Has()
        {
            return File.Exists(PathOf());
        }

        static void Ensure()
        {
            if (_player != null || _failed) return;
            string path = PathOf();
            if (!File.Exists(path)) return;      // 无占位文件：保持静默
            try
            {
                MediaPlayer mp = new MediaPlayer();
                mp.Volume = 0;
                mp.MediaOpened += (s, e) =>
                {
                    _opening = false;
                    if (_wantPlay) Start();
                };
                mp.MediaFailed += (s, e) =>
                {
                    _failed = true;
                    LastError = e.ErrorException != null ? e.ErrorException.Message : "unknown";
                };
                mp.MediaEnded += (s, e) =>
                {
                    // MediaPlayer 没有原生 loop：播完回零再放一次
                    if (!_wantPlay) return;
                    try { mp.Position = TimeSpan.Zero; mp.Play(); } catch { }
                };
                _opening = true;
                mp.Open(new Uri(path, UriKind.Absolute));
                _player = mp;
            }
            catch (Exception ex)
            {
                _failed = true;
                LastError = ex.Message;
            }
        }

        static void Start()
        {
            if (_player == null) return;
            if (_playing) return;      // 已经在放，别重复回零
            try
            {
                _player.Volume = TargetVolume();
                _player.Position = TimeSpan.Zero;
                _player.Play();
                _playing = true;
                FadeIn();
            }
            catch { }
        }

        public static void Play()
        {
            _wantPlay = true;
            if (Muted) return;
            Ensure();
            if (_player == null) return;
            if (_opening) return;     // 打开完成后 MediaOpened 会补播
            Start();
        }

        public static void Stop()
        {
            _wantPlay = false;
            _playing = false;
            if (_fadeTimer != null) { _fadeTimer.Stop(); _fadeTimer = null; }
            if (_player == null) return;
            try { _player.Pause(); } catch { }
        }

        // 丢弃当前播放器。Pause 只是停在原地，MediaPlayer 手里的文件句柄与解码缓冲要等 GC
        // 才归还；一局 24 层 map/battle 要交替二十多次，不 Close 就会越积越多，
        // 后期切曲变哑、内存一路涨都是从这里来的。
        static void Release()
        {
            _wantPlay = false;
            _playing = false;
            if (_fadeTimer != null) { _fadeTimer.Stop(); _fadeTimer = null; }
            if (_player != null)
            {
                try { _player.Stop(); _player.Close(); } catch { }
            }
            _player = null;
        }

        // 设置面板改音量时直接调
        public static void Apply()
        {
            if (_fadeTimer != null) { _fadeTimer.Stop(); _fadeTimer = null; }
            if (_restoreTimer != null) { _restoreTimer.Stop(); _restoreTimer = null; }
            if (_player != null)
            {
                try { _player.Volume = TargetVolume(); } catch { }
            }
            // 调音量恰好打断了切曲淡出：把没做完的切曲立刻做掉，别把目标曲丢掉
            if (_pending != null) ApplyPending();
        }

        // 临时压低 BGM：给连杀 sting 让出低频。
        // 不改进音量本体 —— 到点自动回到 Volume。
        public static void Duck(int ms, double factor)
        {
            if (_player == null || Muted) return;
            if (factor < 0) factor = 0;
            if (factor > 1) factor = 1;
            if (_restoreTimer != null) { _restoreTimer.Stop(); _restoreTimer = null; }
            try { _player.Volume = TargetVolume() * factor; } catch { }
            if (_duckTimer != null) { _duckTimer.Stop(); _duckTimer = null; }
            _duckTimer = new System.Windows.Threading.DispatcherTimer();
            _duckTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(80, ms));
            _duckTimer.Tick += (s, e) =>
            {
                System.Windows.Threading.DispatcherTimer t = (System.Windows.Threading.DispatcherTimer)s;
                t.Stop();
                _duckTimer = null;
                RestoreVolume();
            };
            _duckTimer.Start();
        }

        // 让位结束后的回收：原来是把音量一步跳回目标值，听起来像有人把旋钮"啪"地拧回去。
        // 改成 120ms 线性回升，跟耳机链路上的 duck 行为一致。
        static void RestoreVolume()
        {
            if (_player == null || Muted) return;
            double target = TargetVolume();
            double from;
            try { from = _player.Volume; } catch { return; }
            if (from >= target - 0.001)
            {
                try { _player.Volume = target; } catch { }
                return;
            }
            if (_restoreTimer != null) { _restoreTimer.Stop(); _restoreTimer = null; }
            int steps = 6, i = 0;
            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(20);
            t.Tick += (s, e) =>
            {
                i++;
                try { if (_player != null) _player.Volume = from + (target - from) * i / steps; } catch { }
                if (i >= steps) { t.Stop(); if (ReferenceEquals(_restoreTimer, t)) _restoreTimer = null; }
            };
            _restoreTimer = t;
            t.Start();
        }

        public static string Report()
        {
            return "bgm track=" + PathOf() + " file=" + Has() + " volume=" + Volume.ToString("0.00")
                + " gain=" + GainOf(TrackName).ToString("0.0") + " effective=" + TargetVolume().ToString("0.00")
                + " muted=" + Muted + " err='" + LastError + "'";
        }
    }
}
