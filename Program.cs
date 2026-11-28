using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace 海战棋肉鸽
{
    // v2（WPF 单 XAML 版）的全局静态：与 v1 控制台版同名同语义，供 Core 复用
    public static class Program
    {
        public static int Size = 10;
        public static Random Rng = new Random();

        public static string Col(int x)
        {
            return ((char)('A' + x)).ToString();
        }

        public static string ShipName(int len)
        {
            if (len <= 1) return "护卫舰";
            if (len == 2) return "驱逐舰";
            if (len == 3) return "巡洋舰";
            if (len == 4) return "战列舰";
            return "航空母舰";
        }
    }
}

namespace HaiZhanRogue.Wpf
{
    public static class Launcher
    {
        [STAThread]
        public static void Main()
        {
            string seed = Environment.GetEnvironmentVariable("DSH_SEED");
            int n;
            if (int.TryParse(seed, out n)) 海战棋肉鸽.Program.Rng = new Random(n);

            Application app = new Application();

            // 存档：目录不可写也不影响开局；设置从存档读回来（音效层初始化之后再落到音量上）
            Store.Init();

            // 音效：自检/截图时只加载不出声，正常游玩出声；DSH_NO_AUDIO=1 可全局静音
            Sfx.Muted = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DSH_UI_SMOKE"))
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DSH_UI_SNAP"))
                || Environment.GetEnvironmentVariable("DSH_NO_AUDIO") == "1";
            Sfx.Init();
            Cfg.Load();
            Cfg.Apply();

            string smoke = Environment.GetEnvironmentVariable("DSH_UI_SMOKE");
            if (!string.IsNullOrEmpty(smoke))
            {
                string result;
                try
                {
                    MainWindow.Headless = true;   // 无头流程不点按钮：序章分页直接跳过
                    MainWindow w = new MainWindow();
                    result = "== 主流程 ===" + Environment.NewLine + w.SelfTest()
                        + "== 教程 ===" + Environment.NewLine + w.SelfTestTutorial()
                        + "== 界面分支 ===" + Environment.NewLine + w.SelfTestScreens()
                        + "== A3/A4/B5 ===" + Environment.NewLine + w.SelfTestUI()
                        + "== A2/A5/A7 ==" + Environment.NewLine + w.SelfTestCards()
                        + "== 技能永久消耗 ==" + Environment.NewLine + w.SelfTestSkills()
                        + "== 改版自检：情报/吃水/评分/全灭返航 ==" + Environment.NewLine + w.SelfTestReview()
                        + "== 多BOSS与诅咒 ==" + Environment.NewLine + w.SelfTestBoss()
                        + "== 朝向箭头 ==" + Environment.NewLine + w.SelfTestArrows()
                        + "== 音效 ==" + Environment.NewLine + Sfx.Report()
                        + "== 打击音分层 ==" + Environment.NewLine + Mix.Report()
                        + "== 音频解码 ==" + Environment.NewLine + w.SelfTestAudio()
                        + "== 键盘快捷键 ==" + Environment.NewLine + w.SelfTestKeys()
                        + "== 道具上限与炮弹 ==" + Environment.NewLine + w.SelfTestEconomy()
                        + "== 美术资源 ==" + Environment.NewLine + w.SelfTestArt()
                        + "== 存档/设置/BGM ==" + Environment.NewLine + w.SelfTestStore()
                        + "== 手感 ==" + Environment.NewLine + w.SelfTestFeel()
                + "== BOSS 差异 ==" + Environment.NewLine + w.SelfTestBossMech();
                }
                catch (Exception ex)
                {
                    result = "ERR " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace;
                }
                System.IO.File.WriteAllText(smoke, result, new System.Text.UTF8Encoding(false));
                app.Shutdown();
                return;
            }

            // 截图钩子：DSH_UI_SNAP=<输出png路径>，配合 DSH_UI_SNAP_BOARD=<盘面边长> 可指定盘面
            string snap = Environment.GetEnvironmentVariable("DSH_UI_SNAP");
            if (!string.IsNullOrEmpty(snap))
            {
                string result;
                try
                {
                    MainWindow.Headless = true;   // 截图钩子同样没有点击：序章不参与
                    MainWindow w = new MainWindow();
                    int board;
                    if (int.TryParse(Environment.GetEnvironmentVariable("DSH_UI_SNAP_BOARD"), out board))
                        w.SnapBoard(board);
                    string step = Environment.GetEnvironmentVariable("DSH_UI_SNAP_STEP");
                    if (!string.IsNullOrEmpty(step)) w.SnapStep(step);
                    result = SnapWindow(w, snap);
                }
                catch (Exception ex)
                {
                    result = "ERR " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace;
                }
                System.IO.File.WriteAllText(snap + ".txt", result, new System.Text.UTF8Encoding(false));
                app.Shutdown();
                return;
            }

            app.Run(new MainWindow());
        }

        // 不显示窗口，直接把窗口内容渲染成 PNG（用于核对布局/标号）
        static string SnapWindow(MainWindow w, string path)
        {
            int width = (int)w.Width - 16;      // 去掉边框，近似客户区
            int height = (int)w.Height - 40;    // 去掉标题栏
            if (width < 320) width = 1320;
            if (height < 320) height = 900;
            w.Width = width;
            w.Height = height;
            FrameworkElement root = w.Content as FrameworkElement;
            if (root == null) return "no content";
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
            // 布局定了再画舰体/瞄准线，否则拿到的格子尺寸是 0
            string fleet = w.SnapRelayout();
            // 舰体/瞄准线是刚加进 Canvas 的，必须再排一次版，否则截图里是空的
            root.UpdateLayout();

            RenderTargetBitmap bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            // 窗口本身不参与渲染，这里先铺一层底色，否则截图是白底
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(10, 15, 19)), null, new Rect(0, 0, width, height));
                dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, width, height));
            }
            bmp.Render(dv);
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (System.IO.FileStream fs = new System.IO.FileStream(path, System.IO.FileMode.Create))
            {
                enc.Save(fs);
            }
            return "OK " + width + "x" + height + " path=" + path + " | " + fleet;
        }
    }
}
