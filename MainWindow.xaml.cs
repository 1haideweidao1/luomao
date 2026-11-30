using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using 海战棋肉鸽;
using P = 海战棋肉鸽.Point;

namespace HaiZhanRogue.Wpf
{
    // v2：整个游戏只有一个 XAML（本窗口），其余全是 C#。
    // 流程用「阶段 + 按钮」推进，不用 async/await 驱动界面。
    public partial class MainWindow : Window
    {
        enum Phase { Menu, Tutorial, Intro, Squad, Route, Map, Deploy, Battle, Result, Shop, Event, Trade, Ending, Codex, Rank, Help, Settings }

        // 自检/截图环境（Launcher 在 DSH_UI_SMOKE / DSH_UI_SNAP 时置 true）：
        // 序章分页需要玩家点两次按钮，无头流程没有点击，直接落到海图，否则自检第一轮就 break。
        internal static bool Headless;

        // BOSS 登场字的时间轴：用手动 tick 推进而不是 Storyboard，
        // 这样截图钩子可以按毫秒把画面定格在"字砸下来"的任意一刻。
        DispatcherTimer _introTimer;
        DateTime _introStart;
        const double IntroJump = 0.17;    // 被拉长的字砸回本位
        const double IntroHold = 1.12;    // 停到这一刻开始退场
        const double IntroFade = 0.26;    // 退场时长

        class Offer
        {
            public string Kind;      // relic / skill / shell
            public string Label;
            public string Sub;
            public int Price;
            public RelicType Relic;
            public SkillType Skill;
            public ShellType Shell;
            public int ShipLen;      // kind = hull 时用：买/卖的这艘船有几格
            public bool Sold;
        }

        readonly RunState _run = new RunState();
        Phase _phase = Phase.Menu;
        Board _player;
        Board _enemy;
        BattleContext _ctx;

        bool _elite, _boss;
        int _bossPhase = 1;
        int _bossSpecialCount = 0;   // 本场已放出的绝活次数：招式轮换按它算，不按回合数          // 守锚者阶段：1 常态，2 暴走（半血触发），3 只有岑（残血）
        int _bossSayCount;           // 本场 BOSS 全屏演出已弹次数（上限 4，阶段台词不计入）
        int _bossSayLastTurn = -99;  // 上一次弹出的回合：两次至少隔 2 回合，同回合追加炮不重复弹
        // 第 12 号「封锁区」：这些格子打不进去（点进去算白花一发）
        readonly HashSet<int> _blocked = new HashSet<int>();
        int _zeroSpawns = 0;         // 零号「起锚」本场已复活次数
        BossKind _bossKind = BossKind.None;   // 当前 BOSS：第12号 / 零号 / 记录员 / 岑
        bool _trench;              // 归墟海沟：归墟之锚解锁的隐藏航程，不通向海图
        int _trenchStage;          // 即将进行海沟第几场：1、2（强化战），3 = 岑
        // 岑之前的前奏（2026-11-27）：0=未开始 1=正在打那场硬仗 2=补给点 3=行商 4=已走完
        int _trenchPrelude;
        bool _shopToCen;           // 行商是从海沟进来的：离开时直接推到岑，而不是回海图
        bool _adjutantDone;
        string _coverArt;          // 用上的封面底图文件名（null = 纯色占位），仅自检/排查用
        Border _stageCard;   // 当前"舞台卡"，CardOpt 往里塞按钮
        Action _stageAct; bool _stageEnabled = true; string _stageFoot;   // BOSS 只剩 1 艘时，副官给破绽只说一次
        int _deployIdx;
        bool _horizontal = true;
        readonly List<ShipInfo> _placed = new List<ShipInfo>();
        int _shellSel = -1;
        int _shots;
        int _turn;
        bool _twinUsed;
        int _torpGold;
        int _freeShots;
        int _squadPage;          // 分队卡当前页（0/1），六个分队三张一页
        int _squadIdx = -1;      // 本局选的分队编号（-1 = 还没选），存档里记下来
        int _routeSel;           // 航程先选后定：0=还没选，12/24=选中的层数
        bool _over;

        // ===== 本机文件存档 =====
        // 一层一存：进"去哪儿"这一屏时把 RunState + 本层三个选项写进库；
        // 读回来时选项原样恢复，不会因为重开程序就换一批节点。
        List<NodeType> _mapNodes;            // 本层选项；null = 按随机重新生成
        List<MapNode> _map;                  // 本局分支地图（DAG），PickRoute 时按种子生成
        int _mapStart;                       // 起点节点 id
        Store.Snapshot _saveSnap;               // 缓存的上次存档（菜单要看摘要，不能每次点开都读盘）
        string _saveSummary = "";

        // 精英场的敌方装备：图标沿用藏品/技能那套，效果写进 tooltip
        readonly List<KeyValuePair<string, string>> _enemyGear = new List<KeyValuePair<string, string>>();
        int _gearShipAdd;        // 敌舰额外格数（直接生成一艘）
        int _gearBudgetCut;      // 本场弹药削减
        int _gearExtraShot;      // 每 N 回合敌方可补一炮，0＝没有
        bool _gearFog;           // 敌·雾幕：我方情报记号全部失效

        BattleOutcome _outcome;
        int _stars;
        readonly List<P> _hitsOnPlayer = new List<P>();
        readonly Dictionary<int, int> _hitCount = new Dictionary<int, int>();

        readonly List<Offer> _stock = new List<Offer>();
        int _refreshLeft;
        int _best;
        string _bestText = "（暂无记录）";
        Button[,] _pCells, _eCells;     // 我方海域 / 敌方海域
        bool _revealEnemy;              // 战斗结束后揭示敌方舰位
        bool _rewardPicked;             // 本场战后奖励是否已领过（三选一只能领一次）

        // A5：每个格子一个常驻画刷，闪烁动画直接改它的 Color（不然 Paint 每帧新建画刷，动画会丢）
        readonly Dictionary<Button, SolidColorBrush> _bg = new Dictionary<Button, SolidColorBrush>();
        // 动画期间 SetBg 不能直接改 Color（会被动画盖住），这里记住"最终该是什么色"，
        // 动画收尾时按它复位——否则延迟播放期间又 Paint 一次，格子会停在旧色上
        readonly Dictionary<Button, Color> _want = new Dictionary<Button, Color>();

        // 手感层：一次炮击的表现计划。逻辑先算完（自检读到的状态不变），
        // 表现按 Delay 毫秒延后播出——「炮响 → 一顿 → 落点亮」的节奏全靠这个 Delay。
        struct FxHit
        {
            public Button Cell;
            public Color Flash;
            public int Delay;        // 毫秒，落点反馈的延迟
            public double Punch;     // 格子放大的比例（0＝不放大）
            public double Shake;     // 整块战场位移（px，0＝不震）
            public bool White;       // 击沉：全屏白闪一帧
            public bool Pop;         // 命中：全屏轻闪一下（白闪的弱化版）
            public bool Ripple;      // 打空水：一圈涟漪
            public bool Hurt;        // 玩家挨打：四边压红
            public int Debris;       // 击沉：碎片数量（0＝不掉碎片）
            public string Label;     // 飞字（"击沉" / "沉没"）
            public Color LabelColor;

            // ==== 2026-11-25：落点层 / 海面层分开 ====
            // 落点 = 硬、快、小（白热核心、水柱、水珠、弹坑）：回答"这一格怎么了"
            // 海面 = 软、宽、慢（冲击波环、水面整体亮一下）：回答"这片海被压了一下"
            public bool Core;        // 白热核心
            public bool Pit;         // 弹坑
            public int Spray;        // 水柱射线数量
            public int Water;        // 水珠数量
            public double Sea;       // 海面冲击强度 0..1（0＝不惊动海面）
            public bool SeaRed;      // 海面环用锈红（我方挨打），否则青白
        }
        readonly List<FxHit> _fxQueue = new List<FxHit>();
        readonly List<string> _fxTrace = new List<string>();   // 手感自检用：记下每次反馈的档位与延迟
        int _hitStreak;                 // 连续命中数：命中音逐级升调，打空就断
        TranslateTransform _shake;      // 套在 BattleLayer 上，震屏只动位置不动布局
        bool _fxReady;                  // 手感层是否已装配（渲染钩子也能安全调用）
        const int FxCap = 72;           // 飞字/水花同时在场的上限，超了清旧的
        // 2026-11-25：一次击沉现在要同时挂 1 核心 + 1 水柱 + 1 弹坑 + 12 水柱射线 + 14 水珠 ≈ 29 个元素，
        // 28 的上限会在同一发的后半段把这一发自己的核心/弹坑删掉（TrimFx 从头删），所以抬到 72。

        // A2：战报卡数据，FinishBattle 填，ShowReport 渲染
        string _repTitle = "";
        int _repStars = 0;          // 1..3，0＝非全歼（撤退/覆没），战报标题挂评级印章用
        string _dropName = "无";
        readonly List<KeyValuePair<string, string>> _repRows = new List<KeyValuePair<string, string>>();

        // ===== 新手教程状态 =====
        bool _tutMode;                          // 当前是否处在教程里（影响抬头/编制上限/敌方回合）
        int _tutStep;                           // 0=未开始，1=布阵，2..8=各步，9=已完成
        int _tutTargetX = -1, _tutTargetY = -1; // 这一步要求点中的格子（-1 = 不限制）
        int _tutHelp;                           // 这一步点了几次「提示」
        bool _tutDone;                          // 本窗口内是否已看过教程

        public MainWindow()
        {
            InitializeComponent();
            ApplyDisplayFont();
            // 存档：目录不可写只是没有存档，不影响开局；设置从存档读回来再落到音效层
            Store.Init();
            Cfg.Load();
            Cfg.Apply();
            InitSea();
            LoadBest();
            RefreshSave();
            ShowMenu();
            TryLoadCoverArt();
            Bgm.Play();
        }

        // 演出字体：Game\Font 放的是思源宋体 Heavy（雕版感的衬线）。只换全屏演出与封面标题，
        // 正文、按钮、日志保持雅黑——小字用宋体会发虚，读起来更累。
        void ApplyDisplayFont()
        {
            FontFamily f = DisplayFont.Family;
            if (f == null) return;

            BossSayText.FontFamily = f;
            BossSayText.FontWeight = FontWeights.Heavy;

            BossSayWho.FontFamily = f;
            BossSayWho.FontWeight = FontWeights.Bold;
            BossSayWho.FontSize = 20;
            BossSayWho.Foreground = new SolidColorBrush(Color.FromRgb(0xB2, 0x3A, 0x42));

            CoverTitle.FontFamily = f;
            CoverTitle.FontWeight = FontWeights.Heavy;

            // 登场大字与主角名也用同一套雕版宋体
            IntroBig.FontFamily = f;
            IntroBig.FontWeight = FontWeights.Heavy;
            IntroSub.FontFamily = f;
            IntroSub.FontWeight = FontWeights.Bold;
        }

        // ===== BOSS 登场字 =====
        // 要的是"突然跳出来"，不是淡入：第一帧就是完整白字，只是被竖向拉到 2.2 倍，
        // 在 0.17 秒里砸回本位；上下两条白线同时从中心向两侧撕开，配一次 0.09 秒的白闪。
        void PlayBossIntro(BossKind kind)
        {
            BossInfo bi = BossBook.Of(kind);
            if (bi == null) return;

            IntroBig.Text = Spaced(bi.Name);
            IntroBig.FontSize = bi.Name.Length <= 2 ? 100 : (bi.Name.Length <= 3 ? 84 : 72);
            IntroSub.Text = Spaced(bi.Title);
            IntroCode.Text = BossCode(kind);

            if (_introTimer != null) { _introTimer.Stop(); _introTimer = null; }
            IntroLayer.Visibility = Visibility.Visible;
            // 档案卡在演出期间退到近乎透明：字落在空底上才立得住，也不会被正文的白线切成碎块
            PanelCard.Opacity = 0.12;

            // 截图钩子没有渲染时钟：按 DSH_SNAP_INTRO（秒）定格，缺省停在字已落位那一帧
            if (Headless)
            {
                double at = 1.0;
                string env = Environment.GetEnvironmentVariable("DSH_SNAP_INTRO");
                if (!string.IsNullOrEmpty(env)) double.TryParse(env, out at);
                ApplyIntroAt(at);
                return;
            }

            _introStart = DateTime.UtcNow;
            ApplyIntroAt(0);
            _introTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _introTimer.Tick += (s, e) =>
            {
                double t = (DateTime.UtcNow - _introStart).TotalSeconds;
                ApplyIntroAt(t);
                if (t >= IntroHold + IntroFade)
                {
                    _introTimer.Stop();
                    _introTimer = null;
                    IntroLayer.Visibility = Visibility.Collapsed;
                    IntroLayer.Opacity = 1;
                    PanelCard.Opacity = 1;
                }
            };
            _introTimer.Start();
        }

        // 时间轴 t（秒）→ 画面状态。手感全在这一处，改曲线只改这里。
        void ApplyIntroAt(double t)
        {
            double jump = CubicOut(Math.Min(1, t / IntroJump));      // 砸下来的那一下
            IntroScale.ScaleY = 2.2 - 1.2 * jump;
            IntroScale.ScaleX = 1.30 - 0.30 * jump;

            double lineT = CubicOut(Math.Min(1, t / 0.19));          // 白线比字稍慢一点张开
            IntroLineTopScale.ScaleX = lineT;
            IntroLineBotScale.ScaleX = lineT;
            IntroLineTop.Opacity = t < 0.02 ? 0 : 1;
            IntroLineBot.Opacity = t < 0.02 ? 0 : 1;

            // 白闪是"出现的那一瞬就最亮"，再往下掉；不能从 0 渐强，否则第一眼会先黑一下
            if (t < 0.03) IntroFlash.Opacity = 0.16;
            else if (t < 0.11) IntroFlash.Opacity = 0.16 * (1 - (t - 0.03) / 0.08);
            else IntroFlash.Opacity = 0;

            double fade = t <= IntroHold ? 1 : Math.Max(0, 1 - (t - IntroHold) / IntroFade);
            IntroLayer.Opacity = fade;
        }

        static double CubicOut(double x) { double k = 1 - x; return 1 - k * k * k; }

        // 字与字之间拉开，数字连写不拆：第12号 → 第　12　号
        static string Spaced(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace(" ", "").Replace("\u3000", "");
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            bool prevDigit = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool digit = c >= '0' && c <= '9';
                if (i > 0 && !(digit && prevDigit)) sb.Append('\u3000');
                sb.Append(c);
                prevDigit = digit;
            }
            return sb.ToString();
        }

        static string BossCode(BossKind kind)
        {
            if (kind == BossKind.Iron12) return "N O .   1 2";
            if (kind == BossKind.Zero) return "Z E R O";
            if (kind == BossKind.Scribe) return "S C R I B E";
            if (kind == BossKind.Cen) return "C E N";
            return "";
        }

        // ===== 键盘快捷键 =====
        // 只认五个"操作区"容器里的按钮：棋盘格也是 Button，绝不能被数字键选中。
        void CollectButtons(DependencyObject root, List<Button> list)
        {
            if (root == null) return;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(root, i);
                Button b = c as Button;
                if (b != null)
                {
                    if (b.IsEnabled && b.Visibility == Visibility.Visible && !list.Contains(b)) list.Add(b);
                    continue;
                }
                CollectButtons(c, list);
            }
        }

        // 当前屏幕上可点的按钮，顺序＝阅读顺序（正文 → 卡片 → 操作区 → 主菜单）
        List<Button> EnabledButtons()
        {
            List<Button> list = new List<Button>();
            CollectButtons(PanelBody, list);
            CollectButtons(CardPanel, list);
            CollectButtons(PanelActions, list);
            CollectButtons(ActionPanel, list);
            CollectButtons(MenuButtons, list);
            return list;
        }

        static int DigitOf(Key k)
        {
            if (k >= Key.D1 && k <= Key.D9) return k - Key.D0;
            if (k >= Key.NumPad1 && k <= Key.NumPad9) return k - Key.NumPad0;
            return 0;
        }

        // 海图屏这一步能去的节点（按图上从上到下的顺序），数字键直接对应它们
        List<MapNode> _mapOptions;

        // 数字键＝第 n 个可用按钮（和 Tab 顺序一致，和眼睛看到的顺序也一致）
        // 海图屏例外：选路按钮已经撤了，数字键＝图上第 n 个亮着的航路
        bool PressDigit(int n)
        {
            if (_phase == Phase.Map && _mapOptions != null)
            {
                if (n < 1) return false;
                if (n <= _mapOptions.Count) { EnterNode(_mapOptions[n - 1]); return true; }
                // 序号过了航路数，接着数底下的改道按钮：3 条航路时，4 = 重洗、5 = 换精英
                List<Button> mapBtns = EnabledButtons();
                int bi = n - _mapOptions.Count;
                if (bi > mapBtns.Count) return false;
                mapBtns[bi - 1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent, mapBtns[bi - 1]));
                return true;
            }
            List<Button> list = EnabledButtons();
            if (n < 1 || n > list.Count) return false;
            Button b = list[n - 1];
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, b));
            return true;
        }

        // 按关键字找按钮：Esc/Enter/R/U/A 都走这里，避免给 14 个阶段各写一套分支
        bool ClickByKeyword(params string[] keys)
        {
            List<Button> list = EnabledButtons();
            foreach (string key in keys)
            {
                foreach (Button b in list)
                {
                    string s = ButtonText(b);
                    if (s == null) continue;
                    if (s.Contains(key)) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, b)); return true; }
                }
            }
            return false;
        }

        void Window_KeyDown(object sender, KeyEventArgs e)
        {
            // 焦点在按钮上时，Enter/空格交给 WPF 原生处理，否则会点两次
            bool onButton = Keyboard.FocusedElement is Button;
            if ((e.Key == Key.Enter || e.Key == Key.Space) && onButton) return;

            if (e.Key == Key.Escape)
            {
                if (ClickByKeyword("返回", "撤退", "离开", "不碰", "主菜单")) e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                if (ClickByKeyword("开始战斗", "继续", "接受", "下一步", "回到主菜单", "确认", "追击", "确 定")) e.Handled = true;
                return;
            }
            if (e.Key == Key.R && _phase == Phase.Deploy) { if (ClickByKeyword("旋转")) e.Handled = true; return; }
            if (e.Key == Key.U && _phase == Phase.Deploy) { if (ClickByKeyword("撤销")) e.Handled = true; return; }
            if (e.Key == Key.A && _phase == Phase.Deploy) { if (ClickByKeyword("随机摆")) e.Handled = true; return; }

            int n = DigitOf(e.Key);
            if (n > 0 && PressDigit(n)) e.Handled = true;
        }
        // ===== 基础输出 =====
        // 面板层服务哪些阶段：这些阶段没有棋盘，文字/卡片/按钮全部进居中面板
        bool IsPanelPhase()
        {
            return _phase == Phase.Intro
                || _phase == Phase.Squad || _phase == Phase.Route || _phase == Phase.Map || _phase == Phase.Help
                || _phase == Phase.Shop || _phase == Phase.Event || _phase == Phase.Trade
                || _phase == Phase.Result || _phase == Phase.Ending
                || _phase == Phase.Codex || _phase == Phase.Rank || _phase == Phase.Settings;
        }

        string PhaseTitle()
        {
            switch (_phase)
            {
                case Phase.Squad: return "选择分队";
                case Phase.Route: return "选择航程";
                case Phase.Intro: return "落锚之夜 · 第一次下潜";
                case Phase.Help: return "操作说明";
                case Phase.Map: return "第 " + (_run == null ? 1 : _run.Floor) + " 层 · 去哪儿";
                case Phase.Shop: return "行商";
                case Phase.Event: return "不期而遇";
                case Phase.Trade: return "失与得";
                case Phase.Result: return "战斗结束";
                case Phase.Ending: return "航程结束";
                case Phase.Codex: return "收藏品图鉴";
                case Phase.Rank: return "排行榜";
                case Phase.Settings: return "设置";
                default: return "";
            }
        }

        // 三层布局唯一开关：封面 / 战场 / 面板。Collapsed 不用 Hidden（不留隐形占位）
        // 美术占位约定：Game\Art\cover.(png|jpg|jpeg) 存在就用它当封面底图，不存在就保持纯色。
        // 后续拿到成品/AI 图，直接丢文件进去即可，不用改代码。
        void TryLoadCoverArt()
        {
            string[] names = { "cover.png", "cover.jpg", "cover.jpeg" };
            foreach (string name in names)
            {
                string path = System.IO.Path.Combine(AppContext.BaseDirectory, "Game", "Art", name);
                if (!System.IO.File.Exists(path)) continue;
                try
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(path);
                    bmp.EndInit();
                    CoverLayer.Background = new ImageBrush(bmp)
                    {
                        Stretch = Stretch.UniformToFill,
                        Opacity = 0.5   // 压暗：字要压得住
                    };
                    _coverArt = name;
                }
                catch { _coverArt = null; }
                return;
            }
        }

        // 面板底色 / 压暗层 / 边线：解析一次，ApplyLayout 每个阶段都复位，
        // 免得航程页的「透明卡 + 背景图」状态串到别的面板上
        static readonly SolidColorBrush PanelDimBrush = new SolidColorBrush(Color.FromArgb(0xE6, 0x07, 0x0B, 0x0E));
        static readonly SolidColorBrush PanelCardBrush = new SolidColorBrush(Color.FromRgb(0x0E, 0x18, 0x1E));
        static readonly SolidColorBrush PanelEdgeBrush = new SolidColorBrush(Color.FromRgb(0x2B, 0x44, 0x4E));
        static readonly SolidColorBrush AccentCalm = new SolidColorBrush(Color.FromRgb(0x4E, 0xC9, 0xB0));
        static readonly SolidColorBrush AccentBurn = new SolidColorBrush(Color.FromRgb(0xD9, 0x41, 0x41));

        void ApplyLayout()
        {
            bool cover = _phase == Phase.Menu;
            bool panel = IsPanelPhase();
            CoverLayer.Visibility = cover ? Visibility.Visible : Visibility.Collapsed;
            PanelLayer.Visibility = panel ? Visibility.Visible : Visibility.Collapsed;
            BattleLayer.Visibility = (!cover && !panel) ? Visibility.Visible : Visibility.Collapsed;
            if (panel) PanelTitle.Text = PhaseTitle();
            // 分队三张竖卡并排，720 放不下；航程两张横卡用 900。其它面板仍是 720，一行不改
            bool route = _phase == Phase.Route;
            bool artPage = _phase == Phase.Shop || _phase == Phase.Event;   // 行商 / 不期而遇：全屏插画、无外框
            bool flat = route || artPage;
            // 海图要一屏画到守锚者，给 1340；其余面板沿用原宽度
            PanelCard.Width = _phase == Phase.Squad ? 1180 : (route ? 900 : (_phase == Phase.Map ? 1340 : 720));

            // 航程页把整张背景图放出来：面板卡自己变透明，压暗交给 scrim，文字才压得住画面
            // 行商 / 不期而遇同样走全屏，但插画主体在右侧，额外叠一层左重右轻的横向压暗
            PanelBg.Visibility = flat ? Visibility.Visible : Visibility.Collapsed;
            PanelScrim.Visibility = route ? Visibility.Visible : Visibility.Collapsed;
            PanelScrimArt.Visibility = artPage ? Visibility.Visible : Visibility.Collapsed;
            PanelScrimX.Visibility = artPage ? Visibility.Visible : Visibility.Collapsed;
            if (artPage)
            {
                PanelBg.Source = Art.Load(_phase == Phase.Shop ? ArtMap.ShopBg : ArtMap.EventBg(_eventId));
                PanelBg.Opacity = 1.0;
            }
            PanelLayer.Background = flat ? Brushes.Transparent : PanelDimBrush;
            PanelCard.Background = flat ? Brushes.Transparent : PanelCardBrush;
            PanelCard.BorderThickness = flat ? new Thickness(0) : new Thickness(1);
            PanelCard.BorderBrush = PanelEdgeBrush;
            // 航程页的提示压在火焰上，正常灰会糊掉，这里提一档
            PanelNote.Foreground = flat ? Br(198, 208, 209) : Br(155, 174, 176);
            // 登场演出会把卡片压掉，这里保证任何一次切页都让它回到实心（演出自己会再压一次）
            PanelCard.Opacity = 1;
            // 切页时如果登场字还没退完（玩家看一眼就点"迎战"），立刻收掉，别让它盖住下一屏
            if (_introTimer != null)
            {
                _introTimer.Stop();
                _introTimer = null;
                IntroLayer.Visibility = Visibility.Collapsed;
                IntroLayer.Opacity = 1;
            }
        }

        // 当前阶段的按钮落在哪：战场在右下，面板在卡片底部
        Panel ActHost() { return IsPanelPhase() ? (Panel)PanelActions : ActionPanel; }
        // 面板正文清空（每个面板屏在入口显式调一次，不在 ApplyLayout 里做：那样会把刚写好的内容擦掉）
        void ClearBody()
        {
            PanelBody.Children.Clear();
            PanelNote.Text = "";
            PanelCard.Width = 720;   // 默认窄卡片；海图屏会自己加宽
        }

        // 航海日志里的一行：Narr=true 的是剧情演出，和"炮击 A1：未中"分开显示
        public class LogLine
        {
            public string Text { get; set; }
            public bool Narr { get; set; }
        }

        void Log(string s) { AddRow(s, false); }

        // 剧情通道：序章、环境句、行商招呼、事件旁白、结局、BOSS 台词
        void Narrate(string s) { AddRow(s, true); }

        void AddRow(string s, bool narr)
        {
            if (IsPanelPhase())
            {
                // 面板自己已经有标题，===== 那种分割标题就不再重复一遍
                if (s.StartsWith("=====")) return;
                if (s.Length == 0 && PanelBody.Children.Count == 0) return;
                if (!narr)
                {
                    PanelBody.Children.Add(new TextBlock
                    {
                        Text = s,
                        Foreground = Br(224, 216, 196),
                        FontSize = 16,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 25
                    });
                }
                else
                {
                    // 剧情：左侧金色竖线 + 暖色字，和数值/系统行一眼分得开
                    Border box = new Border
                    {
                        BorderBrush = Br(180, 146, 62),
                        BorderThickness = new Thickness(3, 0, 0, 0),
                        Padding = new Thickness(12, 2, 0, 2),
                        Margin = new Thickness(0, 6, 0, 6),
                        Child = new TextBlock
                        {
                            Text = s,
                            Foreground = Br(232, 217, 176),
                            FontSize = 16.5,
                            TextWrapping = TextWrapping.Wrap,
                            LineHeight = 27
                        }
                    };
                    PanelBody.Children.Add(box);
                }
                return;
            }
            LogList.Items.Add(new LogLine { Text = s, Narr = narr });
            if (LogList.Items.Count > 0) LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
        }

        void Hint(string s)
        {
            if (IsPanelPhase()) PanelNote.Text = s;
            else HintText.Text = s;
        }

        void Status(string s)
        {
            StatusText.Text = s;
            UpdateBars();
            // A2/A7 的显示切换集中在这里：每次阶段推进都会调 Status
            ReportCard.Visibility = (_phase == Phase.Result && _repRows.Count > 0)
                ? Visibility.Visible : Visibility.Collapsed;
            CardPanel.Visibility = (_phase == Phase.Event || _phase == Phase.Trade)
                ? Visibility.Visible : Visibility.Collapsed;

            // 布局切换统一交给 ApplyLayout（三层：封面 / 战场 / 面板）
            ApplyLayout();
        }

        // ===== A5：格子上色与闪烁 =====
        // 改造后 Paint 只改颜色、不换画刷，动画结束把颜色落回基色
        void SetBg(Button b, Color c)
        {
            _want[b] = c;
            SolidColorBrush br;
            if (!_bg.TryGetValue(b, out br))
            {
                br = new SolidColorBrush(c);
                _bg[b] = br;
                b.Background = br;
                return;
            }
            if (!br.HasAnimatedProperties) br.Color = c;
        }

        Color WantOf(Button b, Color fallback)
        {
            Color c;
            return _want.TryGetValue(b, out c) ? c : fallback;
        }

        // 先记下来，等 Paint 完再播，保证动画基色就是最终颜色
        void AddFlash(Button b, Color c)
        {
            if (b != null) _fxQueue.Add(new FxHit { Cell = b, Flash = c, Delay = 70, Label = "" });
        }

        // 手感入口：结果分档决定了这一炮"有多重"
        //   0 空水：70ms 后一圈涟漪，不震不放大
        //   1 命中：85ms 后亮起 + 格子放大 15% + 震 5px
        //   2 击沉：110ms 后亮起 + 放大 18% + 震 9px + 白闪 + "击沉"飞字
        // 玩家挨打（own=true）额外加四边压红
        void FxShot(Button b, int result, bool own)
        {
            FxShot(b, result, own, 0);
        }

        // atMs：把这次反馈整体往后挪（敌方回合要用，否则两边的落点会同时亮，分不出先后）
        void FxShot(Button b, int result, bool own, int atMs)
        {
            if (b == null) return;
            // 打的是精英/BOSS 场，反馈整体加重：震得更狠、放大更多、碎片更多
            // （BOSS 打我也更重，被它砸要有区别）
            double mul = own ? (_boss ? 1.3 : 1.0) : FxTierMul();
            FxHit h = new FxHit { Cell = b, Flash = FlashColor(result), Label = "", SeaRed = own };
            if (result == 0)
            {
                h.Delay = 70;
                h.Ripple = true;
                h.Sea = 0.55;
                h.Core = true;
                h.Spray = 6;
                h.Water = 8;
            }
            else if (result == 1)
            {
                h.Delay = 85;
                h.Punch = 0.12 * mul;
                h.Shake = (own ? 14 : 11) * mul;
                if (own) h.Hurt = true;
                else h.Pop = true;
                h.Sea = 0.85;
                h.Core = true;
                h.Pit = true;
                h.Spray = 8;
                h.Water = 10;
            }
            else
            {
                h.Delay = 110;
                h.Punch = 0.17 * mul;
                h.Shake = (own ? 22 : 17) * mul;
                h.White = !own;
                h.Hurt = own;
                h.Debris = own ? 0 : (int)Math.Round(8 * mul);
                h.Label = own ? "沉没" : "击沉";
                h.LabelColor = own ? Color.FromRgb(217, 65, 65) : Color.FromRgb(222, 182, 106);
                h.Sea = 1.0;
                h.Core = true;
                h.Pit = true;
                h.Spray = 12;
                h.Water = 14;
            }
            h.Delay += atMs;
            _fxQueue.Add(h);
            _fxTrace.Add((own ? "P" : "E") + result + "@" + h.Delay + (mul > 1.01 ? "x" + mul.ToString("0.0") : ""));
        }

        double FxTierMul()
        {
            if (_boss) return 1.6;
            if (_elite) return 1.35;
            return 1.0;
        }

        internal void ResetFxTrace() { _fxTrace.Clear(); }
        internal string FxTraceText() { return string.Join(" ", _fxTrace.ToArray()); }

        void EnsureFx()
        {
            if (_fxReady) return;
            _fxReady = true;
            if (BattleLayer != null)
            {
                _shake = new TranslateTransform(0, 0);
                BattleLayer.RenderTransform = _shake;
            }
        }

        // 统一在这里起播：给所有动画同一个 Delay，音画才对得上
        void RunFlashes()
        {
            if (_fxQueue.Count == 0) return;
            EnsureFx();
            bool white = false, hurt = false, pop = false;
            int whiteAt = 110, hurtAt = 95, popAt = 85;
            for (int i = 0; i < _fxQueue.Count; i++)
            {
                FxHit h = _fxQueue[i];
                if (h.White && !white) whiteAt = h.Delay;
                if (h.Hurt && !hurt) hurtAt = h.Delay + 10;
                if (h.Pop && !pop) popAt = h.Delay;
                if (h.White) white = true;
                if (h.Hurt) hurt = true;
                if (h.Pop) pop = true;

                SolidColorBrush br;
                if (!_bg.TryGetValue(h.Cell, out br)) continue;
                Color baseColor = br.Color;

                ColorAnimation ca = new ColorAnimation(h.Flash, baseColor, TimeSpan.FromMilliseconds(300));
                ca.BeginTime = TimeSpan.FromMilliseconds(h.Delay);
                ca.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                ca.Completed += (s, e) =>
                {
                    br.BeginAnimation(SolidColorBrush.ColorProperty, null);
                    br.Color = WantOf(h.Cell, baseColor);   // 延迟期间若又 Paint 过，以最新的目标色为准
                };
                br.BeginAnimation(SolidColorBrush.ColorProperty, ca);

                if (h.Punch > 0 && h.Cell.RenderTransform is ScaleTransform)
                    PunchCell(h.Cell, h.Punch, h.Delay);
                if (h.Shake > 0) Shake(h.Shake, h.Delay);
                if (h.Ripple) Ripple(h.Cell, h.Delay);
                if (h.Debris > 0) Debris(h.Cell, h.Debris, h.Delay);
                if (!string.IsNullOrEmpty(h.Label)) FlyLabel(h.Cell, h.Label, h.LabelColor, h.Delay);

                // 落点层：回答"这一格怎么了"（硬、快、小）
                if (h.Core) HotCore(h.Cell, h.Delay, h.Flash);
                if (h.Pit) Crater(h.Cell, h.Delay);
                if (h.Spray > 0) SprayRays(h.Cell, h.Spray, h.Delay, h.Flash);
                if (h.Water > 0) Droplets(h.Cell, h.Water, h.Delay);
                // 海面层：回答"这片海被压了一下"（软、宽、慢）
                if (h.Sea > 0) SeaShock(h.Cell, h.Sea, h.Delay - 45, h.SeaRed);
            }
            _fxQueue.Clear();
            if (white) SinkWhite(whiteAt, 0.20);   // 白闪 / 红压都压在各自落点那一拍，炮弹没落地不闪
            else if (pop) SinkWhite(popAt, 0.11);   // 普通命中也给一帧轻闪，砸得下去
            if (hurt) HurtFlash(hurtAt);
        }

        static TimeSpan Ms(double ms) { return TimeSpan.FromMilliseconds(ms); }

        // 格子在世界坐标里的位置（Viewbox 会缩放，所以要问 WPF 要真实变换，不能自己按 520 算）
        // FxLayer 与棋盘是兄弟节点，必须走 BattleLayer 再减掉 FxLayer 相对它自己的偏移
        bool CellBox(Button b, out double left, out double top, out double w, out double h)
        {
            left = top = w = h = 0;
            if (b == null || FxLayer == null || BattleLayer == null) return false;
            try
            {
                GeneralTransform gt = b.TransformToAncestor(BattleLayer);
                System.Windows.Point p0 = gt.Transform(new System.Windows.Point(0, 0));
                System.Windows.Point p1 = gt.Transform(new System.Windows.Point(b.ActualWidth, b.ActualHeight));
                System.Windows.Point fx = FxLayer.TransformToAncestor(BattleLayer).Transform(new System.Windows.Point(0, 0));
                left = Math.Min(p0.X, p1.X) - fx.X;
                top = Math.Min(p0.Y, p1.Y) - fx.Y;
                w = Math.Abs(p1.X - p0.X);
                h = Math.Abs(p1.Y - p0.Y);
            }
            catch { return false; }
            return w > 2 && h > 2;
        }

        void TrimFx()
        {
            if (FxLayer == null) return;
            while (FxLayer.Children.Count > FxCap) FxLayer.Children.RemoveAt(0);
        }

        // 命中时格子“顶”一下：1 → 1+amount → 1，落点那一刻才起跳
        void PunchCell(Button b, double amount, int delay)
        {
            ScaleTransform st = b.RenderTransform as ScaleTransform;
            if (st == null) return;
            st.BeginAnimation(ScaleTransform.ScaleXProperty, PunchAnim(1 + amount, delay));
            st.BeginAnimation(ScaleTransform.ScaleYProperty, PunchAnim(1 + amount, delay));
        }

        DoubleAnimationUsingKeyFrames PunchAnim(double peak, int delay)
        {
            DoubleAnimationUsingKeyFrames a = new DoubleAnimationUsingKeyFrames();
            a.BeginTime = Ms(delay);
            // 先一顿（被砸下去）再顶起来：硬切两帧，比一路放大更像挨了一下
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0.94, Ms(16), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(peak, Ms(64), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, Ms(240), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            return a;
        }

        // 震屏：整块战场（含盘面、日志、按钮）一起错开几像素再弹回
        void Shake(double px, int delay)
        {
            EnsureFx();
            if (_shake == null) return;
            _shake.BeginAnimation(TranslateTransform.XProperty, ShakeAnim(px, delay, 1));
            _shake.BeginAnimation(TranslateTransform.YProperty, ShakeAnim(px * 0.55, delay, -1));
        }

        DoubleAnimationUsingKeyFrames ShakeAnim(double amp, int delay, int dir)
        {
            DoubleAnimationUsingKeyFrames a = new DoubleAnimationUsingKeyFrames();
            a.BeginTime = Ms(delay);
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(amp * dir, Ms(35), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(-amp * 0.72 * dir, Ms(85)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(amp * 0.42 * dir, Ms(135)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(-amp * 0.2 * dir, Ms(185)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(250), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            return a;
        }

        // 击沉：一帧白闪，把"这一炮打穿了"顶出来
        void SinkWhite(int delay, double peak = 0.34)
        {
            if (SinkFlash == null) return;
            DoubleAnimationUsingKeyFrames a = new DoubleAnimationUsingKeyFrames();
            a.BeginTime = Ms(delay);
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(peak, Ms(45)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(300), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            SinkFlash.BeginAnimation(OpacityProperty, a);
        }

        // 玩家挨打：四边压一层红，300ms 退掉
        void HurtFlash(int delay)
        {
            if (HurtVignette == null) return;
            DoubleAnimationUsingKeyFrames a = new DoubleAnimationUsingKeyFrames();
            a.BeginTime = Ms(delay);
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0.92, Ms(90), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(430), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            HurtVignette.BeginAnimation(OpacityProperty, a);
        }

        // 打空水：一圈冷白涟漪从落点推开
        void Ripple(Button b, int delay)
        {
            double l, t, w, h;
            if (!CellBox(b, out l, out t, out w, out h)) return;
            SpawnRipple(l + w / 2, t + h / 2, Math.Max(w, h), delay);
        }

        // 单独拆出来：坐标由调用方给，无头自检才能验到元素（不依赖布局）
        internal void SpawnRipple(double cx, double cy, double cell, int delay)
        {
            if (FxLayer == null) return;
            double size = cell * 1.05;
            System.Windows.Shapes.Ellipse ring = new System.Windows.Shapes.Ellipse();
            ring.Width = size;
            ring.Height = size;
            ring.Stroke = Br(158, 200, 208);
            ring.StrokeThickness = 1.5;
            ring.Fill = Brushes.Transparent;
            ring.Opacity = 0;
            ring.IsHitTestVisible = false;
            Canvas.SetLeft(ring, cx - size / 2);
            Canvas.SetTop(ring, cy - size / 2);
            FxLayer.Children.Add(ring);
            TrimFx();

            ScaleTransform st = new ScaleTransform(0.35, 0.35);
            ring.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            ring.RenderTransform = st;

            DoubleAnimationUsingKeyFrames fade = new DoubleAnimationUsingKeyFrames();
            fade.BeginTime = Ms(delay);
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.62, Ms(60)));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(480), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            fade.Completed += (s, e) => { if (FxLayer != null) FxLayer.Children.Remove(ring); };
            ring.BeginAnimation(OpacityProperty, fade);

            DoubleAnimationUsingKeyFrames grow = new DoubleAnimationUsingKeyFrames();
            grow.BeginTime = Ms(delay);
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(1.55, Ms(540), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            st.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, grow.Clone());
        }

        // ===== 2026-11-25：落点层 / 海面层拆开 =====
        // 之前所有反馈都挤在"落点这一格"：格子变色 + 一圈涟漪 + 飞字。
        // 棋盘（海面）本身一动不动，所以再加重量也只是"UI 里一个方块亮了"，不是"海被打了一下"。
        // 现在分两层，各自回答不同的问题：
        //   落点（硬、快、小）：白热核心 / 水柱射线 / 水珠 / 弹坑 → 这一格怎么了
        //   海面（软、宽、慢）：冲击波环 + 水面整体脉冲（被海域裁边） → 这片海被压了一下
        static RadialGradientBrush Radial(Color inner, Color outer)
        {
            RadialGradientBrush rb = new RadialGradientBrush();
            rb.GradientStops.Add(new GradientStop(inner, 0));
            rb.GradientStops.Add(new GradientStop(outer, 1));
            return rb;
        }

        void HotCore(Button b, int delay, Color flash)
        {
            double l, t, w, h;
            if (!CellBox(b, out l, out t, out w, out h)) return;
            SpawnHotCore(l + w / 2, t + h / 2, delay, flash, 0);
        }

        internal int SpawnHotCore(double cx, double cy, int delay, Color flash, double freeze)
        {
            if (FxLayer == null) return 0;
            const double sz = 78;
            Ellipse core = new Ellipse
            {
                Width = sz, Height = sz,
                Fill = Radial(Color.FromArgb(0xFF, 255, 253, 244), Color.FromArgb(0x00, 255, 242, 214)),
                Effect = new BlurEffect { Radius = 12 },
                Opacity = 0,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(core, cx - sz / 2);
            Canvas.SetTop(core, cy - sz / 2);
            ScaleTransform st = new ScaleTransform(1.25, 1.25);
            core.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            core.RenderTransform = st;
            FxLayer.Children.Add(core);
            TrimFx();

            // 水柱：从落点朝上窜起来的一道白，才是最像"水花"的那一笔
            const double colW = 18, colH = 92;
            Ellipse col = new Ellipse
            {
                Width = colW, Height = colH,
                Fill = new LinearGradientBrush(
                    Color.FromArgb(0x00, 255, 255, 250), Color.FromArgb(0xE6, 255, 255, 250), 90),
                Effect = new BlurEffect { Radius = 4 },
                Opacity = 0,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(col, cx - colW / 2);
            Canvas.SetTop(col, cy - colH);
            ScaleTransform ct = new ScaleTransform(1, 0.15);
            col.RenderTransformOrigin = new System.Windows.Point(0.5, 1.0);
            col.RenderTransform = ct;
            FxLayer.Children.Add(col);
            TrimFx();

            if (freeze > 0)
            {
                core.Opacity = Math.Max(0, 0.98 - freeze * 1.5);
                st.ScaleX = st.ScaleY = 1.25 - freeze * 0.6;
                col.Opacity = Math.Max(0, 0.9 - freeze * 1.4);
                ct.ScaleY = 0.15 + freeze * 0.9;
                return 2;
            }

            DoubleAnimationUsingKeyFrames o = new DoubleAnimationUsingKeyFrames();
            o.BeginTime = Ms(delay);
            o.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            o.KeyFrames.Add(new LinearDoubleKeyFrame(0.98, Ms(18)));
            o.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(130), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            o.Completed += delegate { if (FxLayer != null) FxLayer.Children.Remove(core); };
            core.BeginAnimation(OpacityProperty, o);

            DoubleAnimationUsingKeyFrames g = new DoubleAnimationUsingKeyFrames();
            g.BeginTime = Ms(delay);
            g.KeyFrames.Add(new LinearDoubleKeyFrame(1.25, Ms(0)));
            g.KeyFrames.Add(new EasingDoubleKeyFrame(0.5, Ms(160), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            st.BeginAnimation(ScaleTransform.ScaleXProperty, g);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, g.Clone());

            DoubleAnimationUsingKeyFrames co = new DoubleAnimationUsingKeyFrames();
            co.BeginTime = Ms(delay);
            co.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            co.KeyFrames.Add(new EasingDoubleKeyFrame(0.9, Ms(34), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            co.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(210), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            co.Completed += delegate { if (FxLayer != null) FxLayer.Children.Remove(col); };
            col.BeginAnimation(OpacityProperty, co);

            DoubleAnimationUsingKeyFrames cg = new DoubleAnimationUsingKeyFrames();
            cg.BeginTime = Ms(delay);
            cg.KeyFrames.Add(new LinearDoubleKeyFrame(0.15, Ms(0)));
            cg.KeyFrames.Add(new EasingDoubleKeyFrame(1.15, Ms(95), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            cg.KeyFrames.Add(new EasingDoubleKeyFrame(0.55, Ms(210), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            ct.BeginAnimation(ScaleTransform.ScaleYProperty, cg);
            return 2;
        }

        void Crater(Button b, int delay)
        {
            double l, t, w, h;
            if (!CellBox(b, out l, out t, out w, out h)) return;
            SpawnCrater(l + w / 2, t + h / 2, Math.Max(w, h), delay, 0);
        }

        internal int SpawnCrater(double cx, double cy, double cell, int delay, double freeze)
        {
            if (FxLayer == null) return 0;
            double sz = cell * 1.42;
            Ellipse pit = new Ellipse
            {
                Width = sz, Height = sz,
                Fill = Radial(Color.FromArgb(0x8C, 2, 12, 12), Color.FromArgb(0x00, 2, 12, 12)),
                Opacity = 0,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(pit, cx - sz / 2);
            Canvas.SetTop(pit, cy - sz / 2);
            FxLayer.Children.Add(pit);
            TrimFx();
            if (freeze > 0) { pit.Opacity = 0.44 - freeze * 0.2; return 1; }

            DoubleAnimationUsingKeyFrames o = new DoubleAnimationUsingKeyFrames();
            o.BeginTime = Ms(delay);
            o.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            o.KeyFrames.Add(new EasingDoubleKeyFrame(0.55, Ms(55), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            o.KeyFrames.Add(new LinearDoubleKeyFrame(0.34, Ms(320)));
            o.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(600), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            o.Completed += delegate { if (FxLayer != null) FxLayer.Children.Remove(pit); };
            pit.BeginAnimation(OpacityProperty, o);
            return 1;
        }

        void SprayRays(Button b, int count, int delay, Color flash)
        {
            double l, t, w, h;
            if (!CellBox(b, out l, out t, out w, out h)) return;
            SpawnRays(l + w / 2, t + h / 2, Math.Max(w, h), count, delay, flash, 0);
        }

        // 水柱：从落点朝四周射出去的短白光条，160ms 内收掉 —— 落点是"尖的"
        internal int SpawnRays(double cx, double cy, double cell, int count, int delay, Color flash, double freeze)
        {
            if (FxLayer == null || count <= 0) return 0;
            int made = 0;
            for (int i = 0; i < count; i++)
            {
                double ang = 360.0 / count * i + Program.Rng.NextDouble() * 14 - 7;
                double len = cell * (0.85 + Program.Rng.NextDouble() * 0.6);
                System.Windows.Shapes.Rectangle ray = new System.Windows.Shapes.Rectangle();
                ray.Width = len;
                ray.Height = 3.2;
                ray.Fill = new LinearGradientBrush(
                    Color.FromArgb(0xFF, 255, 252, 236),
                    Color.FromArgb(0x00, flash.R, flash.G, flash.B), 0);
                ray.Opacity = 0;
                ray.IsHitTestVisible = false;
                Canvas.SetLeft(ray, cx);
                Canvas.SetTop(ray, cy - 1.1);

                ScaleTransform sx = new ScaleTransform(0.22, 1);
                RotateTransform rt = new RotateTransform(ang, 0, 1.1);
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(sx);        // 先沿长度方向伸缩（原点在落点）
                tg.Children.Add(rt);        // 再绕落点转到该角度
                ray.RenderTransform = tg;
                FxLayer.Children.Add(ray);
                TrimFx();
                made++;
                if (freeze > 0) { ray.Opacity = 0.85 - freeze * 0.45; sx.ScaleX = 0.6 + freeze * 0.5; continue; }

                DoubleAnimationUsingKeyFrames o = new DoubleAnimationUsingKeyFrames();
                o.BeginTime = Ms(delay);
                o.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
                o.KeyFrames.Add(new EasingDoubleKeyFrame(0.95, Ms(22), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                o.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(180), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                o.Completed += delegate { if (FxLayer != null) FxLayer.Children.Remove(ray); };
                ray.BeginAnimation(OpacityProperty, o);

                DoubleAnimationUsingKeyFrames g = new DoubleAnimationUsingKeyFrames();
                g.BeginTime = Ms(delay);
                g.KeyFrames.Add(new LinearDoubleKeyFrame(0.22, Ms(0)));
                g.KeyFrames.Add(new EasingDoubleKeyFrame(1.18, Ms(170), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                sx.BeginAnimation(ScaleTransform.ScaleXProperty, g);
            }
            return made;
        }

        void Droplets(Button b, int count, int delay)
        {
            double l, t, w, h;
            if (!CellBox(b, out l, out t, out w, out h)) return;
            SpawnDroplets(l + w / 2, t + h / 2, Math.Max(w, h), count, delay, 0);
        }

        // 水珠：抛物线溅出去再落下来。跟击沉铁屑同一套动画手法，但走"上抛 → 下坠"的水花弧
        internal int SpawnDroplets(double cx, double cy, double cell, int count, int delay, double freeze)
        {
            if (FxLayer == null || count <= 0) return 0;
            int made = 0;
            for (int i = 0; i < count; i++)
            {
                double sz = 2.6 + Program.Rng.NextDouble() * 3.8;
                Ellipse drop = new Ellipse();
                drop.Width = sz;
                drop.Height = sz * (0.75 + Program.Rng.NextDouble() * 0.5);
                drop.Fill = new SolidColorBrush(Color.FromArgb(
                    (byte)(170 + Program.Rng.Next(60)), 226, 242, 244));
                drop.Opacity = 0;
                drop.IsHitTestVisible = false;
                double ox = (Program.Rng.NextDouble() - 0.5) * cell * 0.5;
                double oy = (Program.Rng.NextDouble() - 0.5) * cell * 0.3;
                Canvas.SetLeft(drop, cx + ox);
                Canvas.SetTop(drop, cy + oy);
                TranslateTransform tt = new TranslateTransform(0, 0);
                drop.RenderTransform = tt;
                FxLayer.Children.Add(drop);
                TrimFx();
                made++;
                double dx = (Program.Rng.NextDouble() - 0.5) * cell * 2.0;
                double up = -(8 + Program.Rng.NextDouble() * cell * 1.0);
                double down = 18 + Program.Rng.NextDouble() * cell * 1.5;
                int life = 340 + (int)(Program.Rng.NextDouble() * 260);
                if (freeze > 0)
                {
                    double u = 0.55;
                    tt.X = dx * u;
                    tt.Y = up + (down - up) * (u * u);
                    drop.Opacity = 0.8 - freeze * 0.3;
                    continue;
                }

                DoubleAnimationUsingKeyFrames fade = new DoubleAnimationUsingKeyFrames();
                fade.BeginTime = Ms(delay);
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.88, Ms(40)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.88, Ms(life - 120)));
                fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(life), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                fade.Completed += delegate { if (FxLayer != null) FxLayer.Children.Remove(drop); };
                drop.BeginAnimation(OpacityProperty, fade);

                DoubleAnimationUsingKeyFrames fx = new DoubleAnimationUsingKeyFrames();
                fx.BeginTime = Ms(delay);
                fx.KeyFrames.Add(new EasingDoubleKeyFrame(dx, Ms(life), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                tt.BeginAnimation(TranslateTransform.XProperty, fx);

                DoubleAnimationUsingKeyFrames fy = new DoubleAnimationUsingKeyFrames();
                fy.BeginTime = Ms(delay);
                fy.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(0)));
                fy.KeyFrames.Add(new EasingDoubleKeyFrame(up, Ms(150), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                fy.KeyFrames.Add(new EasingDoubleKeyFrame(down, Ms(life), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                tt.BeginAnimation(TranslateTransform.YProperty, fy);
            }
            return made;
        }

        // 海面层：这一下砸下去，整片海面被压出一圈波。环画在海域自己的 Canvas 里，
        // 所以会被海域裁边 —— 这正是"海面"而不是"落点"的视觉证据。
        void SeaShock(Button b, double power, int delay, bool red)
        {
            if (b == null) return;
            Grid sea = red ? PlayerSea : EnemySea;
            Canvas fx = red ? PlayerSeaFx : EnemySeaFx;
            Rectangle water = red ? PlayerWater : EnemyWater;
            Rectangle hi = red ? PlayerWaterHi : EnemyWaterHi;
            if (sea == null || fx == null) return;
            System.Windows.Point c;
            try
            {
                c = b.TransformToAncestor(sea).Transform(new System.Windows.Point(b.ActualWidth / 2, b.ActualHeight / 2));
            }
            catch { return; }
            double board = Math.Max(sea.ActualWidth, sea.ActualHeight);
            SeaRing(fx, c.X, c.Y, board, power, delay, red, 0);

            // 水面整体亮一下再落回去：这是"海"的呼吸，跟落点的小闪光不是一回事
            if (water == null) return;
            double wBase = water.Opacity;
            DoubleAnimationUsingKeyFrames wa = new DoubleAnimationUsingKeyFrames();
            wa.BeginTime = Ms(Math.Max(0, delay));
            wa.KeyFrames.Add(new LinearDoubleKeyFrame(wBase, Ms(0)));
            wa.KeyFrames.Add(new EasingDoubleKeyFrame(Math.Min(1.0, wBase + 0.30 * power), Ms(110),
                new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            wa.KeyFrames.Add(new EasingDoubleKeyFrame(wBase, Ms(460)));
            water.BeginAnimation(OpacityProperty, wa);
            if (hi != null)
            {
                double hBase = hi.Opacity;
                DoubleAnimationUsingKeyFrames ha = new DoubleAnimationUsingKeyFrames();
                ha.BeginTime = Ms(Math.Max(0, delay));
                ha.KeyFrames.Add(new LinearDoubleKeyFrame(hBase, Ms(0)));
                ha.KeyFrames.Add(new EasingDoubleKeyFrame(Math.Min(1.0, hBase + 0.42 * power), Ms(90),
                    new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                ha.KeyFrames.Add(new EasingDoubleKeyFrame(hBase, Ms(420)));
                hi.BeginAnimation(OpacityProperty, ha);
            }
        }

        // 三道冲击波，错开 70ms 往外推；压扁成椭圆（俯视水面的透视），直径大于棋盘，
        // 所以只会漏出"扫过水面"的弧 —— 这是海面，不是落点。
        internal int SeaRing(Canvas fx, double cx, double cy, double board, double power, int delay, bool red, double freeze)
        {
            if (fx == null || board < 40) return 0;
            Color c = red ? Color.FromRgb(200, 84, 60) : Color.FromRgb(210, 238, 232);
            int made = 0;
            for (int k = 0; k < 3; k++)
            {
                double wSize = board * (1.50 + 0.26 * k);
                double hSize = wSize * 0.72;
                // 一圈"硬边 + 柔光"包在一个 Canvas 里：整体一起淡，柔光负责让它像水不像线
                Canvas wave = new Canvas { Width = wSize, Height = hSize, Opacity = 0, IsHitTestVisible = false };
                Ellipse halo = new Ellipse
                {
                    Width = wSize, Height = hSize,
                    Stroke = Solid(Color.FromArgb(0xFF, c.R, c.G, c.B)),
                    StrokeThickness = 16.0 - k * 3,
                    Fill = Brushes.Transparent,
                    Opacity = 0.42,
                    Effect = new BlurEffect { Radius = 9 },
                    IsHitTestVisible = false
                };
                Ellipse ring = new Ellipse
                {
                    Width = wSize, Height = hSize,
                    Stroke = Solid(Color.FromArgb(0xFF, c.R, c.G, c.B)),
                    StrokeThickness = 7.0 - k * 1.5,
                    Fill = Brushes.Transparent,
                    IsHitTestVisible = false
                };
                wave.Children.Add(halo);
                wave.Children.Add(ring);
                Canvas.SetLeft(wave, cx - wSize / 2);
                Canvas.SetTop(wave, cy - hSize / 2);
                ScaleTransform st = new ScaleTransform(0.18, 0.13);
                wave.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
                wave.RenderTransform = st;
                fx.Children.Add(wave);
                while (fx.Children.Count > 12) fx.Children.RemoveAt(0);   // 海面层自己的上限（连打时不清空旧环）
                made++;
                double peak = (0.40 - k * 0.09) * power;
                int dur = 520 + k * 150;
                if (freeze > 0)
                {
                    wave.Opacity = Math.Max(0, peak * (1.1 - freeze));
                    st.ScaleX = 0.18 + 0.82 * freeze;
                    st.ScaleY = 0.13 + 0.59 * freeze;
                    continue;
                }

                DoubleAnimationUsingKeyFrames o = new DoubleAnimationUsingKeyFrames();
                o.BeginTime = Ms(delay + k * 70);
                o.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
                o.KeyFrames.Add(new EasingDoubleKeyFrame(peak, Ms(100), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                o.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(dur), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                o.Completed += delegate { if (fx != null) fx.Children.Remove(wave); };
                wave.BeginAnimation(OpacityProperty, o);

                DoubleAnimationUsingKeyFrames gx = new DoubleAnimationUsingKeyFrames();
                gx.BeginTime = Ms(delay + k * 70);
                gx.KeyFrames.Add(new LinearDoubleKeyFrame(0.18, Ms(0)));
                gx.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, Ms(dur), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                st.BeginAnimation(ScaleTransform.ScaleXProperty, gx);

                DoubleAnimationUsingKeyFrames gy = new DoubleAnimationUsingKeyFrames();
                gy.BeginTime = Ms(delay + k * 70);
                gy.KeyFrames.Add(new LinearDoubleKeyFrame(0.13, Ms(0)));
                gy.KeyFrames.Add(new EasingDoubleKeyFrame(0.72, Ms(dur), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                st.BeginAnimation(ScaleTransform.ScaleYProperty, gy);
            }
            return made;
        }

        // 截图核对用：把一次打击的落点层 / 海面层定格在某一帧
        //   stage 0 = 落点帧（核心 + 弹坑 + 水柱 + 水珠）
        //   stage 1 = 海面帧（冲击波环推到中段）
        internal string FreezeImpact(int x, int y, int own, int result, int stage)
        {
            if (_pCells == null || _eCells == null) return "no board";
            Button b = own == 1 ? _pCells[x, y] : _eCells[x, y];
            double l, t, w, h;
            if (!CellBox(b, out l, out t, out w, out h)) return "no cell";
            Color flash = FlashColor(result);
            int n = 0;
            if (stage == 0)
            {
                n += SpawnCrater(l + w / 2, t + h / 2, Math.Max(w, h), 0, 0.15);
                n += SpawnRays(l + w / 2, t + h / 2, Math.Max(w, h), result == 2 ? 12 : 8, 0, flash, 0.2);
                n += SpawnDroplets(l + w / 2, t + h / 2, Math.Max(w, h), result == 0 ? 8 : 12, 0, 0.25);
                n += SpawnHotCore(l + w / 2, t + h / 2, 0, flash, 0.05);
            }
            else
            {
                Grid sea = own == 1 ? PlayerSea : EnemySea;
                Canvas fx = own == 1 ? PlayerSeaFx : EnemySeaFx;
                if (fx != null) fx.Children.Clear();
                System.Windows.Point c;
                try { c = b.TransformToAncestor(sea).Transform(new System.Windows.Point(b.ActualWidth / 2, b.ActualHeight / 2)); }
                catch { return "no transform"; }
                n += SeaRing(fx, c.X, c.Y, Math.Max(sea.ActualWidth, sea.ActualHeight), 1.0, 0, own == 1, 0.45);
            }
            return "impact own=" + own + " result=" + result + " stage=" + stage + " nodes=" + n;
        }

        // 飞字：击沉/沉没从格子里浮起来再淡掉
        void FlyLabel(Button b, string text, Color color, int delay)
        {
            double l, t, w, h;
            if (!CellBox(b, out l, out t, out w, out h)) return;
            SpawnLabel(l + w / 2, t + h / 2, text, color, delay);
        }

        internal void SpawnLabel(double cx, double cy, string text, Color color, int delay)
        {
            if (FxLayer == null) return;
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontFamily = new FontFamily("Microsoft YaHei UI");
            tb.FontSize = 22;
            tb.FontWeight = FontWeights.SemiBold;
            tb.Foreground = new SolidColorBrush(color);
            tb.Opacity = 0;
            tb.IsHitTestVisible = false;
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double tw = tb.DesiredSize.Width, th = tb.DesiredSize.Height;
            Canvas.SetLeft(tb, cx - tw / 2);
            Canvas.SetTop(tb, cy - th / 2);
            TranslateTransform tr = new TranslateTransform(0, 0);
            tb.RenderTransform = tr;
            FxLayer.Children.Add(tb);
            TrimFx();

            DoubleAnimationUsingKeyFrames fade = new DoubleAnimationUsingKeyFrames();
            fade.BeginTime = Ms(delay);
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, Ms(110)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, Ms(430)));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(720), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            fade.Completed += (s, e) => { if (FxLayer != null) FxLayer.Children.Remove(tb); };
            tb.BeginAnimation(OpacityProperty, fade);

            DoubleAnimation rise = new DoubleAnimation(0, -34, Ms(720));
            rise.BeginTime = Ms(delay);
            rise.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            tr.BeginAnimation(TranslateTransform.YProperty, rise);
        }

        // 击沉碎片：几块铁屑往外崩，抛物线落下去。用的是"每个粒子自己带三条动画"，
        // 不跑常驻渲染循环，打完就自己从画布上摘掉。
        void Debris(Button b, int count, int delay)
        {
            double l, t, w, h;
            if (!CellBox(b, out l, out t, out w, out h)) return;
            SpawnDebris(l + w / 2, t + h / 2, Math.Max(w, h), count, delay);
        }

        internal void SpawnDebris(double cx, double cy, double cell, int count, int delay)
        {
            if (FxLayer == null || count <= 0) return;
            for (int i = 0; i < count; i++)
            {
                double sz = 2 + Program.Rng.NextDouble() * 3.4;          // 2–5.4px 铁屑
                System.Windows.Shapes.Rectangle chip = new System.Windows.Shapes.Rectangle();
                chip.Width = sz;
                chip.Height = sz * (0.6 + Program.Rng.NextDouble() * 0.8);
                chip.Fill = new SolidColorBrush(Color.FromRgb(
                    (byte)(Program.Rng.Next(3) == 0 ? 222 : (Program.Rng.Next(2) == 0 ? 196 : 122)),
                    (byte)(Program.Rng.Next(3) == 0 ? 182 : 160),
                    (byte)40));
                chip.Opacity = 0;
                chip.IsHitTestVisible = false;
                Canvas.SetLeft(chip, cx + (Program.Rng.NextDouble() - 0.5) * cell);
                Canvas.SetTop(chip, cy + (Program.Rng.NextDouble() - 0.5) * cell);
                TranslateTransform tt = new TranslateTransform(0, 0);
                RotateTransform rt = new RotateTransform(0, sz / 2, sz / 2);
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(rt);
                tg.Children.Add(tt);
                chip.RenderTransform = tg;
                FxLayer.Children.Add(chip);
                TrimFx();

                double dx = (Program.Rng.NextDouble() - 0.5) * cell * 1.5;
                double up = -(8 + Program.Rng.NextDouble() * cell * 0.7);
                double down = 26 + Program.Rng.NextDouble() * cell * 1.1;
                int life = 560 + (int)(Program.Rng.NextDouble() * 260);

                DoubleAnimationUsingKeyFrames fade = new DoubleAnimationUsingKeyFrames();
                fade.BeginTime = Ms(delay);
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.92, Ms(60)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.92, Ms(life - 160)));
                fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(life), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                fade.Completed += (s, e) => { if (FxLayer != null) FxLayer.Children.Remove(chip); };
                chip.BeginAnimation(OpacityProperty, fade);

                DoubleAnimationUsingKeyFrames fx = new DoubleAnimationUsingKeyFrames();
                fx.BeginTime = Ms(delay);
                fx.KeyFrames.Add(new EasingDoubleKeyFrame(dx, Ms(life), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                tt.BeginAnimation(TranslateTransform.XProperty, fx);

                DoubleAnimationUsingKeyFrames fy = new DoubleAnimationUsingKeyFrames();
                fy.BeginTime = Ms(delay);
                fy.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(0)));
                fy.KeyFrames.Add(new EasingDoubleKeyFrame(up, Ms(200), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                fy.KeyFrames.Add(new EasingDoubleKeyFrame(down, Ms(life), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                tt.BeginAnimation(TranslateTransform.YProperty, fy);

                DoubleAnimation spin = new DoubleAnimation(0, (Program.Rng.NextDouble() - 0.5) * 300, Ms(life));
                spin.BeginTime = Ms(delay);
                rt.BeginAnimation(RotateTransform.AngleProperty, spin);
            }
        }

        // 敌方开火前的锁定：我方海域外面套一圈红框，闪一下就灭（在被砸之前给一点预告）
        internal void AimPulse(int delay)
        {
            if (FxLayer == null || _pCells == null) return;
            int n = _pCells.GetLength(0) - 1;
            double l0, t0, w0, h0, l1, t1, w1, h1;
            if (!CellBox(_pCells[0, 0], out l0, out t0, out w0, out h0)) return;
            if (!CellBox(_pCells[n, n], out l1, out t1, out w1, out h1)) return;
            System.Windows.Shapes.Rectangle frame = new System.Windows.Shapes.Rectangle();
            frame.Width = Math.Max(1, l1 + w1 - l0 + 8);
            frame.Height = Math.Max(1, t1 + h1 - t0 + 8);
            frame.Stroke = Br(217, 65, 65);
            frame.StrokeThickness = 2;
            frame.Fill = new SolidColorBrush(Color.FromArgb(16, 217, 65, 65));
            frame.Opacity = 0;
            frame.IsHitTestVisible = false;
            Canvas.SetLeft(frame, l0 - 4);
            Canvas.SetTop(frame, t0 - 4);
            FxLayer.Children.Add(frame);
            TrimFx();

            DoubleAnimationUsingKeyFrames a = new DoubleAnimationUsingKeyFrames();
            a.BeginTime = Ms(delay);
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0.75, Ms(110), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0.75, Ms(280)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(420), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            a.Completed += (s, e) => { if (FxLayer != null) FxLayer.Children.Remove(frame); };
            frame.BeginAnimation(OpacityProperty, a);
        }

        // 两条进度条：敌方已被击破的格数 / 本场已用弹药。没有敌方盘时整行隐藏。
        void UpdateBars()
        {
            if (_enemy == null || _enemy.Ships.Count == 0)
            {
                BarRow.Visibility = Visibility.Collapsed;
            }
            else
            {
                BarRow.Visibility = Visibility.Visible;
                int total = 0, left = 0;
                int n = _enemy.Ship.GetLength(0);
                for (int i = 0; i < _enemy.Ships.Count; i++) total += _enemy.Ships[i].Length;
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                        if (_enemy.Ship[y, x] && !_enemy.Hit[y, x]) left++;
                int broken = total - left;
                EnemyBar.Maximum = total <= 0 ? 1 : total;
                EnemyBar.Value = broken;
                EnemyLabel.Text = "敌方 " + broken + "/" + total + " 格";
            }

            if (_ctx == null)
            {
                AmmoBar.Maximum = 1;
                AmmoBar.Value = 0;
                AmmoLabel.Text = "弹药 ——";
            }
            else
            {
                AmmoBar.Maximum = Math.Max(1, _ctx.Budget);
                AmmoBar.Value = Math.Min(_shots, AmmoBar.Maximum);
                AmmoLabel.Text = "弹药 " + _shots + "/" + _ctx.Budget;
            }
        }

        void ClearActions()
        {
            ActionPanel.Children.Clear();
            MenuButtons.Children.Clear();
            PanelActions.Children.Clear();
            PanelFoot.Children.Clear();
            ApplyLayout();
        }

        // tip 非空时挂到 ToolTip 上：鼠标停在按钮上能看说明，不用翻图鉴
        // enabled=false 时按钮变暗且不响应点击（用于「本场已用」的技能）
        Button Btn(string text, Action act, string tip = null, bool enabled = true, Panel host = null, string icon = null, bool compact = false)
        {
            // 外观统一由 XAML 里的隐式 Button 样式提供，这里不再各自设色
            Button b = new Button
            {
                Margin = new Thickness(0, 0, compact ? 8 : 10, compact ? 8 : 10),
                Padding = new Thickness(compact ? 14 : 20, compact ? 9 : 13, compact ? 14 : 20, compact ? 9 : 13),
                FontSize = compact ? 15 : 16.5,
                MinWidth = compact ? 132 : 176,
                MinHeight = compact ? 44 : 54
            };
            b.Content = ButtonContent(text, icon, compact ? 28 : 38, compact ? 15 : 16.5);
            if (tip != null) b.ToolTip = tip;
            if (enabled)
            {
                b.Click += (s, e) => { PlayUi(text); act(); };
            }
            else
            {
                b.IsEnabled = false;
            }
            (host ?? ActHost()).Children.Add(b);
            return b;
        }

        // UI 分三层音：退一档用软的一下，往前走用机械「咔」，其余（卡片、选项）仍是原 click。
        // 判据只能取按钮文案——图标化后文字仍在 ButtonContent 的 StackPanel 里，ButtonText 取的也是这段。
        // 返回值给自检断言用：文案改了而映射没跟上，一跑就能看见。
        static string UiPick(string text)
        {
            string s = text == null ? "" : text;
            if (s.Contains("返回") || s.Contains("回到主菜单") || s.Contains("上页") || s.Contains("下页")
                || s.Contains("◀") || s.Contains("▶")) return "ui_back";
            if (s.Contains("迎战") || s.Contains("开始战斗") || s.Contains("开始教程") || s.Contains("新 游 戏")
                || s.Contains("下潜") || s.Contains("下 潜") || s.Contains("入 海") || s.Contains("起锚")
                || s.Contains("继续") || s.Contains("看一遍")) return "ui_confirm";
            return "click";
        }

        static void PlayUi(string text) { Sfx.Play(UiPick(text)); }

        static SolidColorBrush Br(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }

        // 按钮内容：有图就「图标 + 文字」，没图（或加载失败）就纯文字。
        // 图标不再压到 22px：96 源图缩到 22 会损失 95% 的信息，现在默认 34，缩到 34 仍然看得出轮廓
        object ButtonContent(string text, string icon, double size = 38, double fontSize = 16.5)
        {
            if (string.IsNullOrEmpty(icon)) return text;
            Image img = Art.Icon(ArtMap.Small(icon), size);
            if (img == null) return text;
            img.VerticalAlignment = VerticalAlignment.Center;
            img.Margin = new Thickness(0, 0, 12, 0);

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(img);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontSize = fontSize });
            return sp;
        }

        // 按钮上显示的文字。内容和图标一起变成 StackPanel 之后，
        // 「按文字找按钮」（Esc/Enter 快捷键）必须从这里取字，否则永远匹配不到。
        static string ButtonText(Button b)
        {
            string s = b == null ? null : b.Content as string;
            if (s != null) return s;
            StackPanel sp = b == null ? null : b.Content as StackPanel;
            if (sp == null) return "";
            for (int i = 0; i < sp.Children.Count; i++)
            {
                TextBlock tb = sp.Children[i] as TextBlock;
                if (tb != null) return tb.Text;
            }
            return "";
        }

        // ===== 棋盘 =====
        void BuildBoard(int size, bool playerClickable, bool enemyClickable)
        {
            _bg.Clear();            // 旧格子的画刷记录作废（两张盘会一起重建）
            _want.Clear();
            _fxQueue.Clear();
            if (FxLayer != null) FxLayer.Children.Clear();
            _pCells = BuildGrid(PlayerGrid, size, playerClickable, PlayerCell_Click);
            _eCells = BuildGrid(EnemyGrid, size, enemyClickable, EnemyCell_Click);
            PlayerTitle.Text = playerClickable ? "我方海域（点格子布船）" : "我方海域";
            EnemyTitle.Text = enemyClickable ? "敌方海域（点格子开火）" : "敌方海域";
        }

        // ===== 海面 / 伪 3D 棋盘（2026-11-23）=====
        // 目标：不再是"平铺色块"，而是一块有光的水面。
        //   1) 水本体 + 高光两层贴图，各自极慢平移，无缝平铺；
        //   2) 雾两层反向漂移，压住船体下缘，远端更浓；
        //   3) 纵向"远亮近暗" + 四周压深 + 投影，制造俯视景深；
        //   4) 舰体画成带舷侧暗面和投影的浮体，不再用 # 号占格。
        // 所有新增覆盖层 IsHitTestVisible=false，点击仍落在原来的格子上。
        bool _seaReady;

        void InitSea()
        {
            if (_seaReady) return;
            _seaReady = true;
            DressBase(EnemyWaterBase, false);
            DressBase(PlayerWaterBase, true);
            DressSea(EnemySea, EnemyWater, EnemyWaterHi, EnemyFogA, EnemyFogB, EnemyDepth, EnemyBevel, false);
            DressSea(PlayerSea, PlayerWater, PlayerWaterHi, PlayerFogA, PlayerFogB, PlayerDepth, PlayerBevel, true);
            if (EnemyGrid != null) EnemyGrid.MouseLeave += delegate { ClearAim(); };
            SizeChanged += delegate { try { PaintFleets(); } catch { } };
        }

        // 底水：整张拉满、不平铺。它负责打散"平铺格子"的重复感，上面再叠平铺层做流动。
        void DressBase(Rectangle r, bool mine)
        {
            if (r == null) return;
            BitmapImage bmp = Art.Load("sea/water.png");
            if (bmp == null) { r.Fill = Solid(Color.FromRgb(8, 20, 25)); return; }
            r.Fill = new ImageBrush(bmp)
            {
                Stretch = Stretch.UniformToFill,
                Opacity = mine ? 0.55 : 0.62
            };
        }

        void DressSea(Grid sea, Rectangle water, Rectangle hi, Rectangle fogA, Rectangle fogB,
                      Rectangle depth, Rectangle bevel, bool mine)
        {
            if (sea == null || water == null) return;

            ImageBrush wb = TileBrush("sea/water.png", 260, 210, 150, false);
            if (wb != null) { wb.Opacity = mine ? 0.55 : 0.60; water.Fill = wb; }
            else water.Fill = Solid(Color.FromRgb(9, 24, 30));

            ImageBrush hb = TileBrush("sea/water_hi.png", 260, 160, 240, true);
            if (hb != null) hi.Fill = hb;

            ImageBrush fa = TileBrush("sea/fog.png", 820, 200, 0, false);
            if (fa != null) fogA.Fill = fa;
            ImageBrush fb = TileBrush("sea/fog.png", 1020, 0, 170, true);
            if (fb != null) fogB.Fill = fb;

            // 远（上）亮、中透、下压暗：一块斜看下去的平面
            LinearGradientBrush dp = new LinearGradientBrush();
            dp.StartPoint = new System.Windows.Point(0, 0);
            dp.EndPoint = new System.Windows.Point(0, 1);
            dp.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0x9E, 0xD6, 0xD0), 0.0));
            dp.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x00, 0x00, 0x00), 0.30));
            dp.GradientStops.Add(new GradientStop(Color.FromArgb(0x18, 0x00, 0x00, 0x00), 0.62));
            dp.GradientStops.Add(new GradientStop(Color.FromArgb(0x5E, 0x01, 0x05, 0x07), 1.0));
            depth.Fill = dp;

            // 边框：上左受光、下右入暗，像一块浮在水里的钢板边缘
            LinearGradientBrush bp = new LinearGradientBrush();
            bp.StartPoint = new System.Windows.Point(0, 0);
            bp.EndPoint = new System.Windows.Point(1, 1);
            bp.GradientStops.Add(new GradientStop(mine ? Color.FromArgb(0x88, 0x74, 0xC6, 0xC8) : Color.FromArgb(0x88, 0xC0, 0x84, 0x66), 0));
            bp.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0x2A, 0x44, 0x4E), 0.45));
            bp.GradientStops.Add(new GradientStop(Color.FromArgb(0x77, 0x03, 0x09, 0x0C), 1));
            bevel.Stroke = bp;
            bevel.StrokeThickness = 1.2;
            bevel.Margin = new Thickness(0.6);

            sea.Effect = new DropShadowEffect
            {
                Color = Colors.Black, BlurRadius = 30, ShadowDepth = 9, Direction = 270, Opacity = 0.55
            };
        }

        static SolidColorBrush Solid(Color c) { return new SolidColorBrush(c); }

        // 平铺 + 极慢平移的贴图刷。平移量正好等于一格贴图，循环处不会跳。
        static ImageBrush TileBrush(string rel, double tile, double secX, double secY, bool reverse)
        {
            BitmapImage bmp = Art.Load(rel);
            if (bmp == null) return null;
            ImageBrush br = new ImageBrush(bmp)
            {
                TileMode = TileMode.Tile,
                Stretch = Stretch.Fill,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new System.Windows.Rect(0, 0, tile, tile)
            };
            TranslateTransform drift = new TranslateTransform();
            br.Transform = drift;
            if (secX > 0)
            {
                DoubleAnimation ax = new DoubleAnimation(reverse ? tile : 0, reverse ? 0 : tile,
                    TimeSpan.FromSeconds(secX)) { RepeatBehavior = RepeatBehavior.Forever };
                drift.BeginAnimation(TranslateTransform.XProperty, ax);
            }
            if (secY > 0)
            {
                DoubleAnimation ay = new DoubleAnimation(reverse ? tile : 0, reverse ? 0 : tile,
                    TimeSpan.FromSeconds(secY)) { RepeatBehavior = RepeatBehavior.Forever };
                drift.BeginAnimation(TranslateTransform.YProperty, ay);
            }
            return br;
        }

        // 舰体：投影 + 舷侧暗面 + 受光边 + 舰首 + 甲板接缝 + 破洞。
        // 敌方的舰只在沉没或战后揭示后才画，未沉的一律不画 —— 绝不提前泄露布阵。
        void PaintFleets()
        {
            DrawFleet(_player, _pCells, PlayerHull, true);
            DrawFleet(_enemy, _eCells, EnemyHull, false);
        }

        void DrawFleet(Board board, Button[,] cells, Canvas layer, bool mine)
        {
            if (layer == null) return;
            layer.Children.Clear();
            if (board == null || cells == null) return;

            int n = cells.GetLength(0);
            for (int si = 0; si < board.Ships.Count; si++)
            {
                ShipInfo s = board.Ships[si];
                if (!mine && !s.Sunk && !_revealEnemy) continue;

                double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
                bool any = false;
                for (int i = 0; i < s.Cells.Count; i++)
                {
                    int cx = s.Cells[i].X, cy = s.Cells[i].Y;
                    if (cx < 0 || cy < 0 || cx >= n || cy >= n) continue;
                    double bl, bt, bw, bh;
                    if (!CellBoxIn(cells[cx, cy], layer, out bl, out bt, out bw, out bh)) continue;
                    any = true;
                    if (bl < l) l = bl;
                    if (bt < t) t = bt;
                    if (bl + bw > r) r = bl + bw;
                    if (bt + bh > b) b = bt + bh;
                }
                if (!any) continue;

                bool horiz = (r - l) >= (b - t);
                double pad = 1.5;
                double x0 = l + pad, y0 = t + pad, w0 = r - l - pad * 2, h0 = b - t - pad * 2;
                if (w0 < 6 || h0 < 6) continue;

                // 舰首一律朝敌：我方朝上/左，敌方朝下/右
                bool bowStart = mine;
                PointCollection hull = HullOutline(x0, y0, w0, h0, horiz, bowStart);

                Color deckHi = mine ? Color.FromRgb(150, 196, 202) : Color.FromRgb(198, 154, 118);
                Color deckLo = mine ? Color.FromRgb(26, 48, 55) : Color.FromRgb(48, 28, 20);
                Color rim = mine ? Color.FromArgb(0xE6, 0xB6, 0xEC, 0xE4) : Color.FromArgb(0xE6, 0xE8, 0xBA, 0x8C);
                Color edge = Color.FromArgb(0xFF, 0x08, 0x14, 0x18);

                // 投影：水下暗面，整条船浮起来
                Polygon sh = new Polygon { Points = ShiftPts(hull, 2.6, 7.0), Fill = Solid(Color.FromArgb(0x70, 0, 0, 0)) };
                sh.Effect = new BlurEffect { Radius = 9 };
                layer.Children.Add(sh);

                // 船体：先一圈深色舷边，再铺甲板，形成"侧面厚度"
                Polygon side = new Polygon { Points = hull, Fill = Solid(edge) };
                layer.Children.Add(side);

                double icx = x0 + w0 / 2, icy = y0 + h0 / 2;
                PointCollection deckPts = ScalePts(hull, icx, icy, 0.90);
                LinearGradientBrush deckBr = new LinearGradientBrush(deckHi, deckLo, horiz ? 90 : 0);
                Polygon deck = new Polygon
                {
                    Points = deckPts,
                    Fill = deckBr,
                    Stroke = Solid(rim),
                    StrokeThickness = 1.1
                };
                layer.Children.Add(deck);

                // 甲板再压一层更暗的芯板，避免整块死板
                Polygon core = new Polygon
                {
                    Points = ScalePts(hull, icx, icy, 0.70),
                    Fill = Solid(Color.FromArgb(0x46, 0, 0, 0))
                };
                layer.Children.Add(core);

                double len = horiz ? w0 : h0;
                double wid = horiz ? h0 : w0;
                double ux = horiz ? 1 : 0, uy = horiz ? 0 : 1;   // 沿舰轴的单位向量
                double dir = bowStart ? 1 : -1;                  // 从舰首往舰尾

                // 甲板中线 + 舷侧栏杆：几根线就能把"船"读出来
                System.Windows.Shapes.Line keel = new System.Windows.Shapes.Line
                {
                    X1 = icx + ux * dir * len * 0.30, Y1 = icy + uy * dir * len * 0.30,
                    X2 = icx - ux * dir * len * 0.36, Y2 = icy - uy * dir * len * 0.36,
                    Stroke = Solid(Color.FromArgb(0x40, rim.R, rim.G, rim.B)), StrokeThickness = 1
                };
                layer.Children.Add(keel);

                Path railing = new Path
                {
                    Data = new PathGeometry { Figures = { new PathFigure { StartPoint = deckPts[0], IsClosed = false, Segments = { new PolyLineSegment(deckPts, true) } } } },
                    Stroke = Solid(Color.FromArgb(0x5A, rim.R, rim.G, rim.B)), StrokeThickness = 0.8,
                    StrokeDashArray = new DoubleCollection { 3, 2.4 }
                };
                layer.Children.Add(railing);

                // 炮塔：长舰两座、短舰一座，一眼看出舰种
                int turrets = s.Cells.Count >= 4 ? 2 : 1;
                double tr = Math.Max(3.2, Math.Min(wid * 0.30, 13));
                for (int ti = 0; ti < turrets; ti++)
                {
                    double tpos = turrets == 1 ? 0.30 : (ti == 0 ? 0.22 : 0.58);
                    System.Windows.Point tp = AxisPt(x0, y0, w0, h0, horiz, bowStart, tpos, 0);
                    Ellipse tur = new Ellipse
                    {
                        Width = tr * 2, Height = tr * 2,
                        Fill = Solid(Color.FromArgb(0xFF, 0x3C, 0x4E, 0x52)),
                        Stroke = Solid(rim), StrokeThickness = 1
                    };
                    Canvas.SetLeft(tur, tp.X - tr);
                    Canvas.SetTop(tur, tp.Y - tr);
                    layer.Children.Add(tur);
                    // 炮管朝舰首
                    System.Windows.Shapes.Line barrel = new System.Windows.Shapes.Line
                    {
                        X1 = tp.X, Y1 = tp.Y,
                        X2 = tp.X + ux * dir * tr * 1.7, Y2 = tp.Y + uy * dir * tr * 1.7,
                        Stroke = Solid(Color.FromArgb(0xDD, 0x22, 0x2C, 0x30)), StrokeThickness = Math.Max(1.4, tr * 0.30)
                    };
                    layer.Children.Add(barrel);
                }

                // 舰桥：靠舰尾的一块方舱，带一条受光边
                if (s.Cells.Count >= 3)
                {
                    System.Windows.Point bp = AxisPt(x0, y0, w0, h0, horiz, bowStart, 0.78, 0);
                    double bw = horiz ? len * 0.16 : wid * 0.52;
                    double bh = horiz ? wid * 0.52 : len * 0.16;
                    Rectangle bridge = new Rectangle
                    {
                        Width = bw, Height = bh, RadiusX = 2, RadiusY = 2,
                        Fill = Solid(Color.FromArgb(0xE6, deckLo.R, deckLo.G, deckLo.B)),
                        Stroke = Solid(Color.FromArgb(0x80, rim.R, rim.G, rim.B)), StrokeThickness = 0.9
                    };
                    Canvas.SetLeft(bridge, bp.X - bw / 2);
                    Canvas.SetTop(bridge, bp.Y - bh / 2);
                    layer.Children.Add(bridge);
                }

                // 舰首浪：两条朝前的碎浪，船"在动"
                System.Windows.Point nose = AxisPt(x0, y0, w0, h0, horiz, bowStart, -0.06, 0);
                for (int wi = 0; wi < 2; wi++)
                {
                    System.Windows.Shapes.Line wake = new System.Windows.Shapes.Line
                    {
                        X1 = nose.X, Y1 = nose.Y,
                        X2 = nose.X + ux * dir * len * 0.10 + (horiz ? 0 : (wi == 0 ? -1 : 1) * wid * 0.26),
                        Y2 = nose.Y + uy * dir * len * 0.10 + (horiz ? (wi == 0 ? -1 : 1) * wid * 0.26 : 0),
                        Stroke = Solid(Color.FromArgb(0x66, 0xCF, 0xF0, 0xF2)), StrokeThickness = 1.1
                    };
                    layer.Children.Add(wake);
                }

                // 命中：船体上的破洞 + 洞上的红字（朝向信息不丢）
                for (int i = 0; i < s.Cells.Count; i++)
                {
                    int cx = s.Cells[i].X, cy = s.Cells[i].Y;
                    if (cx < 0 || cy < 0 || cx >= n || cy >= n) continue;
                    if (!board.Hit[cy, cx]) continue;
                    double bl, bt, bw, bh;
                    if (!CellBoxIn(cells[cx, cy], layer, out bl, out bt, out bw, out bh)) continue;

                    Ellipse hole = new Ellipse
                    {
                        Width = bw * 0.52, Height = bh * 0.52,
                        Fill = Solid(Color.FromArgb(0xF0, 0x0C, 0x07, 0x06)),
                        Stroke = Solid(Color.FromArgb(0xB0, 0x8E, 0x2C, 0x1C)),
                        StrokeThickness = 1
                    };
                    Canvas.SetLeft(hole, bl + bw * 0.24);
                    Canvas.SetTop(hole, bt + bh * 0.24);
                    layer.Children.Add(hole);

                    TextBlock mark = new TextBlock
                    {
                        Text = mine ? "X" : HitGlyph(cx, cy),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = Math.Max(13, bh * 0.34),
                        Foreground = Solid(Color.FromArgb(0xFF, 0xF2, 0xA8, 0xA0))
                    };
                    mark.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                    Canvas.SetLeft(mark, bl + (bw - mark.DesiredSize.Width) / 2);
                    Canvas.SetTop(mark, bt + (bh - mark.DesiredSize.Height) / 2);
                    layer.Children.Add(mark);
                }

                if (s.Sunk)
                {
                    Polygon burnt = new Polygon
                    {
                        Points = hull,
                        Fill = Solid(Color.FromArgb(0xB4, 0x07, 0x0D, 0x10)),
                        Stroke = Solid(Color.FromArgb(0xD0, 0x8E, 0x36, 0x22)), StrokeThickness = 1.4
                    };
                    layer.Children.Add(burnt);
                }
            }
        }

        // 船体轮廓：尖首、胖中段、收尾。t 是从舰首到舰尾的推进量，k 是该处半宽系数
        PointCollection HullOutline(double x, double y, double w, double h, bool horiz, bool bowStart)
        {
            double[] t = { 0.00, 0.08, 0.22, 0.38, 0.56, 0.74, 0.88, 1.00 };
            double[] k = { 0.03, 0.30, 0.60, 0.84, 1.00, 0.96, 0.82, 0.64 };
            PointCollection p = new PointCollection();
            for (int i = 0; i < t.Length; i++) p.Add(AxisPt(x, y, w, h, horiz, bowStart, t[i], -k[i]));
            for (int i = t.Length - 1; i >= 0; i--) p.Add(AxisPt(x, y, w, h, horiz, bowStart, t[i], k[i]));
            return p;
        }

        // 船体坐标：t=0 在舰首，t=1 在舰尾；half 是横向的半宽系数（-1..1）
        System.Windows.Point AxisPt(double x, double y, double w, double h, bool horiz, bool bowStart, double t, double half)
        {
            double cx = x + w / 2, cy = y + h / 2;
            if (horiz)
            {
                double ax = bowStart ? x + t * w : x + w - t * w;
                return new System.Windows.Point(ax, cy + half * h / 2);
            }
            double ay2 = bowStart ? y + t * h : y + h - t * h;
            return new System.Windows.Point(cx + half * w / 2, ay2);
        }

        PointCollection ShiftPts(PointCollection src, double dx, double dy)
        {
            PointCollection p = new PointCollection();
            for (int i = 0; i < src.Count; i++) p.Add(new System.Windows.Point(src[i].X + dx, src[i].Y + dy));
            return p;
        }

        PointCollection ScalePts(PointCollection src, double cx, double cy, double s)
        {
            PointCollection p = new PointCollection();
            for (int i = 0; i < src.Count; i++)
                p.Add(new System.Windows.Point(cx + (src[i].X - cx) * s, cy + (src[i].Y - cy) * s));
            return p;
        }

        System.Windows.Shapes.Line DeckSeam(double x, double y, double dx, double dy, Color c)
        {
            return new System.Windows.Shapes.Line
            {
                X1 = x, Y1 = y, X2 = x + dx, Y2 = y + dy,
                Stroke = Solid(Color.FromArgb(0x50, c.R, c.G, c.B)), StrokeThickness = 0.9
            };
        }

        // 格子在某层坐标系里的盒子（Viewbox 会缩放，必须问 WPF 要真实变换）
        // 棋盘格与覆盖层是兄弟节点，不能互相 TransformToAncestor，统一先到 BattleLayer 再减掉覆盖层偏移
        bool CellBoxIn(Button b, FrameworkElement layer, out double left, out double top, out double w, out double h)
        {
            left = top = w = h = 0;
            if (b == null || layer == null || BattleLayer == null) return false;
            try
            {
                GeneralTransform gt = b.TransformToAncestor(BattleLayer);
                System.Windows.Point a0 = gt.Transform(new System.Windows.Point(0, 0));
                System.Windows.Point a1 = gt.Transform(new System.Windows.Point(b.ActualWidth, b.ActualHeight));
                // 再反变换回覆盖层自己的坐标系（Viewbox 缩放时两端尺度不同，不能只减偏移）
                GeneralTransform inv = layer.TransformToAncestor(BattleLayer).Inverse;
                System.Windows.Point p0 = inv.Transform(a0);
                System.Windows.Point p1 = inv.Transform(a1);
                left = Math.Min(p0.X, p1.X);
                top = Math.Min(p0.Y, p1.Y);
                w = Math.Abs(p1.X - p0.X);
                h = Math.Abs(p1.Y - p0.Y);
            }
            catch { return false; }
            return w > 1 && h > 1;
        }

        bool CellCenter(Button b, FrameworkElement host, out double cx, out double cy)
        {
            cx = cy = 0;
            double l, t, w, h;
            if (!CellBoxIn(b, host, out l, out t, out w, out h)) return false;
            cx = l + w / 2;
            cy = t + h / 2;
            return true;
        }

        bool ShipCenter(ShipInfo s, Button[,] cells, FrameworkElement host, out double cx, out double cy)
        {
            cx = cy = 0;
            int n = cells.GetLength(0), got = 0;
            double ax = 0, ay = 0;
            for (int i = 0; i < s.Cells.Count; i++)
            {
                int x = s.Cells[i].X, y = s.Cells[i].Y;
                if (x < 0 || y < 0 || x >= n || y >= n) continue;
                double px, py;
                if (!CellCenter(cells[x, y], host, out px, out py)) continue;
                ax += px; ay += py; got++;
            }
            if (got == 0) return false;
            cx = ax / got; cy = ay / got;
            return true;
        }

        // ===== 抛物线虚线：所有在役舰船吊射目标格 =====
        // 悬停敌方格子 → 我方每一艘未沉的舰都拉一条抛物线虚线到该格；开炮时炮弹沿同一条弧按舰位错开 45ms 飞出去。
        // 敌方开炮只从敌方海域靠我方的边缘画一条红色弧 —— 从敌舰身上画会直接泄露它的布阵。
        void ClearAim()
        {
            if (AimLayer != null) AimLayer.Children.Clear();
        }

        void DrawAim(int tx, int ty)
        {
            if (AimLayer == null) return;
            AimLayer.Children.Clear();
            if (_phase != Phase.Battle || _over || _pCells == null || _eCells == null || _player == null) return;
            int n = _eCells.GetLength(0);
            if (tx < 0 || ty < 0 || tx >= n || ty >= n) return;

            double cxT, cyT, tw, th;
            if (!CellBoxIn(_eCells[tx, ty], AimLayer, out _, out _, out tw, out th)) return;
            if (!CellCenter(_eCells[tx, ty], AimLayer, out cxT, out cyT)) return;

            Ellipse ring = new Ellipse
            {
                Width = tw * 0.92, Height = th * 0.92,
                Stroke = Solid(Color.FromArgb(0xF2, 0xEC, 0xC8, 0x82)), StrokeThickness = 1.9,
                StrokeDashArray = new DoubleCollection { 3.4, 2.2 }
            };
            Canvas.SetLeft(ring, cxT - tw * 0.46);
            Canvas.SetTop(ring, cyT - th * 0.46);
            AimLayer.Children.Add(ring);

            for (int i = 0; i < _player.Ships.Count; i++)
            {
                ShipInfo s = _player.Ships[i];
                if (s.Sunk) continue;
                double sx, sy;
                if (!ShipCenter(s, _pCells, AimLayer, out sx, out sy)) continue;
                AimLayer.Children.Add(AimRay(sx, sy, cxT, cyT, Color.FromArgb(0xF2, 0xEC, 0xC8, 0x82), 3.4, false, 0));
            }
        }

        // 一发齐射：每艘在役舰一条虚线 + 箭头，按舰序延迟
        void SalvoFx(int tx, int ty, int delay)
        {
            if (FxLayer == null || _pCells == null || _eCells == null || _player == null) return;
            double cxT, cyT;
            if (!CellCenter(_eCells[tx, ty], FxLayer, out cxT, out cyT)) return;

            Canvas group = new Canvas { IsHitTestVisible = false };
            int k = 0;
            for (int i = 0; i < _player.Ships.Count; i++)
            {
                ShipInfo s = _player.Ships[i];
                if (s.Sunk) continue;
                double sx, sy;
                if (!ShipCenter(s, _pCells, FxLayer, out sx, out sy)) continue;
                group.Children.Add(AimRay(sx, sy, cxT, cyT, Color.FromArgb(0xFF, 0xF7, 0xF3, 0xB4), 4.8, true, delay + k * 45));
                k++;
                if (k >= 9) break;
            }
            if (group.Children.Count == 0) return;
            group.IsHitTestVisible = false;
            FxLayer.Children.Add(group);
            TrimFx();
            DispatcherTimer tm = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay + 1500) };
            tm.Tick += delegate { tm.Stop(); if (FxLayer != null) FxLayer.Children.Remove(group); };
            tm.Start();
        }

        // 截图核对用：把最近一次齐射的每条弧定格在炮弹飞到 u 的那一帧（动画起播前截图是空的）
        internal int FreezeArcs(int tx, int ty, double u, bool landing = false)
        {
            if (FxLayer == null || FxLayer.Children.Count == 0) return 0;
            if (landing) u = 0.985;
            Canvas group = FxLayer.Children[FxLayer.Children.Count - 1] as Canvas;
            if (group == null) return 0;
            double cxT, cyT;
            if (!CellCenter(_eCells[tx, ty], FxLayer, out cxT, out cyT)) return 0;
            System.Windows.Point T = new System.Windows.Point(cxT, cyT);
            int n = 0;
            foreach (UIElement child in group.Children)
            {
                Canvas ray = child as Canvas;
                if (ray == null) continue;
                foreach (UIElement el in ray.Children)
                {
                    el.BeginAnimation(UIElement.OpacityProperty, null);
                    System.Windows.Shapes.Path arc = el as System.Windows.Shapes.Path;
                    if (arc != null)
                    {
                        arc.Opacity = arc.Effect != null ? 0.5 : 1;   // 光晕层保持半透明
                        arc.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, null);
                        continue;
                    }
                    System.Windows.Shapes.Ellipse ring = el as System.Windows.Shapes.Ellipse;
                    if (ring != null)
                    {
                        bool muzzleGlow = ring.Effect != null && ring.Width >= 30;
                        bool disc = ring.Fill is RadialGradientBrush;
                        // 飞行帧：只留炮口闪光；落地帧：炮口灭、落点环和落点闪光全亮（炮口环只有 22px，落地时早灭了）
                        bool landingRing = ring.Width >= 50;
                        ring.Opacity = muzzleGlow ? (landing ? 0 : 0.85) : (landing && (disc || landingRing) ? (disc ? 0.85 : 0.9) : 0);
                        ScaleTransform rs = ring.RenderTransform as ScaleTransform;
                        if (rs != null && ring.Opacity > 0)
                        {
                            rs.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                            rs.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                            rs.ScaleX = muzzleGlow ? 1.4 : 1.8; rs.ScaleY = rs.ScaleX;
                        }
                        continue;
                    }
                    Canvas box = el as Canvas;
                    if (box == null) continue;
                    if ((string)box.Tag == "arc") { box.Opacity = 1; continue; }
                    TranslateTransform st = box.RenderTransform as TranslateTransform;
                    if (st == null) continue;
                    string tag = (string)box.Tag;
                    double back = tag == "tail0" ? 0.05 : tag == "tail1" ? 0.10 : tag == "tail2" ? 0.16 : 0;
                    st.BeginAnimation(TranslateTransform.XProperty, null);
                    st.BeginAnimation(TranslateTransform.YProperty, null);
                    System.Windows.Point S = new System.Windows.Point(st.X, st.Y);   // 取消动画后回到基值 = 起点炮位
                    System.Windows.Point p = Bezier2(S, ArcControl(S.X, S.Y, T.X, T.Y), T, Math.Max(0, u - back));
                    st.X = p.X; st.Y = p.Y;
                    box.Opacity = landing ? 0 : 1;
                    if (tag == "shell") n++;
                }
            }
            return n;
        }

        void EnemySalvoFx(int tx, int ty, int delay)
        {
            if (FxLayer == null || _pCells == null || _eCells == null) return;
            double cxT, cyT;
            if (!CellCenter(_pCells[tx, ty], FxLayer, out cxT, out cyT)) return;
            double ex, ey, ew, eh;
            if (!CellBoxIn(_eCells[0, 0], FxLayer, out ex, out ey, out ew, out eh)) return;

            double sx = ex + ew + 6, sy = ey + eh * 0.5;
            Canvas group = new Canvas { IsHitTestVisible = false };
            group.Children.Add(AimRay(sx, sy, cxT, cyT, Color.FromArgb(0xFF, 0xF5, 0x6B, 0x4A), 4.8, true, delay, EnemyFlightMs));

            Ellipse ring = new Ellipse
            {
                Width = 34, Height = 34,
                Stroke = Solid(Color.FromArgb(0xDD, 0xD0, 0x5C, 0x44)), StrokeThickness = 1.6,
                StrokeDashArray = new DoubleCollection { 3, 2 }
            };
            Canvas.SetLeft(ring, cxT - 17);
            Canvas.SetTop(ring, cyT - 17);
            group.Children.Add(ring);

            FxLayer.Children.Add(group);
            TrimFx();
            DispatcherTimer tm = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay + 1150) };
            tm.Tick += delegate { tm.Stop(); if (FxLayer != null) FxLayer.Children.Remove(group); };
            tm.Start();
        }

        // ===== 抛物线弹道 =====
        // 二次贝塞尔 B(u)：起点 S、终点 T、控制点 C。u∈[0,1]
        static System.Windows.Point Bezier2(System.Windows.Point s, System.Windows.Point c, System.Windows.Point t, double u)
        {
            double v = 1 - u;
            return new System.Windows.Point(v * v * s.X + 2 * v * u * c.X + u * u * t.X,
                                            v * v * s.Y + 2 * v * u * c.Y + u * u * t.Y);
        }

        // 抛物线控制点：取中点，沿垂线往上顶。垂线取朝上的那一侧，不管两片海域谁在上，弧永远向上拱
        static System.Windows.Point ArcControl(double sx, double sy, double tx, double ty)
        {
            double dx = tx - sx, dy = ty - sy;
            double len = Math.Sqrt(dx * dx + dy * dy);
            double px = -dy / len, py = dx / len;
            if (py > 0) { px = -px; py = -py; }
            double bulge = Math.Max(34, len * 0.36);
            return new System.Windows.Point((sx + tx) / 2 + px * bulge, (sy + ty) / 2 + py * bulge);
        }

        // 一条弹道：从 (sx,sy) 吊射到 (tx,ty)，弧顶永远顶在连线上方。
        // fade=false：悬停瞄准 —— 静态虚线弧 + 箭头，虚线朝目标缓缓流动。
        // fade=true ：开火 —— 虚线弧亮起并流动，一枚发光炮弹沿弧飞 flight 毫秒，
        //             起点炮口闪光，落地炸一圈冲击环；弧线随后散掉。
        Canvas AimRay(double sx, double sy, double tx, double ty, Color color, double thickness, bool fade, int delay)
        {
            return AimRay(sx, sy, tx, ty, color, thickness, fade, delay, ShotFlightMs);
        }

        Canvas AimRay(double sx, double sy, double tx, double ty, Color color, double thickness, bool fade, int delay, int flight)
        {
            Canvas g = new Canvas { IsHitTestVisible = false };
            double dx = tx - sx, dy = ty - sy;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 2) return g;
            System.Windows.Point S = new System.Windows.Point(sx, sy);
            System.Windows.Point T = new System.Windows.Point(tx, ty);
            System.Windows.Point C = ArcControl(sx, sy, tx, ty);

            // 弧线在离目标格中心 14px 处收住，箭头 / 落点环补上这一段
            double uEnd = Math.Max(0.85, 1 - 14 / len);
            System.Windows.Point E = Bezier2(S, C, T, uEnd);

            PathGeometry geo = new PathGeometry();
            PathFigure fig = new PathFigure { StartPoint = S };
            fig.Segments.Add(new QuadraticBezierSegment(C, E, true));
            geo.Figures.Add(fig);

            const double dashA = 11, dashB = 7;   // 粗段大间隔：远看也是一段一段往外送
            // 底下垫一层加粗的模糊光晕，上面压亮线：只画一根细线压不住海面纹理
            System.Windows.Shapes.Path halo = new System.Windows.Shapes.Path
            {
                Data = geo,
                Stroke = Solid(color),
                StrokeThickness = thickness * 3.4,
                StrokeDashArray = new DoubleCollection { dashA, dashB },
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Effect = new BlurEffect { Radius = 10 },
                Opacity = 0.5,
                IsHitTestVisible = false
            };
            System.Windows.Shapes.Path arc = new System.Windows.Shapes.Path
            {
                Data = geo,
                Stroke = Solid(color),
                StrokeThickness = thickness,
                StrokeDashArray = new DoubleCollection { dashA, dashB },
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                IsHitTestVisible = false
            };
            Canvas holder = new Canvas { IsHitTestVisible = false, Tag = "arc" };
            holder.Children.Add(halo);
            holder.Children.Add(arc);
            g.Children.Add(holder);
            // 光晕和亮线的虚线一起朝目标流
            Action<DoubleAnimation> marchAll = delegate (DoubleAnimation a)
            {
                halo.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, a);
                arc.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, a.Clone());
            };

            // 炮口闪光：开火那一刻在起点炸一下（瞄准态不显示，留着不碍事）
            Ellipse muzzle = new Ellipse
            {
                Width = 34, Height = 34,
                Fill = Solid(Color.FromArgb(0xE6, color.R, color.G, color.B)),
                Effect = new BlurEffect { Radius = 10 },
                Opacity = 0,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(muzzle, sx - 17);
            Canvas.SetTop(muzzle, sy - 17);
            ScaleTransform mz = new ScaleTransform(0.4, 0.4);
            muzzle.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            muzzle.RenderTransform = mz;
            g.Children.Add(muzzle);

            if (!fade)
            {
                // 瞄准：虚线朝目标缓缓流动，箭头贴在弧末端沿切线指过去
                DoubleAnimation march = new DoubleAnimation(0, -(dashA + dashB) * 5, Ms(1000));
                march.RepeatBehavior = RepeatBehavior.Forever;
                marchAll(march);

                System.Windows.Point p0 = Bezier2(S, C, T, uEnd - 0.08);
                Polygon head = new Polygon();
                head.Points = new PointCollection();
                head.Points.Add(new System.Windows.Point(0, 0));
                head.Points.Add(new System.Windows.Point(-13, 5));
                head.Points.Add(new System.Windows.Point(-13, -5));
                head.Fill = Solid(color);
                head.IsHitTestVisible = false;
                head.RenderTransform = new RotateTransform(Math.Atan2(E.Y - p0.Y, E.X - p0.X) * 180 / Math.PI);
                Canvas.SetLeft(head, E.X);
                Canvas.SetTop(head, E.Y);
                g.Children.Add(head);
                return g;
            }

            // ---- 开火 ----
            // 弧线：亮起 → 炮弹落地后散掉；虚线一路朝目标流
            holder.Opacity = 0;
            DoubleAnimationUsingKeyFrames ao = new DoubleAnimationUsingKeyFrames();
            ao.BeginTime = Ms(delay);
            ao.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            ao.KeyFrames.Add(new EasingDoubleKeyFrame(1, Ms(90), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            ao.KeyFrames.Add(new LinearDoubleKeyFrame(1, Ms(flight)));
            ao.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(flight + 340), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            holder.BeginAnimation(UIElement.OpacityProperty, ao);
            DoubleAnimation marchFire = new DoubleAnimation(0, -(dashA + dashB) * 5, Ms(240));
            marchFire.BeginTime = Ms(delay);
            marchFire.RepeatBehavior = new RepeatBehavior(flight / 240.0 + 1.3);
            marchAll(marchFire);

            // 炮口闪光：一顶就灭；外加一圈炮口环往外推开
            DoubleAnimationUsingKeyFrames mo = new DoubleAnimationUsingKeyFrames();
            mo.BeginTime = Ms(delay);
            mo.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            mo.KeyFrames.Add(new EasingDoubleKeyFrame(1, Ms(40), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            mo.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(230), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            muzzle.BeginAnimation(UIElement.OpacityProperty, mo);
            DoubleAnimationUsingKeyFrames ms = new DoubleAnimationUsingKeyFrames();
            ms.BeginTime = Ms(delay);
            ms.KeyFrames.Add(new LinearDoubleKeyFrame(0.4, Ms(0)));
            ms.KeyFrames.Add(new EasingDoubleKeyFrame(1.9, Ms(120), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            ms.KeyFrames.Add(new EasingDoubleKeyFrame(0.3, Ms(230), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            mz.BeginAnimation(ScaleTransform.ScaleXProperty, ms);
            mz.BeginAnimation(ScaleTransform.ScaleYProperty, ms.Clone());

            Ellipse mzRing = new Ellipse
            {
                Width = 22, Height = 22,
                Stroke = Solid(Color.FromArgb(0xF0, color.R, color.G, color.B)),
                StrokeThickness = 3,
                IsHitTestVisible = false,
                Opacity = 0
            };
            Canvas.SetLeft(mzRing, sx - 11);
            Canvas.SetTop(mzRing, sy - 11);
            ScaleTransform mr = new ScaleTransform(0.3, 0.3);
            mzRing.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            mzRing.RenderTransform = mr;
            g.Children.Add(mzRing);
            DoubleAnimationUsingKeyFrames mro = new DoubleAnimationUsingKeyFrames();
            mro.BeginTime = Ms(delay);
            mro.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, Ms(0)));
            mro.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(240), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            mzRing.BeginAnimation(UIElement.OpacityProperty, mro);
            DoubleAnimationUsingKeyFrames mrg = new DoubleAnimationUsingKeyFrames();
            mrg.BeginTime = Ms(delay);
            mrg.KeyFrames.Add(new LinearDoubleKeyFrame(0.3, Ms(0)));
            mrg.KeyFrames.Add(new EasingDoubleKeyFrame(2.4, Ms(240), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            mr.BeginAnimation(ScaleTransform.ScaleXProperty, mrg);
            mr.BeginAnimation(ScaleTransform.ScaleYProperty, mrg.Clone());

            // 炮弹：外圈光晕 + 内芯，沿贝塞尔采样点飞
            Ellipse glow = new Ellipse
            {
                Width = 26, Height = 26,
                Fill = Solid(Color.FromArgb(0xD8, color.R, color.G, color.B)),
                Effect = new BlurEffect { Radius = 7 },
                IsHitTestVisible = false
            };
            Ellipse core = new Ellipse { Width = 10, Height = 10, Fill = Br(255, 250, 232), IsHitTestVisible = false };
            Canvas shell = new Canvas { Width = 0, Height = 0, IsHitTestVisible = false, Tag = "shell" };
            Canvas.SetLeft(glow, -13); Canvas.SetTop(glow, -13);
            Canvas.SetLeft(core, -5); Canvas.SetTop(core, -5);
            shell.Children.Add(glow);
            shell.Children.Add(core);
            TranslateTransform st = new TranslateTransform(sx, sy);
            shell.RenderTransform = st;
            shell.Opacity = 0;
            g.Children.Add(shell);

            // 拖尾：三颗递减的光点跟在炮弹后面
            double[] tailBack = { 0.05, 0.10, 0.16 };
            double[] tailSize = { 15, 9, 5 };
            double[] tailAlpha = { 0.6, 0.35, 0.18 };
            for (int k = 0; k < tailBack.Length; k++)
            {
                Ellipse td = new Ellipse
                {
                    Width = tailSize[k], Height = tailSize[k],
                    Fill = Solid(color), Effect = new BlurEffect { Radius = 3 },
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(td, -tailSize[k] / 2);
                Canvas.SetTop(td, -tailSize[k] / 2);
                Canvas tc = new Canvas { Width = 0, Height = 0, IsHitTestVisible = false, Tag = "tail" + k };
                tc.Children.Add(td);
                TranslateTransform tt = new TranslateTransform(sx, sy);
                tc.RenderTransform = tt;
                tc.Opacity = 0;
                g.Children.Add(tc);
                DoubleAnimationUsingKeyFrames txa = new DoubleAnimationUsingKeyFrames();
                DoubleAnimationUsingKeyFrames tya = new DoubleAnimationUsingKeyFrames();
                txa.BeginTime = Ms(delay); tya.BeginTime = Ms(delay);
                for (int i = 0; i <= 16; i++)
                {
                    double u = (double)i / 16;
                    double ut = Math.Max(0, u - tailBack[k]);
                    System.Windows.Point p = Bezier2(S, C, T, ut);
                    KeyTime kt = KeyTime.FromTimeSpan(Ms(flight * Math.Pow(u, 1.15)));
                    txa.KeyFrames.Add(new LinearDoubleKeyFrame(p.X, kt));
                    tya.KeyFrames.Add(new LinearDoubleKeyFrame(p.Y, kt));
                }
                tt.BeginAnimation(TranslateTransform.XProperty, txa);
                tt.BeginAnimation(TranslateTransform.YProperty, tya);
                DoubleAnimationUsingKeyFrames to = new DoubleAnimationUsingKeyFrames();
                to.BeginTime = Ms(delay);
                to.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
                to.KeyFrames.Add(new LinearDoubleKeyFrame(tailAlpha[k], Ms(70)));
                to.KeyFrames.Add(new LinearDoubleKeyFrame(tailAlpha[k], Ms(flight - 30)));
                to.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(flight + 10)));
                tc.BeginAnimation(UIElement.OpacityProperty, to);
            }

            const int N = 16;
            DoubleAnimationUsingKeyFrames ax = new DoubleAnimationUsingKeyFrames();
            DoubleAnimationUsingKeyFrames ay = new DoubleAnimationUsingKeyFrames();
            ax.BeginTime = Ms(delay); ay.BeginTime = Ms(delay);
            for (int i = 0; i <= N; i++)
            {
                double u = (double)i / N;
                // 出膛快、弧顶略慢、下坠再快：时间按 u^1.15 走
                System.Windows.Point p = Bezier2(S, C, T, u);
                KeyTime kt = KeyTime.FromTimeSpan(Ms(flight * Math.Pow(u, 1.15)));
                ax.KeyFrames.Add(new LinearDoubleKeyFrame(p.X, kt));
                ay.KeyFrames.Add(new LinearDoubleKeyFrame(p.Y, kt));
            }
            st.BeginAnimation(TranslateTransform.XProperty, ax);
            st.BeginAnimation(TranslateTransform.YProperty, ay);

            DoubleAnimationUsingKeyFrames so = new DoubleAnimationUsingKeyFrames();
            so.BeginTime = Ms(delay);
            so.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            so.KeyFrames.Add(new LinearDoubleKeyFrame(1, Ms(30)));
            so.KeyFrames.Add(new LinearDoubleKeyFrame(1, Ms(flight - 20)));
            so.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(flight + 10)));
            shell.BeginAnimation(UIElement.OpacityProperty, so);

            // 落地：一坨闪光 + 两圈冲击环先后炸开，接上格子自己的闪 / 顶 / 震
            Ellipse flashDisc = new Ellipse
            {
                Width = 152, Height = 152,
                Fill = new RadialGradientBrush(
                    Color.FromArgb(0xF0, color.R, color.G, color.B), Color.FromArgb(0x00, color.R, color.G, color.B)),
                IsHitTestVisible = false,
                Opacity = 0
            };
            Canvas.SetLeft(flashDisc, tx - 76);
            Canvas.SetTop(flashDisc, ty - 76);
            g.Children.Add(flashDisc);
            DoubleAnimationUsingKeyFrames fo = new DoubleAnimationUsingKeyFrames();
            fo.BeginTime = Ms(delay + flight);
            fo.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
            fo.KeyFrames.Add(new EasingDoubleKeyFrame(1, Ms(45), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            fo.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(330), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            flashDisc.BeginAnimation(UIElement.OpacityProperty, fo);

            for (int k = 0; k < 2; k++)
            {
                double ringSize = k == 0 ? 118 : 182;
                int ringAt = delay + flight + k * 50;
                Ellipse burst = new Ellipse
                {
                    Width = ringSize, Height = ringSize,
                    Stroke = Solid(Color.FromArgb(0xF4, color.R, color.G, color.B)),
                    StrokeThickness = k == 0 ? 6.0 : 3.4,
                    IsHitTestVisible = false,
                    Opacity = 0
                };
                Canvas.SetLeft(burst, tx - ringSize / 2);
                Canvas.SetTop(burst, ty - ringSize / 2);
                ScaleTransform bs = new ScaleTransform(0.2, 0.2);
                burst.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
                burst.RenderTransform = bs;
                g.Children.Add(burst);

                DoubleAnimationUsingKeyFrames bo = new DoubleAnimationUsingKeyFrames();
                bo.BeginTime = Ms(ringAt);
                bo.KeyFrames.Add(new LinearDoubleKeyFrame(0, Ms(0)));
                bo.KeyFrames.Add(new EasingDoubleKeyFrame(1, Ms(30), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                bo.KeyFrames.Add(new EasingDoubleKeyFrame(0, Ms(300), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                burst.BeginAnimation(UIElement.OpacityProperty, bo);
                DoubleAnimationUsingKeyFrames bg = new DoubleAnimationUsingKeyFrames();
                bg.BeginTime = Ms(ringAt);
                bg.KeyFrames.Add(new LinearDoubleKeyFrame(0.2, Ms(0)));
                bg.KeyFrames.Add(new EasingDoubleKeyFrame(k == 0 ? 2.1 : 1.3, Ms(300), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                bs.BeginAnimation(ScaleTransform.ScaleXProperty, bg);
                bs.BeginAnimation(ScaleTransform.ScaleYProperty, bg.Clone());
            }

            return g;
        }

        // ===== 藏品弹窗 =====
        // 触发式藏品在生效那一刻弹一张卡；点海域标题旁的藏品图标也能弹（带完整说明）。
        void RelicToast(RelicType t, string text)
        {
            if (RelicToastHost == null) return;
            while (RelicToastHost.Children.Count >= 3) RelicToastHost.Children.RemoveAt(0);

            Border card = new Border
            {
                Width = 392,
                Margin = new Thickness(0, 0, 0, 10),
                Padding = new Thickness(12, 10, 14, 11),
                Background = new LinearGradientBrush(
                    Color.FromArgb(0xF7, 0x11, 0x21, 0x27), Color.FromArgb(0xF7, 0x07, 0x11, 0x15), 90),
                BorderBrush = Solid(Color.FromArgb(0xE0, 0x8A, 0x6A, 0x2E)),
                BorderThickness = new Thickness(3, 1, 1, 1),
                CornerRadius = new CornerRadius(2),
                Opacity = 0,
                RenderTransform = new TranslateTransform(28, 0),
                Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = 0.55, Color = Colors.Black }
            };
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Image icon = Art.Icon(ArtMap.Relic(t), 46);
            if (icon != null)
            {
                icon.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(icon, 0);
                grid.Children.Add(icon);
            }
            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock
            {
                Text = RelicPool.Name(t),
                FontSize = 15,
                Foreground = Solid(Color.FromArgb(0xFF, 0xE8, 0xCE, 0x96))
            });
            texts.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(Color.FromArgb(0xFF, 0xBF, 0xCE, 0xCE))
            });
            Grid.SetColumn(texts, 1);
            grid.Children.Add(texts);
            card.Child = grid;

            RelicToastHost.Children.Add(card);

            card.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            TranslateTransform tt = (TranslateTransform)card.RenderTransform;
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(28, 0,
                TimeSpan.FromMilliseconds(220)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });

            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(3000) };
            timer.Tick += delegate
            {
                timer.Stop();
                DoubleAnimation outA = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(360));
                outA.Completed += delegate { RelicToastHost.Children.Remove(card); };
                card.BeginAnimation(UIElement.OpacityProperty, outA);
            };
            timer.Start();
        }

        // 截图钩子专用：Arrange 之后棋盘才有真实尺寸，舰体和瞄准线必须在这之后画
        internal string SnapRelayout()
        {
            if (Environment.GetEnvironmentVariable("DSH_SEA_NODIM") == "1")
            {
                foreach (FrameworkElement e in new FrameworkElement[] { PlayerFogA, PlayerFogB, PlayerDepth, PlayerBevel, EnemyFogA, EnemyFogB, EnemyDepth, EnemyBevel })
                    if (e != null) e.Visibility = Visibility.Collapsed;
            }
            PaintFleets();
            return "fleet playerHull=" + (PlayerHull == null ? "null" : PlayerHull.Children.Count.ToString())
                + " enemyHull=" + (EnemyHull == null ? "null" : EnemyHull.Children.Count.ToString())
                + " playerSea=" + (PlayerSea == null ? "null" : PlayerSea.ActualWidth + "x" + PlayerSea.ActualHeight)
                + " cell=" + (_pCells == null ? "null" : _pCells[0, 0].ActualWidth.ToString())
                + " pgrid=" + (PlayerGrid == null ? "null" : PlayerGrid.ActualWidth.ToString())
                + " shell=" + (BoardShell == null ? "null" : BoardShell.ActualWidth + "x" + BoardShell.ActualHeight)
                + " hullSize=" + (PlayerHull == null ? "null" : PlayerHull.ActualWidth + "x" + PlayerHull.ActualHeight)
                + " first=" + FirstHullPos();
        }

        string FirstHullPos()
        {
            if (PlayerHull == null || PlayerHull.Children.Count == 0) return "none";
            FrameworkElement e = PlayerHull.Children[0] as FrameworkElement;
            if (e == null) return "?";
            return Canvas.GetLeft(e).ToString("0.0") + "," + Canvas.GetTop(e).ToString("0.0")
                + " " + e.Width.ToString("0.0") + "x" + e.Height.ToString("0.0");
        }

        // 只给截图钩子用：直接把界面推到指定状态，便于核对渲染
        internal void SnapStep(string step)
        {
            // 序章三页：无头模式下 PickRoute 会直接落到海图，这里手动回到序章页
            if (step == "prologue" || step == "prologue2" || step == "prologue3")
            {
                StartNewGame(); PickSquad(1); PickRoute(12);
                int page = step == "prologue" ? 0 : (step == "prologue2" ? 1 : 2);
                ShowPrologue(page);
                return;
            }
            // BOSS 迎战界面：把当前节点放到能直达守锚者的位置，让 ShowMap 自己走进 BOSS 分支
            if (step == "bossintro" || step == "scribeintro")
            {
                StartNewGame(); PickSquad(1); PickRoute(24);
                int wantLayer = step == "scribeintro" ? 11 : 23;
                if (step == "scribeintro") _run.Relics.Add(RelicType.CursedLog);
                for (int i = 0; i < _map.Count; i++)
                {
                    if (_map[i].Layer != wantLayer) continue;
                    _run.CurrentNode = _map[i].Id;
                    _run.Floor = _map[i].Layer;
                    break;
                }
                ShowMap();
                return;
            }
            if (step == "intel")
            {
                // 情报落盘：◆ 确认舰体 + · 扫过为空 + 整行底色，一屏看清三种记号
                StartNewGame(); PickSquad(0); PickRoute(12);
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                _run.Skills.Add(SkillType.Scout);
                _ctx.CursorX = 2; _ctx.CursorY = 2;
                UseSkill(_run.Skills.Count - 1);
                _run.Skills.Add(SkillType.Sonar);
                UseSkill(_run.Skills.Count - 1);
                Paint();
                return;
            }
            if (step == "trench")
            {
                // 归墟海沟终点：岑的立绘与绝活清单
                StartNewGame(); PickSquad(1); PickRoute(24);
                TakeCurse(RelicType.CursedAnchor);
                _trench = true; _trenchStage = 3;
                TrenchBattle();
                return;
            }
            if (step == "trenchrest")
            {
                // 不点按钮，直接走「继续下潜」那条路：验证 run.json 能不能把局面接回来
                ContinueRun();
                return;
            }
            if (step == "cenbattle")
            {
                // 同上，再多走一步：从存档直接进岑的迎战页
                ContinueRun();
                TrenchBattle();
                return;
            }
            if (step == "cenbattle2")
            {
                // 再走一步：跳过「迎战」按钮，直接进岑战的布阵页
                ContinueRun();
                TrenchBattle();
                BeginDeploy();
                return;
            }
            if (step == "trenchsupply")
            {
                // 岑之前那场硬仗打完之后的补给页
                ContinueRun();
                ShowTrenchSupply();
                return;
            }
            if (step == "shopmany" || step == "shopmanyend")
            {
                // 船多的行商：舰队塞到编制上限附近，验证卖出列表再长也不会把退出按钮挤走
                StartNewGame(); PickSquad(1); PickRoute(24);
                _run.Fleet.Clear();
                int[] many = new int[] { 2, 2, 3, 3, 4, 4, 2, 3 };
                for (int i = 0; i < many.Length; i++) _run.Fleet.Add(many[i]);
                _run.CapBonus = 40;
                _run.Skills.Add(SkillType.Scout);
                _run.Skills.Add(SkillType.Sonar);
                _run.Skills.Add(SkillType.Radar);
                _run.Gold = 480;
                BeginShop();
                // shopmanyend：把操作区滚到底，检查卖出/销毁两列的排布
                if (step == "shopmanyend")
                {
                    PanelActionScroll.UpdateLayout();
                    PanelActionScroll.ScrollToEnd();
                }
                return;
            }
            if (step == "trenchshop")
            {
                // 补给选完、进海沟里那间行商
                ContinueRun();
                ShowTrenchSupply();
                TrenchToShop();
                return;
            }
            if (step == "whisper")
            {
                StartNewGame(); PickSquad(1); PickRoute(12);
                BeginEvent(6);
                return;
            }
            if (step == "tutdeploy")
            {
                StartTutorial();
                return;
            }
            if (step == "tutbattle" || step == "tuthit")
            {
                StartTutorial();
                DeployClick(0, 0);   // 3 格舰：A1、B1、C1
                DeployClick(0, 3);   // 2 格舰：D1、E1
                TutorialBeginBattle();
                if (step == "tuthit")
                {
                    FireAt(2, 2);    // C3 未中
                    FireAt(0, 0);    // A1 命中
                }
                return;
            }
            if (step == "aim" || step == "toast")
            {
                // 瞄准线 / 藏品弹窗：先摆好战斗界面，再手动触发，截图才能定格
                StartNewGame(); PickSquad(1); PickRoute(12);
                _run.Relics.Add(RelicType.IronAnchor);
                _run.Relics.Add(RelicType.Telescope);
                _run.Relics.Add(RelicType.NavyFlag);
                _run.Relics.Add(RelicType.FastReload);
                _run.Relics.Add(RelicType.GoldCompass);
                _run.Skills.Add(SkillType.Radar);
                _run.Shells.Add(ShellPool.Make(ShellType.Cross));
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                FrameworkElement root0 = this.Content as FrameworkElement;
                if (root0 != null)
                {
                    double cw0 = Math.Max(320, Width - 16), ch0 = Math.Max(320, Height - 40);
                    root0.Measure(new Size(cw0, ch0));
                    root0.Arrange(new Rect(0, 0, cw0, ch0));
                    root0.UpdateLayout();
                    PaintFleets();
                    root0.UpdateLayout();
                }
                if (step == "aim") DrawAim(2, 2);
                else
                {
                    RelicToast(RelicType.GoldCompass, RelicPool.Desc(RelicType.GoldCompass));
                    RelicToast(RelicType.FastReload, RelicPool.Desc(RelicType.FastReload));
                    if (RelicToastHost != null)
                        foreach (FrameworkElement c in RelicToastHost.Children)
                        {
                            c.BeginAnimation(UIElement.OpacityProperty, null);
                            c.Opacity = 1;
                            TranslateTransform ttx = c.RenderTransform as TranslateTransform;
                            if (ttx != null) { ttx.BeginAnimation(TranslateTransform.XProperty, null); ttx.X = 0; }
                        }
                }
                return;
            }
            if (step == "squad") { StartNewGame(); return; }
            if (step == "squad2") { StartNewGame(); _squadPage = 1; ShowSquadCards(); return; }
            if (step == "route") { StartNewGame(); PickSquad(1); return; }
            if (step == "route12") { StartNewGame(); PickSquad(1); _routeSel = 12; ShowRouteCards(); return; }
            if (step == "route24") { StartNewGame(); PickSquad(1); _routeSel = 24; ShowRouteCards(); return; }
            if (step == "map") { StartNewGame(); PickSquad(1); PickRoute(12); return; }
            if (step == "map24") { StartNewGame(); PickSquad(1); PickRoute(24); return; }
            if (step == "mapmid")
            {
                // 模拟已推进 6 层：看已走航路高亮、当前位置、前方全图
                StartNewGame(); PickSquad(1); PickRoute(24);
                for (int k = 0; k < 6; k++)
                {
                    MapNode c = MapGen.Find(_map, _run.CurrentNode);
                    if (c == null || c.Next.Count == 0) break;
                    MapNode nx = MapGen.Find(_map, c.Next[0]);
                    if (nx == null) break;
                    _run.CurrentNode = nx.Id; _run.Floor = nx.Layer; nx.Visited = true;
                    _run.MapPath += (_run.MapPath.Length > 0 ? "," : "") + nx.Id;
                }
                ShowMap();
                return;
            }
            if (step == "battleicons")
            {
                StartNewGame(); PickSquad(1); PickRoute(12);
                _run.Relics.Add(RelicType.IronAnchor);
                _run.Relics.Add(RelicType.Telescope);
                _run.Relics.Add(RelicType.NavyFlag);
                _run.Relics.Add(RelicType.FastReload);
                _run.Relics.Add(RelicType.GoldCompass);
                _run.Skills.Add(SkillType.Radar);
                _run.Shells.Add(ShellPool.Make(ShellType.Cross));
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                return;
            }
            if (step == "battleelite")
            {
                // 精英场：敌方装备条 + 我方藏品条同屏
                StartNewGame(); PickSquad(2); PickRoute(12);
                _run.Floor = 6;
                _run.Relics.Add(RelicType.IronAnchor);
                _run.Relics.Add(RelicType.Telescope);
                _run.Relics.Add(RelicType.NavyFlag);
                _run.Relics.Add(RelicType.FastReload);
                _run.Relics.Add(RelicType.GoldCompass);
                _run.Relics.Add(RelicType.TwinCannon);
                _run.Skills.Add(SkillType.Radar);
                _run.Skills.Add(SkillType.Airstrike);
                _elite = true;
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                return;
            }
            if (step == "recruit")
            {
                // 战后招募的三选一：三艘候选舰同屏
                StartNewGame(); PickSquad(2); PickRoute(12);
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                FinishBattle(BattleOutcome.Cleared);
                ShowRecruitCandidates();
                return;
            }
            if (step == "bossay")
            {
                // BOSS 全屏红字：先开一场 24 层 BOSS 战，再让他说一句
                StartNewGame(); PickSquad(1); PickRoute(24);
                _run.Floor = 24;
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                BossSpeak(Narrative.Voice("hit"));
                return;
            }
            if (step == "ending")
            {
                StartNewGame(); PickSquad(1); PickRoute(24);
                _run.Floor = 24; _run.HP = 3;
                ShowEnding(EndingKind.Home);
                return;
            }
            if (step == "tiercurse") { ShowCodex(); ShowTier(RelicTier.Cursed); return; }
            if (step == "curserelics")
            {
                // 诅咒/净化五件同屏 + 精英场敌装备条：核对新图在真实 UI 尺寸下的辨识度
                StartNewGame(); PickSquad(1); PickRoute(12);
                _run.Relics.Clear();
                _run.Relics.Add(RelicType.CursedLog);
                _run.Relics.Add(RelicType.CursedAnchor);
                _run.Relics.Add(RelicType.CursedBell);
                _run.Relics.Add(RelicType.PureLog);
                _run.Relics.Add(RelicType.PureAnchor);
                _elite = true; BeginDeploy(); RandomPlaceRest(); BeginBattle();
                return;
            }
            if (step == "tier") { ShowCodex(); ShowTier(RelicTier.Common); return; }
            if (step == "tierrare") { ShowCodex(); ShowTier(RelicTier.Legendary); return; }
            if (step == "iron") { StartNewGame(); PickSquad(1); PickRoute(24); EnterBossFight(BossKind.Iron12, 12, 24); return; }
            if (step == "zero") { StartNewGame(); PickSquad(1); PickRoute(24); EnterBossFight(BossKind.Zero, 24, 24); return; }
            if (step == "shop")
            {
                StartNewGame(); PickSquad(2); PickRoute(12);
                _run.Gold = 900;
                _run.Skills.Add(SkillType.Scout);
                _run.Skills.Add(SkillType.Sonar);
                _run.Skills.Add(SkillType.DepthCharge);
                _run.Relics.Add(RelicType.IronAnchor);
                _run.Relics.Add(RelicType.Telescope);
                _run.Relics.Add(RelicType.NavyFlag);
                _run.Shells.Add(ShellPool.Make(ShellType.Cross));
                BeginShop();
                return;
            }
            if (step == "help") { ShowHelp(); return; }
            if (step == "profile") { ShowProfile(); return; }
            if (step == "menu") { ShowMenu(); return; }
            if (step == "codex") { ShowCodex(); return; }
            if (step == "settings") { ShowSettings(); return; }
            if (step == "continue") { ContinueRun(); return; }
            if (step == "rank") { ShowRank(); return; }
            if (step.StartsWith("event") && step.Length == 6 && step[5] >= '0' && step[5] <= '5')
            {
                // 逐个事件截图：背景必须是这一事件自己的那张
                StartNewGame(); PickSquad(1); PickRoute(12);
                BeginEvent(step[5] - '0');
                return;
            }
            if (step == "arcfire")
            {
                // 抛物线齐射定格：炮弹钉在弧线中段、弧线全亮，截图核对弹道形状
                StartNewGame(); PickSquad(1); PickRoute(12);
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                FrameworkElement rootA = this.Content as FrameworkElement;
                if (rootA != null)
                {
                    double cw = Math.Max(320, Width - 16), ch = Math.Max(320, Height - 40);
                    rootA.Measure(new Size(cw, ch));
                    rootA.Arrange(new Rect(0, 0, cw, ch));
                    rootA.UpdateLayout();
                }
                SalvoFx(2, 1, 0);
                FreezeArcs(2, 1, 0.58);
                return;
            }
            if (step == "arcimpact")
            {
                // 抛物线落地定格：炮弹到点，冲击环 / 落点闪光全亮
                StartNewGame(); PickSquad(1); PickRoute(12);
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                FrameworkElement rootB = this.Content as FrameworkElement;
                if (rootB != null)
                {
                    double cw = Math.Max(320, Width - 16), ch = Math.Max(320, Height - 40);
                    rootB.Measure(new Size(cw, ch));
                    rootB.Arrange(new Rect(0, 0, cw, ch));
                    rootB.UpdateLayout();
                }
                SalvoFx(2, 1, 0);
                FreezeArcs(2, 1, 0.985, true);
                return;
            }
            if (step == "feel")
            {
                // 手感核对：把击沉那一炮的所有反馈定格在"最亮的一帧"再截图
                // （动画有 BeginTime，正常渲染会截在动画开始前，所以这里手动定格）
                StartNewGame(); PickSquad(1); PickRoute(12);
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                // 截图流程是先 SnapStep 再 Arrange，这里得先把布局跑一遍，格子才有实际尺寸
                FrameworkElement root = this.Content as FrameworkElement;
                if (root != null)
                {
                    double cw = Math.Max(320, Width - 16), ch = Math.Max(320, Height - 40);
                    root.Measure(new Size(cw, ch));
                    root.Arrange(new Rect(0, 0, cw, ch));
                    root.UpdateLayout();
                }
                int size = _eCells.GetLength(0);
                int hx = -1, hy = -1;
                for (int y = 0; y < size && hx < 0; y++)
                    for (int x = 0; x < size && hx < 0; x++)
                        if (_enemy.Ship[y, x] && !_enemy.Hit[y, x]) { hx = x; hy = y; }
                if (hx < 0) { hx = 3; hy = 3; }
                _enemy.Attack(hx, hy);
                Paint();
                FxShot(_eCells[hx, hy], 2, false);
                Paint();
                // 定格：白闪 / 红压直接给不透明度，取消动画
                SinkFlash.BeginAnimation(OpacityProperty, null);
                SinkFlash.Opacity = 0.26;
                HurtVignette.BeginAnimation(OpacityProperty, null);
                HurtVignette.Opacity = 0.5;
                if (_shake != null) { _shake.BeginAnimation(TranslateTransform.XProperty, null); _shake.X = 5; }
                double l, t, w, h;
                if (CellBox(_eCells[hx, hy], out l, out t, out w, out h))
                {
                    int k0 = FxLayer.Children.Count;
                    SpawnRipple(l + w / 2, t + h / 2, Math.Max(w, h), 0);
                    SpawnLabel(l + w / 2, t + h / 2, "击沉", Color.FromRgb(222, 182, 106), 0);
                    SpawnDebris(l + w / 2, t + h / 2, Math.Max(w, h), 10, 0);
                    AimPulse(0);
                    // 把刚加进来的水花/飞字/碎片/红框定格在"看得见"的那一帧
                    for (int i = k0; i < FxLayer.Children.Count; i++)
                    {
                        UIElement el = FxLayer.Children[i];
                        el.BeginAnimation(UIElement.OpacityProperty, null);
                        el.Opacity = (el is TextBlock) ? 1.0 : 0.8;
                        FrameworkElement fe = el as FrameworkElement;
                        if (fe != null && fe.RenderTransform is ScaleTransform)
                        {
                            ScaleTransform ss = (ScaleTransform)fe.RenderTransform;
                            ss.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                            ss.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                            ss.ScaleX = 1.11; ss.ScaleY = 1.11;
                        }
                        if (fe != null && fe.RenderTransform is TranslateTransform)
                        {
                            TranslateTransform tt = (TranslateTransform)fe.RenderTransform;
                            tt.BeginAnimation(TranslateTransform.YProperty, null);
                            tt.Y = -12;
                        }
                    }
                    ScaleTransform st = _eCells[hx, hy].RenderTransform as ScaleTransform;
                    if (st != null) { st.BeginAnimation(ScaleTransform.ScaleXProperty, null); st.BeginAnimation(ScaleTransform.ScaleYProperty, null); st.ScaleX = 1.11; st.ScaleY = 1.11; }
                    Hint("手感定格：落点 " + Program.Col(hx) + (hy + 1) + "，格 " + w.ToString("0") + "px");
                }
                else Hint("手感定格：CellBox 取不到坐标");
                return;
            }
            if (step == "event" || step == "trade")
            {
                StartNewGame();
                PickSquad(1);
                PickRoute(12);
                _run.Gold = 320;
                if (step == "event") BeginEvent(); else BeginTrade();
                return;
            }
            if (step == "impacts" || step == "seawave")
            {
                // 落点层 / 海面层定格：同一发击沉，分别看"这一格"和"这片海"
                StartNewGame(); PickSquad(1); PickRoute(12);
                BeginDeploy(); RandomPlaceRest(); BeginBattle();
                FrameworkElement rootI = this.Content as FrameworkElement;
                if (rootI != null)
                {
                    double cw = Math.Max(320, Width - 16), ch = Math.Max(320, Height - 40);
                    rootI.Measure(new Size(cw, ch));
                    rootI.Arrange(new Rect(0, 0, cw, ch));
                    rootI.UpdateLayout();
                    PaintFleets();
                    rootI.UpdateLayout();
                }
                int sz = _eCells.GetLength(0);
                int ix = -1, iy = -1;
                for (int y = 0; y < sz && ix < 0; y++)
                    for (int x = 0; x < sz && ix < 0; x++)
                        if (_enemy.Ship[y, x] && !_enemy.Hit[y, x]) { ix = x; iy = y; }
                if (ix < 0) { ix = 3; iy = 3; }
                _enemy.Attack(ix, iy);
                Paint();
                Hint(FreezeImpact(ix, iy, 0, 2, step == "impacts" ? 0 : 1));
                return;
            }
            if (step == "arrows")
            {
                StartNewGame();
                PickSquad(1);
                PickRoute(12);
                BeginDeploy();
                RandomPlaceRest();
                BeginBattle();
                _enemy = new Board();
                _enemy.PlaceEnemyAt(new List<P>[]
                {
                    new List<P> { new P(0, 0), new P(1, 0), new P(2, 0) },
                    new List<P> { new P(5, 0), new P(5, 1), new P(5, 2) },
                    new List<P> { new P(2, 4), new P(3, 4) }
                });
                _ctx.Enemy = _enemy;
                FireAt(0, 0);   // 单格：X
                FireAt(1, 0);   // 同舰两格：↔
                FireAt(5, 0);
                FireAt(5, 1);   // 纵向两格：↕
                FireAt(2, 4);   // 2 格舰只中 1 格：X
                Paint();
                return;
            }            if (step == "skillused")
            {
                // 有一个技能、且本场已经用掉：按钮应显示「本场已用」并变灰
                StartNewGame();
                PickSquad(1);
                PickRoute(12);
                _run.Skills.Clear();
                _run.Skills.Add(SkillType.Radar);
                _run.Skills.Add(SkillType.Sonar);
                BeginDeploy();
                RandomPlaceRest();
                BeginBattle();
                UseSkill(0);
                return;
            }
            if (step == "prologue")
            {
                StartNewGame();
                PickSquad(1);
                PickRoute(12);
                return;
            }
            if (step == "boss")
            {
                StartNewGame();
                PickSquad(1);
                PickRoute(24);
                _run.Floor = 24;
                ShowMap();
                return;
            }
            if (step == "ending")
            {
                StartNewGame();
                PickSquad(1);
                PickRoute(12);
                _run.Floor = 12;
                _run.HP = 3;
                _run.Gold = 420;
                ShowEnding(true);
                return;
            }            if (step == "battle" || step == "result")
            {
                StartNewGame();
                PickSquad(1);
                PickRoute(12);
                BeginDeploy();
                RandomPlaceRest();
                BeginBattle();
                AutoBattleStep();
                AutoBattleStep();
                AutoBattleStep();
                if (step == "result")
                {
                    // 真把敌舰打完再结算，否则战报卡会显示“全歼 0/1 艘”这种自相矛盾的状态
                    for (int y = 0; y < Program.Size; y++)
                        for (int x = 0; x < Program.Size; x++)
                            if (_enemy.Ship[y, x] && !_enemy.Hit[y, x]) _enemy.Attack(x, y);
                    _shots = 3;
                    _run.HP = 3;
                    FinishBattle(BattleOutcome.Cleared);
                }
            }
        }

        // 只给截图钩子用：铺一个空盘（带行列标号），不进入任何阶段
        internal void SnapBoard(int size)
        {
            Program.Size = size;
            BuildBoard(size, true, true);
            Hint("截图核对：盘面 " + size + "×" + size + "，外圈为行列标号（左列行号、上行列号）。");
        }

        Button[,] BuildGrid(Grid g, int size, bool clickable, RoutedEventHandler handler)
        {
            g.Children.Clear();
            g.RowDefinitions.Clear();
            g.ColumnDefinitions.Clear();

            // 第 0 行放列号（A、B、C…），第 0 列放行号（1、2、3…），所以定义要 size+1 条
            // 格子一律按像素定死：Viewbox 会把棋盘无约束测量，星号列会按内容撑到 82px 而溢出棋盘，必须锁死
            double boardPx = g.Width > 0 ? g.Width : 520;
            double cellPx = (boardPx - 24) / size;
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            for (int i = 0; i < size; i++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(cellPx) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cellPx) });
            }

            // 列字母
            for (int x = 0; x < size; x++)
            {
                TextBlock t = new TextBlock
                {
                    Text = Program.Col(x),
                    Foreground = Br(178, 214, 222),
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetRow(t, 0);
                Grid.SetColumn(t, x + 1);
                g.Children.Add(t);
            }

            // 行号
            for (int y = 0; y < size; y++)
            {
                TextBlock t = new TextBlock
                {
                    Text = (y + 1).ToString(),
                    Foreground = Br(178, 214, 222),
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetRow(t, y + 1);
                Grid.SetColumn(t, 0);
                g.Children.Add(t);
            }

            Button[,] cells = new Button[size, size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Button b = new Button
                    {
                        Margin = new Thickness(0.6),
                        Padding = new Thickness(0),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = size <= 8 ? 22 : (size <= 10 ? 17 : 14),
                        Foreground = Br(200, 225, 230),
                        Tag = new P(x, y),
                        Focusable = false,
                        // 命中时"顶一下"用的缩放中心：不设原点会从左上角放大，像错位
                        RenderTransform = new ScaleTransform(1, 1),
                        RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                        // 格子不再是一块实色板，而是一层淡淡的水面蚀刻：只留一格细边
                        BorderThickness = new Thickness(0.7),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x8A, 0xC6, 0xCC))
                    };
                    SetBg(b, Color.FromArgb(0x0C, 0x00, 0x00, 0x00));
                    if (clickable)
                    {
                        b.Click += handler;
                        b.MouseEnter += CursorOnCell;
                    }
                    Grid.SetRow(b, y + 1);
                    Grid.SetColumn(b, x + 1);
                    g.Children.Add(b);
                    cells[x, y] = b;
                }
            }
            return cells;
        }

        void CursorOnCell(object sender, MouseEventArgs e)
        {
            if (_ctx == null) return;
            Button b = sender as Button;
            if (b == null || !(b.Tag is P)) return;
            P p = (P)b.Tag;
            _ctx.CursorX = p.X;
            _ctx.CursorY = p.Y;

            // 停在敌方格子上：每一艘在役舰都拉一条虚线 + 箭头到该格
            bool onEnemy = _eCells != null
                && p.X < _eCells.GetLength(0) && p.Y < _eCells.GetLength(1)
                && _eCells[p.X, p.Y] == b;
            if (onEnemy) DrawAim(p.X, p.Y);
        }

        void PlayerCell_Click(object sender, RoutedEventArgs e)
        {
            P p = (P)((Button)sender).Tag;
            if (_phase == Phase.Deploy) DeployClick(p.X, p.Y);
        }

        void EnemyCell_Click(object sender, RoutedEventArgs e)
        {
            P p = (P)((Button)sender).Tag;
            if (_phase == Phase.Battle) FireAt(p.X, p.Y);
            else if (_phase == Phase.Deploy) Hint("布阵时请在我方海域摆船。");
        }

        void Paint()
        {
            PaintPlayer();
            PaintEnemy();
            PaintFleets();
            RunFlashes();
        }

        // 我方海域：舰位 # / 被打中 X / 空位被打 o
        void PaintPlayer()
        {
            if (_pCells == null) return;
            int size = _pCells.GetLength(0);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Button b = _pCells[x, y];
                    b.Content = "";
                    b.Foreground = Br(200, 225, 230);
                    SetBg(b, Color.FromArgb(0x0C, 0x00, 0x00, 0x00));
                    if (_player == null) continue;

                    if (_player.Hit[y, x]) { b.Content = "X"; b.Foreground = Br(226, 90, 80); SetBg(b, Color.FromArgb(0x8C, 0x58, 0x18, 0x14)); }
                    else if (_player.Miss[y, x]) { b.Content = "o"; b.Foreground = Br(132, 148, 150); }
                    else if (_player.Ship[y, x])
                    {
                        // 舰位不再打 # —— 船体已经画在 PlayerHull 上了，格子里只留命中标记
                        b.Content = "";
                        SetBg(b, Color.FromArgb(0x00, 0x00, 0x00, 0x00));
                        b.Foreground = Br(110, 216, 197);
                    }
                }
            }
        }

        // 敌方海域：命中 X / 未中 o / 情报记号（◆ 确认舰体、· 已扫为空、整行底色）/ 结束时揭示舰位 ■
        void PaintEnemy()
        {
            if (_eCells == null) return;
            int size = _eCells.GetLength(0);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Button b = _eCells[x, y];
                    b.Content = "";
                    b.Foreground = Br(200, 225, 230);
                    b.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x8A, 0xC6, 0xCC));
                    b.BorderThickness = new Thickness(0.7);

                    // 整行情报的底色：这一行"还有船"= 暖色，"没船"= 压暗，瞄一眼就知道该往哪打
                    if (_ctx != null && _ctx.RowState != null && y < _ctx.RowState.Length)
                    {
                        if (_ctx.RowState[y] == 1) SetBg(b, Color.FromArgb(0x22, 0x8A, 0x62, 0x2A));
                        else if (_ctx.RowState[y] == 2) SetBg(b, Color.FromArgb(0x14, 0x0A, 0x1C, 0x24));
                        else SetBg(b, Color.FromArgb(0x0C, 0x00, 0x00, 0x00));
                    }
                    else SetBg(b, Color.FromArgb(0x0C, 0x00, 0x00, 0x00));
                    if (_enemy == null) continue;

                    if (_enemy.Hit[y, x]) { b.Content = HitGlyph(x, y); b.Foreground = Br(226, 90, 80); SetBg(b, Color.FromArgb(0x8C, 0x58, 0x18, 0x14)); }
                    else if (_enemy.Miss[y, x]) { b.Content = "o"; b.Foreground = Br(132, 148, 150); }
                    else if (IsBlocked(x, y))
                    {
                        b.Content = "▨";
                        b.Foreground = Br(158, 172, 184);
                        b.BorderThickness = new Thickness(1.4);
                        b.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x8A, 0x9A, 0xA6));
                        SetBg(b, Color.FromArgb(0x46, 0x0E, 0x18, 0x1E));
                    }
                    else if (_ctx != null && _ctx.Guide != null && _ctx.Guide.X == x && _ctx.Guide.Y == y)
                    {
                        b.Content = "*";
                        b.Foreground = Br(214, 178, 96);
                        SetBg(b, Color.FromArgb(0x3C, 0x44, 0x37, 0x18));
                    }
                    else if (_revealEnemy && _enemy.Ship[y, x])
                    {
                        b.Content = "■";
                        b.Foreground = Br(190, 140, 100);
                        SetBg(b, Color.FromArgb(0x30, 0x34, 0x26, 0x20));
                    }
                    else if (_ctx != null && _ctx.Mark != null && _ctx.Mark[y, x])
                    {
                        // 情报：这一格确定有船。金色 ◆ + 亮边，和普通格子一眼分开
                        b.Content = "◆";
                        b.Foreground = Br(255, 214, 128);
                        b.BorderBrush = new SolidColorBrush(Color.FromArgb(0xCC, 0xE8, 0xB4, 0x5A));
                        b.BorderThickness = new Thickness(1.4);
                        SetBg(b, Color.FromArgb(0x4A, 0x3C, 0x2C, 0x10));
                    }
                    else if (_ctx != null && _ctx.Seen != null && _ctx.Seen[y, x])
                    {
                        // 情报：扫过，这一格没有船。淡青 ·，避免重复扫同一片海
                        b.Content = "·";
                        b.Foreground = Br(120, 168, 176);
                    }
                }
            }
        }

        // 命中格的显示：只用「玩家此时已经能推断出来」的信息，不泄露还没打中的船体。
        //   1 格命中        → X        （朝向仍然未知）
        //   同舰 ≥2 格命中  → ↔ / ↕    （朝向已确定：这条线就是它的躺法）
        //   该舰已沉        → ■        （全格必已命中，没有额外信息）
        string HitGlyph(int x, int y)
        {
            ShipInfo s = ShipAt(_enemy, x, y);
            if (s == null) return "X";
            if (s.Sunk) return "■";

            int hits = 0, fx = -1, fy = -1;
            bool sameRow = true, sameCol = true;
            for (int i = 0; i < s.Cells.Count; i++)
            {
                int cx = s.Cells[i].X, cy = s.Cells[i].Y;
                if (!_enemy.Hit[cy, cx]) continue;
                hits++;
                if (fx < 0) { fx = cx; fy = cy; }
                else
                {
                    if (cy != fy) sameRow = false;
                    if (cx != fx) sameCol = false;
                }
            }
            if (hits >= 2 && sameRow) return "↔";
            if (hits >= 2 && sameCol) return "↕";
            return "X";
        }

        static ShipInfo ShipAt(Board b, int x, int y)
        {
            if (b == null) return null;
            for (int i = 0; i < b.Ships.Count; i++)
            {
                ShipInfo s = b.Ships[i];
                for (int j = 0; j < s.Cells.Count; j++)
                    if (s.Cells[j].X == x && s.Cells[j].Y == y) return s;
            }
            return null;
        }

        string Hearts()
        {
            string s = "";
            for (int i = 0; i < _run.MaxHP; i++) s += i < _run.HP ? "♥" : "♡";
            return s;
        }

        string RelicText()
        {
            if (_run.Relics.Count == 0) return "（无）";
            string s = "";
            for (int i = 0; i < _run.Relics.Count; i++)
            {
                if (i > 0) s += "、";
                s += RelicPool.Name(_run.Relics[i]);
            }
            return s;
        }

        string SkillText()
        {
            if (_run.Skills.Count == 0) return "（无）";
            string s = "";
            for (int i = 0; i < _run.Skills.Count; i++)
            {
                if (i > 0) s += "、";
                s += SkillPool.Name(_run.Skills[i]);
            }
            return s;
        }

        string ShellText()
        {
            if (_run.Shells.Count == 0) return "（无）";
            string s = "";
            for (int i = 0; i < _run.Shells.Count; i++)
            {
                if (i > 0) s += "、";
                s += _run.Shells[i].Name + "×" + _run.Shells[i].CurrentAmmo;
            }
            return s;
        }

        string EnemyText()
        {
            if (_enemy == null) return "敌方：尚未交战";
            int n = _enemy.Ship.GetLength(0);
            int total = 0, left = 0;
            for (int i = 0; i < _enemy.Ships.Count; i++) total += _enemy.Ships[i].Length;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (_enemy.Ship[y, x] && !_enemy.Hit[y, x]) left++;
            string s = "敌方 " + _enemy.ShipsAlive + "/" + _enemy.Ships.Count + " 艘存活 · 待击破 " + left + "/" + total + " 格";
            if (_phase == Phase.Battle && _ctx != null) s += " · 本场弹药 " + _shots + "/" + _ctx.Budget;
            return s;
        }

        string StatusLine()
        {
            string s = _tutMode
                ? "教学海域（6×6）"
                : ("第 " + _run.Floor + "/" + _run.TotalFloors + " 层（" +
                   (_run.TotalFloors > GameConfig.MiniBossFloor ? "远征航程" : "标准航程") + "）");
            s += "　　生命 " + Hearts() + " " + _run.HP + "/" + _run.MaxHP;
            s += "　　金币 " + _run.Gold;
            s += "　　编制 " + _run.FleetCells() + "/" + CapNow() + " 格";
            s += "\n";
            s += EnemyText();
            s += "\n";
            s += "藏品 " + _run.Relics.Count + "：" + RelicText();
            s += "　　技能 " + _run.Skills.Count + "：" + SkillText();
            s += "　　技能位 " + _run.Skills.Count + "/" + GameConfig.MaxSkills;
            s += "\n";
            s += "炮弹：" + ShellText();
            return s;
        }

        // ===== 主菜单 =====
        void ShowMenu()
        {
            _phase = Phase.Menu;
            // 回菜单永远回菜单曲：原来这里没有任何 BGM 绑定，从战斗或结局退出来，
            // 战斗曲/BOSS 曲会一直跟在菜单上，直到下一次进作战才被换掉。
            Bgm.Switch("bgm_menu");
            _ctx = null;
            _player = null;
            _enemy = null;
            _revealEnemy = false;
            _tutMode = false;
            _adjutantDone = false;          // 回首屏也清掉副官状态，避免残留
            _tutTargetX = -1; _tutTargetY = -1;
            Program.Size = GameConfig.BoardSize(1);
            BuildBoard(Program.Size, false, false);
            Paint();
            Status(Narrative.GameName + " —— " + Narrative.GameSub);
            Hint("用鼠标操作：点格子摆船/开火，右下角是当前可用的按钮。");
            ClearActions();
            ClearCards();
            // 封面上的标题/副标题/题记在 XAML 里，这里只填数据
            CoverTitle.Text = "落　锚";
            CoverSub.Text = Narrative.GameSub;
            CoverLine.Text = "落锚之夜，海把自己钉死了。你下去，把那些名字一一起上来。";
            Hint("");
            CoverBest.Text = "最佳成绩：" + _bestText;
            // 主菜单按钮放到封面上（决策与信息同区），不再散在右下角
            Btn("新 游 戏", StartNewGame, "选出航流派 → 选 12 层或 24 层航程，然后一层层下潜。", true, MenuButtons);
            if (_saveSnap != null)
            {
                string tip = _saveSummary.Length > 0 ? "从存档继续：" + _saveSummary : "从上次存档接着打。";
                Btn("继续航程", ContinueRun, tip, true, MenuButtons);
            }
            Btn("引航员档案", ShowProfile, "吃水养成、船籍册、局外成长：每一局都有带得走的东西。", true, MenuButtons);
            Btn(_tutDone ? "新手教程（已回顾）" : "新手教程", TutorialIntro,
                "6 步教学：布阵 → 打空/命中 → 击沉 → 技能 → 炮弹 → 收尾。点错格子不耗弹药。", true, MenuButtons);
            Btn("收藏品图鉴", ShowCodex, "看全部藏品的效果与品阶；鼠标停在条目上有详细说明。", true, MenuButtons);
            Btn("排行榜", ShowRank, "历史战绩，存在本机文件里，关掉程序也在。", true, MenuButtons);
            Btn("设 置", ShowSettings, "音效/音乐音量、静音，以及存档位置。", true, MenuButtons);
            Btn("操作说明", ShowHelp, "三行讲清怎么玩。", true, MenuButtons);
            if (Store.Ready)
            {
                // 存档是否可写，直接写在封面底部，不用点进设置才知道
                CoverBest.Text += "　｜　存档已就绪（本机文件）";
            }
        }

        void ShowHelp()
        {
            _phase = Phase.Help;
            ClearBody();
            Status("操作说明");
            ClearActions();
            Log("1) 布阵：点格子放船，[R] 旋转 / [U] 撤销 / [A] 自动摆剩余；放满全部舰船才能开战。");
            Log("2) 战斗：点敌方格子开火，每炮 1 发弹药。弹药打完仍未全歼＝☆撤退；我方全灭＝重伤返航（扣生命，航程继续），生命归零才是终局。");
            Log("3) 最重要的一招：命中之后，立刻打它上下左右的相邻格。船是连着躺的，追到下一格就能一路打沉。");
            Log("   命中后不追、重新乱点，等于把到手的战果扔掉。同舰命中 ≥2 格会显示朝向箭头 ↔ / ↕。");
            Log("4) 情报：侦察、声呐、雷达等会把结果直接标在敌盘上——◆ 这格有船，· 这格没船，整行变色＝该行还有舰体。");
            Log("5) 技能与炮弹：先把鼠标移到目标格，再点右下角按钮。技能是永久消耗品，用掉即消失、永不恢复；炮弹买下即永久持有，每场回满。");
            Log("6) 评级与得分：用弹 ≤70% ★★★，≤85% ★★；★★★ 收入最高且不掉血。评分看击沉格数、全歼场数与星数，全灭扣分——光赶路不打仗拿不到高分。");
            Log("7) 键盘：[1-9] 按顺序点当前屏幕按钮；[Enter] 开始 / 继续 / 接受；[Esc] 返回上一级（战斗中＝撤退，行商＝离开）。");
            Log("8) 守锚者：第 12 层是「第 12 号 · 封锁」，擅长整行齐射；航程终点是「零号 · 初锚」，会修复自己的弹孔。迎战前会列出它们的绝活与对策。");
            Log("9) 诅咒与隐藏 BOSS：事件「低语」里可以主动接过诅咒藏品，不接没有任何损失。");
            Log("   「倒写名籍」：第 12 层换成「记录员 · 倒写者」，他专撕你的情报，击败后名籍净化，开局标出所有敌舰所在行。");
            Log("   「归墟之锚」：通关后开启归墟海沟——三场连战，场间只能休整一项；她之前还有一场硬仗、一次补给、一间行商。尽头是「岑 · 起锚者」，会召唤新的锚生体。击败她，航程以「起锚」作结。");
            Btn("返回主菜单", ShowMenu, "回到主菜单。", true);
        }

        // ===== 新游戏 =====
        void StartNewGame()
        {
            _phase = Phase.Squad;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面
            Status("选择分队");
            Hint("分队决定初始金币、生命与藏品。");
            Log("===== 选择分队 =====");
            _squadPage = 0;
            ShowSquadCards();
        }

        static string SquadTitle(int i)
        {
            if (i == 0) return "1 指挥强化（100金 / 5血 / 侦察+信号弹）";
            if (i == 1) return "2 后勤补给（300金 / 5血 / 航海日志+海军旗）";
            if (i == 2) return "3 突击战术（100金 / 4血 / 快速装填）";
            if (i == 3) return "4 堡垒战术（100金 / 7血 / 雷达+舰长勋章）";
            if (i == 4) return "5 主力突破（50金 / 5血 / 雷达技能+海神三叉戟）";
            return "6 收藏家（150金 / 5血 / 随机3个普通藏品）";
        }

        static string SquadName(int i)
        {
            if (i == 0) return "指挥强化";
            if (i == 1) return "后勤补给";
            if (i == 2) return "突击战术";
            if (i == 3) return "堡垒战术";
            if (i == 4) return "主力突破";
            return "收藏家";
        }

        // 卡片右上角的三个字：一句话说清这个分队靠什么活
        static string SquadKind(int i)
        {
            if (i == 0) return "侦察型";
            if (i == 1) return "积蓄型";
            if (i == 2) return "突击型";
            if (i == 3) return "守备型";
            if (i == 4) return "主攻型";
            return "收类型";
        }

        // 名字底下那行：这个分队白给什么（数字不放这里，数字由 SquadPool 现算后进数值行）
        static string SquadGift(int i)
        {
            if (i == 0) return "侦察技能 + 信号弹";
            if (i == 1) return "航海日志 + 海军旗";
            if (i == 2) return "快速装填";
            if (i == 3) return "雷达 + 舰长勋章";
            if (i == 4) return "雷达技能 + 海神三叉戟";
            return "随机 3 件普通藏品";
        }

        // 卡片最底一行：这个分队该怎么用。手绘稿底部那几道波浪线，落成一句实话
        static string SquadLine(int i)
        {
            if (i == 0) return "先侦察，算准了再开炮。弹药要省到最后那一发。";
            if (i == 1) return "开局钱最多，能在行商连买两轮，中期才真正起飞。";
            if (i == 2) return "船小但格数多，铺开阵形，让对面一炮打不完。";
            if (i == 3) return "血厚，扛得住两次错手，适合边打边试敌舰位置。";
            if (i == 4) return "一条五格长舰压住正面，不绕圈，直接推过去。";
            return "开局三件随机藏品，走哪条线取决于你抽到什么。";
        }

        // ===== 分队卡：三张一页，两页装完六个 =====
        // 版式照手绘稿：竖卡 · 上方一大块徽记 · 名称条 · 一句引语 · 数值行 · 底部初始携带。
        // 数值不写死，全部来自 SquadPool.Apply 到临时 RunState 的真实结果，改配置时卡片自动跟着变。
        void ShowSquadCards()
        {
            ClearActions();
            PanelBody.Children.Clear();

            WrapPanel row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            int from = _squadPage * 3;
            for (int i = from; i < from + 3 && i < 6; i++) row.Children.Add(SquadCard(i));
            PanelBody.Children.Add(row);

            // 翻页箭头的可用态表示「那边还有没有」，点了才知道
            Btn("◀ 上页", () => { _squadPage = 0; ShowSquadCards(); }, "另外三个分队。", _squadPage > 0);
            PanelActions.Children.Add(new TextBlock
            {
                Text = (_squadPage + 1) + " / 2",
                Foreground = Br(122, 120, 114),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 10, 8)
            });
            Btn("下页 ▶", () => { _squadPage = 1; ShowSquadCards(); }, "另外三个分队。", _squadPage < 1);
            // 教程从主菜单挪到新游戏的第一屏：新玩家不必先退出去找教程。
            // 教程是独立的一局，进去会清掉未开局的暂存，所以放在选分队之前最安全。
            Btn(_tutDone ? "再看一遍教程" : "先看一遍怎么打", TutorialIntro, "3 分钟，一块 6×6 的教学海域。看完回主菜单，再从这里重新开局。");
            Btn("返回", ShowMenu, "回到主菜单。");
        }

        Button SquadCard(int idx)
        {
            RunState tmp = new RunState();
            SquadPool.Apply(tmp, idx);   // 只为读数值，不动真局

            StackPanel sp = new StackPanel { Width = 300 };

            // 顶行：编号 + 类型。手绘稿里那个挂在上沿的数字，这里落在卡内左上，省一条悬挂线
            Grid head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock no = new TextBlock
            {
                Text = "0" + (idx + 1),
                Foreground = Br(196, 160, 91),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold
            };
            TextBlock kind = new TextBlock
            {
                Text = SquadKind(idx),
                Foreground = Br(111, 131, 133),
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(kind, 1);
            head.Children.Add(no);
            head.Children.Add(kind);
            sp.Children.Add(head);

            // 徽记：150 高的暗格装 118px 的图。这一屏是全项目图标最大的地方，96 源图放到 118 仍然清楚
            Border box = new Border
            {
                Height = 150,
                Margin = new Thickness(0, 10, 0, 0),
                Background = Br(10, 13, 17),
                BorderBrush = Br(30, 42, 49),
                BorderThickness = new Thickness(1)
            };
            Image emblem = Art.Icon(ArtMap.Squad(idx), 118, SquadName(idx));
            if (emblem != null)
            {
                emblem.HorizontalAlignment = HorizontalAlignment.Center;
                emblem.VerticalAlignment = VerticalAlignment.Center;
                box.Child = emblem;
            }
            else
            {
                // 缺图不塌：留一个等高的文字槽，卡片照旧可点
                box.Child = new TextBlock
                {
                    Text = SquadName(idx),
                    Foreground = Br(70, 84, 90),
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            sp.Children.Add(box);

            sp.Children.Add(new TextBlock
            {
                Text = SquadName(idx),
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = Br(220, 228, 228),
                Margin = new Thickness(0, 12, 0, 0)
            });
            sp.Children.Add(new TextBlock
            {
                Text = SquadGift(idx),
                FontSize = 12.5,
                Foreground = Br(126, 140, 141),
                Margin = new Thickness(0, 3, 0, 0)
            });
            sp.Children.Add(new TextBlock
            {
                Text = "「" + Narrative.Motto(idx) + "」",
                FontSize = 12.5,
                Foreground = Br(150, 166, 167),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 7, 0, 0)
            });

            sp.Children.Add(new Border
            {
                Height = 1,
                Background = Br(34, 48, 57),
                Margin = new Thickness(0, 12, 0, 10)
            });

            AddStat(sp, "金币", StatText(tmp.Gold.ToString(), Br(196, 160, 91), 15));
            AddStat(sp, "船体", HeartRow(tmp.HP, tmp.MaxHP));
            AddStat(sp, "舰队", StatText(JoinFleet(tmp.Fleet) + " · 共 " + tmp.FleetCells() + " 格", Br(212, 222, 222), 13.5));

            sp.Children.Add(new TextBlock
            {
                Text = "初始携带",
                FontSize = 11,
                Foreground = Br(122, 120, 114),
                Margin = new Thickness(0, 14, 0, 6)
            });

            WrapPanel carry = new WrapPanel();
            if (idx == 5)
            {
                // 收藏家那三件是开局现抽的，画成具体图标等于骗人，这里留空槽
                for (int k = 0; k < 3; k++)
                {
                    Border q = new Border
                    {
                        Width = 42,
                        Height = 42,
                        Margin = new Thickness(0, 0, 8, 0),
                        BorderBrush = Br(44, 68, 78),
                        BorderThickness = new Thickness(1),
                        ToolTip = "开局随机抽一件普通藏品"
                    };
                    q.Child = new TextBlock
                    {
                        Text = "?",
                        Foreground = Br(90, 104, 110),
                        FontSize = 15,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    carry.Children.Add(q);
                }
            }
            else
            {
                for (int k = 0; k < tmp.Relics.Count; k++)
                {
                    Image ic = Art.Icon(ArtMap.Small(ArtMap.Relic(tmp.Relics[k])), 46, RelicPool.Name(tmp.Relics[k]));
                    if (ic != null) { ic.Margin = new Thickness(0, 0, 8, 0); carry.Children.Add(ic); }
                }
                for (int k = 0; k < tmp.Skills.Count; k++)
                {
                    Image ic = Art.Icon(ArtMap.Small(ArtMap.Skill(tmp.Skills[k])), 46, SkillPool.Name(tmp.Skills[k]));
                    if (ic != null) { ic.Margin = new Thickness(0, 0, 8, 0); carry.Children.Add(ic); }
                }
            }
            sp.Children.Add(carry);

            // 最底：一句怎么用。手绘稿卡底那几道波浪线，就是这块
            sp.Children.Add(new TextBlock
            {
                Text = SquadLine(idx),
                FontSize = 11.5,
                Foreground = Br(108, 120, 122),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17,
                Margin = new Thickness(0, 12, 0, 0)
            });

            Button b = new Button
            {
                Width = 352,
                Margin = new Thickness(0, 0, 16, 0),
                Padding = new Thickness(20, 18, 20, 18),
                Background = Br(19, 24, 29),
                BorderBrush = Br(43, 68, 78),
                BorderThickness = new Thickness(1),
                ToolTip = SquadTitle(idx),
                VerticalAlignment = VerticalAlignment.Top
            };
            b.Content = sp;
            b.Click += (s, e) => { Sfx.Play("click"); PickSquad(idx); };
            return b;
        }

        static TextBlock StatText(string s, Brush fg, double size)
        {
            return new TextBlock
            {
                Text = s,
                Foreground = fg,
                FontSize = size,
                HorizontalAlignment = HorizontalAlignment.Right
            };
        }

        // 一行数值：左灰标签、右亮数值，中间自动留空
        void AddStat(StackPanel host, string label, FrameworkElement value)
        {
            Grid g = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = Br(122, 120, 114),
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(value, 1);
            g.Children.Add(value);
            host.Children.Add(g);
        }

        // 船体用红心表示：满血几颗实心，掉过的位置留暗心
        StackPanel HeartRow(int hp, int max)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < max; i++)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = "♥",
                    FontSize = 14,
                    Foreground = i < hp ? Br(217, 65, 65) : Br(44, 51, 56),
                    Margin = new Thickness(0, 0, 3, 0)
                });
            }
            sp.Children.Add(new TextBlock
            {
                Text = hp + "/" + max,
                FontSize = 12,
                Foreground = Br(122, 120, 114),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 0, 0)
            });
            return sp;
        }

        static string JoinFleet(List<int> fleet)
        {
            string s = "";
            for (int i = 0; i < fleet.Count; i++)
            {
                if (i > 0) s += " + ";
                s += fleet[i];
            }
            return s;
        }

        void PickSquad(int idx)
        {
            _squadIdx = idx;
            _mapNodes = null;
            _run.Fleet.Clear(); _run.Skills.Clear(); _run.Relics.Clear(); _run.Shells.Clear();
            _run.RelicPaidPrice.Clear();
            _run.HP = 5; _run.MaxHP = 5; _run.Gold = 100; _run.Floor = 1;
            _run.CapBonus = 0; _run.AmmoBonus = 0; _run.MiniBossBonus = 0; _run.FreeRefresh = 0;
            SquadPool.Apply(_run, idx);
            // 引航员档案（局外养成）给开局加成：吃水越高，起点越厚
            int bonusHp = Profile.BonusHp(), bonusGold = Profile.BonusGold();
            if (bonusHp > 0) { _run.MaxHP += bonusHp; _run.HP += bonusHp; }
            if (bonusGold > 0) _run.Gold += bonusGold;
            if (Profile.StartRelicSlots() > 0)
            {
                RelicType extra = RelicPool.RandomCommon();
                if (RelicPool.CanAdd(_run, extra)) { _run.Relics.Add(extra); _run.RelicPaidPrice.Add(0); }
            }
            if (bonusHp > 0 || bonusGold > 0)
                Log("  吃水加成：生命 +" + bonusHp + "，金币 +" + bonusGold + "（吃水 " + Profile.Resonance + " 级）。");
            Log("你选择了「" + SquadTitle(idx) + "」。");
            if (Narrative.Motto(idx).Length > 0) Narrate("「" + Narrative.Motto(idx) + "」");
            Log("  起始：金币 " + _run.Gold + "，生命 " + _run.HP + "/" + _run.MaxHP
                + "，舰队 " + FleetText() + "，已带藏品 " + _run.Relics.Count + " 件 · 技能 " + _run.Skills.Count + "/" + GameConfig.MaxSkills + "。");
            _phase = Phase.Route;
            _routeSel = 0;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面
            Status("选择航程");
            Hint("先点一张卡选中，再点确定。选哪张，这一局就长什么样。");
            Log("===== 选择航程 =====");
            ShowRouteCards();
        }

        // ===== 航程：先选后定 =====
        // 两张横卡的骨架完全一样（大数字 · 时长 · 结构 · 气氛一句），只有 24 层那张的语气和画面更狠。
        void ShowRouteCards()
        {
            ClearActions();
            PanelBody.Children.Clear();
            RouteBgApply();     // 换背景跟着选择走：没选=平静且压暗，选 12=平静，选 24=撕裂

            WrapPanel row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(RouteCard(12));
            row.Children.Add(RouteCard(24));
            PanelBody.Children.Add(row);

            Btn("确 定", ConfirmRoute, "选中的航程就是这个局的长短。", _routeSel > 0);
            Btn("返回", StartNewGame, "回到分队选择。");
        }

        void RouteBgApply()
        {
            PanelBg.Source = Art.Load(ArtMap.RouteBg(_routeSel == 24 ? 24 : 12));
            // 画面亮度即反馈：没选之前压暗，选中之后放亮，24 层那张直接给满
            PanelBg.Opacity = _routeSel == 24 ? 1.0 : (_routeSel == 12 ? 1.0 : 0.88);
        }

        void ConfirmRoute()
        {
            if (_routeSel == 0) return;
            PickRoute(_routeSel);
        }

        Button RouteCard(int floors)
        {
            bool on = _routeSel == floors;
            bool longRun = floors >= 24;
            Brush accent = longRun ? AccentBurn : AccentCalm;

            StackPanel sp = new StackPanel { Width = 356 };

            // 顶行：大数字 + 危险度格 + 「已选」角标
            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock big = new TextBlock
            {
                Text = floors.ToString(),
                FontSize = 52,
                FontWeight = FontWeights.Bold,
                Foreground = on ? accent : Br(208, 199, 180),
                LineHeight = 56
            };
            TextBlock unit = new TextBlock
            {
                Text = " 层",
                FontSize = 13,
                Foreground = Br(122, 120, 114),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 10)
            };
            StackPanel num = new StackPanel { Orientation = Orientation.Horizontal };
            num.Children.Add(big);
            num.Children.Add(unit);
            Grid.SetColumn(num, 0);
            top.Children.Add(num);

            StackPanel right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(DangerBar(longRun ? 5 : 3, accent));
            if (on)
            {
                right.Children.Add(new TextBlock
                {
                    Text = "已 选",
                    FontSize = 11,
                    Foreground = accent,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 6, 0, 0)
                });
            }
            Grid.SetColumn(right, 1);
            top.Children.Add(right);
            sp.Children.Add(top);

            // 结构：两张卡这一段句式一模一样，只有「多出来的那 12 层」不一样
            sp.Children.Add(new TextBlock
            {
                Text = longRun ? "完整两幕 · 约 30 分钟" : "短航程 · 约 15 分钟",
                FontSize = 13.5,
                Foreground = Br(196, 205, 206),
                Margin = new Thickness(0, 4, 0, 0)
            });
            sp.Children.Add(new TextBlock
            {
                Text = longRun
                    ? "第 12 层只是小 BOSS，后面还有 12 层。"
                    : "第 12 层就是小 BOSS，打完即通关。",
                FontSize = 12.5,
                Foreground = Br(150, 166, 167),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            });

            sp.Children.Add(new Border
            {
                Height = 1,
                Background = Br(34, 48, 57),
                Margin = new Thickness(0, 12, 0, 10)
            });

            // 气氛一句：这一句是两张卡真正分家的地方
            sp.Children.Add(new TextBlock
            {
                Text = longRun ? "再往下十二层，锚链会绷到尽头。那下面是零号。" : "十二层够走完第一幕。你只需要认全前面那些名字。",
                FontSize = 12.5,
                Foreground = longRun ? Br(217, 65, 65) : Br(78, 201, 176),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            });

            Button b = new Button
            {
                Width = 400,
                Margin = new Thickness(0, 0, 20, 0),
                Padding = new Thickness(22, 18, 22, 18),
                Background = on ? Br(23, 33, 38) : Br(19, 24, 29),
                BorderBrush = on ? accent : PanelEdgeBrush,
                BorderThickness = new Thickness(1),
                ToolTip = longRun ? "24 层：完整两幕，小 BOSS 之后还有 12 层。" : "12 层：短航程，第 12 层打完即通关。",
                VerticalAlignment = VerticalAlignment.Top
            };
            b.Content = sp;
            b.Click += (s, e) => { Sfx.Play("click"); _routeSel = floors; ShowRouteCards(); };
            return b;
        }

        // 危险度：五格小方块，点亮几格就是几级。24 层永远满格
        StackPanel DangerBar(int filled, Brush accent)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < 5; i++)
            {
                sp.Children.Add(new Border
                {
                    Width = 16,
                    Height = 5,
                    Margin = new Thickness(0, 0, 4, 0),
                    Background = i < filled ? accent : Br(34, 48, 57)
                });
            }
            return sp;
        }

        void PickRoute(int floors)
        {
            _run.TotalFloors = floors;
            _run.Floor = 1;
            // 生成本局分支地图：种子固定，存档后可原样重建
            _run.MapSeed = Environment.TickCount & 0x7FFFFFFF;
            _map = MapGen.Generate(floors, _run.MapSeed, out _mapStart);
            _run.CurrentNode = _mapStart;
            _run.MapPath = "";
            Bgm.Switch("bgm_map");

            // 序章原来直接 Narrate 进面板，随后 ShowMap 的 ClearBody 把它整段擦掉——
            // 序章七段其实从没显示过。现在它是一段自己的过场，读完才进海图。
            if (Headless) { ShowMap(); return; }
            ShowPrologue(0);
        }

        // 序章过场：三屏（1 / 3 / 3 段）。第一屏只放海图来历一段，当封面用；
        // 后两屏是舱内对话与下潜，短句为主，三下点完。
        void ShowPrologue(int page)
        {
            _phase = Phase.Intro;
            ClearBody();
            ClearActions();
            Status("落锚之夜 · 第一次下潜");
            PanelTitle.Text = PhaseTitle();

            int p = page < 0 ? 0 : (page > 2 ? 2 : page);
            int[] from = { 0, 1, 4 };
            int[] to = { 1, 4, Narrative.Prologue.Length };
            string[] pics = { "bg/map_chart.jpg", "bg/ev_voice.jpg", "bg/ev_wreck.jpg" };
            string[] miles = { "下 潜", "继续下潜", "入 海" };
            string[] tips = { "点「下潜」，船开始往下走。", "她只说了这一句。", "下面没有回头路。" };

            Image pic = Art.Picture(pics[p], 560, 236, true);
            if (pic != null)
            {
                pic.HorizontalAlignment = HorizontalAlignment.Center;
                pic.Margin = new Thickness(0, 2, 0, 12);
                PanelBody.Children.Add(pic);
            }

            int end = Math.Min(to[p], Narrative.Prologue.Length);
            for (int i = from[p]; i < end; i++) Narrate(Narrative.Prologue[i]);

            Hint(tips[p]);
            Btn(miles[p], () =>
            {
                if (p >= 2) ShowMap();
                else ShowPrologue(p + 1);
            });
        }

        // ===== 分支地图 =====
        void ShowMap()
        {
            _phase = Phase.Map;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面（宽度由 ApplyLayout 按相位给）
            _boss = false;
            _elite = false;
            _bossKind = BossKind.None;
            Status(StatusLine());
            ClearActions();
            Bgm.Switch("bgm_map");

            if (_map == null)
            {
                // 没有地图（老存档/异常）：按种子重建；没种子就现生成一个
                if (_run.MapSeed == 0) _run.MapSeed = Environment.TickCount & 0x7FFFFFFF;
                _map = MapGen.Generate(_run.TotalFloors, _run.MapSeed, out _mapStart);
                if (_run.CurrentNode < 0) _run.CurrentNode = _mapStart;
            }

            MapNode cur = MapGen.Find(_map, _run.CurrentNode);
            if (cur == null) { cur = _map[0]; _run.CurrentNode = cur.Id; }

            // 当前节点的 Next 就是这一步能去的航向
            List<MapNode> options = new List<MapNode>();
            for (int i = 0; i < cur.Next.Count; i++)
            {
                MapNode n = MapGen.Find(_map, cur.Next[i]);
                if (n != null && !options.Contains(n)) options.Add(n);
            }

            // 全层海图：出港到守锚者一次画全，点图上的节点也能走
            _mapOptions = options;
            DrawMapGraph(cur, options);

            // 唯一选项且是 BOSS：守锚者战（诅咒藏品会把这里改写成隐藏 BOSS）
            if (options.Count == 1 && options[0].Type == NodeType.Boss)
            {
                MapNode boss = options[0];
                _boss = true;
                _bossKind = BossForFloor(boss.Layer);
                BossInfo bi = BossBook.Of(_bossKind);
                // BOSS 迎战页是档案页，不是选路页：把上方海图让出来，绝活清单必须一屏读完
                if (PanelBody.Children.Count > 0 && PanelBody.Children[0] is Canvas)
                    PanelBody.Children.RemoveAt(0);
                // 面板相位下 ===== 标题会被 Log 丢弃，BOSS 名字要放在顶部标题栏
                Status("第 " + boss.Layer + " 层 · " + bi.FullName);
                // ApplyLayout 会把面板标题刷回 PhaseTitle()，所以在这里单独落一次 BOSS 名
                PanelTitle.Text = "第 " + boss.Layer + " 层 · " + bi.FullName;
                PlayBossIntro(_bossKind);
                StackPanel bossHead = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                Image bp = Art.Picture(ArtMap.BossPortrait(_bossKind), 104, 104, true);
                if (bp != null) bossHead.Children.Add(bp);
                bossHead.Children.Add(new TextBlock
                {
                    Text = bi.Name + "\n" + bi.Title,
                    FontSize = 20,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Br(232, 198, 138),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(16, 0, 0, 0)
                });
                PanelBody.Children.Add(bossHead);
                // 记录员不占第 12 号的位置：12 层的环境句会把玩家指向错的敌人。
                // 零号与第 12 号已经有整段登场，环境句再压在前面会变成一句断头的碎句，
                // 所以只给没有完整登场的两个 BOSS 补这一句。
                if (_bossKind != BossKind.Zero && _bossKind != BossKind.Iron12)
                    Narrate(_bossKind == BossKind.Scribe
                        ? "前面没有舰队。只有一盏灯，停在原本该是第 12 号的位置。"
                        : Narrative.AmbientLine(boss.Layer));
                // 先文字后立绘：绝活清单必须第一眼看到，立绘殿后，别把介绍挤出可视区
                string[] intro = BossIntroLines(_bossKind);
                for (int i = 0; i < intro.Length; i++) Log(intro[i]);
                Log("—— 绝活 ——");
                for (int i = 0; i < bi.Skills.Length; i++) Log("· " + bi.Skills[i]);
                Log(bi.Hint);
                if (_bossKind == BossKind.Scribe) Log("「倒写名籍」在你手里发烫。名字就是他倒着写上去的。");
                Hint("守锚者战：每 " + GameConfig.BossTurnGap + " 回合放一次绝活；半血后每 " + GameConfig.BossTurnGap2 + " 回合，残血后每 " + GameConfig.BossTurnGap3 + " 回合。");
                SaveNow();
                Btn("迎战", () => EnterNode(boss));
                return;
            }

            int nextLayer = cur.Layer + 1;
            Log("");
            Log("===== 第 " + nextLayer + " 层 · 选择航向 =====");
            Narrate(Narrative.AmbientLine(nextLayer));
            if (nextLayer <= _run.TotalFloors)
                Log("前方盘面约 " + GameConfig.BoardSize(nextLayer) + "×" + GameConfig.BoardSize(nextLayer)
                    + "，弹药预算约 " + GameConfig.AmmoBudget(nextLayer) + "。");
            Log("已走航路：" + (_run.MapPath.Length == 0 ? "（刚出港）" : _run.MapPath));
            Hint("点海图上亮着的航路继续。也可以花代价改道。");
            SaveNow();      // 存档点：进"去哪儿"这一屏就落盘
            Btn("改道 · 150 金重洗", () => RerouteGold(cur), "付 150 金，把这一步的可选航向重洗一遍。");
            Btn("改道 · 一件藏品换精英", () => RerouteRelic(cur), "交出一件随机藏品，把一条普通作战改成精英作战（必掉藏品）。");
        }

        // 这一层的 BOSS 是谁：诅咒藏品会改写成隐藏 BOSS。
        // 注意顺序：第 12 层永远是小 BOSS（12 层航程的终点也是第 12 号，不是零号），
        // 只有更后面的最终层才是零号——先判 MiniBossFloor，再判最终层。
        BossKind BossForFloor(int floor)
        {
            if (_trench) return _trenchStage >= 3 ? BossKind.Cen : BossKind.None;
            if (floor == GameConfig.MiniBossFloor)
                return RelicPool.Has(_run, RelicType.CursedLog) ? BossKind.Scribe : BossKind.Iron12;
            if (floor >= _run.TotalFloors) return BossKind.Zero;
            return BossKind.None;
        }

        // 迎战页的登场文本：零号（终局）与第 12 号（中段）用 Narrative 里那套完整登场，
        // 记录员与岑沿用 BossBook 自己的两段——这两套本来就是按他们的身份写的。
        static string[] BossIntroLines(BossKind kind)
        {
            if (kind == BossKind.Zero) return Narrative.BossIntro(true);
            if (kind == BossKind.Iron12) return Narrative.BossIntro(false);
            BossInfo bi = BossBook.Of(kind);
            return bi != null && bi.Intro != null ? bi.Intro : new string[0];
        }

        // 二阶段要讲的那一段历史：只有零号和第 12 号有完整四段，另外两个 BOSS 各一句
        static string[] BossPhaseTwoLines(BossKind kind)
        {
            if (kind == BossKind.Zero) return Narrative.PhaseTwoFirst;
            if (kind == BossKind.Iron12) return Narrative.PhaseTwoIron;
            return null;
        }

        // 敌方实际总格数（诅咒与岑会临时加舰，不能只查数值表）
        int EnemyTotalCells()
        {
            int n = 0;
            for (int i = 0; i < _enemy.Ships.Count; i++) n += _enemy.Ships[i].Length;
            return Math.Max(1, n);
        }

        static string NodeTitle(NodeType t)
        {
            if (t == NodeType.Combat) return "作战（概率掉藏品）";
            if (t == NodeType.EliteCombat) return "精英作战（必掉藏品，收入 ×2.2）";
            if (t == NodeType.Merchant) return "行商（买藏品/技能/炮弹）";
            if (t == NodeType.Encounter) return "不期而遇";
            if (t == NodeType.Rest) return "休整（回血/强化）";
            if (t == NodeType.Boss) return "守锚者";
            return "失与得（藏品换藏品）";
        }

        // ===== 分支地图可视化：当前位置 → 可选航向 → 下一层预告 =====
        static Color NodeColor(NodeType t)
        {
            switch (t)
            {
                case NodeType.Combat: return Color.FromRgb(0x6F, 0xA9, 0xC9);
                case NodeType.EliteCombat: return Color.FromRgb(0xC8, 0x55, 0x3D);
                case NodeType.Merchant: return Color.FromRgb(0xD4, 0xAF, 0x6A);
                case NodeType.Encounter: return Color.FromRgb(0x9B, 0x7E, 0xC9);
                case NodeType.Trade: return Color.FromRgb(0xC9, 0x8A, 0x4A);
                case NodeType.Rest: return Color.FromRgb(0x6F, 0xC9, 0x8A);
                case NodeType.Boss: return Color.FromRgb(0xD9, 0x41, 0x41);
            }
            return Colors.Gray;
        }

        static string NodeShort(NodeType t)
        {
            switch (t)
            {
                case NodeType.Combat: return "作战";
                case NodeType.EliteCombat: return "精英";
                case NodeType.Merchant: return "行商";
                case NodeType.Encounter: return "事件";
                case NodeType.Trade: return "失与得";
                case NodeType.Rest: return "休整";
                case NodeType.Boss: return "守锚";
            }
            return "?";
        }

        FrameworkElement MakeMapNode(MapNode n, bool small, bool current)
        {
            Color c = NodeColor(n.Type);
            Border bd = new Border
            {
                Width = small ? 64 : 96,
                Height = small ? 30 : 44,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(current ? (byte)0xF0 : (byte)0xC0, 0x10, 0x1E, 0x28)),
                BorderBrush = new SolidColorBrush(c),
                BorderThickness = new Thickness(current ? 2.4 : 1.6),
                Child = new TextBlock
                {
                    Text = current && n.Layer == 0 ? "出港" : NodeShort(n.Type),
                    Foreground = new SolidColorBrush(c),
                    FontSize = small ? 13 : 17,
                    FontWeight = current ? FontWeights.Bold : FontWeights.Normal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (current)
                bd.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = c, BlurRadius = 14, ShadowDepth = 0, Opacity = 0.6 };
            return bd;
        }

        void MapLink(Canvas cv, double x1, double y1, double x2, double y2, bool bright)
        {
            System.Windows.Shapes.Line ln = new System.Windows.Shapes.Line
            {
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                Stroke = new SolidColorBrush(bright ? Color.FromArgb(0xCC, 0x6F, 0xD9, 0xC1) : Color.FromArgb(0x55, 0x6A, 0x86, 0x92)),
                StrokeThickness = bright ? 2 : 1.2,
                StrokeDashArray = bright ? null : new DoubleCollection { 3, 3 }
            };
            cv.Children.Add(ln);
        }

        void DrawMapGraph(MapNode cur, List<MapNode> options)
        {
            if (!IsPanelPhase()) return;
            if (_map == null || _map.Count == 0) return;

            int floors = Math.Max(1, _run.TotalFloors);
            const double W = 1260, H = 322;
            const double padL = 44, padR = 44;
            double stepX = (W - padL - padR) / floors;   // 24 层约 49px，12 层约 98px，都能一屏放下
            double centerY = H / 2 + 10;
            const double rowGap = 96;

            // 横向排布：X = 层号（左出港，右守锚者），Y = 同层分支上下错开
            Dictionary<int, List<MapNode>> byLayer = new Dictionary<int, List<MapNode>>();
            for (int i = 0; i < _map.Count; i++)
            {
                MapNode n = _map[i];
                if (!byLayer.ContainsKey(n.Layer)) byLayer[n.Layer] = new List<MapNode>();
                byLayer[n.Layer].Add(n);
            }
            Dictionary<int, System.Windows.Point> pos = new Dictionary<int, System.Windows.Point>();
            foreach (KeyValuePair<int, List<MapNode>> kv in byLayer)
            {
                List<MapNode> list = kv.Value;
                double x = padL + kv.Key * stepX;
                for (int k = 0; k < list.Count; k++)
                {
                    double y = centerY + (k - (list.Count - 1) / 2.0) * rowGap;
                    pos[list[k].Id] = new System.Windows.Point(x, y);
                }
            }

            Canvas cv = new Canvas { Width = W, Height = H, Margin = new Thickness(0, 6, 0, 6), ClipToBounds = true };
            Image chart = Art.Picture("bg/map_chart.jpg", W, H, true);
            if (chart != null) { chart.Opacity = 0.78; cv.Children.Add(chart); }
            else cv.Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x16, 0x1E));

            // 已走节点 / 这一步可达节点
            HashSet<int> walked = new HashSet<int>();
            if (!string.IsNullOrEmpty(_run.MapPath))
            {
                string[] parts = _run.MapPath.Split(',');
                for (int i = 0; i < parts.Length; i++) { int t; if (int.TryParse(parts[i], out t)) walked.Add(t); }
            }
            HashSet<int> reach = new HashSet<int>();
            for (int i = 0; i < options.Count; i++) reach.Add(options[i].Id);

            // 层号刻度：一眼看到第几层、还有多远到守锚者
            foreach (KeyValuePair<int, List<MapNode>> kv in byLayer)
            {
                if (kv.Key == 0) continue;
                bool isBoss = kv.Value.Count == 1 && kv.Value[0].Type == NodeType.Boss;
                TextBlock tb = new TextBlock
                {
                    Text = kv.Key.ToString(),
                    FontSize = isBoss ? 13 : 11.5,
                    FontWeight = isBoss ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = isBoss ? Br(0xC8, 0x55, 0x3D) : Br(150, 180, 190)
                };
                Canvas.SetLeft(tb, padL + kv.Key * stepX - 6);
                Canvas.SetTop(tb, 4);
                cv.Children.Add(tb);
            }

            // 先画连线，再画节点，免得线压在图标上
            for (int i = 0; i < _map.Count; i++)
            {
                MapNode n = _map[i];
                if (!pos.ContainsKey(n.Id)) continue;
                System.Windows.Point a = pos[n.Id];
                for (int k = 0; k < n.Next.Count; k++)
                {
                    int nid = n.Next[k];
                    if (!pos.ContainsKey(nid)) continue;
                    System.Windows.Point b = pos[nid];
                    bool onPath = walked.Contains(n.Id) && walked.Contains(nid);
                    bool open = n.Id == cur.Id && reach.Contains(nid);
                    MapLink(cv, a.X, a.Y, b.X, b.Y, onPath || open);
                }
            }

            for (int i = 0; i < _map.Count; i++)
            {
                MapNode n = _map[i];
                if (!pos.ContainsKey(n.Id)) continue;
                System.Windows.Point p = pos[n.Id];
                bool isCur = n.Id == cur.Id, isReach = reach.Contains(n.Id), isWalk = walked.Contains(n.Id);
                int num = 0;
                for (int oi = 0; oi < options.Count; oi++) if (options[oi].Id == n.Id) num = oi + 1;
                FrameworkElement el = MakeChartNode(n, isCur, isReach, isWalk, num);
                double sz = n.Type == NodeType.Boss ? 64 : 44;
                Canvas.SetLeft(el, p.X - sz / 2);
                Canvas.SetTop(el, p.Y - sz / 2);
                cv.Children.Add(el);
                if (isReach)
                {
                    MapNode target = n;
                    el.Cursor = System.Windows.Input.Cursors.Hand;
                    el.MouseLeftButtonUp += (s, e) => { e.Handled = true; EnterNode(target); };
                }
            }

            PanelBody.Children.Add(cv);
        }

        // 海图上的单个节点：图标 + 底座。亮 = 走过/当前/这一步能去，暗 = 还没到
        FrameworkElement MakeChartNode(MapNode n, bool current, bool reachable, bool walked, int num = 0)
        {
            bool boss = n.Type == NodeType.Boss;
            double sz = boss ? 64 : 44;
            Color c = NodeColor(n.Type);
            bool lit = current || reachable || walked || boss;   // 终点守锚者始终亮着，一眼能看到头

            Grid box = new Grid { Width = sz, Height = sz };
            Border bd = new Border
            {
                Width = sz,
                Height = sz,
                CornerRadius = new CornerRadius(boss ? 8 : 20),
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x0C, 0x16, 0x1E)),
                BorderBrush = new SolidColorBrush(lit ? c : Color.FromRgb(0x41, 0x50, 0x58)),
                BorderThickness = new Thickness(current ? 2.6 : 1.4),
                ToolTip = n.Layer == 0 ? "出港" : "第 " + n.Layer + " 层 · " + NodeTitle(n.Type)
            };

            if (n.Layer == 0)
            {
                bd.Child = new TextBlock
                {
                    Text = "出港",
                    FontSize = 12,
                    Foreground = Br(0xE8, 0xDC, 0xC8),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            else
            {
                Image icon = Art.Icon(ArtMap.Node(n.Type), sz * (boss ? 0.78 : 0.68));
                if (icon != null) bd.Child = icon;
                else bd.Child = new TextBlock
                {
                    Text = NodeShort(n.Type),
                    FontSize = boss ? 14 : 11,
                    Foreground = new SolidColorBrush(c),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }

            if (!lit) bd.Opacity = 0.72;   // 未来层也看得清是什么节点，不再淡到只剩一个影子
            if (reachable && !current)
                bd.Effect = new System.Windows.Media.Effects.DropShadowEffect
                { Color = c, BlurRadius = 12, ShadowDepth = 0, Opacity = 0.6 };
            if (current)
                bd.Effect = new System.Windows.Media.Effects.DropShadowEffect
                { Color = Color.FromRgb(0x6F, 0xD9, 0xC1), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.85 };
            box.Children.Add(bd);

            // 这一步能去的节点标上序号：数字键 1/2/3 直接走，不用非得用鼠标
            if (reachable && num > 0)
            {
                Border badge = new Border
                {
                    Width = 18, Height = 18,
                    CornerRadius = new CornerRadius(9),
                    Background = new SolidColorBrush(Color.FromRgb(0xE8, 0xDC, 0xC8)),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, -5, -5),
                    IsHitTestVisible = false,
                    Child = new TextBlock
                    {
                        Text = num.ToString(),
                        FontSize = 11.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = Br(0x0A, 0x16, 0x20),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                box.Children.Add(badge);
            }
            return box;
        }

        void EnterNode(MapNode n)
        {
            if (n == null) return;
            _run.CurrentNode = n.Id;
            _run.Floor = n.Layer;
            n.Visited = true;
            _run.MapPath += (_run.MapPath.Length > 0 ? "," : "") + n.Id;
            _mapNodes = null;

            if (n.Type == NodeType.Merchant) { BeginShop(); return; }
            if (n.Type == NodeType.Encounter) { BeginEvent(); return; }
            if (n.Type == NodeType.Trade) { BeginTrade(); return; }
            if (n.Type == NodeType.Rest) { BeginRest(); return; }

            _boss = n.Type == NodeType.Boss;
            _elite = n.Type == NodeType.EliteCombat;
            _bossKind = BossForFloor(n.Layer);
            // 岑不在常规航程里（第 24 层是零号），它只出现在归墟海沟第三场，
            // 那条路径的切曲在 TrenchBattle 里单独处理。
            if (_boss) Bgm.Switch("bgm_boss"); else Bgm.Switch("bgm_battle");
            Log("你选择了「" + NodeTitle(n.Type) + "」。");
            BeginDeploy();
        }

        // ===== 改道 =====
        void RerouteGold(MapNode cur)
        {
            if (_run.Gold < 150) { Hint("金币不够 150，改不了道。"); return; }
            _run.Gold -= 150;
            // 重洗当前可选节点的类型（BOSS 不动）
            Random rng = new Random(Environment.TickCount);
            for (int i = 0; i < cur.Next.Count; i++)
            {
                MapNode n = MapGen.Find(_map, cur.Next[i]);
                if (n == null || n.Type == NodeType.Boss) continue;
                n.Type = MapGen.PickTypePublic(n.Layer, rng);
            }
            Log("你付了 150 金，海图上的航向重新显影了。");
            ShowMap();
        }

        void RerouteRelic(MapNode cur)
        {
            if (_run.Relics.Count == 0) { Hint("没有藏品可以交出去。"); return; }
            // 找一条普通作战改成精英
            MapNode target = null;
            for (int i = 0; i < cur.Next.Count; i++)
            {
                MapNode n = MapGen.Find(_map, cur.Next[i]);
                if (n != null && n.Type == NodeType.Combat) { target = n; break; }
            }
            if (target == null) { Hint("这一步没有普通作战可以升级成精英。"); return; }
            int idx = Program.Rng.Next(_run.Relics.Count);
            RelicType given = _run.Relics[idx];
            _run.Relics.RemoveAt(idx);
            target.Type = NodeType.EliteCombat;
            Log("你把「" + RelicPool.Name(given) + "」沉回海里，一条普通航道显出了精英的轮廓。");
            ShowMap();
        }

        // ===== 休整节点 =====
        void BeginRest()
        {
            _phase = Phase.Event;
            ClearBody();
            ClearActions();
            Log("");
            Log("===== 休整 =====");
            Log("你把船锚在一片相对平静的水域，锚音在这里稀薄得几乎看不见。");
            Log("难得能喘口气。你检查了船体，也检查了自己。");
            Hint("休整：选一样，然后继续下潜。");
            Btn("修补船体：生命 +3", () =>
            {
                int before = _run.HP;
                _run.HP = Math.Min(_run.MaxHP, _run.HP + 3);
                Log("你把漏水的舱室一一补好。生命 " + before + " → " + _run.HP + "。");
                ShowMap();
            });
            Btn("校准锚音：下一场弹药 +4", () =>
            {
                _run.AmmoBonus += 4;
                Log("你把锚音调到一个更稳的频段。下一场战斗弹药 +4，打完就用掉，不会逐层累计。");
                ShowMap();
            });
            Btn("整理名籍：名籍 +1", () =>
            {
                _run.MemoryShards += 1;
                Log("你把一路上捞到的零碎记忆理出一段完整的名字。名籍 +1（现 " + _run.MemoryShards + "）。");
                ShowMap();
            });
        }

        // ===== 三结局选择（长航程终局） =====
        void ShowEndingChoice()
        {
            _phase = Phase.Ending;
            ClearBody();
            ClearActions();
            Log("");
            Log("===== 零号散了 =====");
            Log("你把名单摊在甲板上。现在，该决定这些名字的去处了。");
            Log("名籍 " + _run.MemoryShards + " ｜ 记录员线索 " + _run.LanternClue + " ｜ 周潜线索 " + _run.OldZhouClue);
            Hint("选择一个结局。");
            Btn("归航：把名字带回海面", () => ShowEnding(EndingKind.Home));
            Btn("驻守：留下成为新的守锚者", () => ShowEnding(EndingKind.Stay));
            if (_run.LanternClue > 0 && _run.OldZhouClue > 0 && _run.MemoryShards >= 8)
                Btn("起锚：让所有记忆回到海面", () => ShowEnding(EndingKind.Awaken));
            else
            {
                // 缺什么就说缺什么：原来的写法把"差一枚名籍"和"一次都没跟周潜成交"混成同一句，
                // 玩家无从判断该往哪补。
                string lack = "";
                if (_run.LanternClue <= 0) lack += "记录员线索 ";
                if (_run.OldZhouClue <= 0) lack += "跟周潜做成一次失与得 ";
                if (_run.MemoryShards < 8) lack += "名籍 " + _run.MemoryShards + "/8 ";
                Log("（起锚还差：" + lack.Trim() + "）");
            }
        }

        // ===== 布阵 =====
        int CapNow()
        {
            if (_tutMode) return 5;     // 教程：两艘舰共 5 格，编制正好 5
            int cap = GameConfig.DeployCap(_run.Floor) + _run.CapBonus;
            for (int i = 0; i < _run.Relics.Count; i++)
            {
                if (_run.Relics[i] == RelicType.IronAnchor) cap += 2;
                else if (_run.Relics[i] == RelicType.CaptainMedal) cap += 1;
                else if (_run.Relics[i] == RelicType.FleetAdmiral) cap += 2;
            }
            return cap;
        }

        string FleetText()
        {
            string s = "";
            for (int i = 0; i < _run.Fleet.Count; i++)
            {
                if (i > 0) s += " + ";
                s += _run.Fleet[i];
            }
            return s + "（共 " + _run.FleetCells() + " 格）";
        }

        void BeginDeploy()
        {
            Program.Size = GameConfig.BoardSize(_run.Floor);
            _player = new Board();
            _enemy = null;
            _revealEnemy = false;
            _placed.Clear();
            _deployIdx = 0;
            _horizontal = true;
            _ctx = null;
            _phase = Phase.Deploy;
            BuildBoard(Program.Size, true, false);
            Log("");
            Log("===== 布阵（第 " + _run.Floor + " 层）=====");
            Log("舰队：" + FleetText() + "；上阵上限 " + CapNow() + " 格。");
            Status(StatusLine());
            DeployActions();
            Paint();
        }

        void DeployActions()
        {
            ClearActions();
            if (_deployIdx < _run.Fleet.Count)
                Hint("下一艘：" + Program.ShipName(_run.Fleet[_deployIdx]) + "（" + _run.Fleet[_deployIdx] + " 格），方向：" + (_horizontal ? "横向" : "纵向") + "。点格子放置。");
            else
                Hint("全部舰船已就位，点「开始战斗」（或按 Enter）。");

            Btn("旋转（" + (_horizontal ? "横" : "纵") + "）", () =>
            {
                _horizontal = !_horizontal;
                DeployActions();
            }, "换这艘船的方向：横向躺着 ／ 纵向立着。");

            Btn("随机摆剩余", () =>
            {
                RandomPlaceRest();
                DeployActions();
                Paint();
            }, "把还没放的船随机摆进空位，已经放好的不动。");

            Btn("撤销上一艘", () =>
            {
                UndoLastShip();
                DeployActions();
                Paint();
            }, "退回最近放下的那一艘，重新摆。");

            if (_deployIdx >= _run.Fleet.Count)
            {
                if (_tutMode) Btn("开始战斗", TutorialBeginBattle, "进入教学战斗。");
                else Btn("开始战斗", BeginBattle, "布阵完成，进入战斗。弹药预算见顶部进度条。");
            }
        }

        void DeployClick(int x, int y)
        {
            if (_deployIdx >= _run.Fleet.Count) { Hint("已经放完了，点「开始战斗」。"); return; }
            int len = _run.Fleet[_deployIdx];
            int used = 0;
            for (int i = 0; i < _placed.Count; i++) used += _placed[i].Length;
            if (used + len > CapNow()) { Hint("编制上限 " + CapNow() + " 格，装不下这艘了。"); return; }

            int dx = _horizontal ? 1 : 0, dy = _horizontal ? 0 : 1;
            for (int i = 0; i < len; i++)
            {
                int nx = x + dx * i, ny = y + dy * i;
                if (nx < 0 || ny < 0 || nx >= Program.Size || ny >= Program.Size) { Hint("放不下：会超出棋盘。"); return; }
                if (_player.Ship[ny, nx]) { Hint("放不下：和已有舰船重叠。"); return; }
            }

            ShipInfo info = new ShipInfo { Length = len };
            for (int i = 0; i < len; i++)
            {
                int nx = x + dx * i, ny = y + dy * i;
                _player.Ship[ny, nx] = true;
                info.Cells.Add(new P(nx, ny));
            }
            _player.Ships.Add(info);
            _player.ShipsAlive++;
            _placed.Add(info);
            _deployIdx++;
            DeployActions();
            Paint();
        }

        void UndoLastShip()
        {
            if (_placed.Count == 0) return;
            ShipInfo s = _placed[_placed.Count - 1];
            for (int i = 0; i < s.Cells.Count; i++) _player.Ship[s.Cells[i].Y, s.Cells[i].X] = false;
            _player.Ships.Remove(s);
            _player.ShipsAlive--;
            _placed.RemoveAt(_placed.Count - 1);
            _deployIdx--;
        }

        void RandomPlaceRest()
        {
            while (_deployIdx < _run.Fleet.Count)
            {
                int len = _run.Fleet[_deployIdx];
                int used = 0;
                for (int i = 0; i < _placed.Count; i++) used += _placed[i].Length;
                if (used + len > CapNow()) break;

                bool ok = false;
                for (int guard = 0; guard < 500 && !ok; guard++)
                {
                    bool horiz = Program.Rng.Next(2) == 0;
                    int x = Program.Rng.Next(Program.Size);
                    int y = Program.Rng.Next(Program.Size);
                    int dx = horiz ? 1 : 0, dy = horiz ? 0 : 1;
                    int endX = x + dx * (len - 1), endY = y + dy * (len - 1);
                    if (endX >= Program.Size || endY >= Program.Size) continue;
                    bool clear = true;
                    for (int i = 0; i < len; i++) if (_player.Ship[y + dy * i, x + dx * i]) { clear = false; break; }
                    if (!clear) continue;

                    ShipInfo info = new ShipInfo { Length = len };
                    for (int i = 0; i < len; i++)
                    {
                        int nx = x + dx * i, ny = y + dy * i;
                        _player.Ship[ny, nx] = true;
                        info.Cells.Add(new P(nx, ny));
                    }
                    _player.Ships.Add(info);
                    _player.ShipsAlive++;
                    _placed.Add(info);
                    _deployIdx++;
                    ok = true;
                }
                if (!ok) break;
            }
        }

        // ===== 战斗 =====
        void BeginBattle()
        {
            // 每场都从一阶段开始：硬节点允许原地重打，不重置会把上一次的暴走/残血状态带进来
            _bossPhase = 1;
            _bossSpecialCount = 0;
            _bossSayCount = 0; _bossSayLastTurn = -99;   // 演出节流每场归零
            _blocked.Clear();
            _zeroSpawns = 0;
            _enemy = new Board();
            List<int> efleet = new List<int>(GameConfig.EnemyFleet(_run.Floor));
            RollEnemyGear(efleet);                       // 精英场先发敌方装备，可能加舰
            // 诅咒与隐藏 BOSS 的额外舰只：倒写名籍多一艘 2 格舰，岑带一艘 3 格亲卫
            if (RelicPool.Has(_run, RelicType.CursedLog)) { efleet.Add(2); _gearFog = true; }
            if (_boss) { int guard = GameConfig.BossGuard(_bossKind); if (_run.Floor >= _run.TotalFloors) guard += 2; efleet.Add(guard); }
            if (_trench && _trenchStage == 2) efleet.Add(2);   // 海沟第二场再压一艘
            int ecells = 0;
            for (int i = 0; i < efleet.Count; i++) ecells += efleet[i];
            _enemy.PlaceEnemy(efleet.ToArray());
            if (_boss && _bossKind == BossKind.Iron12) SeedBlocked(3);

            _ctx = new BattleContext { Player = _player, Enemy = _enemy, Run = _run };
            _ctx.AllocIntel(Program.Size);   // 情报记号：◆ 确认舰体 / · 已扫为空 / 整行底色
            _ctx.Budget = GameConfig.AmmoBudget(_run.Floor) + _run.AmmoBonus;
            if (_gearBudgetCut > 0) _ctx.Budget = Math.Max(1, _ctx.Budget - _gearBudgetCut);
            if (RelicPool.Has(_run, RelicType.CursedAnchor)) _ctx.Budget = Math.Max(1, _ctx.Budget - 2);   // 归墟之锚的诅咒侧
            _ctx.RepairK = GameConfig.RepairK(_run.Floor);
            _run.AmmoBonus = 0;

            _shots = 0;
            _turn = 0;
            _twinUsed = false;
            _torpGold = 0;
            _freeShots = 0;
            _hitStreak = 0;
            Mix.ResetStreak();          // 连杀 sting 的档位也归零
            // 炮弹买一次永久持有：每场战斗开始时弹药恢复满（2026-11-19 起）
            for (int si = 0; si < _run.Shells.Count; si++) _run.Shells[si].CurrentAmmo = _run.Shells[si].Ammo;
            _shellSel = -1;
            _over = false;
            _adjutantDone = false;
            _hitsOnPlayer.Clear();
            _hitCount.Clear();

            for (int i = 0; i < _run.Relics.Count; i++) RelicPool.ApplyStart(_run.Relics[i], _ctx);

            // 精英「雾幕」：开局情报全部作废，且本场后续扫描也标不上（对情报流的克制）
            if (_gearFog)
            {
                _ctx.ClearIntel();
                _ctx.Intel.Add("  [敌·雾幕] 海雾压住了所有信号：本场侦察类技能与藏品无法标出敌舰。");
            }

            _phase = Phase.Battle;
            _revealEnemy = false;
            BuildBoard(Program.Size, false, true);
            RefreshBattleStrips();
            Log("");
            Log("===== " + (_boss ? BossBook.Of(_bossKind).FullName : "战斗") + "（第 " + _run.Floor + " 层）=====");
            if (_run.Floor == 1 && !_tutMode)
                Log("提示：每一炮都算预算。第 1 层只有 " + GameConfig.AmmoBudget(1) + " 发，打完仍未全歼就判 ☆ 撤退。");
            Log("弹药预算 " + _ctx.Budget + " 发；敌方 " + _enemy.Ships.Count + " 艘 / " + ecells + " 格。");
            for (int i = 0; i < _enemyGear.Count; i++) Log("  敌方携带：" + _enemyGear[i].Value);
            for (int i = 0; i < _ctx.Intel.Count; i++) Log(_ctx.Intel[i]);
            Status(StatusLine());
            Hint("点敌方格子开火；弹药打完仍未全歼＝☆撤退。");
            BattleActions();
            Paint();
        }

        // 精英场的敌方装备：两件（一件加强、一件骚扰），图标沿用藏品/技能那套，效果写进 tooltip
        void RollEnemyGear(List<int> fleet)
        {
            _enemyGear.Clear();
            _gearShipAdd = 0; _gearBudgetCut = 0; _gearExtraShot = 0; _gearFog = false;
            if (!_elite) return;

            int a = Program.Rng.Next(5);
            int b = (a + 1 + Program.Rng.Next(4)) % 5;   // 保证两件不重复
            ApplyEnemyGear(a, fleet);
            ApplyEnemyGear(b, fleet);
        }

        void ApplyEnemyGear(int kind, List<int> fleet)
        {
            string icon = ArtMap.Gear(kind);
            if (kind == 0)
            {
                _gearShipAdd += 2;
                fleet.Add(2);
                _enemyGear.Add(new KeyValuePair<string, string>(icon,
                    "敌·铁锚：多一艘 2 格舰"));
            }
            else if (kind == 1)
            {
                _gearBudgetCut += 2;
                _enemyGear.Add(new KeyValuePair<string, string>(icon,
                    "敌·雷达网：本场弹药预算 -2"));
            }
            else if (kind == 2)
            {
                _gearExtraShot = _gearExtraShot == 0 ? 4 : Math.Min(_gearExtraShot, 4);
                _enemyGear.Add(new KeyValuePair<string, string>(icon,
                    "敌·深水炸弹：每 4 回合敌方补一炮"));
            }
            else if (kind == 3)
            {
                _gearExtraShot = _gearExtraShot == 0 ? 6 : Math.Min(_gearExtraShot, 6);
                _enemyGear.Add(new KeyValuePair<string, string>(icon,
                    "敌·声呐：每 6 回合敌方补一炮"));
            }
            else
            {
                // 第五种（2026-11-25）：不再只是数值加减，而是直接针对一种玩法流派
                _gearFog = true;
                _enemyGear.Add(new KeyValuePair<string, string>(icon,
                    "敌·雾幕：我方侦察情报全部失效，技能与藏品都标不出敌舰"));
            }
        }

        // 战斗信息区两条带子：我方藏品（左，自家海域标题旁）+ 敌方装备（敌方海域标题旁）
        void RefreshBattleStrips()
        {
            PlayerRelics.Children.Clear();
            int shown = 0;
            for (int i = 0; i < _run.Relics.Count && i < 8; i++)
            {
                Image ic = Art.Icon(ArtMap.Relic(_run.Relics[i]), 46,
                    RelicPool.Name(_run.Relics[i]) + "\n" + RelicPool.Desc(_run.Relics[i]));
                if (ic == null) continue;
                ic.Margin = new Thickness(0, 0, 6, 0);
                RelicType rt = _run.Relics[i];
                ic.Cursor = Cursors.Hand;
                ic.MouseLeftButtonUp += delegate { RelicToast(rt, RelicPool.Desc(rt)); };
                PlayerRelics.Children.Add(ic);
                shown++;
            }
            if (_run.Relics.Count > shown)
                PlayerRelics.Children.Add(new TextBlock
                {
                    Text = "+" + (_run.Relics.Count - shown),
                    FontSize = 11.5,
                    Foreground = Br(143, 163, 166),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 0, 0, 0)
                });

            EnemyGear.Children.Clear();
            for (int i = 0; i < _enemyGear.Count; i++)
            {
                Image ic = Art.Icon(_enemyGear[i].Key, 36, _enemyGear[i].Value);
                if (ic != null) { ic.Margin = new Thickness(0, 0, 6, 0); EnemyGear.Children.Add(ic); }
                EnemyGear.Children.Add(new TextBlock
                {
                    Text = _enemyGear[i].Value.Length > 0 ? _enemyGear[i].Value.Split('：')[0].Replace("敌·", "") : "",
                    FontSize = 12,
                    Foreground = Br(214, 146, 110),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0),
                    ToolTip = _enemyGear[i].Value
                });
            }
        }

        // ===== BOSS 说话：全屏红字，2.5 秒后自己退场 =====
        DispatcherTimer _bossSayTimer;

        // 演出节流（2026-11-26）：命中 / 沉船 / 回合三类台词，一场最多 4 次，两次至少隔 2 回合。
        // 同一回合内的追加炮（双联炮、快速装填、连环炮）因此只弹第一次。阶段台词不受此限。
        bool BossSayAllowed()
        {
            if (_bossSayCount >= 4) return false;
            if (_turn - _bossSayLastTurn < 2) return false;
            _bossSayCount++;
            _bossSayLastTurn = _turn;
            return true;
        }

        // 阶段变化必须看得见：不走次数上限，但仍刷新间隔，避免紧接着再来一条
        void BossSayForce(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _bossSayLastTurn = _turn;
            BossSpeak(line);
        }

        void BossSpeak(string line)
        {
            if (string.IsNullOrEmpty(line) || _tutMode) return;
            // 说话的是谁就挂谁的立绘与名字：守锚者、记录员、岑不再是同一张"红字"
            BossInfo bi = _bossKind != BossKind.None ? BossBook.Of(_bossKind) : null;
            BossSayWho.Text = bi != null ? bi.FullName : "守 锚 者";
            if (bi != null)
            {
                BitmapImage bmp = Art.Load(ArtMap.BossPortrait(_bossKind));
                if (bmp != null) { BossSayPortrait.Source = bmp; BossSayPortrait.Visibility = Visibility.Visible; }
                else BossSayPortrait.Visibility = Visibility.Collapsed;
            }
            else BossSayPortrait.Visibility = Visibility.Collapsed;
            BossSayText.Text = "「" + line + "」";
            BossSayLayer.Visibility = Visibility.Visible;
            BossSayLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            if (_bossSayTimer == null)
            {
                _bossSayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
                _bossSayTimer.Tick += (a, b) => HideBossSay();
            }
            _bossSayTimer.Stop();
            _bossSayTimer.Start();
        }

        void HideBossSay()
        {
            if (_bossSayTimer != null) _bossSayTimer.Stop();
            if (BossSayLayer.Visibility != Visibility.Visible) return;
            DoubleAnimation fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(300));
            fade.Completed += (a, b) => { BossSayLayer.Visibility = Visibility.Collapsed; };
            BossSayLayer.BeginAnimation(OpacityProperty, fade);
        }

        // A5：闪烁颜色按结果分档（2 击沉 / 1 命中 / 0 未中 / -1 重复格）
        static Color FlashColor(int result)
        {
            if (result == 2) return Color.FromRgb(214, 178, 96);
            if (result == 1) return Color.FromRgb(226, 90, 80);
            if (result == 0) return Color.FromRgb(80, 130, 150);
            return Color.FromRgb(60, 72, 78);
        }

        // ===== A2：战报卡 =====
        void ReportRow(string label, string value)
        {
            Grid row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock l = new TextBlock { Text = label, Foreground = Br(120, 150, 158), FontSize = 13 };
            TextBlock v = new TextBlock { Text = value, Foreground = Br(214, 228, 232), FontSize = 13 };
            Grid.SetColumn(l, 0);
            Grid.SetColumn(v, 1);
            row.Children.Add(l);
            row.Children.Add(v);
            ReportBody.Children.Add(row);
        }

        // 战报标题：全歼时在左边盖评级印章（1/2/3 颗星）；撤退/覆没没有印章，退回纯文字
        UIElement ReportHeader()
        {
            TextBlock tb = new TextBlock
            {
                Text = _repTitle,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Br(213, 222, 222),
                VerticalAlignment = VerticalAlignment.Center
            };

            Image stamp = _repStars > 0 ? Art.Icon(ArtMap.Small(ArtMap.Stamp(_repStars)), 42) : null;
            if (stamp == null)
            {
                tb.Margin = new Thickness(0, 0, 0, 10);
                return tb;
            }

            stamp.VerticalAlignment = VerticalAlignment.Center;
            stamp.Margin = new Thickness(0, 0, 10, 0);
            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 10)
            };
            sp.Children.Add(stamp);
            sp.Children.Add(tb);
            return sp;
        }

        void ShowReport()
        {
            // 战场层那份（自检要读 ReportCard.Visibility）照旧填
            ReportTitle.Text = _repTitle;
            ReportBody.Children.Clear();
            for (int i = 0; i < _repRows.Count; i++) ReportRow(_repRows[i].Key, _repRows[i].Value);

            // 结算在面板层展示时，再把同一份数据画进 PanelBody，战报与三选一同屏
            if (!IsPanelPhase()) return;
            PanelBody.Children.Add(ReportHeader());
            for (int i = 0; i < _repRows.Count; i++)
            {
                Grid g = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                TextBlock k = new TextBlock { Text = _repRows[i].Key, Foreground = Br(143, 163, 166), FontSize = 13 };
                TextBlock v = new TextBlock { Text = _repRows[i].Value, Foreground = Br(200, 214, 214), FontSize = 13, TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(v, 1);
                g.Children.Add(k); g.Children.Add(v);
                PanelBody.Children.Add(g);
            }
        }

        // ===== A7：事件 / 交易的卡片 =====
        void ClearCards() { CardPanel.Children.Clear(); }

        Border Card(string title, string body, string foot, Action act, bool enabled = true)
        {
            // 不期而遇已经改成全屏插画页，卡片只当"文字块 + 按钮"用，不再画外框
            bool flat = _phase == Phase.Event;
            Border card = new Border
            {
                Width = flat ? double.NaN : 520,   // 事件/交易是"舞台卡"，够宽才装得下选项按钮
                Margin = new Thickness(0, 0, 10, 8),
                Padding = flat ? new Thickness(0, 0, 0, 0) : new Thickness(12, 10, 12, 10),
                CornerRadius = new CornerRadius(4),
                Background = flat ? Brushes.Transparent : (enabled ? Br(16, 32, 38) : Br(18, 22, 26)),
                BorderBrush = flat ? Brushes.Transparent : (enabled ? Br(42, 74, 82) : Br(34, 40, 44)),
                BorderThickness = flat ? new Thickness(0) : new Thickness(1),
                Cursor = enabled ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow
            };
            if (flat) card.HorizontalAlignment = HorizontalAlignment.Left;

            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = enabled ? Br(126, 227, 208) : Br(110, 124, 128),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            });
            sp.Children.Add(new TextBlock
            {
                Text = body,
                FontSize = 12,
                Foreground = enabled ? Br(180, 198, 202) : Br(104, 116, 120),
                TextWrapping = TextWrapping.Wrap
            });
            // 收益行不重复显示：它已经是卡片里"接受"按钮的文字（见 CardAccept）
            card.Child = sp;
            card.Tag = sp;   // CardOpt 靠它找到卡片内部的 StackPanel
            _stageAct = act; _stageEnabled = enabled; _stageFoot = foot;

            if (enabled)
            {
                card.MouseEnter += (s, e) => card.BorderBrush = Br(126, 227, 208);
                card.MouseLeave += (s, e) => card.BorderBrush = Br(42, 74, 82);
                card.MouseLeftButtonUp += (s, e) => { Sfx.Play("click"); act(); };
            }
            (IsPanelPhase() ? (Panel)PanelBody : CardPanel).Children.Add(card);
            _stageCard = card;
            return card;
        }

        // 卡里两个按钮：接受（用卡片自己的收益文案）+ 放弃。整张卡仍然可点，等于接受。
        void CardAccept()
        {
            if (_stageAct != null) CardOpt(_stageFoot, _stageAct, _stageEnabled);
        }

        void CardOpt(string text, Action act, bool enabled = true)
        {
            if (_stageCard == null) return;
            StackPanel sp = _stageCard.Tag as StackPanel;
            if (sp == null) return;
            Button b = Btn(text, act, null, enabled, sp);
            b.Margin = new Thickness(0, 12, 8, 0);
            b.HorizontalAlignment = HorizontalAlignment.Left;
        }

        string ResultText(int r)
        {
            if (r == -1) return "这一格已经打过了";
            if (r == 0) return "未中";
            if (r == 1) return "命中";
            return "击沉！";
        }

        void BattleActions()
        {
            ClearActions();
            for (int i = 0; i < _run.Skills.Count; i++)
            {
                int idx = i;
                SkillType sk = _run.Skills[i];
                Btn("技能·" + SkillPool.Name(sk),
                    () => UseSkill(idx),
                    SkillPool.Desc(sk) + "\n永久消耗：用掉即从技能栏消失，之后任何一场都不会恢复。",
                    true, null, ArtMap.Skill(sk));
            }
            for (int i = 0; i < _run.Shells.Count; i++)
            {
                ShellData s = _run.Shells[i];
                int idx = i;
                Btn((_shellSel == i ? "▶ " : "") + s.Name + " " + s.CurrentAmmo, () =>
                {
                    _shellSel = (_shellSel == idx) ? -1 : idx;
                    BattleActions();
                    Hint(_shellSel >= 0 ? "已选 " + s.Name + "：点敌方格子开火。" : "已切回普通炮。");
                }, s.Desc + "\n本场剩 " + s.CurrentAmmo + " 发（每场战斗自动回满）；用这种炮弹开火也占 1 发弹药预算。",
                    true, null, ArtMap.Shell(s.Type));
            }
            if (HardNode())
                Btn("死战（不能撤退）", () => { }, "BOSS、航程终点与归墟海沟都不允许撤退：要么打完，要么全灭。", false);
            else
                Btn("撤退", () =>
                {
                    if (!_over) FinishBattle(BattleOutcome.Retreated);
                }, "立刻结束本场：按已击沉的比例拿一点赏金，评级记 ☆。");
        }

        void UseSkill(int idx)
        {
            if (_over || idx < 0 || idx >= _run.Skills.Count) return;
            SkillType t = _run.Skills[idx];
            if (_tutMode && t == SkillType.Radar) { _ctx.CursorX = 5; _ctx.CursorY = 3; }  // 教程固定在 F4 上侦察
            SkillPool.Use(t, _ctx);
            if (_gearFog) _ctx.ClearIntel();   // 敌·雾幕：扫得再准也标不上
            Sfx.Play("skill");
            if (_ctx.Intel.Count > 0) Log("  " + _ctx.Intel[_ctx.Intel.Count - 1].Trim());
            if (_gearFog) Log("  [敌·雾幕] 情报被海雾吞掉了，敌盘上不会留下记号。");
            // 技能是永久消耗品（2026-11-25 定）：用掉即从技能栏消失，之后任何一场都不会恢复
            _run.Skills.RemoveAt(idx);
            Log("  「" + SkillPool.Name(t) + "」已永久消耗。");
            RefreshBattleStrips();
            Paint();
            Status(StatusLine());
            if (_tutMode) { TutAfterSkill(); return; }
            BattleActions();
            if (_enemy.ShipsAlive <= 0) FinishBattle(BattleOutcome.Cleared);
        }

        void FireAt(int x, int y)
        {
            if (_over) return;

            if (_tutMode && _tutTargetX >= 0 && (x != _tutTargetX || y != _tutTargetY))
            {
                // 教程与正片同口径：点错格照样花一发预算（正片里没有黄框）
                _shots++;
                _ctx.ShotsUsed++;
                Sfx.Play("miss");
                Log("炮击 " + Program.Col(x) + (y + 1) + "：点错格，这一发照样算预算。");
                if (_ctx.ShotsUsed >= _ctx.Budget - 1)
                {
                    _ctx.ShotsUsed = 0;
                    Log("（教学：预算快见底，这里帮你补满；正片里到这一步就是 ☆ 撤退了。）");
                }
                RefreshBattleStrips();
                Status(StatusLine());
                Hint("教程这一步先点 " + Program.Col(_tutTargetX) + (_tutTargetY + 1) + "（黄色 * 那格）。正片里没有黄框，点错就白花一发。");
                return;
            }

            if (_freeShots > 0)
            {
                _freeShots--;
                Sfx.Play("fire");
                int r0 = _enemy.Attack(x, y);
                SalvoFx(x, y, 0);
                FxShot(_eCells[x, y], r0, false, ShotFlightMs);   // 落点反馈等炮弹飞到再起
                Log("  [双联炮] 追加 " + Program.Col(x) + (y + 1) + "：" + ResultText(r0));
                AfterShot(r0, ShotFlightMs);
                return;
            }

            if (_shots >= _ctx.Budget) { FinishBattle(BattleOutcome.Retreated); return; }
            if (_enemy.Hit[y, x] || _enemy.Miss[y, x]) { Hint("这一格已经打过了，换一格。"); return; }
            if (IsBlocked(x, y))
            {
                _shots++;
                _ctx.ShotsUsed++;
                Sfx.Play("miss");
                Log("炮击 " + Program.Col(x) + (y + 1) + "：封锁区，炮弹被压在海床上。");
                if (_shots >= _ctx.Budget) { FinishBattle(BattleOutcome.Retreated); return; }
                RefreshBattleStrips();
                Status(StatusLine());
                Hint("灰色 ▨ 是封锁区，打不进去（照样花一发）。绕开它——它每个绝活还会再钉死一格。");
                return;
            }

            Sfx.Play("fire");
            int result;   // 普通炮 / 炮弹两种分支都要赋值
            // 弹药打光只是“本场用完”，炮弹本身永久保留，下一场自动回满
            if (_shellSel >= 0 && _shellSel < _run.Shells.Count && _run.Shells[_shellSel].CurrentAmmo <= 0) _shellSel = -1;
            if (_shellSel >= 0 && _shellSel < _run.Shells.Count)
            {
                ShellData sh = _run.Shells[_shellSel];
                result = ShellPool.Fire(sh.Type, _enemy, x, y);
                sh.CurrentAmmo--;
                Log("炮击 " + Program.Col(x) + (y + 1) + "（" + sh.Name + "）：" + ResultText(result) + "（剩 " + sh.CurrentAmmo + "）");
                if (sh.CurrentAmmo <= 0)
                {
                    Log("  " + sh.Name + " 本场用完了，下一场战斗恢复满弹。");
                    _shellSel = -1;
                }
            }
            else
            {
                result = _enemy.Attack(x, y);
                Log("炮击 " + Program.Col(x) + (y + 1) + "：" + ResultText(result));
            }
            _shots++;
            _ctx.ShotsUsed = _shots;
            SalvoFx(x, y, 0);                                    // 所有在役舰沿抛物线打出炮弹
            FxShot(_eCells[x, y], result, false, ShotFlightMs);  // A5：炮弹落地那一刻这一格才炸（按命中档位演出）
            AfterShot(result, ShotFlightMs);
        }

        // 炮弹飞行时长：落点闪光 / 震屏 / 音效都从这一刻起算，弹没到不炸
        const int ShotFlightMs = 240;     // 我方：抛物线吊射
        const int EnemyFlightMs = 200;    // 敌方：从它海域边缘打过来

        void AfterShot(int result, int atMs = 0)
        {
            // 连击：命中数一路累加，音高跟着升；打空就断掉重来（升调变体由 hit.wav 重采样得到）
            if (result >= 1) _hitStreak++;
            else _hitStreak = 0;
            double bump = 0.95 + Math.Min(_hitStreak, 6) * 0.045;

            // 声音跟画面同一个 Delay：炮响 → 炮弹飞 atMs → 落地"一顿"，命中才砸得下去
            // 分层与连杀递进在 Mix 里排队（击沉第 2 艘起逐级加 sting）
            if (result == 2) Mix.Sink(atMs, bump);
            else if (result == 1) Mix.Hit(_hitStreak, atMs, bump);
            else if (result == 0) Mix.Miss(atMs);

            if (_boss && !_tutMode)
            {
                string line = BossBook.Bark(_bossKind, result == 2 ? "sink" : (result == 1 ? "hit" : "miss"), _turn);
                if (!string.IsNullOrEmpty(line))
                {
                    Narrate("「" + line + "」");            // 台词始终进日志
                    if (BossSayAllowed()) BossSpeak(line);  // 全屏演出受节流
                }
            }

            if (_tutMode) { TutAfterShot(result); return; }

            if (_run.Relics.Contains(RelicType.ChainGun) && _shots > 0 && _shots % 3 == 0) ChainExtra();

            if (!_twinUsed && result >= 1 && _run.Relics.Contains(RelicType.TwinCannon))
            {
                _twinUsed = true;
                _freeShots = 2;
                Log("  [双联炮] 首次命中，可免费追加 2 格。");
                RelicToast(RelicType.TwinCannon, "首次命中触发：本场追加 2 次免费炮击");
            }

            if (result == 2 && _run.Relics.Contains(RelicType.TorpedoTube) && _torpGold < 90)
            {
                _torpGold += 30;
                Log("  [鱼雷管] 击沉赏金 +30（本场累计 " + _torpGold + "）。");
                RelicToast(RelicType.TorpedoTube, "击沉赏金 +30（本场累计 " + _torpGold + "）");
            }

            if (_boss && _bossKind == BossKind.Zero && result == 2 && _enemy.ShipsAlive > 0 && _zeroSpawns < 2)
            {
                _zeroSpawns++;
                Log("  [零号] 起锚：沉船又站了起来（本场第 " + _zeroSpawns + " 次）");
                SpawnAnchorling();
                // 起锚的声：铁链收紧、锚从海床里被拔起来。原来是预警音，语义不对。
                Sfx.Play("anchor_chain", 0.9);
            }

            if (_enemy.ShipsAlive <= 0) { FinishBattle(BattleOutcome.Cleared); return; }
            if (_shots >= _ctx.Budget) { FinishBattle(BattleOutcome.Retreated); return; }
            if (_boss && !_adjutantDone && _enemy.ShipsAlive == 1) AdjutantBreak();

            // 守锚者二阶段：剩余格数过半时进入暴走；岑在残血时再进三阶段
            if (_boss && _bossPhase == 1)
            {
                int totalCells = EnemyTotalCells();
                int remain = totalCells - CountHits(_enemy);
                if (remain * 2 <= totalCells) EnterBossPhaseTwo();
            }
            else if (_bossKind == BossKind.Cen && _bossPhase == 2)
            {
                int totalCells = EnemyTotalCells();
                int remain = totalCells - CountHits(_enemy);
                if (remain * 4 <= totalCells) EnterBossPhaseThree();
            }

            bool extra = result >= 1 && _run.Relics.Contains(RelicType.FastReload);
            if (extra) { Log("  [快速装填] 本回合追加一炮（敌方不行动）。"); RelicToast(RelicType.FastReload, "本回合追加一炮，敌方不行动"); }
            else EnemyTurn();

            if (_over) return;
            Paint();
            BattleActions();
            Status(StatusLine());
        }

        void ChainExtra()
        {
            for (int t = 0; t < 200; t++)
            {
                int x = Program.Rng.Next(Program.Size), y = Program.Rng.Next(Program.Size);
                if (_enemy.Hit[y, x] || _enemy.Miss[y, x]) continue;
                int r = _enemy.Attack(x, y);
                SalvoFx(x, y, 180);
                FxShot(_eCells[x, y], r, false, 180 + ShotFlightMs);
                Log("  [连环炮] 追加炮击 " + Program.Col(x) + (y + 1) + "：" + ResultText(r));
                RelicToast(RelicType.ChainGun, "每 3 发触发：随机追加一次炮击");
                return;
            }
        }

        void EnemyTurn()
        {
            int enemyAt = 210 + ShotFlightMs;   // 等我这发炮弹落地炸完，对面再开火，一炮一炮分得清
            Sfx.PlayAfter("enemy_fire", enemyAt);
            AimPulse(enemyAt - 120);             // 先在我方海域外圈亮一下红框：它在瞄我
            int bx, by;
            DensityAI.PickBest(_player, out bx, out by);
            int r = _player.Attack(bx, by);
            EnemySalvoFx(bx, by, enemyAt);      // 敌方只从海域边缘画，不泄露舰位
            FxShot(_pCells[bx, by], r, true, enemyAt + EnemyFlightMs);
            if (r == 0) Sfx.PlayAfter("miss", enemyAt + EnemyFlightMs + 70, 0.8);
            Log("敌方炮击 " + Program.Col(bx) + (by + 1) + "：" + ResultText(r));
            if (r >= 1) TrackPlayerHit(bx, by, enemyAt + EnemyFlightMs + 85);
            if (r == 2 && _boss)
            {
                string l2 = BossBook.Bark(_bossKind, "playerSunk", _turn);
                Log("  「" + l2 + "」");
                if (BossSayAllowed()) BossSpeak(l2);
            }
            _turn++;
            if (_boss && _turn % 3 == 0 && _turn % GameConfig.BossTurnGap != 0)
            {
                string l3 = BossBook.Bark(_bossKind, "turn", _turn);
                Log("  「" + l3 + "」");
                if (BossSayAllowed()) BossSpeak(l3);
            }
            int bossGap = _bossPhase >= 3 ? GameConfig.BossTurnGap3 : (_bossPhase >= 2 ? GameConfig.BossTurnGap2 : GameConfig.BossTurnGap);
            if (_boss && _turn % bossGap == 0) BossSpecial();

            // 精英装备「补炮」：按装备写的间隔，敌方在同一回合多打一炮
            if (_gearExtraShot > 0 && _turn % _gearExtraShot == 0 && !_over)
            {
                int ex, ey;
                DensityAI.PickBest(_player, out ex, out ey);
                int er = _player.Attack(ex, ey);
                if (er >= 0)
                {
                    FxShot(_pCells[ex, ey], er, true, 460 + ShotFlightMs + EnemyFlightMs);
                    Log("  [敌方装备] 补射 " + Program.Col(ex) + (ey + 1) + "：" + ResultText(er));
                    if (er >= 1) TrackPlayerHit(ex, ey, 460 + ShotFlightMs + EnemyFlightMs + 85);
                    if (_player.ShipsAlive <= 0) { FinishBattle(BattleOutcome.Wiped); return; }
                }
            }

            if (_player.ShipsAlive <= 0) FinishBattle(BattleOutcome.Wiped);
        }

        void TrackPlayerHit(int x, int y, int atMs = 330)
        {
            Sfx.PlayAfter("damage", atMs);   // 跟敌炮落点同一个节拍
            _hitsOnPlayer.Add(new P(x, y));
            int idx = -1;
            for (int i = 0; i < _player.Ships.Count; i++)
                if (ShipHas(_player.Ships[i], x, y)) { idx = i; break; }
            if (idx < 0) return;

            int k = _ctx.RepairK;
            if (k <= 0) return;

            int c;
            if (!_hitCount.TryGetValue(idx, out c)) c = 0;
            c++;
            _hitCount[idx] = c;
            if (c % k != 0) return;

            ShipInfo s = _player.Ships[idx];
            for (int j = 0; j < _hitsOnPlayer.Count; j++)
            {
                P p = _hitsOnPlayer[j];
                if (!ShipHas(s, p.X, p.Y)) continue;
                if (!_player.Hit[p.Y, p.X]) continue;
                _player.Hit[p.Y, p.X] = false;
                if (s.Sunk) { s.Sunk = false; _player.ShipsAlive++; }
                _hitsOnPlayer.RemoveAt(j);
                Log("  [修复舰] 恢复了 " + Program.Col(p.X) + (p.Y + 1) + " 的损伤。");
                return;
            }
        }

        static bool ShipHas(ShipInfo s, int x, int y)
        {
            for (int i = 0; i < s.Cells.Count; i++)
                if (s.Cells[i].X == x && s.Cells[i].Y == y) return true;
            return false;
        }

        // BOSS 只剩 1 艘：副官给一次破绽（叙事 + 一条真实情报，不再额外改数值）
        void AdjutantBreak()
        {
            _adjutantDone = true;
            for (int i = 0; i < Narrative.AdjutantFinal.Length; i++) Narrate(Narrative.AdjutantFinal[i]);
            for (int i = 0; i < _enemy.Ships.Count; i++)
            {
                ShipInfo s = _enemy.Ships[i];
                if (s.Sunk) continue;
                Log("  [副官] 旗舰在第 " + (s.Cells[0].Y + 1) + " 行。");
                break;
            }
        }

        void BossSpecial()
        {
            // 绝活的声是钟：船底那口钟替它报时。比预警音更贴"锚"这条线，也更不容易和受击混淆。
            Sfx.Play("anchor_bell", 0.85);
            // 招式按「本场第几次绝活」轮换：间隔被阶段缩短后仍必须换招
            // （原来用 _turn / 8 推招式号，间隔缩到 3/2 之后就变成同一招连发）
            _bossSpecialCount++;
            int pattern = ((_bossSpecialCount - 1) % 3) + 1;
            // 2026-11-25：每个 BOSS 一套独立绝活，档案见 Game/BossBook.cs
            switch (_bossKind)
            {
                case BossKind.Scribe: ScribeSpecial(pattern); break;
                case BossKind.Cen: CenSpecial(pattern); break;
                case BossKind.Zero: ZeroSpecial(pattern); break;
                default: IronSpecial(pattern); break;
            }
            if (_bossPhase >= 2) HitRandomPlayerCell();   // 暴走后每招再多压一格
            if (_player.ShipsAlive <= 0) FinishBattle(BattleOutcome.Wiped);
        }

        // 记录员 · 倒写者：改写你的情报和经济。火力不强，但会把你最依赖的东西拿走。
        void ScribeSpecial(int pattern)
        {
            // 独有机制：每次绝活都「倒写」一格进度（不是只有第 1 招）
            BossMendEnemyCell();
            if (pattern == 1)
            {
                Log("  [记录员] 倒写：修复 1 格，你的情报记号被整页撕掉");
                HitRandomPlayerCell();
                _ctx.ClearIntel();
            }
            else if (pattern == 2)
            {
                Log("  [记录员] 涂改：情报记号全部作废，我方预算 -2");
                _ctx.ClearIntel();
                _ctx.Budget -= 2;
                if (_ctx.Budget < 0) _ctx.Budget = 0;
            }
            else
            {
                Log("  [记录员] 焚稿：随机 3 格，金币 -50");
                for (int i = 0; i < 3; i++) HitRandomPlayerCell();
                _run.Gold = Math.Max(0, _run.Gold - 50);
            }
        }

        // 岑 · 起锚者：海沟终点。召唤新舰拖长战斗，十字齐射压制，残血进入三阶段。
        void CenSpecial(int pattern)
        {
            if (pattern == 1)
            {
                Log("  [岑] 锚生体：敌阵新长出一艘 2 格舰");
                SpawnAnchorling();
                HitRandomPlayerCell();
            }
            else if (pattern == 2)
            {
                Log("  [岑] 潮汐：整行加整列的十字齐射");
                int row = Program.Rng.Next(Program.Size);
                int col = Program.Rng.Next(Program.Size);
                for (int x = 0; x < Program.Size; x++)
                {
                    if (_player.Hit[row, x] || _player.Miss[row, x]) continue;
                    int r = _player.Attack(x, row);
                    FxShot(_pCells[x, row], r, true, 480 + ShotFlightMs);
                    if (r >= 1) TrackPlayerHit(x, row, 480 + ShotFlightMs + 85);
                }
                for (int y = 0; y < Program.Size; y++)
                {
                    if (y == row) continue;
                    if (_player.Hit[y, col] || _player.Miss[y, col]) continue;
                    int r = _player.Attack(col, y);
                    FxShot(_pCells[col, y], r, true, 480 + ShotFlightMs);
                    if (r >= 1) TrackPlayerHit(col, y, 480 + ShotFlightMs + 85);
                }
            }
            else
            {
                Log("  [岑] 归墟：修复 2 格，我方预算 -3");
                BossMendEnemyCell();
                BossMendEnemyCell();
                _ctx.Budget -= 3;
                if (_ctx.Budget < 0) _ctx.Budget = 0;
                HitRandomPlayerCell();
            }
        }

        // 锚生体：在敌阵的空位上长出一艘新的 2 格舰。
        // 只挑没打过的格子长（长在 Miss 格上会让那格永远打不中），长出来就把旧情报抹掉。
        // 第 12 号独有：封锁区。只落在空格上（不盖舰、不盖已打过的格）
        void SeedBlocked(int count)
        {
            for (int t = 0; t < 240 && count > 0; t++)
            {
                int x = Program.Rng.Next(Program.Size), y = Program.Rng.Next(Program.Size);
                if (_enemy.Ship[y, x] || _enemy.Hit[y, x] || _enemy.Miss[y, x]) continue;
                if (!_blocked.Add(y * Program.Size + x)) continue;
                count--;
            }
        }

        bool IsBlocked(int x, int y) { return _blocked.Contains(y * Program.Size + x); }

        void SpawnAnchorling()
        {
            for (int t = 0; t < 300; t++)
            {
                bool horiz = Program.Rng.Next(2) == 0;
                int x = Program.Rng.Next(Program.Size), y = Program.Rng.Next(Program.Size);
                int dx = horiz ? 1 : 0, dy = horiz ? 0 : 1;
                int x2 = x + dx, y2 = y + dy;
                if (x2 >= Program.Size || y2 >= Program.Size) continue;
                if (_enemy.Ship[y, x] || _enemy.Ship[y2, x2]) continue;
                if (_enemy.Hit[y, x] || _enemy.Hit[y2, x2]) continue;
                if (_enemy.Miss[y, x] || _enemy.Miss[y2, x2]) continue;

                ShipInfo s = new ShipInfo { Length = 2 };
                s.Cells.Add(new 海战棋肉鸽.Point(x, y));
                s.Cells.Add(new 海战棋肉鸽.Point(x2, y2));
                _enemy.Ships.Add(s);
                _enemy.Ship[y, x] = true;
                _enemy.Ship[y2, x2] = true;
                _enemy.ShipsAlive++;
                if (_ctx.Mark != null) { _ctx.Mark[y, x] = false; _ctx.Mark[y2, x2] = false; }
                if (_ctx.Seen != null) { _ctx.Seen[y, x] = false; _ctx.Seen[y2, x2] = false; }
                Log("  [岑] " + Program.Col(x) + (y + 1) + " 附近的海面鼓起一截新的锚链：敌舰 +1 艘。");
                return;
            }
            Log("  [岑] 锚生体找不到落脚的地方，改为随机炮击 1 格。");
            HitRandomPlayerCell();
        }

        // 第 12 号：航路封锁型
        void IronSpecial(int pattern)
        {
            if (pattern == 1)
            {
                Log("  [第12号] 深水炮击：随机 2 格");
                for (int i = 0; i < 2; i++) HitRandomPlayerCell();
            }
            else if (pattern == 2)
            {
                Log("  [第12号] 全行齐射：一整行");
                int row = Program.Rng.Next(Program.Size);
                for (int x = 0; x < Program.Size; x++)
                {
                    if (_player.Hit[row, x] || _player.Miss[row, x]) continue;
                    int r = _player.Attack(x, row);
                    FxShot(_pCells[x, row], r, true, 480 + ShotFlightMs);
                    if (r >= 1) TrackPlayerHit(x, row, 480 + ShotFlightMs + 85);
                }
            }
            else
            {
                Log("  [第12号] 鱼雷幕：随机 3 格，我方预算 -2");
                for (int i = 0; i < 3; i++) HitRandomPlayerCell();
                _ctx.Budget -= 2;
                if (_ctx.Budget < 0) _ctx.Budget = 0;
            }
            // 封锁推进：每放一次绝活，再钉死一格（上限 6 格）
            if (_blocked.Count < 6)
            {
                int before = _blocked.Count;
                SeedBlocked(1);
                if (_blocked.Count > before) Log("  [第12号] 封锁推进：又钉死一格（当前 " + _blocked.Count + " 格）");
            }
        }

        // 零号：消耗型。核心是「起锚」——把自己身上的弹孔拉回去，逼玩家尽快集火。
        void ZeroSpecial(int pattern)
        {
            if (pattern == 1)
            {
                Log("  [零号] 起锚：锚链回卷，修复自己的弹孔");
                BossMendEnemyCell();
                HitRandomPlayerCell();
            }
            else if (pattern == 2)
            {
                Log("  [零号] 舰桥齐射：一整列，外加 1 格");
                int col = Program.Rng.Next(Program.Size);
                for (int y = 0; y < Program.Size; y++)
                {
                    if (_player.Hit[y, col] || _player.Miss[y, col]) continue;
                    int r = _player.Attack(col, y);
                    FxShot(_pCells[col, y], r, true, 480 + ShotFlightMs);
                    if (r >= 1) TrackPlayerHit(col, y, 480 + ShotFlightMs + 85);
                }
                HitRandomPlayerCell();
            }
            else
            {
                Log("  [零号] 钟鸣：随机 2 格，我方预算 -3");
                for (int i = 0; i < 2; i++) HitRandomPlayerCell();
                _ctx.Budget -= 3;
                if (_ctx.Budget < 0) _ctx.Budget = 0;
            }
        }

        // 修复"伤得最重但还没沉"的那艘敌舰的一格。修过的格子会恢复成未命中状态，
        // 如果之前有情报 ◆ 标着它，玩家能直接看出"这一格要重打"。
        void BossMendEnemyCell()
        {
            ShipInfo best = null;
            int bestHits = 0;
            for (int i = 0; i < _enemy.Ships.Count; i++)
            {
                ShipInfo s = _enemy.Ships[i];
                if (s.Sunk) continue;
                int h = 0;
                for (int j = 0; j < s.Cells.Count; j++) if (_enemy.Hit[s.Cells[j].Y, s.Cells[j].X]) h++;
                if (h > bestHits) { bestHits = h; best = s; }
            }
            if (best == null || bestHits == 0)
            {
                Log("  [零号] 起锚：没有弹孔可修，转为随机炮击 1 格");
                HitRandomPlayerCell();
                return;
            }
            for (int j = best.Cells.Count - 1; j >= 0; j--)
            {
                海战棋肉鸽.Point p = best.Cells[j];
                if (!_enemy.Hit[p.Y, p.X]) continue;
                _enemy.Hit[p.Y, p.X] = false;
                Log("  [零号] " + Program.Col(p.X) + (p.Y + 1) + " 的弹孔被拉了回去：这一格需要重新命中。");
                break;
            }
        }

        // 二阶段：半血暴走。记录员起雾，零号揭记忆，第 12 号加密炮击。
        void EnterBossPhaseTwo()
        {
            _bossPhase = 2;
            BossInfo bi = BossBook.Of(_bossKind);
            Log("—— " + bi.FullName + " 进入二阶段 ——");
            // 零号与第 12 号在这一刻才把"为什么"讲出来：四段进日志，
            // 红字只弹其中最该被看见的一句，避免整块演出把盘面盖住十秒。
            string[] two = BossPhaseTwoLines(_bossKind);
            if (two != null && two.Length > 0)
            {
                for (int i = 0; i < two.Length; i++) Narrate(two[i]);
                int keyLine = _bossKind == BossKind.Zero
                    ? Math.Min(2, two.Length - 1)
                    : Math.Min(1, two.Length - 1);
                BossSayForce(two[keyLine]);
            }
            else BossSayForce(bi.PhaseTwoLine);
            if (_bossKind == BossKind.Scribe)
            {
                _gearFog = true;
                _ctx.ClearIntel();
                Log("海雾压下来了。你的侦察再也标不上任何东西。");
            }
            // 阶段爆发的音：一面锣。原来先是借 hit3（命中升调变体，听感会被误读成"又打中一格"），
            // 后来临时用 damage 顶；现在换成低频更足的锣，局势翻面这件事才听得出来。
            Sfx.Play("anchor_gong", 0.9);
            Hint(bi.FullName + " 进入二阶段：额外攻击更频繁了，稳住。");
        }

        // 三阶段：只有岑。残血时她不再留着力气。
        void EnterBossPhaseThree()
        {
            _bossPhase = 3;
            BossInfo bi = BossBook.Of(_bossKind);
            Log("—— " + bi.FullName + " 进入三阶段 ——");
            BossSayForce(bi.PhaseThreeLine);
            // 三阶段比二阶段再重一档：同一面锣全音量，不再叠新的音色
            Sfx.Play("anchor_gong", 1.0);
            Hint("起锚者进入三阶段：炮击间隔再缩一半，别再拖了。");
        }

        void HitRandomPlayerCell()
        {
            for (int t = 0; t < 200; t++)
            {
                int x = Program.Rng.Next(Program.Size), y = Program.Rng.Next(Program.Size);
                if (_player.Hit[y, x] || _player.Miss[y, x]) continue;
                int r = _player.Attack(x, y);
                FxShot(_pCells[x, y], r, true, 480 + ShotFlightMs);
                if (r >= 1) TrackPlayerHit(x, y, 480 + ShotFlightMs + 85);
                return;
            }
        }

        static int CountHits(Board b)
        {
            int n = 0;
            for (int y = 0; y < Program.Size; y++)
                for (int x = 0; x < Program.Size; x++)
                    if (b.Hit[y, x]) n++;
            return n;
        }

        // ===== 结算 =====
        void FinishBattle(BattleOutcome outcome)
        {
            if (_over) return;
            _over = true;
            _outcome = outcome;
            HideBossSay();   // 打完立刻收掉全屏台词，别盖住战报

            int sunk = _enemy.Ships.Count - _enemy.ShipsAlive;
            int sunkCells = CountHits(_enemy);
            double u = _ctx.Budget <= 0 ? 1.0 : (double)_shots / _ctx.Budget;

            int stars = 0;
            if (outcome == BattleOutcome.Cleared) stars = u <= 0.70 ? 3 : (u <= 0.85 ? 2 : 1);
            _stars = stars;

            // 战后金币（2026-11-30）：全局固定基准，不随层数与击沉数变化，只叠星级和精英系数
            int baseGold = GameConfig.BattleBaseGold;
            int gold = 0;
            if (outcome == BattleOutcome.Cleared)
            {
                double coef = GameConfig.RatingCoefTenth(stars) / 100.0;
                if (_elite) coef *= 2.2;
                gold = (int)Math.Round(baseGold * coef);
                gold = gold * RelicPool.GoldModifier(_run) / 100;
            }
            else if (outcome == BattleOutcome.Retreated)
            {
                int total = EnemyTotalCells();
                gold = (int)Math.Round(baseGold * 0.50 * ((double)sunkCells / total));
            }
            gold += _torpGold;

            int hpCost = GameConfig.HpCost(stars, outcome, _run.Floor);
            _run.HP -= hpCost;
            _run.Gold += gold;
            if (_run.Gold > GameConfig.MaxGold) _run.Gold = GameConfig.MaxGold;

            // 战斗表现累计：评分要看你打得多好，而不只是你走到了第几层
            _run.BattleCount++;
            _run.SunkCellsTotal += sunkCells;
            if (outcome == BattleOutcome.Cleared) { _run.ClearCount++; _run.StarCount += stars; }
            if (outcome == BattleOutcome.Wiped) _run.WipeCount++;

            for (int i = 0; i < _run.Relics.Count; i++) RelicPool.ApplyEnd(_run.Relics[i], _run);

            Log("");
            Log("===== 战斗结束 =====");
            if (outcome == BattleOutcome.Cleared)
                Log("全歼！评级 " + GameConfig.StarText(stars) + "，用弹 " + _shots + "/" + _ctx.Budget
                    + "（" + (int)Math.Round(u * 100) + "%）。（第 " + _run.Floor + " 层）");
            else if (outcome == BattleOutcome.Retreated)
                Log("☆ 预算耗尽撤离：击沉 " + sunk + "/" + _enemy.Ships.Count + " 艘，" + sunkCells + " 格。");
            else
                Log("✕ 我方全舰覆没——重伤返航。舰队重新集结，但这一层没有战利品、没有名字。");

            if (gold > 0) Log("赏金 +" + gold + " 金。");
            if (hpCost > 0) Log("生命 -" + hpCost + "（现 " + _run.HP + "/" + _run.MaxHP + "）。");

            _dropName = "无";   // 先置默认值；下面真的掉了东西再覆盖
            // 精英必掉藏品，普通按星级概率掉（2026-11-27 下调为 40%/30%/20%）
            bool doDrop = outcome == BattleOutcome.Cleared
                && (_elite || Program.Rng.Next(100) < GameConfig.DropChance(stars, false));
            if (doDrop)
            {
                RelicType drop = _elite ? RandomRelicElite() : RandomRelicByFloor();
                Sfx.Play("relic");
                Log("战利品：「" + RelicPool.Name(drop) + "」（" + RelicPool.Desc(drop) + "）");
                _dropName = RelicPool.Name(drop);
                AddRelic(drop, 0);
            }

            // 名籍与沉银：精英战给完整的名字，普通战看运气
            if (outcome == BattleOutcome.Cleared)
            {
                if (_elite)
                {
                    _run.MemoryShards += 1;
                    Profile.AddName(Profile.NameAt(_run.MemoryShards - 1));
                    Log("你从锚音里收拢了一段完整的名字：「" + Profile.NameAt(_run.MemoryShards - 1) + "」。名籍 +1（现 " + _run.MemoryShards + "）。");
                }
                else if (Program.Rng.Next(100) < 40)
                {
                    _run.MemoryShards += 1;
                    Profile.AddName(Profile.NameAt(_run.MemoryShards - 1));
                    Log("锚音里浮出一个名字：「" + Profile.NameAt(_run.MemoryShards - 1) + "」。名籍 +1（现 " + _run.MemoryShards + "）。");
                }
                int crystal = _elite ? 20 : 8;
                _run.TideCrystal += crystal;
                Log("沉银 +" + crystal + "（本局累计 " + _run.TideCrystal + "）。");

                // BOSS 与隐藏 BOSS 的额外战利
                if (_boss)
                {
                    _run.TideCrystal += 20;
                    Log("锚链散了一地：沉银 +20。");
                }
                // 倒写名籍的净化：击败倒写者，诅咒变成正本
                if (_bossKind == BossKind.Scribe && RelicPool.Purify(_run, RelicType.CursedLog, RelicType.PureLog))
                {
                    _run.MemoryShards += 2;
                    Profile.AddName(Profile.NameAt(_run.MemoryShards - 1));
                    Log("倒写名籍上的字一个个扶正了。它变成「名籍正本」，名籍 +2。");
                }
            }

            _phase = Phase.Result;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面
            _revealEnemy = true;
            _rewardPicked = false;

            // A2 战报卡：标题 + 六行明细
            _repRows.Clear();
            string rate = outcome == BattleOutcome.Cleared ? ("全歼 " + GameConfig.StarText(stars))
                : (outcome == BattleOutcome.Retreated ? "☆ 撤退" : "✕ 覆没");
            _repTitle = "第 " + _run.Floor + " 层 · " + rate + (_elite ? " · 精英场" : "");
            _repStars = outcome == BattleOutcome.Cleared ? stars : 0;
            _repRows.Add(new KeyValuePair<string, string>("用弹", _shots + "/" + _ctx.Budget
                + "（" + (int)Math.Round(u * 100) + "%）"));
            _repRows.Add(new KeyValuePair<string, string>("击沉", sunk + "/" + _enemy.Ships.Count + " 艘 · "
                + sunkCells + "/" + EnemyTotalCells() + " 格"));
            string goldLine = "基础 " + baseGold;
            if (outcome == BattleOutcome.Cleared)
            {
                double coef = GameConfig.RatingCoefTenth(stars) / 100.0;
                if (_elite) coef *= 2.2;
                goldLine += " × " + coef.ToString("0.00") + " = " + gold;
            }
            else if (outcome == BattleOutcome.Retreated)
                goldLine += " × 0.50 × 击破比例 = " + gold;
            else
                goldLine += " → 0（覆没无赏金）";
            _repRows.Add(new KeyValuePair<string, string>("赏金", goldLine));
            int gm = RelicPool.GoldModifier(_run);
            if (gm != 100) _repRows.Add(new KeyValuePair<string, string>("金币系数", "×" + gm + "%"));
            if (_torpGold > 0) _repRows.Add(new KeyValuePair<string, string>("鱼雷管", "+" + _torpGold + " 金"));
            _repRows.Add(new KeyValuePair<string, string>("生命", (_run.HP - hpCost) + " → " + _run.HP
                + " / " + _run.MaxHP + (hpCost > 0 ? "（-" + hpCost + "）" : "（无损耗）")));
            _repRows.Add(new KeyValuePair<string, string>("战利品", _dropName));
            ShowReport();

            Status(StatusLine());
            Paint();
            ClearActions();

            if (outcome == BattleOutcome.Wiped || _run.HP <= 0)
            {
                Btn("继续", ContinueAfterBattle, "这一局结束，去看结算。");
                return;
            }

            Hint("三选一：修船 ／ 添船 ／ 加弹药，只能挑一样，选完自动进入下一步。");
            Btn("维修：生命 +2", () => PickReward("repair"),
                "把打坏的舱室补上，不超过生命上限。血满时选它没有收益。");
            Btn("招募：挑一艘舰（2–5 格）", () => ShowRecruitCandidates(),
                "三艘候选舰里挑一艘。成功率 2 格 100%、3 格 80%、4 格 60%、5 格 40%；失败拿不到，这次机会也算用掉。5 格舰只有四成概率出现在候选里。");
            Btn("补给：下一层起弹药 +2", () => PickReward("ammo"),
                "每层多 2 发，靠磨的打法更稳。");
            Btn("都不要，直接继续", ContinueAfterBattle, "放弃这次机会，马上推进到下一层或行商。");
        }

        // 战后三选一：只能选一次，选完直接推进
        void PickReward(string kind)
        {
            if (_rewardPicked) { Hint("这次已经选过了。"); return; }
            if (kind == "repair")
            {
                if (_run.HP >= _run.MaxHP) { Hint("生命已满，这一项现在没收益，换一个。"); return; }
                int before = _run.HP;
                _run.HP = Math.Min(_run.MaxHP, _run.HP + 2);
                Log("维修：生命 " + before + " → " + _run.HP + "。");
            }
            else if (kind == "recruit")
            {
                ShowRecruitCandidates();
                return;
            }
            else
            {
                _run.AmmoBonus += 2;
                Log("补给：下一场战斗弹药 +2（与休整的校准锚音叠加，打完一场就用掉）。");
            }
            _rewardPicked = true;
            Status(StatusLine());
            ContinueAfterBattle();
        }

        // 招募：抽舰入列。2/3/4 格保底三艘，另有 40% 概率多出一艘 5 格舰。
        // 出了 5 格基本就没人看 2/3/4，所以「拿不到 5 格」只在没出的那 60% 里发生。
        void ShowRecruitCandidates()
        {
            if (_rewardPicked) { Hint("这次已经选过了。"); return; }
            ClearActions();
            List<int> cand = new List<int> { 2, 3, 4 };
            if (Program.Rng.Next(100) < GameConfig.RecruitMaxChance)
            {
                cand.Add(GameConfig.RecruitMaxCells);
                Hint("这一批里有 2/3/4/5 四艘。成功率 100 / 80 / 60 / 40%，越大的越赌。");
            }
            else
            {
                Hint("这一批只有 2/3/4 三艘，5 格舰没赶上。成功率 100 / 80 / 60%，失败就拿不到。");
            }
            cand.Sort();
            for (int i = 0; i < cand.Count; i++)
            {
                int len = cand[i];
                int fail = GameConfig.RecruitFailChance(len);
                Btn("收下 " + Program.ShipName(len) + "（" + len + " 格，失败 " + fail + "%）", () => TakeRecruit(len),
                    len + " 格船体；编制 +" + len + " 格，舰队加 1 艘。失败率 " + fail
                    + "%，失败就拿不到这艘，这次机会也算用掉。");
            }
            Btn("都不要，直接继续", ContinueAfterBattle, "放弃这次招募，马上推进到下一层或行商。");
        }

        // 真正把某艘候选舰收进舰队（按钮和自检都走这里）。
        // 格数越大失败率越高；失败也照样把这次机会用掉，所以选 5 格是在赌。
        // forceRoll 只给自检用：>=0 时跳过随机，按这个掷点判。
        void TakeRecruit(int len, int forceRoll = -1)
        {
            if (_rewardPicked) { Hint("这次已经选过了。"); return; }
            int fail = GameConfig.RecruitFailChance(len);
            int roll = forceRoll >= 0 ? forceRoll : Program.Rng.Next(100);
            if (roll < fail)
            {
                _rewardPicked = true;
                Log("招募失败：「" + Program.ShipName(len) + "」（" + len + " 格）没谈成，这次机会用掉了。");
                Sfx.Play("click");
                Status(StatusLine());
                ContinueAfterBattle();
                return;
            }
            _rewardPicked = true;
            _run.CapBonus += len;
            _run.Fleet.Add(len);
            Log("招募：「" + Program.ShipName(len) + "」（" + len + " 格）入列，编制 +" + len
                + " 格（现 " + FleetText() + "）。");
            Sfx.Play("buy");
            Status(StatusLine());
            ContinueAfterBattle();
        }

        // BOSS / 航程终点 / 海沟 = 硬节点：不能撤退，全灭也不能滑进结局
        bool HardNode()
        {
            return _trench || _boss || _run.Floor >= _run.TotalFloors || _run.Floor == GameConfig.MiniBossFloor;
        }

        void ContinueAfterBattle()
        {
            if (_run.HP <= 0) { ShowEnding(false); return; }

            // 全灭 = 重伤返航（2026-11-25 起不再一次全灭就整局结束）：
            // 扣生命、没奖励，但航程继续；只有生命归零才是「失联」。
            // 守锚者不会让路：BOSS 层全灭必须在原地重打，不许靠全灭滑进结局。
            // 硬节点不接受撤退：无论从哪个入口进来（按钮、Esc），都按原地重打处理
            if (_outcome == BattleOutcome.Retreated && HardNode())
            {
                Log("这里没有撤退这一说。舰队退出去又开了回来——这一层必须打完。");
                BeginDeploy();
                return;
            }

            if (_outcome == BattleOutcome.Wiped)
            {
                Log("重伤返航：舰队重新集结，没有战利品。");
                if (_boss || _run.Floor == GameConfig.MiniBossFloor || _run.Floor >= _run.TotalFloors)
                {
                    Log("守锚者还在原地。这一层必须重打——生命已经扣过，必要时先改构筑再来。");
                    BeginDeploy();
                    return;
                }
                ShowMap();
                return;
            }

            // ===== 归墟海沟：隐藏航程的连续战斗，不通向海图 =====
            if (_trench)
            {
                // 岑之前那场硬仗打完了：进补给，而不是按"击败岑"收尾
                if (_trenchPrelude == 1)
                {
                    _trenchPrelude = 2;
                    _run.TrenchPrelude = 2;
                    ShowTrenchSupply();
                    return;
                }
                if (_trenchStage >= 3)
                {
                    // 击败岑：归墟之锚净化，以「起锚」作结
                    if (RelicPool.Purify(_run, RelicType.CursedAnchor, RelicType.PureAnchor))
                        Log("归墟之锚在你手里松开了。它不再往下坠——它变成了「起锚」。");
                    _run.MiniBossBonus += 2400;   // 隐藏终局的评分奖励
                    _trench = false;
                    _trenchPrelude = 0;
                    _shopToCen = false;
                    _run.TrenchStage = 0;
                    _run.TrenchPrelude = 0;
                    ShowEnding(EndingKind.Awaken);
                    return;
                }
                _trenchStage++;
                _run.TrenchStage = _trenchStage;
                ShowTrenchRest();
                return;
            }

            // 归墟之锚：通关不是终点。持有它击败终点守锚者，海床以下会再开一段
            if (_run.Floor >= _run.TotalFloors && RelicPool.Has(_run, RelicType.CursedAnchor))
            {
                BeginTrench();
                return;
            }

            if (_run.Floor == GameConfig.MiniBossFloor && _run.TotalFloors > GameConfig.MiniBossFloor)
            {
                _run.MiniBossBonus += GameConfig.MiniBossScoreBonus;
                // 胜利不回血：生命只减不加（2026-11-23 起，小 BOSS 也不补）
                _run.AmmoBonus += GameConfig.MiniBossAmmoBonus;
                _run.FreeRefresh += 1;
                Log("小 BOSS 奖励：评分 +" + GameConfig.MiniBossScoreBonus
                    + "、下一层弹药 +" + GameConfig.MiniBossAmmoBonus + "、白给刷新 +1。");
                OfferMiniBossRelic();
                return;
            }

            if (_run.Floor == GameConfig.MiniBossFloor && _run.TotalFloors == GameConfig.MiniBossFloor)
            {
                _run.MiniBossBonus += GameConfig.MiniBossScoreBonus;
                // 短航程（12 层）：第 12 号落幕即归航
                ShowEnding(EndingKind.Home);
                return;
            }

            // 长航程终局：由玩家选择结局
            if (_run.Floor >= _run.TotalFloors) { ShowEndingChoice(); return; }

            ShowMap();
        }

        // ===== 归墟海沟（归墟之锚解锁的隐藏航程）=====
        // 三场连续战斗：两场强化精英 + 终点岑。场间一次简单整顿，全灭原地重打。
        // 没有海图：海沟里没有航标，只有缆绳还够不够长。
        void BeginTrench()
        {
            _trench = true;
            _trenchStage = 1;
            _trenchPrelude = 0;
            _run.TrenchStage = 1;
            _run.TrenchPrelude = 0;
            _phase = Phase.Event;
            ClearBody();
            ClearActions();
            Bgm.Switch("bgm_boss");
            Status("归墟海沟 · 隐藏航程");
            PanelTitle.Text = "归墟海沟 · 隐藏航程";
            Log("守锚者倒下的地方，海床裂开一道缝。归墟之锚在你手里往下坠，像有人在下面拉。");
            Log("你把缆绳又放长了一截。下面没有海图，没有航标，只有避不开的仗，和一个等你很久的人。");
            Log("规则：三场连续战斗，场间只能做一件事；全灭必须重打，生命归零就是失联。");
            Log("她之前还有一段路：一场硬仗、一次补给、一间行商。走完才见得着她。");
            Log("走到最后，「归墟之锚」会被净化，航程以「起锚」作结，评分另加 2400。");
            Image pic = Art.Picture("ending/awaken.jpg", 480, 220, true);
            if (pic != null) { pic.HorizontalAlignment = HorizontalAlignment.Center; PanelBody.Children.Add(pic); }
            Btn("下潜", ShowTrenchRest);
        }

        // 场间整顿：也是海沟的中途存档点，续玩会回到这里
        void ShowTrenchRest()
        {
            _phase = Phase.Event;
            ClearBody();
            ClearActions();
            _run.TrenchStage = _trenchStage;
            _run.TrenchPrelude = _trenchPrelude;
            Log("");

            // 岑之前的前奏（2026-11-27）：一场硬仗 → 补给 → 行商 → 她
            if (_trenchStage >= 3)
            {
                Status("海沟 · 她之前");
                PanelTitle.Text = "海沟 · 她之前";
                Log("缆绳放到头了。下面坐着一个人，你认得她。");
                Log("但先得走过她布下的那一段：一场硬仗、一次补给、一间行商。");
                Log("当前生命 " + _run.HP + "/" + _run.MaxHP + "；走完这段，才是第 3 场（岑 · 起锚者）。");
                SaveNow();
                if (_trenchPrelude >= 4)
                {
                    Btn("迎战岑 · 起锚者", TrenchBattle, "前奏已经走完，直接进第 3 场。");
                    return;
                }
                Btn("先打那场硬仗（精英）", () =>
                {
                    _trenchPrelude = 1;
                    _run.TrenchPrelude = 1;
                    SaveNow();
                    TrenchPreludeBattle();
                }, "第 27 层强度的精英强化战；清场必得一件藏品。");
                return;
            }

            Status("海沟 · 第 " + _trenchStage + " 场之前");
            PanelTitle.Text = "海沟 · 第 " + _trenchStage + " 场之前";
            Log("缆绳还够你做一次整顿。再往下，就更冷了。");
            Log("当前生命 " + _run.HP + "/" + _run.MaxHP + "，下一场是第 " + _trenchStage + " 场（精英强化）。");
            SaveNow();
            Btn("修补船体：生命 +2", () =>
            {
                _run.HP = Math.Min(_run.MaxHP, _run.HP + 2);
                Log("你把最要命的那道裂缝先补上了。生命 " + _run.HP + "/" + _run.MaxHP + "。");
                TrenchBattle();
            });
            Btn("校准锚音：下一场弹药 +4", () =>
            {
                _run.AmmoBonus += 4;
                Log("锚音调稳了。下一场弹药 +4。");
                TrenchBattle();
            });
            Btn("整理名籍：名籍 +1", () =>
            {
                _run.MemoryShards += 1;
                Log("你把这一路捞到的名字理出一页。名籍 +1。");
                TrenchBattle();
            });
        }

        // 岑之前那场硬仗：和场上第 3 场同一层强度，但按精英算（清场必掉藏品）
        void TrenchPreludeBattle()
        {
            _run.Floor = _run.TotalFloors + _trenchStage;
            _boss = false;
            _bossKind = BossKind.None;
            _elite = true;
            Bgm.Switch("bgm_battle");
            BeginDeploy();
        }

        // 前奏·补给点：回血 / 补弹药 / 名籍，三选一，选完进货架
        void ShowTrenchSupply()
        {
            _phase = Phase.Event;
            ClearBody();
            ClearActions();
            // 硬仗打完了，层号回到"24 层以下"的口径：补给与行商都按 24 层定价，
            // 而不是按那场硬仗临时用的第 27 层，否则行商价格会再往上跳一档。
            _run.Floor = _run.TotalFloors;
            _trenchPrelude = 2;
            _run.TrenchPrelude = 2;
            Status("海沟 · 补给点");
            PanelTitle.Text = "海沟 · 补给点";
            Log("");
            Log("===== 补给 =====");
            Log("硬仗打完了。你把能捞的都捞上来：舱室、弹药箱，还有别人留在沉船里的名字。");
            Log("当前生命 " + _run.HP + "/" + _run.MaxHP + " ｜ 金币 " + _run.Gold + " ｜ 弹药预算 +" + _run.AmmoBonus);
            SaveNow();
            Hint("补给：选一样，然后进货架。");
            Btn("修补船体：生命 +3", () =>
            {
                int before = _run.HP;
                _run.HP = Math.Min(_run.MaxHP, _run.HP + 3);
                Log("漏水的舱室一一补好。生命 " + before + " → " + _run.HP + "。");
                TrenchToShop();
            });
            Btn("整箱弹药：下一场弹药 +6", () =>
            {
                _run.AmmoBonus += 6;
                Log("撬开一个还没进水的弹药箱。下一场战斗弹药 +6，打完就用掉。");
                TrenchToShop();
            });
            Btn("打捞名籍：名籍 +1", () =>
            {
                _run.MemoryShards += 1;
                Log("你在沉船的抽屉里翻出一页名字。名籍 +1（现 " + _run.MemoryShards + "）。");
                TrenchToShop();
            });
        }

        void TrenchToShop()
        {
            _trenchPrelude = 3;
            _run.TrenchPrelude = 3;
            _shopToCen = true;
            SaveNow();
            BeginShop();
        }

        void TrenchBattle()
        {
            _run.Floor = _run.TotalFloors + _trenchStage;
            _boss = _trenchStage >= 3;
            _bossKind = BossForFloor(_run.Floor);
            _elite = !_boss;
            // 三场里的第三场是岑：换它自己的曲；前两场强化战仍用 bgm_boss
            Bgm.Switch(_boss ? "bgm_boss_cen" : "bgm_boss");
            if (_boss)
            {
                // 终点：先把岑的绝活亮出来，再让玩家决定怎么摆阵
                _phase = Phase.Event;
                ClearBody();
                ClearActions();
                BossInfo bi = BossBook.Of(BossKind.Cen);
                Status("海沟终点 · " + bi.FullName);
                PanelTitle.Text = "海沟终点 · " + bi.FullName;
                PlayBossIntro(BossKind.Cen);
                StackPanel cenHead = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                Image bp = Art.Picture(ArtMap.BossPortrait(BossKind.Cen), 104, 104, true);
                if (bp != null) cenHead.Children.Add(bp);
                cenHead.Children.Add(new TextBlock
                {
                    Text = bi.Name + "\n" + bi.Title,
                    FontSize = 20,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Br(232, 198, 138),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(16, 0, 0, 0)
                });
                PanelBody.Children.Add(cenHead);
                string[] intro = BossIntroLines(BossKind.Cen);
                for (int i = 0; i < intro.Length; i++) Log(intro[i]);
                Log("—— 绝活 ——");
                for (int i = 0; i < bi.Skills.Length; i++) Log("· " + bi.Skills[i]);
                Log(bi.Hint);
                Btn("迎战", BeginDeploy);
                return;
            }
            BeginDeploy();
        }

        void OfferMiniBossRelic()
        {
            List<RelicType> pool = new List<RelicType>();
            int guard = 0;
            while (pool.Count < 3 && guard < 300)
            {
                guard++;
                RelicType t = RandomRelicByFloor();
                bool dup = false;
                for (int i = 0; i < pool.Count; i++) if (pool[i] == t) dup = true;
                if (!dup) pool.Add(t);
            }
            ClearActions();
            Hint("小 BOSS 战利品：三选一，必得一件。");
            for (int i = 0; i < pool.Count; i++)
            {
                RelicType t = pool[i];
                Btn(RelicPool.Name(t), () =>
                {
                    AddRelic(t, 0);
                    Log("你收下了「" + RelicPool.Name(t) + "」。");
                    ShowMap();
                });
            }
        }

        // ===== 商店 =====
        void BeginShop()
        {
            _phase = Phase.Shop;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面
            _refreshLeft = GameConfig.RefreshLimit;
            _armKey = "";
            RebuildStock();
            Log("");
            Log("===== 行商 =====");
            string[] greet = Narrative.Greeting(_run.Floor);
            for (int i = 0; i < greet.Length; i++) Narrate(greet[i]);
            ShopActions();
        }

        void RebuildStock()
        {
            _stock.Clear();
            _stock.Add(MakeRelicOffer());
            if (Program.Rng.Next(100) < 35) _stock.Add(MakeSkillOffer());
            else
            {
                Offer second = MakeRelicOffer();
                // 两件同名藏品并排很傻：撞名就重掷一次，还撞就换成第三格炮弹
                if (_stock[0].Label == second.Label) second = MakeRelicOffer();
                if (_stock[0].Label == second.Label) second = MakeShellOffer();
                _stock.Add(second);
            }
            _stock.Add(MakeShellOffer());
            _stock.Add(MakeHullOffer());     // 船坞：买一艘船，编制跟着涨
        }

        Offer MakeHullOffer()
        {
            int cells = 2 + Program.Rng.Next(3);      // 2 / 3 / 4 格
            int price = ShopPrice(cells * 110);
            return new Offer
            {
                Kind = "hull",
                ShipLen = cells,
                Label = "船坞·" + Program.ShipName(cells) + "（" + cells + " 格）",
                Sub = "编入后编制 +" + cells + " 格",
                Price = price
            };
        }

        // 卖船价约为买价一半（2026-11-27 起不再随层数上浮）
        int ShipSellPrice(int cells) { return GameConfig.PriceAt(cells * 55, _run.Floor); }

        // 商店统一售价：基准价 → 罗盘折扣 → 哑钟的涨价（诅咒藏品「哑钟」的代价侧）
        // 2026-11-27 起基准价不再带层数系数，只有藏品效果会改价。
        int ShopPrice(int basePrice)
        {
            int p = GameConfig.ApplyDiscount(GameConfig.PriceAt(basePrice, _run.Floor), RelicPool.PriceModifier(_run));
            int hike = RelicPool.PriceHike(_run);
            if (hike > 0) p = p * (100 + hike) / 100;
            return Math.Max(1, p);
        }

        Offer MakeRelicOffer()
        {
            RelicType t = RandomRelicByFloor();
            int price = ShopPrice(RelicPool.BasePrice(t));
            return new Offer
            {
                Kind = "relic",
                Relic = t,
                Label = RelicPool.Name(t),
                Sub = RelicPool.Desc(t),
                Price = price
            };
        }

        Offer MakeSkillOffer()
        {
            SkillType t = SkillPool.Random();
            int price = ShopPrice(200);
            return new Offer
            {
                Kind = "skill",
                Skill = t,
                Label = "技能·" + SkillPool.Name(t),
                Sub = SkillPool.Desc(t),
                Price = price
            };
        }

        Offer MakeShellOffer()
        {
            ShellType t = ShellPool.Random();
            ShellData s = ShellPool.Make(t);
            int price = ShopPrice(s.Price);
            return new Offer
            {
                Kind = "shell",
                Shell = t,
                Label = s.Name + "（" + s.Desc + "，" + s.Ammo + " 发）",
                Sub = "",
                Price = price
            };
        }

        void ShopActions()
        {
            ClearActions();
            Hint("金币 " + _run.Gold + "，藏品 " + _run.Relics.Count + " 件（不限）· 技能 " + _run.Skills.Count + "/" + GameConfig.MaxSkills
                + " · 舰队 " + FleetText());
            for (int i = 0; i < _stock.Count; i++)
            {
                Offer o = _stock[i];
                int idx = i;
                if (o.Sold) { Btn("已售出：" + o.Label, () => { }); continue; }
                string tip = o.Sub;
                if (o.Kind == "relic") tip = o.Sub + "\n" + RelicPool.Lore(o.Relic);
                else if (o.Kind == "skill") tip = o.Sub + "\n（一次性：用掉就从技能栏消失，不自动恢复）";
                else if (o.Kind == "hull") tip = o.Sub + "\n（买船会同时扩大编制，卖出时编制同步缩水）";
                else tip = o.Sub + "\n（买的是弹药，不占藏品位）";
                string icon = o.Kind == "relic" ? ArtMap.Relic(o.Relic)
                    : (o.Kind == "skill" ? ArtMap.Skill(o.Skill)
                    : (o.Kind == "hull" ? ArtMap.Relic(RelicType.IronAnchor) : ArtMap.Shell(o.Shell)));
                Btn(o.Label + " " + o.Price + "金" + (o.Sub == "" ? "" : "（" + o.Sub + "）"), () => Buy(idx), tip, true, null, icon);
            }
            Btn("刷新（" + (_run.FreeRefresh > 0 ? "免费 " + _run.FreeRefresh + " 次" : GameConfig.RefreshPrice + "金") + "，本店剩 " + _refreshLeft + " 次）",
                DoRefresh, "换一批货架；本次进店最多刷 " + GameConfig.RefreshLimit + " 次，换一家又从头算。");
            Btn("弹药补给 +2 发预算（" + GameConfig.AmmoRefillPrice(_run.Floor) + "金）", BuyAmmoRefill,
                "永久 +2 发弹药预算（每层都多 2 发），价格随层数上涨。");

            // 卖出：拆船换钱，编制同步减少（点两次确认）
            for (int i = 0; i < _run.Fleet.Count; i++)
            {
                int idx = i;
                int cells = _run.Fleet[i];
                Btn((_armKey == "ship:" + idx ? "确认卖出 " : "卖出 ") + Program.ShipName(cells)
                    + "（" + cells + " 格）：+" + ShipSellPrice(cells) + " 金",
                    () => SellShip(idx),
                    "拆掉这艘船换金币；编制同步 -" + cells + " 格。点第一次是瞄准，第二次才真的卖。",
                    true, null, null, true);
            }

            // 销毁：技能一次性之后，不想要的可以丢掉腾位（点两次确认）
            for (int i = 0; i < _run.Skills.Count; i++)
            {
                int idx = i;
                SkillType sk = _run.Skills[i];
                Btn((_armKey == "sk:" + idx ? "确认销毁技能·" : "销毁技能·") + SkillPool.Name(sk),
                    () => DestroySkill(idx),
                    "把「" + SkillPool.Name(sk) + "」从技能栏丢掉，腾出一个技能位。点两次确认。",
                    true, null, ArtMap.Skill(sk), true);
            }

            Btn("离开行商", () =>
            {
                Log("你离开了行商。");
                // 这间行商是海沟里的：出门直接推到岑，没有海图可回
                if (_shopToCen)
                {
                    _shopToCen = false;
                    _trenchPrelude = 4;
                    _run.TrenchPrelude = 4;
                    Log("行商把门帘放下。再往下，缆绳就没有多的了。");
                    SaveNow();
                    TrenchBattle();
                    return;
                }
                ShowMap();
            }, "收好东西，回到海图上继续下潜。", true, PanelFoot);
        }

        // 点两次确认的挂起键（"ship:0" / "sk:1"），ShopActions 每次都按它决定按钮文案
        string _armKey = "";

        void SellShip(int idx)
        {
            if (idx < 0 || idx >= _run.Fleet.Count) return;
            if (_armKey != "ship:" + idx)
            {
                _armKey = "ship:" + idx;
                Hint("再点一次就卖出（编制会同步减少 " + _run.Fleet[idx] + " 格）。");
                ShopActions();
                return;
            }
            int cells = _run.Fleet[idx];
            int price = ShipSellPrice(cells);
            _run.Fleet.RemoveAt(idx);
            _run.CapBonus = Math.Max(0, _run.CapBonus - cells);
            _run.Gold += price;
            _armKey = "";
            Sfx.Play("buy");
            Log("卖出「" + Program.ShipName(cells) + "」（" + cells + " 格）：+" + price + " 金，编制 -" + cells + " 格。");
            ShopActions();
        }

        void DestroySkill(int idx)
        {
            if (idx < 0 || idx >= _run.Skills.Count) return;
            if (_armKey != "sk:" + idx)
            {
                _armKey = "sk:" + idx;
                Hint("再点一次就销毁「" + SkillPool.Name(_run.Skills[idx]) + "」，不可撤回。");
                ShopActions();
                return;
            }
            SkillType t = _run.Skills[idx];
            _run.Skills.RemoveAt(idx);
            _armKey = "";
            Log("销毁了技能「" + SkillPool.Name(t) + "」。");
            ShopActions();
        }

        void Buy(int idx)
        {
            if (idx < 0 || idx >= _stock.Count) return;
            Offer o = _stock[idx];
            if (o.Sold) return;
            if (o.Kind == "skill" && _run.Skills.Count >= GameConfig.MaxSkills) { Hint("技能位已满（" + GameConfig.MaxSkills + " 个），先卖掉一个或换用别的。"); return; }
            if (_run.Gold < o.Price) { Hint("金币不够。"); return; }

            _run.Gold -= o.Price;
            o.Sold = true;
            Sfx.Play("buy");
            if (o.Kind == "relic") { AddRelic(o.Relic, o.Price); Log("买入「" + RelicPool.Name(o.Relic) + "」，-" + o.Price + " 金。"); }
            else if (o.Kind == "skill")
            {
                _run.Skills.Add(o.Skill);
                Log("买入技能「" + SkillPool.Name(o.Skill) + "」，-" + o.Price + " 金。");
            }
            else if (o.Kind == "hull")
            {
                _run.CapBonus += o.ShipLen;
                _run.Fleet.Add(o.ShipLen);
                Log("买入「" + Program.ShipName(o.ShipLen) + "」（" + o.ShipLen + " 格），-" + o.Price
                    + " 金，编制 +" + o.ShipLen + " 格（现 " + FleetText() + "）。");
            }
            else
            {
                ShellData s = ShellPool.Make(o.Shell);
                _run.Shells.Add(s);
                Log("买入炮弹「" + s.Name + "」，-" + o.Price + " 金。");
            }
            ShopActions();
        }

        void DoRefresh()
        {
            if (_refreshLeft <= 0) { Hint("这一家没有更多货了。"); return; }
            if (_run.FreeRefresh > 0) _run.FreeRefresh--;
            else if (_run.Gold >= GameConfig.RefreshPrice) _run.Gold -= GameConfig.RefreshPrice;
            else { Hint("金币不够刷新。"); return; }
            _refreshLeft--;
            RebuildStock();
            Log("货架刷新了。");
            ShopActions();
        }

        void BuyAmmoRefill()
        {
            int price = GameConfig.AmmoRefillPrice(_run.Floor) * (100 + RelicPool.PriceHike(_run)) / 100;
            if (_run.Gold < price) { Hint("金币不够。"); return; }
            _run.Gold -= price;
            _run.AmmoBonus += 2;
            Log("弹药补给：下一场预算 +2 发。");
            ShopActions();
        }

        // ===== 不期而遇：6 个事件各带一张全屏插画 + 各自的效果 =====
        // 恶意事件都写在卡面收益行上（概率或代价），玩家是"知道有坑再决定踩不踩"
        int _eventId;

        void BeginEvent() { BeginEvent(Program.Rng.Next(7)); }

        void BeginEvent(int id)
        {
            _phase = Phase.Event;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面
            _eventId = id < 0 || id > 6 ? 0 : id;
            ClearActions();
            ClearCards();
            ApplyLayout();          // 本事件自己的背景先铺好，再写文字
            Status(StatusLine());   // 卡片区的显示由 Status 按阶段切换
            Log("");
            Log("===== 不期而遇 =====");
            // 记录员线索：无线电与深水事件里，他会现身（每局最多 2 次）
            if ((_eventId == 4 || _eventId == 5) && _run.LanternClue < 2)
            {
                _run.LanternClue += 1;
                Log("雾里有个提灯的身影朝你抬了抬灯。他什么都没说，可你知道他认出了你。（记录员线索 +1）");
            }
            switch (_eventId)
            {
                case 0: EventCrate(); break;
                case 1: EventRustBox(); break;
                case 2: EventWreck(); break;
                case 3: EventBuoy(); break;
                case 4: EventVoice(); break;
                case 6: EventWhisper(); break;
                default: EventTide(); break;
            }
            CardAccept();
            CardOpt("不碰，继续航行", ShowMap);
        }

        // 低语：诅咒藏品的唯一入口。三件都明码标价写出代价，不接没有任何损失。
        void EventWhisper()
        {
            Log("无线电里没有人声，只有一串倒着念的名字。其中有几个你认得——那是你还没捞上来的名字。");
            Log("「接过去。」一个声音说，「接了，你就能见到我们。」");
            Hint("诅咒藏品有明确的代价，但会指向隐藏的战斗。不接，不会有任何损失。");
            // Card 是单卡舞台：每加一张就要立刻 CardAccept，否则只有最后一张有按钮
            Card("倒写名籍", RelicPool.Desc(RelicType.CursedLog) + "上面的名字全是倒着写的。你读出一个，就少一个还记得它的人。",
                "接过来：第 12 层换成「记录员 · 倒写者」，击败后净化为名籍正本", () => TakeCurse(RelicType.CursedLog));
            CardAccept();
            Card("归墟之锚", RelicPool.Desc(RelicType.CursedAnchor) + "锚沉得比船还深。握着它，你能听见海床以下还有一层海。",
                "接过来：生命上限 -1，通关后开启「归墟海沟」与最终 BOSS 岑", () => TakeCurse(RelicType.CursedAnchor));
            CardAccept();
            Card("哑钟", RelicPool.Desc(RelicType.CursedBell) + "钟不响。行商却照样给它让利——他们以为你听不见价签。",
                "接过来：商店更贵，但每一仗都更值钱", () => TakeCurse(RelicType.CursedBell));
            CardAccept();
            _stageAct = null;   // 三张卡的按钮都已装好，阻止 BeginEvent 末尾再给最后一张重复加一个
        }

        void TakeCurse(RelicType t)
        {
            if (!RelicPool.CanAdd(_run, t))
            {
                Log("你已经带着它了。无线电那头沉默一会儿，信号断了。");
                ShowMap();
                return;
            }
            AddRelic(t, 0);
            if (t == RelicType.CursedAnchor)
            {
                _run.MaxHP = Math.Max(1, _run.MaxHP - 1);
                _run.HP = Math.Min(_run.HP, _run.MaxHP);
                Log("锚坠着你的船。生命上限 -1（现 " + _run.HP + "/" + _run.MaxHP + "）。");
            }
            Log("你接过了「" + RelicPool.Name(t) + "」。无线电里的声音停了。");
            Sfx.Play("relic");
            ShowMap();
        }

        void EventCrate()
        {
            string[] f0 = Narrative.EventGold60[Program.Rng.Next(Narrative.EventGold60.Length)];
            for (int i = 0; i < f0.Length; i++) Narrate(f0[i]);
            Hint("拿走它，或者绕开。");
            Card("补给箱", "箱盖冻着没化完的冰，看不出里面是罐头还是别的什么。",
                "打捞：金币 +60", () =>
            {
                _run.Gold += 60;
                Log("获得 60 金。");
                ShowMap();
            });
        }

        void EventRustBox()
        {
            string[] f1 = Narrative.EventGold120Hurt[Program.Rng.Next(Narrative.EventGold120Hurt.Length)];
            for (int i = 0; i < f1.Length; i++) Narrate(f1[i]);
            Hint("砸开它，代价是船身进水。");
            Card("锈死的铁箱", "箱子焊死在剥离的船壳钢板上，要砸开就得动船体结构。",
                "砸开：金币 +120，生命 -1", () =>
            {
                _run.Gold += 120;
                _run.HP -= 1;
                Log("获得 120 金，生命 -1。");
                if (_run.HP <= 0) { ShowEnding(false); return; }
                ShowMap();
            });
        }

        void EventWreck()
        {
            string[] f2 = Narrative.EventRelic60[Program.Rng.Next(Narrative.EventRelic60.Length)];
            for (int i = 0; i < f2.Length; i++) Narrate(f2[i]);
            Hint("下潜可能捞到东西，也可能招来不该来的东西。");
            Card("沉船残骸", "轮廓完整得像刚沉下去；甲板下藏着东西，也可能藏着危险。",
                "下潜：60% 捞到藏品，40% 生命 -1", () =>
            {
                if (Program.Rng.Next(100) < 60)
                {
                    RelicType t = RandomRelicByFloor();
                    AddRelic(t, 0);
                    Log("捞到「" + RelicPool.Name(t) + "」。");
                }
                else
                {
                    _run.HP -= 1;
                    Log("一无所获，还被划伤了。生命 -1。");
                }
                if (_run.HP <= 0) { ShowEnding(false); return; }
                ShowMap();
            });
        }

        // 恶意一：浮标是诱饵，绳子另一头挂着自己的船
        void EventBuoy()
        {
            Log("雾里立着一只旧浮标，铃被浪撞得一声一声地响，灯却是灭的。");
            Log("铃下面绷着一根绳，绳子没进水里，另一头似乎挂着重东西。");
            Hint("拉绳可能拉上来一包货，也可能把水下那位一起拉上来。");
            Card("诱饵浮标", "铃是哑的，绳却是紧的——像有人在水里攥着另一头。",
                "拉绳：65% 金币 +50，35% 遭伏击 生命 -2", () =>
            {
                if (Program.Rng.Next(100) < 65)
                {
                    _run.Gold += 50;
                    Log("拉上来一包油布裹着的货：金币 +50。");
                }
                else
                {
                    _run.HP -= 2;
                    Log("水下炸开一串气泡，几条带倒钩的缆绳刮过船壳。生命 -2。");
                    Sfx.Play("damage");
                }
                if (_run.HP <= 0) { ShowEnding(false); return; }
                ShowMap();
            });
        }

        // 恶意二：喊得出你前任船长的名字，大概率是骗
        void EventVoice()
        {
            Log("雾里有人在喊你的船号，声音不远，但看不见人。");
            Log("喊的是你上一任船长的名字——三年前就该没人知道了。");
            Hint("应答可能捞到一件东西，也可能被当成好骗的船。");
            Card("雾里的人声", "声音从一只空划艇船头的铜传声筒里出来，艇上没有人。",
                "应答：25% 捞到藏品，75% 被骗 生命 -1、金币 -80", () =>
            {
                if (Program.Rng.Next(100) < 25)
                {
                    RelicType t = RandomRelicByFloor();
                    AddRelic(t, 0);
                    Log("雾里递过来一件东西：「" + RelicPool.Name(t) + "」。");
                }
                else
                {
                    int stolen = Math.Min(80, _run.Gold);
                    _run.Gold -= stolen;
                    _run.HP -= 1;
                    Log("声音笑着散开，货舱少了一包东西，船身被划开一道口子：金币 -" + stolen + "、生命 -1。");
                    Sfx.Play("damage");
                }
                if (_run.HP <= 0) { ShowEnding(false); return; }
                ShowMap();
            });
        }

        // 恶意三：明码标价的恶——拖上来一定赚金，一定掉血
        void EventTide()
        {
            Log("退潮之后露出一只木箱，水刚没过箱沿。");
            Log("箱沿上搭着几道发白的东西，分不清是水草还是别的。");
            Hint("箱子很沉，拖上来一定会伤到船体——这一条不赌概率，代价写在脸上。");
            Card("潮下的手", "你想拖，箱沿上那些东西就跟着收紧一点；你能算出要掉多少血，算不出箱子里是什么。",
                "拖上来：金币 +180，生命 -2（必然）", () =>
            {
                _run.Gold += 180;
                _run.HP -= 2;
                Sfx.Play("buy");
                Log("箱子拖上甲板，开盖时船身被刮开一道：金币 +180、生命 -2。");
                if (_run.HP <= 0) { ShowEnding(false); return; }
                ShowMap();
            });
        }

        // ===== 失与得 =====
        void BeginTrade()
        {
            _phase = Phase.Trade;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面
            ClearActions();
            ClearCards();
            Status(StatusLine());
            Log("");
            Log("===== 失与得 =====");
            for (int i = 0; i < Narrative.TradeLines.Length; i++) Narrate(Narrative.TradeLines[i]);
            if (_run.Relics.Count == 0)
            {
                Hint("你身上一件藏品都没有，他没有东西可换。");
                Card("穿大衣的人", "他翻了翻你的口袋，空的，连价都懒得开。",
                    "交易：需要至少一件藏品", () => { }, false);
                CardAccept();
                CardOpt("不换，继续航行", ShowMap);
                return;
            }
            Hint("失与得：拿你的一件藏品，换他的一件。换之前不告诉你换来的是什么。");
            Card("穿大衣的人", "马灯下摊开的那块布上，东西的来历他没打算解释。你放下一件，他放下一件。",
                "交易：一件藏品 → 一件藏品（楼层越深，换到的越好）",
                () => { Hint("点下面你自己的藏品，挑一件换出去。"); });
            CardAccept();
            for (int i = 0; i < _run.Relics.Count; i++)
            {
                int idx = i;
                RelicType own = _run.Relics[i];
                Btn("换出「" + RelicPool.Name(own) + "」", () => TradeRelic(idx),
                    "交出「" + RelicPool.Name(own) + "」（" + RelicPool.Desc(own) + "），换回一件新的；不会换到你已有的同款。",
                    true, null, ArtMap.Relic(own));
            }
            CardOpt("不换，继续航行", ShowMap);
        }

        // 换进来的东西：优先给一件你还没有的，绕开重复（40 次掷不到就退回普通随机）
        RelicType TradeIncoming()
        {
            for (int i = 0; i < 40; i++)
            {
                RelicType t = RandomRelicByFloor();
                bool dup = false;
                for (int j = 0; j < _run.Relics.Count; j++) if (_run.Relics[j] == t) dup = true;
                if (!dup && RelicPool.CanAdd(_run, t)) return t;
            }
            return RandomRelicByFloor();
        }

        void TradeRelic(int idx)
        {
            if (idx < 0 || idx >= _run.Relics.Count) return;
            RelicType own = _run.Relics[idx];
            int paid = idx < _run.RelicPaidPrice.Count ? _run.RelicPaidPrice[idx] : 0;
            _run.Relics.RemoveAt(idx);
            if (idx < _run.RelicPaidPrice.Count) _run.RelicPaidPrice.RemoveAt(idx);

            RelicType got = TradeIncoming();
            if (!RelicPool.CanAdd(_run, got))
            {
                // 他手上没有你缺的东西：原样还回去，这单不算
                _run.Relics.Insert(idx, own);
                _run.RelicPaidPrice.Insert(idx, paid);
                Hint("他手上没有你缺的东西，这笔没谈成。");
                return;
            }
            AddRelic(got, 0);
            Log("失与得：交出「" + RelicPool.Name(own) + "」，换来「" + RelicPool.Name(got) + "」（" + RelicPool.Desc(got) + "）。");
            // 第一次成交才给周潜线索：三个结局的第三问号靠这条线开，
            // 而这条线此前在全项目里没有任何自增点，起锚结局因此永远点不出来。
            if (_run.OldZhouClue <= 0)
            {
                _run.OldZhouClue = 1;
                Narrate("他收起绒布时低声说了一句：「零号把那枚锚的碎片留给我了。你要是真走到海床，回来找我。」");
                Log("周潜线索 +1。");
            }
            Sfx.Play("buy");
            ShowMap();
        }

        // ===== 藏品 =====
        void AddRelic(RelicType t, int paid)
        {
            if (!RelicPool.CanAdd(_run, t)) return;   // 唯品件不重复；藏品数量不设上限
            _run.Relics.Add(t);
            _run.RelicPaidPrice.Add(paid);
            RelicToast(t, RelicPool.Desc(t));          // 到手就弹一张说明卡
        }

        RelicType RandomRelicByFloor()
        {
            int gate = 1;
            if (_run.Floor >= 9) gate = 4;
            else if (_run.Floor >= 6) gate = 3;
            else if (_run.Floor >= 3) gate = 2;

            int roll = Program.Rng.Next(100);
            int tier = 1;
            if (roll < 50) tier = 1;
            else if (roll < 80) tier = 2;
            else if (roll < 95) tier = 3;
            else tier = 4;
            if (tier > gate) tier = gate;

            for (int t = tier; t >= 1; t--)
            {
                List<RelicType> list = RelicPool.ByTier((RelicTier)(t - 1));
                List<RelicType> ok = new List<RelicType>();
                for (int i = 0; i < list.Count; i++) if (RelicPool.CanAdd(_run, list[i])) ok.Add(list[i]);
                if (ok.Count > 0) return ok[Program.Rng.Next(ok.Count)];
            }
            return RelicType.IronAnchor;
        }

        // 精英战掉落：品质保底更高（至少精良，越往后越可能出史诗/传说）
        RelicType RandomRelicElite()
        {
            int roll = Program.Rng.Next(100);
            int tier = roll < 45 ? 2 : (roll < 85 ? 3 : 4);
            for (int t = tier; t >= 1; t--)
            {
                List<RelicType> list = RelicPool.ByTier((RelicTier)(t - 1));
                List<RelicType> ok = new List<RelicType>();
                for (int i = 0; i < list.Count; i++) if (RelicPool.CanAdd(_run, list[i])) ok.Add(list[i]);
                if (ok.Count > 0) return ok[Program.Rng.Next(ok.Count)];
            }
            return RelicType.IronAnchor;
        }

        // ===== 本机文件存档 =====
        // 最佳成绩从 records.json 读：没有记录就是"（暂无记录）"，目录不可写就明说"只在内存里"，
        // 不再出现"关掉程序就清空"这种和实际不符的文案。
        void LoadBest()
        {
            _best = 0;
            _bestText = "（暂无记录）";
            if (!Store.Ready)
            {
                _bestText = "（存档目录不可写：本次成绩只在内存里）";
                return;
            }
            Store.Record? b = Store.Best();
            if (!b.HasValue) return;
            Store.Record r = b.Value;
            _best = r.Score;
            _bestText = "历史最佳 " + r.Score + " 分（" + r.Floors + " 层航程 · 第 " + r.Floor + " 层 · "
                + (r.Win ? "通关" : "沉没") + "）";
        }

        void RefreshSave()
        {
            _saveSnap = Store.LoadRun(out _saveSummary);
        }

        // 一层一存：RunState 整份 + 本层三个选项，进"去哪儿"这一屏时写一次
        void SaveNow()
        {
            if (!Store.Ready) return;
            Store.Snapshot s = new Store.Snapshot();
            s.Run = _run;
            s.Faction = _squadIdx >= 0 ? SquadName(_squadIdx) : "";
            if (_mapNodes != null && _mapNodes.Count > 0)
            {
                s.Nodes = new int[_mapNodes.Count];
                for (int i = 0; i < _mapNodes.Count; i++) s.Nodes[i] = (int)_mapNodes[i];
            }
            string summary = "第 " + _run.Floor + "/" + _run.TotalFloors + " 层 · " + _run.HP + "/" + _run.MaxHP
                + " 血 · " + _run.Gold + " 金 · 藏品 " + _run.Relics.Count + " 件"
                + (s.Faction.Length > 0 ? " · " + s.Faction : "");
            Store.SaveRun(s, summary);
            RefreshSave();
        }

        static int SquadIndexOf(string name)
        {
            for (int i = 0; i < 6; i++) if (SquadName(i) == name) return i;
            return -1;
        }

        // 续玩：把 run.json 里那一份 RunState 灌回 _run，选项原样恢复（不重新随机）
        void ContinueRun()
        {
            RefreshSave();
            if (_saveSnap == null || _saveSnap.Run == null)
            {
                CoverBest.Text = "没有可继续的航程（存档为空）。";
                return;
            }
            RunState r = _saveSnap.Run;
            _run.HP = r.HP; _run.MaxHP = r.MaxHP; _run.Gold = r.Gold; _run.Floor = r.Floor;
            _run.TotalFloors = r.TotalFloors > 0 ? r.TotalFloors : GameConfig.Floors;
            _run.FreeRefresh = r.FreeRefresh; _run.MiniBossBonus = r.MiniBossBonus;
            _run.DeployLimit = r.DeployLimit > 0 ? r.DeployLimit : 5;
            _run.CapBonus = r.CapBonus; _run.AmmoBonus = r.AmmoBonus;

            _run.Fleet.Clear(); if (r.Fleet != null) _run.Fleet.AddRange(r.Fleet);
            _run.Skills.Clear(); if (r.Skills != null) _run.Skills.AddRange(r.Skills);
            _run.Relics.Clear(); if (r.Relics != null) _run.Relics.AddRange(r.Relics);
            _run.RelicPaidPrice.Clear(); if (r.RelicPaidPrice != null) _run.RelicPaidPrice.AddRange(r.RelicPaidPrice);
            _run.Shells.Clear(); if (r.Shells != null) _run.Shells.AddRange(r.Shells);

            // 结局线索与局外资源
            _run.MemoryShards = r.MemoryShards; _run.LanternClue = r.LanternClue;
            _run.OldZhouClue = r.OldZhouClue; _run.TideCrystal = r.TideCrystal;

            // 战斗表现与海沟进度（漏了这些，续玩会把评分和海沟状态清零）
            _run.SunkCellsTotal = r.SunkCellsTotal; _run.ClearCount = r.ClearCount;
            _run.StarCount = r.StarCount; _run.BattleCount = r.BattleCount; _run.WipeCount = r.WipeCount;
            _run.TrenchStage = r.TrenchStage;
            _run.TrenchPrelude = r.TrenchPrelude;

            // 分支地图：按种子重建，并恢复已走节点的 Visited 状态
            _run.MapSeed = r.MapSeed; _run.CurrentNode = r.CurrentNode; _run.MapPath = r.MapPath ?? "";
            if (_run.MapSeed == 0) _run.MapSeed = Environment.TickCount & 0x7FFFFFFF;
            _map = MapGen.Generate(_run.TotalFloors, _run.MapSeed, out _mapStart);
            if (_run.CurrentNode < 0) _run.CurrentNode = _mapStart;
            if (_run.MapPath.Length > 0)
            {
                string[] parts = _run.MapPath.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    int nid;
                    if (int.TryParse(parts[i], out nid))
                    {
                        MapNode mn = MapGen.Find(_map, nid);
                        if (mn != null) mn.Visited = true;
                    }
                }
            }

            _squadIdx = SquadIndexOf(_saveSnap.Faction);
            _routeSel = _run.TotalFloors;
            _mapNodes = null;
            if (_saveSnap.Nodes != null && _saveSnap.Nodes.Length > 0)
            {
                _mapNodes = new List<NodeType>();
                for (int i = 0; i < _saveSnap.Nodes.Length; i++) _mapNodes.Add((NodeType)_saveSnap.Nodes[i]);
            }
            _tutMode = false; _boss = false; _elite = false; _over = false;
            _bossKind = BossKind.None; _trench = false; _trenchStage = 0;
            _trenchPrelude = 0; _shopToCen = false;

            // 海沟中途存档：回到场间整顿，而不是海图
            if (_run.TrenchStage > 0)
            {
                _trench = true;
                _trenchStage = _run.TrenchStage;
                _trenchPrelude = _run.TrenchPrelude;
                // 战斗状态存不下来：那场硬仗打到一半退出，回到开打之前重来
                if (_trenchPrelude == 1) { _trenchPrelude = 0; _run.TrenchPrelude = 0; }
                if (_trenchStage >= 3 && _trenchPrelude == 2) { ShowTrenchSupply(); return; }
                if (_trenchStage >= 3 && _trenchPrelude == 3) { _shopToCen = true; BeginShop(); return; }
                ShowTrenchRest();
                return;
            }
            _phase = Phase.Map;
            ShowMap();
        }

        // ===== 设置 =====
        void ShowSettings()
        {
            _phase = Phase.Settings;
            ClearBody();
            ClearActions();
            Status("设置");
            Hint("改动立即生效，并写进本机存档文件。");

            SettingRow("音效音量", Cfg.SfxVol + " %",
                () => { Cfg.SfxVol = Cfg.Clamp(Cfg.SfxVol - 5); SettingsChanged(); },
                () => { Cfg.SfxVol = Cfg.Clamp(Cfg.SfxVol + 5); SettingsChanged(); },
                "炮声、命中、点击等 14 个音效的总音量。");
            SettingRow("音乐音量", Cfg.BgmVol + " %",
                () => { Cfg.BgmVol = Cfg.Clamp(Cfg.BgmVol - 5); SettingsChanged(); },
                () => { Cfg.BgmVol = Cfg.Clamp(Cfg.BgmVol + 5); SettingsChanged(); },
                "BGM 占位曲的音量；曲目文件还没进场时听不到声音。");

            Grid muteRow = new Grid { Margin = new Thickness(0, 4, 0, 6) };
            muteRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            muteRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock mt = new TextBlock
            {
                Text = "全部静音",
                FontSize = 15,
                Foreground = Br(213, 222, 222),
                VerticalAlignment = VerticalAlignment.Center
            };
            muteRow.Children.Add(mt);
            Button mb = SmallBtn(Cfg.Muted ? "当前：开（点击关闭）" : "当前：关（点击打开）",
                () => { Cfg.Muted = !Cfg.Muted; SettingsChanged(); });
            mb.MinWidth = 190;
            Grid.SetColumn(mb, 1);
            muteRow.Children.Add(mb);
            PanelBody.Children.Add(muteRow);

            PanelBody.Children.Add(new Border
            {
                Height = 1,
                Background = Br(34, 48, 57),
                Margin = new Thickness(0, 14, 0, 12)
            });

            PanelBody.Children.Add(new TextBlock
            {
                Text = "存档位置",
                FontSize = 15,
                Foreground = Br(213, 222, 222),
                Margin = new Thickness(0, 0, 0, 4)
            });
            string dbLine = Store.Ready
                ? "本机文件 · " + Store.Root + " · 战绩 " + Store.RecordCount() + " 条"
                : "目录不可写：" + (Store.LastError.Length > 120 ? Store.LastError.Substring(0, 120) : Store.LastError);
            PanelBody.Children.Add(new TextBlock
            {
                Text = dbLine,
                FontSize = 13,
                Foreground = Store.Ready ? Br(126, 227, 203) : Br(208, 138, 106),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19
            });

            PanelBody.Children.Add(new TextBlock
            {
                Text = "航行存档",
                FontSize = 15,
                Foreground = Br(213, 222, 222),
                Margin = new Thickness(0, 14, 0, 4)
            });
            PanelBody.Children.Add(new TextBlock
            {
                Text = _saveSnap == null ? "（没有存档）" : _saveSummary,
                FontSize = 13,
                Foreground = Br(155, 174, 176),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19
            });
            if (_saveSnap != null)
            {
                Button del = SmallBtn("删除存档", () =>
                {
                    Store.ClearRun();
                    RefreshSave();
                    ShowSettings();
                }, "删掉之后主菜单不再显示「继续航程」。");
                del.Margin = new Thickness(0, 10, 0, 0);
                del.HorizontalAlignment = HorizontalAlignment.Left;
                PanelBody.Children.Add(del);
            }

            Btn("试听音效", () => Sfx.Play("hit"), "按当前音量放一声命中。");
            Btn("恢复默认", () =>
            {
                Cfg.SfxVol = 70; Cfg.BgmVol = 45; Cfg.Muted = false;
                SettingsChanged();
            }, "音效 70%、音乐 45%、不静音。");
            Btn("返回主菜单", ShowMenu);
        }

        void SettingsChanged()
        {
            Cfg.Save();
            Cfg.Apply();
            if (!Cfg.Muted) Bgm.Play();
            ShowSettings();
        }

        // 一行设置：标签 + [−] 数值 [+]
        void SettingRow(string label, string value, Action dec, Action inc, string tip)
        {
            Grid g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock t = new TextBlock
            {
                Text = label,
                FontSize = 15,
                Foreground = Br(213, 222, 222),
                VerticalAlignment = VerticalAlignment.Center
            };
            if (tip != null) t.ToolTip = tip;
            g.Children.Add(t);

            Button minus = SmallBtn("−", dec, "调低 5%。");
            Grid.SetColumn(minus, 1);
            g.Children.Add(minus);

            TextBlock v = new TextBlock
            {
                Text = value,
                FontSize = 15,
                Foreground = Br(126, 227, 203),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(v, 2);
            g.Children.Add(v);

            Button plus = SmallBtn("＋", inc, "调高 5%。");
            Grid.SetColumn(plus, 3);
            g.Children.Add(plus);

            PanelBody.Children.Add(g);
        }

        Button SmallBtn(string text, Action act, string tip = null)
        {
            Button b = new Button
            {
                Padding = new Thickness(16, 6, 16, 6),
                FontSize = 16,
                MinWidth = 54,
                Margin = new Thickness(6, 0, 6, 0)
            };
            b.Content = text;
            if (tip != null) b.ToolTip = tip;
            b.Click += (s, e) => { Sfx.Play("click"); act(); };
            return b;
        }

        // ===== 结局 =====
        int CalcScore()
        {
            // 公式在 Game/Scoring.cs（纯函数，无头自检与平衡模拟共用同一份）
            return Scoring.Total(_run);
        }

        void ShowEnding(bool win) { ShowEnding(win ? EndingKind.Home : EndingKind.Lose); }

        void ShowEnding(EndingKind kind)
        {
            _phase = Phase.Ending;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面
            bool win = kind != EndingKind.Lose;
            // 四个结局原来共用 bgm_map：失败结局播"平静航行曲"，情绪是反的。
            // 现在失联用 BOSS 曲收尾，其余三种归航/驻守/起锚仍用 map。
            Bgm.Switch(kind == EndingKind.Lose ? "bgm_boss" : "bgm_map");
            // 三个活着回来的结局各收一下音：一段 4.45 秒的胜利尾声，只在结束时响一次。
            // 失联不给这一声——它该安静地沉下去。
            if (win) Sfx.Play("win", 0.85);
            int score = CalcScore();
            if (win) score += _run.TotalFloors > GameConfig.MiniBossFloor ? GameConfig.ClearBonusLong : GameConfig.ClearBonusShort;

            // 结局屏只留结局本身：整局的日志留在这里只会把结局挤到屏幕外
            LogList.Items.Clear();
            string endKey = kind == EndingKind.Home ? "home" : kind == EndingKind.Stay ? "stay" : kind == EndingKind.Awaken ? "awaken" : "lose";
            Image endPic = Art.Picture(ArtMap.Ending(endKey), 560, 315, true);
            if (endPic != null)
            {
                endPic.HorizontalAlignment = HorizontalAlignment.Center;
                endPic.Margin = new Thickness(0, 2, 0, 10);
                PanelBody.Children.Add(endPic);
            }
            string title = kind == EndingKind.Home ? "归航" : kind == EndingKind.Stay ? "驻守" : kind == EndingKind.Awaken ? "起锚" : "失联";
            Log("===== 航程结束 · " + title + " =====");
            string[] tail = kind == EndingKind.Home ? Narrative.EndingHome
                : kind == EndingKind.Stay ? Narrative.EndingStay
                : kind == EndingKind.Awaken ? Narrative.EndingAwaken
                : Narrative.EndingLose;
            // 结局按「你实际打的是谁」写第一句：原来不管打谁都写「零号的船散成了光」
            if (kind == EndingKind.Home)
            {
                tail = (string[])tail.Clone();
                tail[0] = _bossKind == BossKind.Zero ? "零号的最后一艘船散成了光。"
                        : _bossKind == BossKind.Scribe ? "记录员的灯灭了。名籍上，少了一行字。"
                        : _bossKind == BossKind.Cen ? "岑的锚松开了，海沟里第一次有了底。"
                        : "第 12 号的队形散了。它守的那条航路，第一次安静下来。";
            }
            for (int i = 0; i < tail.Length; i++) Narrate(tail[i]);

            Log("航程 " + _run.Floor + "/" + _run.TotalFloors + "，生命 " + _run.HP + "/" + _run.MaxHP + "，金币 " + _run.Gold
                + "，藏品 " + _run.Relics.Count + " 件，名籍 " + _run.MemoryShards + "，评分 " + score + "。");
            Log("战绩：全歼 " + _run.ClearCount + "/" + _run.BattleCount + " 场，击沉 " + _run.SunkCellsTotal
                + " 格，星数 " + _run.StarCount + "，全灭 " + _run.WipeCount + " 次。");

            // 沉银入账：本局打捞的局外资源，结算时汇入引航员档案
            int crystal = _run.TideCrystal + _run.Floor * 5 + (win ? 60 : 0) + _run.MemoryShards * 8;
            Profile.AddCrystal(crystal);
            Log("沉银 +" + crystal + "（汇入引航员档案，可用于吃水养成）。");

            // 战绩落盘：一局一条，附带航程/层数/分队/生命/金币/藏品数/结局
            int bestBefore = _best;
            Store.Record rec = new Store.Record();
            rec.Score = score;
            rec.Floors = _run.TotalFloors;
            rec.Floor = _run.Floor;
            rec.Win = win;
            rec.Faction = _squadIdx >= 0 ? SquadName(_squadIdx) : "";
            rec.Hp = _run.HP;
            rec.Gold = _run.Gold;
            rec.RelicCount = _run.Relics.Count;
            rec.Ending = title;
            Store.AddRecord(rec);
            Store.ClearRun();          // 这一局结束了，存档槽清空，菜单不再显示「继续航程」
            RefreshSave();
            if (Store.Ready)
            {
                LoadBest();
                if (score > bestBefore)
                {
                    // 破纪录的提示不抢 win 的头一秒：延 1.2 秒，落在尾声的空档里
                    Sfx.PlayAfter("relic", 1200, 0.8);
                    Log("新纪录：" + score + " 分。");
                }
            }
            else if (score > _best)
            {
                // 库断了也别把最高分丢掉：这一次运行内仍然记着
                _best = score;
                _bestText = "本次运行最高 " + score + " 分（存档目录不可写）";
                Sfx.PlayAfter("relic", 1200, 0.8);
                Log("新纪录：" + score + " 分（只在内存里）。");
            }

            Status("本局结束　　评分 " + score + "　　最高 " + _best);
            Hint("航程结束：评分 " + score + " 分。可以看排行榜，或回到主菜单重新出航。");
            // 截图/无头环境里 Background 级滚动来不及，这里同步滚一次
            try { LogList.UpdateLayout(); if (LogList.Items.Count > 0) LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]); }
            catch { }
            // 日志很长时，ScrollIntoView 在布局未完成前会失效，这里排到 Background 优先级再滚一次
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (LogList.Items.Count > 0) LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
            }), System.Windows.Threading.DispatcherPriority.Background);
            ClearActions();
            Btn("回到主菜单", ShowMenu);
            Btn("排行榜", ShowRank);
        }

        // ===== 引航员档案（局外养成） =====
        void ShowProfile()
        {
            _phase = Phase.Codex;
            ClearBody();
            Status("引航员档案");
            ClearActions();
            PanelTitle.Text = "引航员档案";
            Log("");
            Log("===== 吃水 =====");
            Log(Profile.Summary());
            Log("沉银要沉进锚里才算数：每消耗 200 点换一级吃水，吃水只增不减；留在口袋里的沉银不会自动变成等级。");
            Log("当前开局加成：生命 +" + Profile.BonusHp() + "、金币 +" + Profile.BonusGold()
                + "、改道折扣 " + Profile.RerouteDiscount() + "%"
                + (Profile.StartRelicSlots() > 0 ? "、开局额外藏品 +1" : "") + "。");

            Log("");
            Log("===== 与你同行的人 =====");
            string[] who = { "alan", "zhou", "iron", "first", "lantern" };
            WrapPanel roster = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) };
            for (int i = 0; i < who.Length; i++)
            {
                Image p = Art.Picture(ArtMap.Char(who[i]), 112, 149, true);
                if (p != null) { p.Margin = new Thickness(0, 0, 8, 8); roster.Children.Add(p); }
            }
            if (roster.Children.Count > 0) PanelBody.Children.Add(roster);
            for (int i = 0; i < who.Length; i++)
            {
                string[] bio = Narrative.CharacterBio(who[i]);
                for (int j = 0; j < bio.Length; j++) Log(bio[j]);
                Log("");
            }

            Log("===== 船籍册 =====");
            Profile.Load();
            if (Profile.Current.Names.Count == 0)
                Log("还没有起回完整的名字。精英作战和不期而遇能帮你找到它们。");
            else
                for (int i = 0; i < Profile.Current.Names.Count; i++) Log("· " + Profile.Current.Names[i]);

            ClearActions();
            PanelTitle.Text = "引航员档案";
            Btn("吃水 +1（200 沉银）", () =>
            {
                if (Profile.Attune())
                    Log("沉银入锚。吃水 " + Profile.Resonance + " 级：开局生命 +" + Profile.BonusHp()
                        + "、金币 +" + Profile.BonusGold() + "，改道折扣 " + Profile.RerouteDiscount()
                        + "，藏品槽 " + Profile.StartRelicSlots());
                else Log("沉银不够，还差 " + Math.Max(0, 200 - Profile.Available) + "。");
                ShowProfile();
            });
            Btn("返回主菜单", ShowMenu);
        }

        void ShowCodex()
        {
            _phase = Phase.Codex;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面
            Log("");
            Log("===== 收藏品图鉴（共 " + RelicPool.All.Length + " 件）=====");
            Log("本版本无跨局存档：图鉴展示全部藏品，不代表已收集。");
            ClearActions();
            // 四个品阶 + 诅咒（诅咒不进商店、不标价，只在事件里接过，所以单开一页）
            for (int t = 1; t <= 4; t++)
            {
                int tier = t;
                Btn(RelicPool.TierName((RelicTier)(t - 1)), () => ShowTier((RelicTier)(tier - 1)));
            }
            Btn(RelicPool.TierName(RelicTier.Cursed), () => ShowTier(RelicTier.Cursed));
            Btn("返回", ShowMenu);
        }

        void ShowTier(RelicTier tier)
        {
            ClearBody();
            if (tier == RelicTier.Cursed)
                Log("【诅咒】不出售：只在事件「低语」里主动接过，不接没有任何损失。");
            else
                Log("【" + RelicPool.TierName(tier) + "】基准价 " + TierBase(tier) + " 金");
            List<RelicType> list = RelicPool.ByTier(tier);
            for (int i = 0; i < list.Count; i++) RelicRow(list[i]);
        }

        // 图鉴一行：48px 图标 + 名字 + 效果。缺图时退化成纯文字，行高也不会塌。
        void RelicRow(RelicType t)
        {
            Grid g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Image img = Art.Icon(ArtMap.Small(ArtMap.Relic(t)), 46);
            if (img != null)
            {
                img.VerticalAlignment = VerticalAlignment.Top;
                g.Children.Add(img);
            }

            StackPanel sp = new StackPanel { Margin = new Thickness(img != null ? 10 : 0, 0, 0, 0) };
            sp.Children.Add(new TextBlock
            {
                Text = RelicPool.Name(t),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = Br(213, 222, 222)
            });
            sp.Children.Add(new TextBlock
            {
                Text = RelicPool.Desc(t),
                FontSize = 13,
                Foreground = Br(155, 174, 176),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            // 图鉴文案：Lore 是这件东西的来历，跟效果分开写，效果读快、文案读慢
            string lore = RelicPool.Lore(t);
            if (!string.IsNullOrEmpty(lore))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = lore,
                    FontSize = 12,
                    FontStyle = FontStyles.Italic,
                    Foreground = Br(118, 136, 138),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 18,
                    Margin = new Thickness(0, 4, 0, 0)
                });
            }
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            PanelBody.Children.Add(g);
        }

        static int TierBase(RelicTier tier)
        {
            if (tier == RelicTier.Cursed) return 0;   // 诅咒不出售、不标价
            if (tier == RelicTier.Common) return 100;
            if (tier == RelicTier.Rare) return 240;
            if (tier == RelicTier.Epic) return 420;
            return 640;
        }

        void ShowRank()
        {
            _phase = Phase.Rank;
            ClearBody();   // 进入新面板先清正文，避免上一屏的文字残留在下面
            ClearActions();
            Status("排行榜");
            Log("");
            Log("===== 航海日志 =====");
            for (int i = 0; i < Narrative.RankHeader.Length; i++) Log(Narrative.RankHeader[i]);
            if (!Store.Ready)
            {
                Log("存档目录不可写：" + (Store.LastError.Length > 160 ? Store.LastError.Substring(0, 160) : Store.LastError));
                Log("修好之前，成绩只在内存里；关掉程序就清空。");
            }
            else
            {
                Log("存档：" + Store.Root + "　共 " + Store.RecordCount() + " 条战绩　（按评分从高到低）");
                List<Store.Record> top = Store.Top(10);
                if (top.Count == 0)
                {
                    Log("还没有战绩。打一局，这里就会开始记。");
                }
                for (int i = 0; i < top.Count; i++)
                {
                    Log((i + 1) + ". " + top[i].Line());
                }
            }
            Btn("返回", ShowMenu);
        }

        // ===== 新手教程 =====
        // 与 v1 控制台版的 T1–T6 步骤一一对应，只是把「WASD 移光标 + F 开火」换成「直接点格子」。
        // 关键差别：教程里有固定目标格（_tutTargetX/Y），点错格不开火，只在提示行说明该点哪一格。

        void TutorialIntro()
        {
            _phase = Phase.Tutorial;
            _ctx = null;
            _player = null;
            _enemy = null;
            _revealEnemy = false;
            _tutMode = false;
            _tutTargetX = -1; _tutTargetY = -1;
            Program.Size = 6;
            BuildBoard(6, false, false);
            Paint();
            Status("新手教程");
            Hint("教程用一块固定的 6×6 海域，敌方 2 艘舰，走完约 4–6 分钟。");
            Log("");
            Log("===== 新手教程 =====");
            Log("你会依次学会：布阵、开火、读数、击沉、用技能、用炮弹。");
            Log("每一步右下角都有「提示」按钮：第一次讲一遍，第二次报出目标格，第三次直接替你做。");
            Log("教程局的产出不带入正式局，也不计入排行榜。");
            ClearActions();
            Btn("开始教程", StartTutorial);
            Btn("返回", ShowMenu);
        }

        void StartTutorial()
        {
            _tutMode = true;
            _tutStep = 1;
            _tutTargetX = -1; _tutTargetY = -1;
            _tutHelp = 0;

            _run.Fleet.Clear(); _run.Skills.Clear(); _run.Relics.Clear();
            _run.RelicPaidPrice.Clear(); _run.Shells.Clear();
            _run.HP = 3; _run.MaxHP = 3; _run.Gold = 0; _run.Floor = 1; _run.TotalFloors = 1;
            _run.CapBonus = 0; _run.AmmoBonus = 0; _run.MiniBossBonus = 0; _run.FreeRefresh = 0;
            _run.Fleet.Add(3);
            _run.Fleet.Add(2);

            Program.Size = 6;
            _player = new Board();
            _enemy = null;
            _revealEnemy = false;
            _placed.Clear();
            _deployIdx = 0;
            _horizontal = true;
            _ctx = null;
            _over = false;
            _phase = Phase.Deploy;
            BuildBoard(6, true, false);
            Log("");
            Log("===== T1 · 把自己的船放上去 =====");
            Log("你有 2 艘舰：3 格、2 格。敌方看不见你的布阵。");
            Log("点格子＝以该格为船头放下；「旋转」换横竖，「撤销」退回上一艘。");
            Status(StatusLine());
            DeployActions();
            Paint();
        }

        void TutorialBeginBattle()
        {
            if (_placed.Count < _run.Fleet.Count) { Hint("先把两艘舰都放上去。"); return; }

            _enemy = new Board();
            List<P> e1 = new List<P>();
            e1.Add(new P(0, 0));    // A1
            e1.Add(new P(1, 0));    // B1
            List<P> e2 = new List<P>();
            e2.Add(new P(5, 4));    // F5
            e2.Add(new P(5, 5));    // F6
            _enemy.PlaceEnemyAt(new List<P>[] { e1, e2 });

            _ctx = new BattleContext { Player = _player, Enemy = _enemy, Run = _run };
            _ctx.AllocIntel(Program.Size);
            _ctx.Budget = GameConfig.AmmoBudget(1);   // 与正片第 1 层同口径：教程不是无限子弹
            _ctx.RepairK = 0;
            _ctx.TutorialMode = true;

            _shots = 0;
            _ctx.ShotsUsed = 0;
            _over = false;
            _shellSel = -1;
            _freeShots = 0;
            _twinUsed = false;
            _torpGold = 0;

            _phase = Phase.Battle;
            _revealEnemy = false;
            BuildBoard(6, false, true);
            Log("");
            Log("===== T2 · 打空与命中 =====");
            Log("先点 C3（空格），再点 A1（敌舰所在）。");
            TutGo(2, 2, 2, "T2-1：点黄色 * 标出的 C3。它是空的。",
                  "打空格会显示 o（未中）。这一步是在「排除」。");
        }

        // 进入某一步：设目标格、刷新按钮与提示
        void TutGo(int step, int tx, int ty, string hint, string helpText)
        {
            _tutStep = step;
            _tutTargetX = tx;
            _tutTargetY = ty;
            _tutHelp = 0;
            _ctx.Guide = tx >= 0 ? new P(tx, ty) : null;
            _ctx.Hint = hint;
            Hint(hint);
            TutActions(helpText);
            Paint();
            Status(StatusLine());
        }

        void TutSkillStep()
        {
            _tutStep = 5;
            _tutTargetX = -1; _tutTargetY = -1; _tutHelp = 0;
            _ctx.Guide = null;
            _run.Skills.Clear();
            _run.Skills.Add(SkillType.Radar);

            Log("");
            Log("===== T4 · 用技能换情报 =====");
            Log("点「技能·雷达」：它把光标所在的一整行和一整列里有没有舰告诉你。");
            string hint = "T4：点右下角「技能·雷达」。";
            Hint(hint);
            _ctx.Hint = hint;
            TutActions("雷达侦察的是「一整行 + 一整列」，不是单个格子。");
            Paint();
            Status(StatusLine());
        }

        void TutShellStep()
        {
            _tutStep = 6;
            _tutTargetX = 3; _tutTargetY = 2; _tutHelp = 0;
            _ctx.Guide = new P(3, 2);        // D3
            _run.Shells.Clear();
            _run.Shells.Add(ShellPool.Make(ShellType.Cross));
            _shellSel = -1;

            Log("");
            Log("===== T5 · 炮弹：一发多格 =====");
            Log("先点「十字炮」选中它，再点 D3。一发盖 5 格，但也占 1 发弹药预算。");
            string hint = "T5：先选「十字炮」，再点黄色 * 的 D3。";
            Hint(hint);
            _ctx.Hint = hint;
            TutActions("十字炮打的是「中心 + 上下左右」共 5 格；选中后点 D3。");
            Paint();
            Status(StatusLine());
        }

        void TutActions(string helpText)
        {
            ClearActions();
            for (int i = 0; i < _run.Skills.Count; i++)
            {
                int idx = i;
                Btn("技能·" + SkillPool.Name(_run.Skills[i]), () => UseSkill(idx));
            }
            for (int i = 0; i < _run.Shells.Count; i++)
            {
                ShellData s = _run.Shells[i];
                int idx = i;
                Btn((_shellSel == i ? "▶ " : "") + s.Name + " " + s.CurrentAmmo, () =>
                {
                    _shellSel = (_shellSel == idx) ? -1 : idx;
                    TutActions(helpText);
                    Hint(_shellSel >= 0 ? "已选 " + s.Name + "：点黄色 * 开火。" : "已切回普通炮。");
                });
            }
            Btn("提示", () => TutHelp(helpText));
            Btn("退出教程", () =>
            {
                _tutMode = false;
                _tutTargetX = -1; _tutTargetY = -1;
                ShowMenu();
            });
        }

        void TutHelp(string helpText)
        {
            _tutHelp++;
            if (_tutHelp == 1)
            {
                Hint("提示：" + helpText);
                Log("  [提示] " + helpText);
                return;
            }
            if (_tutHelp == 2 && _tutTargetX >= 0)
            {
                string where = "目标格是 " + Program.Col(_tutTargetX) + (_tutTargetY + 1) + "（黄色 *）。";
                Hint(where);
                Log("  [提示] " + where);
                return;
            }
            Log("  [提示] 教程替你完成这一步。");
            TutAuto();
        }

        // 第三次「提示」：替玩家把这一步做完
        void TutAuto()
        {
            if (_tutStep == 5) { if (_run.Skills.Count > 0) UseSkill(0); return; }
            if (_tutStep == 6 && _shellSel < 0) { _shellSel = 0; TutActions("十字炮打 5 格。"); }
            if (_tutTargetX >= 0) FireAt(_tutTargetX, _tutTargetY);
        }

        void TutAfterShot(int result)
        {
            Paint();
            Status(StatusLine());

            if (_tutStep == 2)
            {
                Log("  ✓ 打空：C3 = o（未中）。");
                TutGo(3, 0, 0, "T2-2：点 A1。它打中了。",
                      "打 A1 会显示 X（命中）。命中之后就能推断整艘船的方向。");
                return;
            }
            if (_tutStep == 3)
            {
                Log("  ✓ 命中：A1 = X。");
                TutGo(4, 1, 0, "T3：点 B1——A1 右边那格。",
                      "同一艘船连续命中会累积到击沉。");
                return;
            }
            if (_tutStep == 4)
            {
                Log("  ✓ 击沉：敌方 2 格舰已沉（剩余 " + _enemy.ShipsAlive + " 艘）。");
                TutEnemyTurn();
                TutSkillStep();
                return;
            }
            if (_tutStep == 6)
            {
                Log("  ✓ 炮弹：十字炮打完，弹药归零。");
                Log("  炮弹每发也占 1 发弹药预算，所以要挑位置。");
                TutGo(7, 5, 4, "T6：敌方还剩一艘在 F 列，点 F5。",
                      "竖着的船也在 F5、F6。");
                return;
            }
            if (_tutStep == 7)
            {
                if (_enemy.ShipsAlive <= 0) { FinishTutorial(); return; }
                TutGo(8, 5, 5, "再点 F6。",
                      "F5 命中后，F6 就是同一艘船的下一格。");
                return;
            }
            if (_tutStep == 8)
            {
                if (_enemy.ShipsAlive <= 0) { FinishTutorial(); return; }
                Hint("还差一点，继续点 F 列剩下的格子。");
                return;
            }
        }

        void TutAfterSkill()
        {
            if (_tutStep != 5) return;
            Log("  ✓ 技能：情报已生成 " + _ctx.Intel.Count + " 条（见右侧日志）。");
            Log("  雷达只给大致位置，剩下的靠自己推。");
            TutShellStep();
        }

        // 教程里的敌方回合：先打一格空格，再命中你最长那艘舰的第一格
        void TutEnemyTurn()
        {
            Log("");
            Log("  敌方反击！（教程里第一炮必打空）");

            bool fired = false;
            for (int y = 0; y < 6 && !fired; y++)
            {
                for (int x = 0; x < 6 && !fired; x++)
                {
                    if (_player.Ship[y, x] || _player.Hit[y, x] || _player.Miss[y, x]) continue;
                    int r = _player.Attack(x, y);
                    Log("  敌方炮击 " + Program.Col(x) + (y + 1) + "：" + ResultText(r));
                    fired = true;
                }
            }

            ShipInfo longest = null;
            for (int i = 0; i < _player.Ships.Count; i++)
                if (longest == null || _player.Ships[i].Length > longest.Length) longest = _player.Ships[i];

            if (longest != null)
            {
                for (int i = 0; i < longest.Cells.Count; i++)
                {
                    P p = longest.Cells[i];
                    if (_player.Hit[p.Y, p.X]) continue;
                    int r2 = _player.Attack(p.X, p.Y);
                    Log("  敌方炮击 " + Program.Col(p.X) + (p.Y + 1) + "：" + ResultText(r2) + "（命中了你的舰）");
                    break;
                }
            }

            Log("  命中不会马上让你输，但评级下降会扣生命。");
            Paint();
            Status(StatusLine());
        }

        void FinishTutorial()
        {
            _tutStep = 9;
            _tutTargetX = -1; _tutTargetY = -1;
            _ctx.Guide = null;
            _phase = Phase.Tutorial;
            _revealEnemy = true;
            _tutDone = true;

            Log("");
            Log("===== 教程完成 =====");
            Log("  校验：敌方剩余 " + _enemy.ShipsAlive + " 艘；我方 " + _player.Ships.Count + " 艘；已用弹药 " + _ctx.ShotsUsed + " 发。");
            Log("  你学会了：布阵、开火、读数、击沉、用技能、用炮弹。");
            Log("  正式局：12 或 24 层，每层三选一去向（作战 / 行商 / 不期而遇 / 失与得）。");
            Log("  每场战斗有弹药预算，打完没全歼就要撤退（☆）；3★ 不掉血且收入最高。");
            Log("  教程局的产出不带入正式局，也不计入排行榜。");
            Status("教程完成 —— 可以开始正式游戏了");
            Hint("点「返回首屏」，再选「新游戏」。");
            ClearActions();
            Btn("返回首屏", ShowMenu);
            Paint();
        }

        // 美术资源自检：每类至少一张能加载，且缺图不影响任何逻辑
        // ===== 存档 / 设置 / BGM 自检 =====
        // Store.SelfTest 只写临时文件 _selftest_records.json 并自己删掉，不碰真正的 run.json。
        internal string SelfTestStore()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(Store.SelfTest());
            RefreshSave();   // 自检可能塞了演示存档（DSH_STORE_SEED_SAVE=1），刷一下缓存再报状态
            Cfg.Save();
            sb.AppendLine("cfg persist sfx='" + Store.GetSetting(Cfg.KeySfx, "") + "' bgm='" + Store.GetSetting(Cfg.KeyBgm, "") + "'"
                + " muted='" + Store.GetSetting(Cfg.KeyMuted, "") + "'");
            sb.AppendLine("cfg value sfx=" + Cfg.SfxVol + " bgm=" + Cfg.BgmVol + " muted=" + Cfg.Muted
                + " appliedVolume=" + Sfx.Volume.ToString("0.00") + " sfxMuted=" + Sfx.Muted);
            // 切曲链路：自检环境 Muted=true，Switch 走即时路径。
            // 这里只验证"目标曲真的落到 TrackName"；淡出淡入的听感只能在真机判断。
            Bgm.Switch("bgm_battle");
            sb.AppendLine("bgm switch battle -> " + Bgm.TrackName);
            Bgm.Switch("bgm_boss");
            sb.AppendLine("bgm switch boss -> " + Bgm.TrackName);
            Bgm.Switch("bgm_map");
            // 岑的专用曲也要过一遍：文件名和槽位名对齐，缺文件时这里会露出 file=False
            Bgm.Switch("bgm_boss_cen");
            sb.AppendLine("bgm switch cen -> " + Bgm.TrackName);
            // UI 三层音的文案映射：文案与音对不上时，这里会直接露出错位
            sb.AppendLine("ui sfx 返回=" + UiPick("返回") + " 上页=" + UiPick("◀ 上页")
                + " 迎战=" + UiPick("迎战") + " 起锚=" + UiPick("起锚：让所有记忆回到海面")
                + " 下潜=" + UiPick("下 潜") + " 其他=" + UiPick("藏品"));
            // 锚音三条的落盘与格式由 Sfx.Report() 的逐条明细覆盖（hz/bits/sec/pool）
            sb.AppendLine(Bgm.Report());
            sb.AppendLine("save run.json=" + (_saveSnap != null) + " summary='" + _saveSummary + "'");
            sb.AppendLine("settings panel=" + (PanelTitle != null));
            return sb.ToString();
        }

        // BOSS 差异自检：封锁区（第12号） / 起锚（零号） / 倒写（记录员）
        void EnterBossFight(BossKind kind, int floor, int total)
        {
            _trench = false;
            _trenchStage = 0;
            _run.Floor = floor;
            _run.TotalFloors = total;
            _run.HP = 5;
            _run.MaxHP = 5;
            _run.DeployLimit = 99;
            ShowMap();                 // ShowMap 会把 _boss 重置成 false，所以下面必须在它之后设
            BeginDeploy();
            RandomPlaceRest();
            _boss = true;
            _bossKind = kind;
            _elite = false;
            BeginBattle();
        }

        internal string SelfTestBossMech()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            // 1) 第 12 号：开局三格封锁区，点进去照样花一发、格子不变
            EnterBossFight(BossKind.Iron12, 12, 12);
            sb.Append("iron blocked0=" + _blocked.Count);
            int bx = -1, by = -1;
            for (int i = 0; i < Program.Size * Program.Size; i++)
                if (_blocked.Contains(i)) { bx = i % Program.Size; by = i / Program.Size; break; }
            int shots0 = _shots;
            if (bx >= 0)
            {
                FireAt(bx, by);
                sb.Append(" fireBlocked shots+" + (_shots - shots0));
                sb.Append(" stillclean=" + (!_enemy.Hit[by, bx] && !_enemy.Miss[by, bx]));
            }
            int blockedBefore = _blocked.Count;
            IronSpecial(3);
            sb.Append(" grow=" + (blockedBefore) + "->" + _blocked.Count);

            // 2) 零号：击沉一艘就起锚复活，但不会抢走最后一击
            EnterBossFight(BossKind.Zero, 24, 24);
            int ships0 = _enemy.Ships.Count;
            AfterShot(2, 0);
            sb.Append(" zeroShips=" + ships0 + "->" + _enemy.Ships.Count + " spawns=" + _zeroSpawns);
            // 战场日志里，BOSS 台词必须落在"剧情行"上（金色竖线那一路）
            bool narrRow = false;
            for (int i = LogList.Items.Count - 1; i >= 0 && i >= LogList.Items.Count - 4; i--)
            {
                LogLine lr = LogList.Items[i] as LogLine;
                if (lr != null && lr.Narr) { narrRow = true; break; }
            }
            sb.Append(" narrRow=" + narrRow);

            // 3) 记录员：每次绝活都倒写一格进度（不限第 1 招）
            EnterBossFight(BossKind.Scribe, 12, 12);
            ShipInfo es = null;
            for (int i = 0; i < _enemy.Ships.Count; i++) if (!_enemy.Ships[i].Sunk) { es = _enemy.Ships[i]; break; }
            if (es != null)
            {
                _enemy.Attack(es.Cells[0].X, es.Cells[0].Y);
                int hitsBefore = CountHits(_enemy);
                ScribeSpecial(2);   // 第 2 招：原来不修格
                int hitsAfter = CountHits(_enemy);
                sb.Append(" scribeHits=" + hitsBefore + "->" + hitsAfter);
            }
            return sb.ToString();
        }

        internal string SelfTestArt()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            Art.Reset();
            sb.Append("art root=" + System.IO.Directory.Exists(Art.RootDir) + " ");
            sb.Append("relic=" + Art.Has(ArtMap.Relic(RelicType.IronAnchor)));
            sb.Append(" relic48=" + Art.Has(ArtMap.Small(ArtMap.Relic(RelicType.IronAnchor))));
            sb.Append(" skill=" + Art.Has(ArtMap.Skill(SkillType.Scout)));
            sb.Append(" shell=" + Art.Has(ArtMap.Shell(ShellType.Cross)));
            sb.Append(" node=" + Art.Has(ArtMap.Node(NodeType.Combat)));
            sb.Append(" stamp3=" + Art.Has(ArtMap.Stamp(3)));
            sb.Append(" cover=" + Art.Has("cover.png"));
            sb.Append(" bg12=" + Art.Has(ArtMap.RouteBg(12)));
            sb.Append(" bg24=" + Art.Has(ArtMap.RouteBg(24)));
            sb.Append(" bgShop=" + Art.Has(ArtMap.ShopBg));
            int evBg = 0;
            for (int i = 0; i < 6; i++) if (Art.Has(ArtMap.EventBg(i))) evBg++;
            sb.Append(" bgEvent=" + evBg + "/6");
            sb.Append(" missing=" + Art.Has("icons/does_not_exist.png"));

            // 21 件藏品 + 5 技能 + 4 炮弹 + 5 节点 + 3 印章 全部必须命中
            int bad = 0;
            for (int i = 0; i < RelicPool.All.Length; i++) if (!Art.Has(ArtMap.Small(ArtMap.Relic(RelicPool.All[i])))) bad++;
            for (int i = 0; i < 5; i++) if (!Art.Has(ArtMap.Small(ArtMap.Skill((SkillType)i)))) bad++;
            for (int i = 0; i < 4; i++) if (!Art.Has(ArtMap.Small(ArtMap.Shell((ShellType)i)))) bad++;
            for (int i = 0; i < 5; i++) if (!Art.Has(ArtMap.Small(ArtMap.Node((NodeType)i)))) bad++;
            for (int i = 1; i <= 3; i++) if (!Art.Has(ArtMap.Small(ArtMap.Stamp(i)))) bad++;
            sb.Append(" allIcons missing_count=" + bad + " cached=" + Art.CachedCount);

            // 按钮带图后，快捷键还能靠文字找到它
            _phase = Phase.Menu;
            ShowMenu();
            Button probe = null;
            List<Button> list = EnabledButtons();
            for (int i = 0; i < list.Count; i++) if (ButtonText(list[i]).Contains("游 戏")) probe = list[i];
            sb.Append(" menuBtnText=\"" + (probe == null ? "<null>" : ButtonText(probe)) + "\"");
            probe = Btn("测试用按钮", () => { }, null, true, null, ArtMap.Relic(RelicType.IronAnchor));
            sb.Append(" iconBtnText=\"" + ButtonText(probe) + "\"");
            return sb.ToString();
        }

        // 自检用：当前可点按钮里有没有文案包含某串字
        bool HasAction(string frag)
        {
            List<Button> list = EnabledButtons();
            for (int i = 0; i < list.Count; i++)
                if (ButtonText(list[i]).Contains(frag)) return true;
            return false;
        }

        // ===== 无界面自检：DSH_UI_SMOKE=<输出文件> 时由 Launcher 调用 =====
        internal string SelfTest()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            StartNewGame();
            PickSquad(0);
            PickRoute(12);

            int guard = 0;
            bool uiDumped = false;
            bool uiResultDumped = false;
            while (_phase != Phase.Ending && guard < 600)
            {
                guard++;
                if (_phase == Phase.Map)
                {
                    // 新分支地图：选当前节点的第一个航向
                    MapNode cur = MapGen.Find(_map, _run.CurrentNode);
                    if (cur != null && cur.Next.Count > 0)
                    {
                        MapNode nxt = MapGen.Find(_map, cur.Next[0]);
                        EnterNode(nxt);
                    }
                    else break;
                }
                else if (_phase == Phase.Deploy)
                {
                    RandomPlaceRest();
                    if (_deployIdx < _run.Fleet.Count)
                    {
                        sb.AppendLine("deploy 未完成 floor=" + _run.Floor
                            + " 已放=" + _deployIdx + "/" + _run.Fleet.Count + " cap=" + CapNow());
                        break;
                    }
                    BeginBattle();
                }
                else if (_phase == Phase.Battle)
                {
                    if (!uiDumped)
                    {
                        uiDumped = true;
                        sb.AppendLine("status " + StatusLine().Replace("\n", " ‖ "));
                        sb.AppendLine("ui enemy=" + CellDump(_eCells) + " player=" + CellDump(_pCells));
                    }
                    AutoBattle();
                }
                else if (_phase == Phase.Result)
                {
                    if (!uiResultDumped)
                    {
                        uiResultDumped = true;
                        sb.AppendLine("uiResult " + StatusLine().Replace("\n", " ‖ "));
                        sb.AppendLine("ui enemy=" + CellDump(_eCells) + " player=" + CellDump(_pCells));
                    }
                    ContinueAfterBattle();
                }
                else if (_phase == Phase.Shop) ShowMap();
                else if (_phase == Phase.Event) ShowMap();
                else if (_phase == Phase.Trade)
                {
                    // 自检也要走一次成交：周潜线索只在「失与得」成交时给，
                    // 不成交的话起锚结局永远不开，这条断言就等于没测。
                    if (_run.Relics.Count > 0) TradeRelic(0);
                    if (_phase == Phase.Trade) ShowMap();
                }
                else if (_phase == Phase.Intro) ShowMap();   // 兜底：无头环境不点序章按钮
                else break;
            }

            sb.AppendLine("rounds=" + guard);
            sb.AppendLine("phase=" + _phase + " floor=" + _run.Floor + "/" + _run.TotalFloors
                + " hp=" + _run.HP + "/" + _run.MaxHP + " gold=" + _run.Gold
                + " relics=" + _run.Relics.Count + " skills=" + _run.Skills.Count
                + " shells=" + _run.Shells.Count);
            sb.AppendLine("score=" + CalcScore());
            sb.AppendLine("clue lantern=" + _run.LanternClue + " oldZhou=" + _run.OldZhouClue + " shards=" + _run.MemoryShards);
            return sb.ToString();
        }

        // 读回界面上真实画出来的字符，用于验证两块海域都渲染了
        string CellDump(Button[,] cells)
        {
            if (cells == null) return "(null)";
            int n = cells.GetLength(0);
            string s = "";
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    string c = cells[x, y].Content as string;
                    s += string.IsNullOrEmpty(c) ? "." : c;
                }
                s += "/";
            }
            return s;
        }

        void AutoBattle()
        {
            int guard = 0;
            while (!_over && guard < 400)
            {
                guard++;
                bool fired = false;
                for (int y = 0; y < Program.Size && !fired; y++)
                {
                    for (int x = 0; x < Program.Size && !fired; x++)
                    {
                        if (_enemy.Hit[y, x] || _enemy.Miss[y, x]) continue;
                        FireAt(x, y);
                        fired = true;
                    }
                }
                if (!fired) break;
            }
        }

        void AutoBattleStep()
        {
            for (int y = 0; y < Program.Size; y++)
            {
                for (int x = 0; x < Program.Size; x++)
                {
                    if (_enemy.Hit[y, x] || _enemy.Miss[y, x]) continue;
                    FireAt(x, y);
                    return;
                }
            }
        }

        // ===== 无界面自检（道具上限与炮弹回满）=====
        internal string SelfTestEconomy()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            StartNewGame(); PickSquad(0); PickRoute(12);

            // 0) 刷新次数按「每家店」独立：第一家用完 2 次，换一家又从 2 次开始
            _run.Gold = 1000;
            BeginShop();
            int rA0 = _refreshLeft;
            DoRefresh(); DoRefresh();
            int rA1 = _refreshLeft;
            BeginShop();
            int rB0 = _refreshLeft;
            sb.AppendLine("refresh per shop 进店A=" + rA0 + " 用完=" + rA1 + " 进店B=" + rB0
                + " gold=" + _run.Gold + "（应 2/0/2，金 1000-120=880）");

            // 1) 藏品不设上限
            _run.Relics.Clear(); _run.RelicPaidPrice.Clear();
            for (int i = 0; i < 12; i++) AddRelic(RelicType.NavyFlag, 100);
            sb.AppendLine("relics unlimited = " + _run.Relics.Count + " 件（连续加 12 次全都进来了，没有上限）");

            // 2) 技能上限 3：第 4 个买不了
            _run.Skills.Clear();
            _run.Skills.Add(SkillType.Scout);
            _run.Skills.Add(SkillType.Sonar);
            _run.Skills.Add(SkillType.Airstrike);
            _run.Gold = 9999;
            _stock.Clear();
            _stock.Add(new Offer { Kind = "skill", Label = "测试技能", Price = 100, Skill = SkillType.Radar });
            Buy(0);
            sb.AppendLine("skill cap: count=" + _run.Skills.Count + " sold=" + _stock[0].Sold + " gold=" + _run.Gold + "（应为 3 / False / 9999，即没花钱）");

            // 3) 炮弹买一次，每场回满
            _run.Shells.Clear();
            _stock.Clear();
            _stock.Add(new Offer { Kind = "shell", Label = "十字炮", Price = 90, Shell = ShellType.Cross });
            Buy(0);
            BeginDeploy(); RandomPlaceRest(); BeginBattle();
            int ammoFull = _run.Shells[0].CurrentAmmo;
            _shellSel = 0;
            FireAt(0, 0);
            int ammoAfter = _run.Shells[0].CurrentAmmo;
            int countAfter = _run.Shells.Count;
            BeginBattle();
            sb.AppendLine("shell: full=" + ammoFull + " after1shot=" + ammoAfter + " kept=" + countAfter + " nextBattle=" + _run.Shells[0].CurrentAmmo);
            ShowMenu();
            return sb.ToString();
        }
        // ===== 无界面自检（键盘快捷键）=====
        internal string SelfTestKeys()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            ShowMenu();
            sb.AppendLine("menu buttons=" + EnabledButtons().Count);
            bool toSquad = PressDigit(1);
            sb.AppendLine("digit1 -> phase=" + _phase + " ok=" + (toSquad && _phase == Phase.Squad));

            bool toRoute = PressDigit(1);
            sb.AppendLine("digit1 on squad -> phase=" + _phase + " ok=" + (toRoute && _phase == Phase.Route));

            bool back = ClickByKeyword("返回");
            sb.AppendLine("Esc(back) -> phase=" + _phase + " ok=" + (back && _phase == Phase.Squad));

            StartNewGame(); PickSquad(1); PickRoute(12);
            bool entered = PressDigit(1);
            sb.AppendLine("map digit1 -> phase=" + _phase + " ok=" + (entered && _phase == Phase.Deploy));

            bool horiz0 = _horizontal;
            ClickByKeyword("旋转");
            sb.AppendLine("R(rotate) " + horiz0 + " -> " + _horizontal + " ok=" + (horiz0 != _horizontal));

            ClickByKeyword("随机摆");
            sb.AppendLine("A(auto) deployed=" + (_deployIdx >= _run.Fleet.Count) + " phase=" + _phase);
            if (_run.Skills.Count == 0) _run.Skills.Add(SkillType.Radar);   // 造一个技能，测数字键能不能用
            BeginBattle();
            sb.AppendLine("battle phase=" + _phase + " skills=" + _run.Skills.Count + " buttons=" + EnabledButtons().Count);
            if (_run.Skills.Count > 0)
            {
                int intel0 = _ctx.Intel.Count;
                bool sk = PressDigit(1);
                sb.AppendLine("digit1 skill ok=" + sk + " intel " + intel0 + " -> " + _ctx.Intel.Count + " skills=" + _run.Skills.Count);
            }
            int shots0 = _shots;
            bool esc = ClickByKeyword("撤退");
            sb.AppendLine("Esc(retreat) phase=" + _phase + " ok=" + esc + " shots=" + shots0);
            ShowMenu();
            return sb.ToString();
        }
        // ===== 无界面自检（教程路径）=====
        // 走的是真实按钮路径：DeployClick / FireAt / UseSkill 都是界面上那几个方法
        internal string SelfTestTutorial()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            TutorialIntro();
            sb.AppendLine("intro phase=" + _phase + " size=" + Program.Size + " tutMode=" + _tutMode);

            StartTutorial();
            sb.AppendLine("start phase=" + _phase + " fleet=" + _run.Fleet.Count + " cap=" + CapNow()
                + " hp=" + _run.HP + "/" + _run.MaxHP + " step=" + _tutStep
                + " enemy=" + (_enemy == null ? "(null)" : "ok"));

            _horizontal = true;
            DeployClick(0, 0);         // 3 格横放 A1-C1
            _horizontal = false;
            DeployClick(0, 3);         // 2 格纵放 A4-A5
            sb.AppendLine("deploy idx=" + _deployIdx + "/" + _run.Fleet.Count
                + " placed=" + _placed.Count + " player=" + CellDump(_pCells));

            TutorialBeginBattle();
            sb.AppendLine("battle phase=" + _phase + " enemyShips=" + _enemy.ShipsAlive
                + " budget=" + _ctx.Budget + " step=" + _tutStep
                + " guide=" + (_ctx.Guide == null ? "-" : Program.Col(_ctx.Guide.X) + (_ctx.Guide.Y + 1)));

            FireAt(2, 2);
            sb.AppendLine("T2-miss step=" + _tutStep + " target=" + Program.Col(_tutTargetX) + (_tutTargetY + 1)
                + " enemy=" + CellDump(_eCells));
            FireAt(0, 0);
            sb.AppendLine("T2-hit  step=" + _tutStep + " shots=" + _ctx.ShotsUsed);
            FireAt(1, 0);
            sb.AppendLine("T3-sink step=" + _tutStep + " enemyShips=" + _enemy.ShipsAlive
                + " player=" + CellDump(_pCells));

            UseSkill(0);
            sb.AppendLine("T4-skill step=" + _tutStep + " intel=" + _ctx.Intel.Count
                + " skills=" + _run.Skills.Count
                + " intel0=" + (_ctx.Intel.Count > 0 ? _ctx.Intel[_ctx.Intel.Count - 1].Trim() : "-"));

            int ammoBefore = _run.Shells.Count > 0 ? _run.Shells[0].CurrentAmmo : -1;
            _shellSel = 0;
            FireAt(3, 2);
            sb.AppendLine("T5-shell step=" + _tutStep + " shells=" + _run.Shells.Count
                + " ammoBefore=" + ammoBefore + " shellSel=" + _shellSel);

            FireAt(5, 4);
            sb.AppendLine("T6-hit  step=" + _tutStep + " enemyShips=" + _enemy.ShipsAlive);
            FireAt(5, 5);
            sb.AppendLine("T6-sink step=" + _tutStep + " enemyShips=" + _enemy.ShipsAlive
                + " phase=" + _phase + " tutDone=" + _tutDone);

            sb.AppendLine("final reveal=" + _revealEnemy + " shots=" + _ctx.ShotsUsed
                + " status=" + StatusLine().Replace("\n", " ‖ "));
            sb.AppendLine("final enemy=" + CellDump(_eCells) + " player=" + CellDump(_pCells));

            ShowMenu();
            sb.AppendLine("backToMenu phase=" + _phase + " tutMode=" + _tutMode
                + " size=" + Program.Size + " actions=" + ActionPanel.Children.Count);

            // 门禁与三档提示：点错格不得耗弹药；连点三次「提示」应代打并进下一步
            TutorialIntro();
            StartTutorial();
            _horizontal = true;
            DeployClick(0, 0);
            _horizontal = false;
            DeployClick(0, 3);
            TutorialBeginBattle();
            int shots0 = _ctx.ShotsUsed;
            FireAt(0, 5);              // 目标本来是 C3，这是错格
            sb.AppendLine("gate wrongCell shots=" + _ctx.ShotsUsed + " (before=" + shots0 + ")"
                + " hint=" + HintText.Text);
            TutHelp("三档提示测试");
            sb.AppendLine("help#1 hint=" + HintText.Text);
            TutHelp("三档提示测试");
            sb.AppendLine("help#2 hint=" + HintText.Text);
            TutHelp("三档提示测试");
            sb.AppendLine("help#3 step=" + _tutStep + " shots=" + _ctx.ShotsUsed
                + " enemy=" + CellDump(_eCells));

            // 收尾：退出教程必须把 _tutMode 复位，否则后续正式局会走教程分支
            _tutMode = false;
            _tutTargetX = -1; _tutTargetY = -1;
            ShowMenu();
            sb.AppendLine("afterTutExit phase=" + _phase + " tutMode=" + _tutMode
                + " actions=" + ActionPanel.Children.Count);
            return sb.ToString();
        }

        // ===== 无界面自检（界面与分支覆盖面）=====
        internal string SelfTestScreens()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            StartNewGame();
            PickSquad(1);
            PickRoute(24);

            BeginShop();
            sb.AppendLine("shop offers=" + _stock.Count + " gold=" + _run.Gold);
            Buy(0);
            sb.AppendLine("after buy gold=" + _run.Gold + " sold=" + _stock[0].Sold + " items=" + _run.ItemCount);
            DoRefresh();
            BuyAmmoRefill();
            sb.AppendLine("after refresh+ammo gold=" + _run.Gold + " ammoBonus=" + _run.AmmoBonus);

            for (int i = 0; i < 3; i++)
            {
                BeginEvent();
                sb.AppendLine("event " + i + " actions=" + ActionPanel.Children.Count + " phase=" + _phase);
            }

            BeginTrade();
            sb.AppendLine("trade actions=" + ActHost().Children.Count + " cardBtns=" + CardBtnCount() + " phase=" + _phase);

            _run.Floor = 12;
            _run.TotalFloors = 24;
            ShowMap();
            sb.AppendLine("boss map phase=" + _phase + " boss=" + _boss);
            BeginDeploy();
            RandomPlaceRest();
            BeginBattle();
            int g = 0;
            while (!_over && g < 90)
            {
                g++;
                AutoBattleStep();
            }
            sb.AppendLine("boss battle over=" + _over + " turns=" + _turn + " shots=" + _shots
                + " outcome=" + _outcome + " phase=" + _phase);

            ShowCodex();
            ShowTier(RelicTier.Epic);
            ShowRank();
            sb.AppendLine("codex/rank ok phase=" + _phase + " best=" + _bestText);

            // 续行与结局分支：构造状态后调用真实方法（不伪造战斗结果）
            _run.Floor = 11; _run.TotalFloors = 24; _run.HP = 5; _outcome = BattleOutcome.Cleared;
            ContinueAfterBattle();
            sb.AppendLine("floor11 -> floor=" + _run.Floor + " phase=" + _phase + " boss=" + _boss);

            _run.Floor = 12; _run.TotalFloors = 24; _run.HP = 3; _run.MaxHP = 5;
            _outcome = BattleOutcome.Cleared;
            int bonusBefore = _run.MiniBossBonus;
            ContinueAfterBattle();
            sb.AppendLine("miniBoss +" + (_run.MiniBossBonus - bonusBefore) + " hp=" + _run.HP
                + " ammoBonus=" + _run.AmmoBonus + " freeRefresh=" + _run.FreeRefresh
                + " lootBtns=" + ActionPanel.Children.Count + " phase=" + _phase);

            _run.Floor = 12; _run.TotalFloors = 12; _run.HP = 4; _run.Gold = 500;
            _outcome = BattleOutcome.Cleared;
            ContinueAfterBattle();
            sb.AppendLine("shortWin phase=" + _phase + " best=" + _bestText);

            return sb.ToString();
        }

        // ===== 无界面自检（命中后的朝向箭头）=====
        // 音频自检：等 MediaOpened，再真实起播，看播放头是否前进
        internal string SelfTestAudio()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            bool muted = Sfx.Muted;
            Sfx.Muted = false;

            Pump(800);
            sb.AppendLine("audio (headless) opened=" + Sfx.OpenedCount + "/" + Sfx.Names.Length
                + " lastError='" + Sfx.LastError + "'");

            int before = Sfx.PlayCount;
            Sfx.Play("fire");
            Pump(1200);
            double pos = Sfx.PositionOf("fire");
            sb.AppendLine("audio playCount " + before + "->" + Sfx.PlayCount
                + " fire pos=" + pos.ToString("0.000") + " advanced=" + (pos > 0)
                + "  (无头流程不推进媒体管线，出声以 DSH_AUDIO_PROBE 真机日志为准)");

            Sfx.Muted = muted;
            return sb.ToString();
        }

        // 让 Dispatcher 空转 ms 毫秒（MediaPlayer 的打开/播放靠消息泵推进）
        static void Pump(int ms)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer(
                TimeSpan.FromMilliseconds(ms), System.Windows.Threading.DispatcherPriority.Normal,
                (s, e) => { frame.Continue = false; }, System.Windows.Threading.Dispatcher.CurrentDispatcher);
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            timer.Stop();
        }
        internal string SelfTestArrows()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            StartNewGame();
            PickSquad(1);
            PickRoute(12);
            BeginDeploy();
            RandomPlaceRest();
            BeginBattle();

            // 换成固定敌阵：横向 3 格 A1/B1/C1，纵向 3 格 F1/F2/F3
            _enemy = new Board();
            _enemy.PlaceEnemyAt(new List<P>[]
            {
                new List<P> { new P(0, 0), new P(1, 0), new P(2, 0) },
                new List<P> { new P(5, 0), new P(5, 1), new P(5, 2) }
            });
            _ctx.Enemy = _enemy;
            Paint();
            sb.AppendLine("setup ships=" + _enemy.Ships.Count + " alive=" + _enemy.ShipsAlive);

            FireAt(0, 0);
            sb.AppendLine("h1 A1=" + Glyph(0, 0) + " (只中 1 格，朝向未知)");
            FireAt(1, 0);
            sb.AppendLine("h2 A1=" + Glyph(0, 0) + " B1=" + Glyph(1, 0) + " C1=" + Glyph(2, 0));

            FireAt(5, 0);
            sb.AppendLine("v1 F1=" + Glyph(5, 0));
            FireAt(5, 1);
            sb.AppendLine("v2 F1=" + Glyph(5, 0) + " F2=" + Glyph(5, 1));
            FireAt(5, 2);
            sb.AppendLine("v3 F1=" + Glyph(5, 0) + " F2=" + Glyph(5, 1) + " F3=" + Glyph(5, 2)
                + " alive=" + _enemy.ShipsAlive);

            // 未命中的格子仍然什么都不显示
            sb.AppendLine("miss D4=" + Glyph(3, 3) + " 空盘=" + Glyph(4, 4));
            ShowMenu();
            sb.AppendLine("back phase=" + _phase);
            return sb.ToString();
        }

        // ===== 2026-11-25 多 BOSS / 诅咒藏品 / 归墟海沟自检 =====
        internal string SelfTestBoss()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            // 1) 四个 BOSS 的档案与立绘
            BossKind[] kinds = { BossKind.Iron12, BossKind.Zero, BossKind.Scribe, BossKind.Cen };
            for (int i = 0; i < kinds.Length; i++)
            {
                BossInfo bi = BossBook.Of(kinds[i]);
                sb.AppendLine("boss " + kinds[i] + " = " + bi.FullName + " 绝活=" + bi.Skills.Length
                    + " 立绘=" + ArtMap.BossPortrait(kinds[i]) + " 存在=" + Art.Has(ArtMap.BossPortrait(kinds[i])));
            }

            // 2) 诅咒的代价：归墟之锚扣生命上限，且不计入评分资产
            StartNewGame();
            PickSquad(0);
            PickRoute(12);
            int maxHp0 = _run.MaxHP;
            TakeCurse(RelicType.CursedAnchor);
            sb.AppendLine("归墟之锚 maxHp " + maxHp0 + "->" + _run.MaxHP
                + " 持有=" + RelicPool.Has(_run, RelicType.CursedAnchor)
                + " 评分价值=" + GameConfig.RelicValue(RelicType.CursedAnchor) + "（应为 0）");

            // 3) 隐藏 BOSS 判定：倒写名籍把第 12 层换成记录员
            _run.Relics.Add(RelicType.CursedLog);
            sb.AppendLine("持倒写名籍 12层=" + BossForFloor(12) + "（应 Scribe）");
            _run.Relics.Remove(RelicType.CursedLog);
            sb.AppendLine("不带诅咒 12层=" + BossForFloor(12) + "（应 Iron12），24层=" + BossForFloor(24));
            _run.TotalFloors = 24;
            sb.AppendLine("24层航程 12层=" + BossForFloor(12) + "（应 Iron12），终点=" + BossForFloor(24) + "（应 Zero）");
            _run.TotalFloors = 12;

            // 4) 海沟：通关不归航 → 三场 → 岑 → 净化 → 起锚结局
            _run.MaxHP = 20; _run.HP = 20;
            _run.Floor = _run.TotalFloors;
            _boss = true; _bossKind = BossKind.Zero; _outcome = BattleOutcome.Cleared;
            ContinueAfterBattle();
            sb.AppendLine("通关后 trench=" + _trench + " stage=" + _trenchStage + " phase=" + _phase);
            TrenchBattle();
            sb.AppendLine("海沟1场 floor=" + _run.Floor + " boss=" + _boss + " elite=" + _elite + " phase=" + _phase);
            _trenchStage = 3;
            TrenchBattle();
            sb.AppendLine("海沟终点 kind=" + _bossKind + "（应 Cen）phase=" + _phase);
            _outcome = BattleOutcome.Cleared;
            ContinueAfterBattle();
            sb.AppendLine("击败岑 净化=" + RelicPool.Has(_run, RelicType.PureAnchor)
                + " 净化后价值=" + GameConfig.RelicValue(RelicType.PureAnchor)
                + " phase=" + _phase + " trench=" + _trench);

            // 4b) 岑之前的前奏（2026-11-27）：硬仗 → 补给 → 行商 → 岑；以及掉落新概率
            sb.AppendLine("掉落概率 3★=" + GameConfig.DropChance(3, false) + " 2★=" + GameConfig.DropChance(2, false)
                + " 1★=" + GameConfig.DropChance(1, false) + " 0★=" + GameConfig.DropChance(0, false)
                + " 精英=" + GameConfig.DropChance(1, true) + "（应 40/30/20/0/100）");
            sb.AppendLine("行商标价 第1层=" + GameConfig.PriceAt(640, 1) + " 第12层=" + GameConfig.PriceAt(640, 12)
                + " 第24层=" + GameConfig.PriceAt(640, 24) + "（应 640/640/640）"
                + " 弹药补给 第1层=" + GameConfig.AmmoRefillPrice(1) + " 第24层=" + GameConfig.AmmoRefillPrice(24)
                + "（应 120/120）");
            _trench = true; _trenchStage = 3; _trenchPrelude = 0;
            _run.TotalFloors = 24;   // 归墟只在 24 层航程后开启，这里按真实层数测（floor 应为 27）
            _run.TrenchStage = 3; _run.TrenchPrelude = 0;
            ShowTrenchRest();
            sb.AppendLine("前奏入口 prelude=" + _trenchPrelude + " stage=" + _trenchStage + " 标题=" + PanelTitle.Text);
            _trenchPrelude = 1; _run.TrenchPrelude = 1;
            TrenchPreludeBattle();
            sb.AppendLine("前奏精英战 boss=" + _boss + " elite=" + _elite + " floor=" + _run.Floor
                + " kind=" + _bossKind + "（应 False/True/27/None）");
            _outcome = BattleOutcome.Cleared;
            ContinueAfterBattle();
            sb.AppendLine("打完硬仗 prelude=" + _trenchPrelude + " 标题=" + PanelTitle.Text);
            TrenchToShop();
            sb.AppendLine("补给后进货架 prelude=" + _trenchPrelude + " shopToCen=" + _shopToCen + " phase=" + _phase);
            _shopToCen = false; _trenchPrelude = 4; _run.TrenchPrelude = 4;
            TrenchBattle();
            sb.AppendLine("出店后到岑 kind=" + _bossKind + "（应 Cen）phase=" + _phase);
            _trench = false; _trenchStage = 0; _trenchPrelude = 0; _shopToCen = false;
            _run.TrenchStage = 0; _run.TrenchPrelude = 0;

            // 5) 锚生体：敌阵真的多一艘舰
            _bossKind = BossKind.None;
            BeginDeploy();
            RandomPlaceRest();
            BeginBattle();
            int ships0 = _enemy.Ships.Count;
            SpawnAnchorling();
            sb.AppendLine("锚生体 ships " + ships0 + "->" + _enemy.Ships.Count + " alive=" + _enemy.ShipsAlive);

            // 6) 演出节流：命中/沉船/回合台词一场最多 4 次，两次至少隔 2 回合（阶段台词不受限）
            _bossSayCount = 0; _bossSayLastTurn = -99;
            bool[] expect = { true, false, true, false, true, false, true, false, false, false };
            System.Text.StringBuilder gate = new System.Text.StringBuilder();
            bool gateOk = true;
            for (int t = 0; t < expect.Length; t++)
            {
                _turn = t;
                bool got = BossSayAllowed();
                gate.Append(got ? '1' : '0');
                if (got != expect[t]) gateOk = false;
            }
            sb.AppendLine("演出节流 turn0-9=" + gate + "（应 1010101000）通过=" + gateOk
                + " 计数=" + _bossSayCount);
            _bossSayCount = 0; _bossSayLastTurn = -99;

            // 7) 台词分流：miss 静默；我方沉船说沉船句，回合口白只说回合句
            sb.AppendLine("台词分流 miss='" + BossBook.Bark(BossKind.Iron12, "miss", 0) + "'（应空）");
            sb.AppendLine("台词分流 playerSunk='" + BossBook.Bark(BossKind.Iron12, "playerSunk", 0) + "'");
            sb.AppendLine("台词分流 turn='" + BossBook.Bark(BossKind.Iron12, "turn", 0) + "'");

            // 8) 演出字体：Game\Font 里的字族能不能真加载，加载不到就必须是回退（不是崩溃）
            sb.AppendLine("演出字体 ready=" + DisplayFont.Ready
                + " 族='" + (DisplayFont.Family != null ? DisplayFont.Family.Source : "缺失→回退")
                + "' 红字='" + BossSayText.FontFamily.Source + "' 名号='" + BossSayWho.FontFamily.Source + "'");

            // 9) 叙事接线：原来只在 Narrative.cs 里躺着、没有任何调用点的 18 段，现在由迎战页/二阶段读
            string[] z2 = BossPhaseTwoLines(BossKind.Zero);
            string[] i2 = BossPhaseTwoLines(BossKind.Iron12);
            sb.AppendLine("叙事接线 序章=" + Narrative.Prologue.Length + "段"
                + " 零号登场=" + BossIntroLines(BossKind.Zero).Length + "段"
                + " 第12号登场=" + BossIntroLines(BossKind.Iron12).Length + "段"
                + " 记录员登场=" + BossIntroLines(BossKind.Scribe).Length + "段"
                + " 岑登场=" + BossIntroLines(BossKind.Cen).Length + "段"
                + " 零号二阶段=" + z2.Length + "段"
                + " 第12号二阶段=" + i2.Length + "段"
                + " 岑二阶段=单句");
            sb.AppendLine("二阶段红字 零号='" + z2[2] + "'");
            sb.AppendLine("二阶段红字 第12号='" + i2[1] + "'");

            // 10) 周潜线索：一次「失与得」成交必须给 1 条，否则起锚结局永远开不出来
            _run.OldZhouClue = 0;
            if (_run.Relics.Count == 0)
            {
                _run.Relics.Add(RelicType.IronAnchor);
                _run.RelicPaidPrice.Add(0);
            }
            int relBefore = _run.Relics.Count;
            TradeRelic(0);
            sb.AppendLine("周潜线索 成交前=0 成交后=" + _run.OldZhouClue
                + " 藏品 " + relBefore + "->" + _run.Relics.Count + " phase=" + _phase);

            // 11) 起锚三选一：条件齐了才出第三个按钮，缺一条就不能出
            _run.LanternClue = 1; _run.OldZhouClue = 1; _run.MemoryShards = 8;
            ShowEndingChoice();
            sb.AppendLine("起锚按钮 齐条件=" + HasAction("起锚"));
            _run.OldZhouClue = 0;
            ShowEndingChoice();
            sb.AppendLine("起锚按钮 缺周潜线索=" + HasAction("起锚"));
            _run.OldZhouClue = 1;

            ShowMenu();
            return sb.ToString();
        }

        // ===== 2026-11-25 改版自检：情报落盘 / 吃水口径 / 评分维度 / 全灭返航 =====
        internal string SelfTestReview()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            // 1) 吃水：等级必须恒等于「已消耗沉银 / 200」。只读校验，绝不动真实档案。
            Profile.Load();
            sb.AppendLine("吃水 level=" + Profile.Resonance + " spent/200=" + (Profile.Current.Spent / 200)
                + " 一致=" + (Profile.Resonance == Profile.Current.Spent / 200)
                + " 可用沉银=" + Profile.Available + " 开局金币+" + Profile.BonusGold());

            // 2) 评分：同样推进层数，打得好必须更高；全灭要扣分
            RunState avoid = new RunState { Floor = 6, HP = 5, Gold = 100 };
            RunState fight = new RunState { Floor = 6, HP = 5, Gold = 100, ClearCount = 6, StarCount = 12, SunkCellsTotal = 60 };
            RunState wiped = new RunState { Floor = 6, HP = 5, Gold = 100, WipeCount = 2 };
            sb.AppendLine("评分 避战=" + Scoring.Total(avoid) + " 善战=" + Scoring.Total(fight)
                + " 全灭x2=" + Scoring.Total(wiped)
                + " 善战更高=" + (Scoring.Total(fight) > Scoring.Total(avoid))
                + " 全灭扣分=" + (Scoring.Total(wiped) < Scoring.Total(avoid)));

            // 3) 前期修复与敌方扰动
            sb.AppendLine("RepairK 1-6 层 = " + GameConfig.RepairK(1) + "," + GameConfig.RepairK(2) + ","
                + GameConfig.RepairK(3) + "," + GameConfig.RepairK(4) + "," + GameConfig.RepairK(5) + ","
                + GameConfig.RepairK(6) + "（旧版全 0）；敌方随机开枪比例=" + GameConfig.EnemyRandomShotPct + "%");

            // 4) 情报落盘：侦察要给 ◆ 与 ·，声呐要给整行底色，雾幕要把它们抹掉
            StartNewGame();
            PickSquad(0);
            PickRoute(12);
            // 把当前节点落到第一层（不走 EnterNode，避免随机到商店/事件节点），
            // 这样后面全灭返航回海图时 ShowMap 有合法的当前节点可用。
            MapNode home = MapGen.Find(_map, _run.CurrentNode);
            if (home != null && home.Next.Count > 0) _run.CurrentNode = home.Next[0];
            _run.Floor = 1;
            BeginDeploy();
            RandomPlaceRest();
            BeginBattle();
            _enemy = new Board();
            _enemy.PlaceEnemyAt(new List<P>[]
            {
                new List<P> { new P(0, 0), new P(1, 0), new P(2, 0) }
            });
            _ctx.Enemy = _enemy;
            _run.Skills.Clear();
            _run.Skills.Add(SkillType.Scout);
            _ctx.CursorX = 0; _ctx.CursorY = 0;
            UseSkill(0);
            int marks = 0, seens = 0;
            for (int y = 0; y < Program.Size; y++)
                for (int x = 0; x < Program.Size; x++)
                {
                    if (_ctx.Mark[y, x]) marks++;
                    if (_ctx.Seen[y, x]) seens++;
                }
            sb.AppendLine("侦察 mark=" + marks + " seen=" + seens
                + " A1=" + Glyph(0, 0) + " B1=" + Glyph(1, 0)
                + " 技能剩余=" + _run.Skills.Count + "（永久消耗，应为 0）");

            _run.Skills.Add(SkillType.Sonar);
            UseSkill(0);
            sb.AppendLine("声呐 RowState[0]=" + _ctx.RowState[0] + "（1=该行有船）");

            _gearFog = true;
            _run.Skills.Add(SkillType.Scout);
            UseSkill(0);
            int marksFog = 0;
            for (int y = 0; y < Program.Size; y++)
                for (int x = 0; x < Program.Size; x++) if (_ctx.Mark[y, x]) marksFog++;
            sb.AppendLine("雾幕后 mark=" + marksFog + "（应为 0）RowState[0]=" + _ctx.RowState[0]);
            _gearFog = false;

            // 5) 全灭 = 重伤返航：普通层回海图而不是终局；守锚者层原地重打
            _run.MaxHP = 20; _run.HP = 20;
            int hp0 = _run.HP;
            FinishBattle(BattleOutcome.Wiped);
            int hp1 = _run.HP;
            ContinueAfterBattle();
            sb.AppendLine("普通层全灭 hp " + hp0 + "->" + hp1 + " phase=" + _phase + "（应为 Map）");

            _run.Floor = _run.TotalFloors;
            _boss = true;
            BeginDeploy();
            RandomPlaceRest();
            BeginBattle();
            FinishBattle(BattleOutcome.Wiped);
            ContinueAfterBattle();
            sb.AppendLine("守锚者层全灭 phase=" + _phase + "（应为 Deploy，原地重打）hp=" + _run.HP);

            ShowMenu();
            return sb.ToString();
        }

        string Glyph(int x, int y)
        {
            if (_eCells == null || x < 0 || y < 0 || x >= _eCells.GetLength(0) || y >= _eCells.GetLength(1)) return "-";
            Button b = _eCells[x, y];
            string s = b.Content as string;
            return string.IsNullOrEmpty(s) ? "·" : s;
        }
        // ===== 无界面自检（技能一次性：用掉即消失，不恢复）=====
        internal string SelfTestSkills()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            StartNewGame();
            PickSquad(1);
            PickRoute(12);
            _run.Skills.Clear();
            _run.Skills.Add(SkillType.Radar);
            BeginDeploy();
            RandomPlaceRest();
            BeginBattle();
            sb.AppendLine("init skills=" + _run.Skills.Count + " text=" + SkillText());

            int intel0 = _ctx.Intel.Count;
            UseSkill(0);
            sb.AppendLine("use1 skills=" + _run.Skills.Count
                + " intel+" + (_ctx.Intel.Count - intel0) + " text=" + SkillText());

            // 技能改成一次性：用过之后技能栏里就没有它了，按钮也应该跟着少一个
            int skillBtns = 0; string label = "-";
            foreach (object c in ActionPanel.Children)
            {
                Button b = c as Button;
                if (b != null && ButtonText(b).Contains("技能")) { skillBtns++; label = ButtonText(b); }
            }
            sb.AppendLine("skillBtns=" + skillBtns + " label=" + label);
            sb.AppendLine("buttons=" + ActionPanel.Children.Count);

            intel0 = _ctx.Intel.Count;
            UseSkill(0);
            sb.AppendLine("use2 intel+" + (_ctx.Intel.Count - intel0) + " skills=" + _run.Skills.Count
                + " hint=" + HintText.Text);

            // 下一场：技能不会回来（因为已经用掉了）
            BeginBattle();
            sb.AppendLine("nextBattle skills=" + _run.Skills.Count + " text=" + SkillText());
            intel0 = _ctx.Intel.Count;
            UseSkill(0);
            sb.AppendLine("use3 intel+" + (_ctx.Intel.Count - intel0) + " skills=" + _run.Skills.Count);

            ShowMenu();
            sb.AppendLine("back skills=" + _run.Skills.Count + " phase=" + _phase);
            return sb.ToString();
        }
        // ===== 无界面自检（A3 进度条 / A4 悬停说明 / B5 战后三选一）=====
        internal string SelfTestUI()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            StartNewGame();
            PickSquad(1);
            PickRoute(12);
            ShowMenu();
            sb.AppendLine("menuTips = " + CountTips(MenuButtons) + " / buttons=" + MenuButtons.Children.Count);

            BeginDeploy();
            RandomPlaceRest();
            BeginBattle();
            sb.AppendLine("bar0 ammo=" + AmmoLabel.Text + " enemy=" + EnemyLabel.Text
                + " vis=" + BarRow.Visibility + " tips=" + CountTips()
                + " playerShips=" + _player.ShipsAlive);

            AutoBattleStep();
            AutoBattleStep();
            sb.AppendLine("bar2 ammo=" + AmmoLabel.Text + " enemy=" + EnemyLabel.Text
                + " bars=" + AmmoBar.Value + "/" + AmmoBar.Maximum
                + " ebar=" + EnemyBar.Value + "/" + EnemyBar.Maximum);

            // 命中一格：敌方进度条必须往上走
            int hx = -1, hy = -1;
            for (int y = 0; y < Program.Size && hx < 0; y++)
                for (int x = 0; x < Program.Size && hx < 0; x++)
                    if (_enemy.Ship[y, x] && !_enemy.Hit[y, x]) { hx = x; hy = y; }
            int eb0 = (int)EnemyBar.Value;
            FireAt(hx, hy);
            sb.AppendLine("barHit at=" + Program.Col(hx) + (hy + 1)
                + " ebar=" + eb0 + "->" + EnemyBar.Value + "/" + EnemyBar.Maximum
                + " ammo=" + AmmoLabel.Text + " over=" + _over);

            // A4：行商货架也要带说明
            if (!_over) { _run.Gold = 300; BeginShop(); }
            sb.AppendLine("shopTips = " + CountTips() + " / buttons=" + ActHost().Children.Count
                + " phase=" + _phase);

            // 船坞：买船涨编制、卖船回钱并缩编制，卖船要点两次
            _run.Gold = 900;
            BeginShop();
            int hullIdx = -1;
            for (int i = 0; i < _stock.Count; i++) if (_stock[i].Kind == "hull") hullIdx = i;
            int bf0 = _run.Fleet.Count, bc0 = _run.CapBonus, bg0 = _run.Gold;
            Buy(hullIdx);
            int boughtCells = _run.Fleet[_run.Fleet.Count - 1];
            sb.AppendLine("buyHull ships=" + bf0 + "->" + _run.Fleet.Count + " cap=" + bc0 + "->" + _run.CapBonus
                + " gold=" + bg0 + "->" + _run.Gold + " cells=" + boughtCells);
            int sellIdx = _run.Fleet.Count - 1;
            int sg0 = _run.Gold, sc0 = _run.CapBonus;
            SellShip(sellIdx);
            sb.AppendLine("sellArm gold=" + _run.Gold + " arm='" + _armKey + "'");
            SellShip(sellIdx);
            sb.AppendLine("sellShip ships=" + _run.Fleet.Count + " cap=" + sc0 + "->" + _run.CapBonus
                + " gold=" + sg0 + "->" + _run.Gold + " cells=" + boughtCells);

            // 技能销毁：一次瞄准、一次确认
            _run.Skills.Clear();
            _run.Skills.Add(SkillType.Scout);
            BeginShop();
            int sk0 = _run.Skills.Count;
            DestroySkill(0);
            sb.AppendLine("destroyArm skills=" + _run.Skills.Count + " arm='" + _armKey + "'");
            DestroySkill(0);
            sb.AppendLine("destroySkill skills=" + sk0 + "->" + _run.Skills.Count);

            // B5-1：选「招募」，之后再选别的必须被拒
            _run.HP = 3;
            int fleet0 = _run.Fleet.Count, cap0 = _run.CapBonus, ammo0 = _run.AmmoBonus;
            FinishBattle(BattleOutcome.Cleared);
            sb.AppendLine("result tips=" + CountTips() + " buttons=" + ActHost().Children.Count
                + " rewardPicked=" + _rewardPicked);
            sb.AppendLine("  state over=" + _over + " outcome=" + _outcome + " stars=" + _stars
                + " hp=" + _run.HP + "/" + _run.MaxHP + " shots=" + _shots + "/" + _ctx.Budget
                + " phase=" + _phase);
            PickReward("recruit");
            int candBtns = ActHost().Children.Count;
            sb.AppendLine("pickRecruit fleet=" + fleet0 + "->" + _run.Fleet.Count
                + " cap=" + cap0 + "->" + _run.CapBonus
                + " candBtns=" + candBtns
                + " picked=" + _rewardPicked + " phase=" + _phase);
            TakeRecruit(3, 99);  // 三选一里挑「巡洋舰」，掷点 99 = 必成：编制必须 +3、舰队 +1 艘
            sb.AppendLine("takeRecruit fleet=" + fleet0 + "->" + _run.Fleet.Count
                + " cap=" + cap0 + "->" + _run.CapBonus + " picked=" + _rewardPicked + " phase=" + _phase);
            // 招募失败：5 格舰掷点 0 必失败，编制与舰队都不能变，这次机会照样用掉
            int fleetF = _run.Fleet.Count, capF = _run.CapBonus;
            _rewardPicked = false;
            TakeRecruit(5, 0);
            sb.AppendLine("recruitFail fleet=" + fleetF + "->" + _run.Fleet.Count
                + " cap=" + capF + "->" + _run.CapBonus + " picked=" + _rewardPicked
                + " fail5=" + GameConfig.RecruitFailChance(5) + " fail2=" + GameConfig.RecruitFailChance(2));
            PickReward("ammo");
            sb.AppendLine("pickAgain ammoBonus=" + ammo0 + "->" + _run.AmmoBonus
                + " hint=" + HintText.Text);

            // B5-2：选「补给」
            BeginBattle();
            FinishBattle(BattleOutcome.Cleared);
            PickReward("ammo");
            sb.AppendLine("pickAmmo ammoBonus=" + _run.AmmoBonus + " phase=" + _phase);

            // B5-3：选「维修」（生命未满才生效，且不超过上限）
            BeginBattle();
            _run.HP = 1;
            FinishBattle(BattleOutcome.Cleared);
            int hpBefore = _run.HP;
            PickReward("repair");
            sb.AppendLine("pickRepair hp=" + hpBefore + "->" + _run.HP + "/" + _run.MaxHP
                + " phase=" + _phase);

            // B5-4：血满时维修应被拒，且仍可改选别的
            BeginBattle();
            _run.HP = _run.MaxHP;
            FinishBattle(BattleOutcome.Cleared);
            PickReward("repair");
            sb.AppendLine("repairFullHp hp=" + _run.HP + "/" + _run.MaxHP
                + " picked=" + _rewardPicked + " hint=" + HintText.Text);
            PickReward("ammo");
            sb.AppendLine("afterRefuseCanPick ammoBonus=" + _run.AmmoBonus
                + " picked=" + _rewardPicked);

            ShowMenu();
            sb.AppendLine("backMenu bar=" + BarRow.Visibility + " phase=" + _phase);
            return sb.ToString();
        }

        // ===== 手感自检（震屏 / 分档 / 延迟 / 飞字 / 白闪 / 红压）=====
        internal string SelfTestFeel()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            StartNewGame();
            PickSquad(1);
            PickRoute(12);
            BeginDeploy();
            RandomPlaceRest();
            BeginBattle();
            EnsureFx();
            sb.AppendLine("feel shake=" + (BattleLayer.RenderTransform is TranslateTransform)
                + " fxLayer=" + (FxLayer != null) + " white=" + (SinkFlash != null) + " hurt=" + (HurtVignette != null));

            // 格子上必须带缩放中心，否则放大是从左上角顶出去
            Button any = _eCells[0, 0];
            sb.AppendLine("feel cellScale=" + (any.RenderTransform is ScaleTransform)
                + " origin=" + any.RenderTransformOrigin.X + "," + any.RenderTransformOrigin.Y);

            int size = _eCells.GetLength(0);
            Button ec = _eCells[size / 2, size / 2];
            Button pc = _pCells[size / 2, size / 2];

            // 1) 命中：格子开始缩放动画，且不带飞字
            ResetFxTrace();
            FxShot(ec, 1, false);
            Paint();
            sb.AppendLine("feel hit trace=" + FxTraceText()
                + " punchAnim=" + ec.RenderTransform.HasAnimatedProperties
                + " fxKids=" + FxLayer.Children.Count);

            // 2) 打空水：延迟 70ms，涟漪元素必须真的加进画布
            int kids0 = FxLayer.Children.Count;
            ResetFxTrace();
            FxShot(ec, 0, false);
            Paint();
            SpawnRipple(120, 120, 44, 70);          // 无头没有布局，坐标单独给（真机走 CellBox）
            sb.AppendLine("feel miss trace=" + FxTraceText() + " rippleKids=" + kids0 + "->" + FxLayer.Children.Count);

            // 3) 击沉：白闪 + 飞字 + 延迟最长
            kids0 = FxLayer.Children.Count;
            ResetFxTrace();
            FxShot(ec, 2, false);
            Paint();
            SpawnLabel(120, 120, "击沉", Color.FromRgb(222, 182, 106), 110);
            sb.AppendLine("feel sink trace=" + FxTraceText()
                + " whiteAnim=" + SinkFlash.HasAnimatedProperties
                + " labelKids=" + kids0 + "->" + FxLayer.Children.Count
                + " cap=" + FxCap + "/" + FxLayer.Children.Count);

            // 4) 玩家挨打：红压必须亮，敌人回合的落点要比我方晚
            ResetFxTrace();
            FxShot(pc, 1, true);
            Paint();
            sb.AppendLine("feel hurt trace=" + FxTraceText() + " hurtAnim=" + HurtVignette.HasAnimatedProperties);

            // 4b) 精英/BOSS 加重：同一发击沉的档位要更高
            _elite = true;
            ResetFxTrace();
            FxShot(ec, 2, false);
            sb.AppendLine("feel tierElite trace=" + FxTraceText() + " mul=" + FxTierMul());
            _boss = true;
            ResetFxTrace();
            FxShot(ec, 2, false);
            sb.AppendLine("feel tierBoss trace=" + FxTraceText() + " mul=" + FxTierMul());
            _boss = false; _elite = false;

            // 4c) 碎片：击沉必须真的掉出碎片
            kids0 = FxLayer.Children.Count;
            SpawnDebris(120, 120, 44, 10, 110);
            sb.AppendLine("feel debris kids=" + kids0 + "->" + FxLayer.Children.Count);

            ResetFxTrace();
            if (!_over && _player.ShipsAlive > 0)
            {
                // 真打一炮：逻辑在 FireAt 里立刻结算，敌方回合的反馈必须排在我方之后
                int hx = -1, hy = -1;
                for (int y = 0; y < size && hx < 0; y++)
                    for (int x = 0; x < size && hx < 0; x++)
                        if (_enemy.Ship[y, x] && !_enemy.Hit[y, x]) { hx = x; hy = y; }
                FireAt(hx, hy);
                sb.AppendLine("feel order trace=" + FxTraceText() + " over=" + _over);
            }

            // 5) 炮弹/皮肤：每格独立画刷，动画不能串到别的格子
            SolidColorBrush b1 = (SolidColorBrush)ec.Background;
            SolidColorBrush b2 = (SolidColorBrush)_eCells[0, size - 1].Background;
            sb.AppendLine("feel brushDistinct=" + (b1 != b2)
                + " regulated=" + _bg.ContainsKey(ec) + "/" + _bg.ContainsKey(_eCells[0, size - 1]));

            // 6) 落点层 / 海面层：两层各自真的往画布加东西，而且互不串台
            int seaE0 = EnemySeaFx == null ? -1 : EnemySeaFx.Children.Count;
            int seaP0 = PlayerSeaFx == null ? -1 : PlayerSeaFx.Children.Count;
            kids0 = FxLayer.Children.Count;
            int nodes = SpawnRays(120, 120, 44, 8, 110, Color.FromRgb(226, 90, 80), 0)
                + SpawnDroplets(120, 120, 44, 8, 110, 0)
                + SpawnCrater(120, 120, 44, 110, 0)
                + SpawnHotCore(120, 120, 110, Color.FromRgb(226, 90, 80), 0);
            sb.AppendLine("impactPoint nodes=" + nodes + " fxKids=" + kids0 + "->" + FxLayer.Children.Count);
            int rings = EnemySeaFx == null ? -1 : SeaRing(EnemySeaFx, 260, 260, 520, 1.0, 110, false, 0);
            sb.AppendLine("seaWave rings=" + rings + " enemySeaFx=" + seaE0 + "->" + (EnemySeaFx == null ? -1 : EnemySeaFx.Children.Count)
                + " playerSeaFx=" + seaP0 + "->" + (PlayerSeaFx == null ? -1 : PlayerSeaFx.Children.Count)
                + " clip=" + (EnemySea != null && EnemySea.ClipToBounds));

            return sb.ToString();
        }

        // ===== 无界面自检（A2 战报卡 / A5 闪烁 / A7 卡片式选项）=====
        internal string SelfTestCards()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            // A2：打完一场，战报卡必须出现在盘面下方并填满行
            StartNewGame();
            PickSquad(1);
            PickRoute(12);
            BeginDeploy();
            RandomPlaceRest();
            BeginBattle();
            sb.AppendLine("battleReport vis=" + ReportCard.Visibility + " title='" + ReportTitle.Text + "'");
            _run.HP = 4;
            FinishBattle(BattleOutcome.Cleared);
            sb.AppendLine("report vis=" + ReportCard.Visibility + " phase=" + _phase
                + " title='" + ReportTitle.Text + "' rows=" + ReportBody.Children.Count
                + " drop='" + _dropName + "'");

            // A5：开一炮后，被点的格子要挂上动画；换盘后旧记录必须清掉
            _run.Gold = 300;
            BeginDeploy(); RandomPlaceRest(); BeginBattle();
            int hx = -1, hy = -1;
            for (int y = 0; y < Program.Size && hx < 0; y++)
                for (int x = 0; x < Program.Size && hx < 0; x++)
                    if (_enemy.Ship[y, x] && !_enemy.Hit[y, x]) { hx = x; hy = y; }
            FireAt(hx, hy);
            SolidColorBrush hitBrush = _eCells[hx, hy].Background as SolidColorBrush;
            sb.AppendLine("flash at=" + Program.Col(hx) + (hy + 1)
                + " animated=" + (hitBrush != null && hitBrush.HasAnimatedProperties)
                + " brushReg=" + _bg.ContainsKey(_eCells[hx, hy]));

            // A7：不期而遇 → 一张卡
            BeginEvent();
            sb.AppendLine("event cards=" + CardHost().Children.Count + " cardBtns=" + CardBtnCount() + " vis=" + CardPanel.Visibility
                + " phase=" + _phase + " btns=" + ActionPanel.Children.Count);
            // 六个事件各走一遍：卡片在、背景图在、而且六张路径互不相同
            string evArts = "";
            for (int i = 0; i < 6; i++)
            {
                BeginEvent(i);
                evArts += (i == 0 ? "" : "|") + ArtMap.EventBg(i);
                sb.AppendLine("event#" + i + " cards=" + CardHost().Children.Count
                    + " body=" + PanelBody.Children.Count
                    + " art=" + Art.Has(ArtMap.EventBg(i)));
            }
            sb.AppendLine("event distinct arts=" + (new System.Collections.Generic.HashSet<string>(
                evArts.Split('|')).Count) + "/6");

            // A7：失与得改成「藏品换藏品」：没藏品时卡片不可点；有藏品时每件给一个按钮
            List<RelicType> keepRelics = new List<RelicType>(_run.Relics);
            List<int> keepPaid = new List<int>(_run.RelicPaidPrice);
            _run.Relics.Clear();
            _run.RelicPaidPrice.Clear();
            BeginTrade();
            Border poor = FirstCard();
            sb.AppendLine("trade noRelic cards=" + CardHost().Children.Count
                + " cursor=" + (poor == null ? "null" : poor.Cursor.ToString())
                + " btns=" + ActionPanel.Children.Count
                + " hint='" + PanelNote.Text + "'");
            _run.Relics.AddRange(keepRelics);
            _run.RelicPaidPrice.AddRange(keepPaid);
            BeginTrade();
            Border rich = FirstCard();
            int goldBefore = _run.Gold;
            sb.AppendLine("trade rich cards=" + CardHost().Children.Count
                + " cursor=" + (rich == null ? "null" : rich.Cursor.ToString())
                + " gold=" + goldBefore + " relics=" + _run.Relics.Count
                + " btns=" + ActHost().Children.Count);

            // 真的换一次：藏品件数不变、金币不变、换出来的不是原来那件
            BeginTrade();
            sb.AppendLine("tradeSwap before=" + _run.Relics.Count + " first=" + RelicPool.Name(_run.Relics[0])
                + " gold=" + _run.Gold);
            TradeRelic(0);
            sb.AppendLine("tradeSwap after=" + _run.Relics.Count
                + " relics=" + string.Join("/", Array.ConvertAll(_run.Relics.ToArray(), r => RelicPool.Name(r)))
                + " gold=" + _run.Gold + " phase=" + _phase);

            ShowMenu();
            sb.AppendLine("backMenu report=" + ReportCard.Visibility + " cards=" + CardPanel.Children.Count
                + " cardVis=" + CardPanel.Visibility);
            return sb.ToString();
        }

        // 当前操作区里挂了多少个 ToolTip（A4：按钮悬停说明）
        // 卡里塞了几个可选按钮（CardAccept + CardOpt）
        Panel CardHost() { return IsPanelPhase() ? (Panel)PanelBody : CardPanel; }

        // 舞台上第一张卡（面板阶段卡在 PanelBody 里，和其它文字混在一起）
        Border FirstCard()
        {
            foreach (var c in CardHost().Children)
            {
                Border b = c as Border;
                if (b != null && b.Tag is StackPanel) return b;
            }
            return null;
        }

        int CardBtnCount()
        {
            int n = 0;
            foreach (var c in CardHost().Children)
            {
                Border bd = c as Border;
                if (bd == null) continue;
                StackPanel sp = bd.Tag as StackPanel;
                if (sp == null) continue;
                foreach (var ch in sp.Children) if (ch is Button) n++;
            }
            return n;
        }

        int CountTips(Panel host = null)
        {
            int n = 0;
            Panel p = host ?? ActHost();
            for (int i = 0; i < p.Children.Count; i++)
            {
                Button b = p.Children[i] as Button;
                if (b != null && b.ToolTip != null) n++;
                // 主菜单的按钮在封面上，卡片里的按钮在卡内，两种都要能数到
                Border bd = p.Children[i] as Border;
                if (bd != null && bd.Tag is StackPanel)
                    foreach (var ch in ((StackPanel)bd.Tag).Children)
                        if (ch is Button && ((Button)ch).ToolTip != null) n++;
            }
            return n;
        }
    }
}
