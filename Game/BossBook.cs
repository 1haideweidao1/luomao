using System;

namespace 海战棋肉鸽
{
    // ===== BOSS 档案（2026-11-25）=====
    // 每个 BOSS 一套独立的绝活，不再共用循环换皮：
    //   第 12 号 = 封锁：多格炮击、整行齐射、削弹药，考验走位与弹药分配。
    //   零号     = 消耗：修复弹孔、整列齐射、更狠的预算削减，考验集火速度。
    //   记录员   = 倒写：改写你的情报与经济，克制侦察流与发育流（隐藏，由倒写名籍解锁）。
    //   岑       = 起锚：召唤新舰、十字齐射、三阶段，归墟海沟的终点（隐藏，由归墟之锚解锁）。
    public class BossInfo
    {
        public string Name;          // 第 12 号 / 零号 / 记录员 / 岑
        public string Title;         // 封锁 / 初锚 / 倒写者 / 起锚者
        public string[] Skills;      // 绝活说明，迎战前列给玩家看
        public string[] Intro;       // 开战前的叙述
        public string PhaseTwoLine;
        public string PhaseThreeLine; // 只有岑有第三阶段
        public string Hint;          // 一句话对策提示
        public string FullName { get { return Name + " · " + Title; } }
    }

    public static class BossBook
    {
        public static BossInfo Of(BossKind kind)
        {
            if (kind == BossKind.Scribe)
            {
                return new BossInfo
                {
                    Name = "记录员",
                    Title = "倒写者",
                    Skills = new string[]
                    {
                        "倒写：每次绝活修复敌舰 1 格——你打掉的进度，他一笔一笔写回来",
                        "涂改：情报记号全部作废，弹药预算 -2",
                        "焚稿：随机 3 格，金币 -50",
                        "二阶段：海雾常驻，你的侦察再也标不上"
                    },
                    Intro = new string[]
                    {
                        "马灯的光是冷的。他提着它，站在你收集的那些名字中间。",
                        "「你捞上来的每一个名字，我这儿都有一页。」他翻开名籍，「现在，把它们还给我。」"
                    },
                    PhaseTwoLine = "这一页，我替你撕了。",
                    PhaseThreeLine = null,
                    Hint = "对策：别把胜算押在侦察上，靠命中后追打相邻格的基本功。"
                };
            }
            if (kind == BossKind.Cen)
            {
                return new BossInfo
                {
                    Name = "岑",
                    Title = "起锚者",
                    Skills = new string[]
                    {
                        "锚生体：敌阵里新长出一艘 2 格舰，拖得越久越难打",
                        "潮汐：整行加整列的十字齐射",
                        "归墟：修复敌舰 2 格，弹药预算 -3",
                        "三阶段：残血时炮击间隔再缩一半"
                    },
                    Intro = new string[]
                    {
                        "海沟底部没有海图。只有一个人，坐在一具比船还大的锚上。",
                        "「你终于下来了。」她没有回头，「我教过你怎么起锚。现在，让我看看你学没学会。」"
                    },
                    PhaseTwoLine = "锚不是你该起的东西。",
                    PhaseThreeLine = "那就一起上去。",
                    Hint = "对策：速战速决。她的锚生体每多一轮，你就多一分输面。"
                };
            }
            if (kind == BossKind.Zero)
            {
                return new BossInfo
                {
                    Name = "零号",
                    Title = "初锚",
                    Skills = new string[]
                    {
                        "起锚：你每击沉一艘，它就复活一艘 2 格残骸舰（本场上限 2 次；最后一击不会被抢）",
                        "舰桥齐射：一整列，外加 1 格",
                        "钟鸣：随机 2 格，弹药预算 -3",
                        "二阶段：绝活更频繁（每 3 回合），每招多压 1 格"
                    },
                    Intro = new string[]
                    {
                        "舰桥在海床上立起来，像一座不愿倒下的碑。",
                        "「大静默，是我们自己选的。」"
                    },
                    PhaseTwoLine = "大静默，是我们自己选的。",
                    PhaseThreeLine = null,
                    Hint = "对策：盯准一艘往死里打，别让它把弹孔一个个修回去。"
                };
            }
            // 默认：第 12 号
            return new BossInfo
            {
                Name = "第 12 号",
                Title = "封锁",
                Skills = new string[]
                {
                    "封锁区：开局钉死 3 格空位，每次绝活再钉 1 格（上限 6 格）。灰格打不进去，照样花一发",
                    "全行齐射：一整行",
                    "鱼雷幕：随机 3 格，弹药预算 -2",
                    "二阶段：绝活更频繁（每 3 回合），每招多压 1 格"
                },
                Intro = new string[]
                {
                    "锚链从脚踝一路拖到看不见的地方。它们站成队列，像一排还没被允许沉没的人。",
                    "「航路……封闭！」"
                },
                PhaseTwoLine = "航路……封闭！",
                PhaseThreeLine = null,
                Hint = "对策：整行齐射躲不掉，提前把修复舰的恢复次数算进耐久里。"
            };
        }

        // ===== 台词（2026-11-26）=====
        // 四个 BOSS 各说各的话：原来共用一个池子，零号会说出第 12 号「奉命守航道」的台词，
        // 与零号「落锚是我们自己选的」的设定直接冲突。what = hit / sink / playerSunk / turn。
        public static string Bark(BossKind kind, string what, int turn)
        {
            string[] hit, sink, sunk, turns;
            if (kind == BossKind.Zero)
            {
                hit  = new string[] { "「手很稳。」", "「再往左一格。你自己知道。」" };
                sink = new string[] { "「散得干净。像我们当年。」", "「沉了就轻了。」" };
                sunk = new string[] { "「你也开始落锚了。」" };
                turns = new string[] { "「我不拦你了。」", "「海床上有我们的名字。」", "「别急着打完，听完。」" };
            }
            else if (kind == BossKind.Scribe)
            {
                hit  = new string[] { "「记下了。这一页写你的名字。」", "「你打得很准，我写得很慢。」" };
                sink = new string[] { "「沉了就好写。」", "「名字轻，纸才装得下。」" };
                sunk = new string[] { "「这一笔我替你收着。」" };
                turns = new string[] { "「你的情报全是倒的。」", "「翻页了。」", "「别念出我的名字。」" };
            }
            else if (kind == BossKind.Cen)
            {
                hit  = new string[] { "「准。」", "「继续，别停。」" };
                sink = new string[] { "「锚还在，船就不算沉。」", "「你学会了一半。」" };
                sunk = new string[] { "「我教过你怎么起锚。」" };
                turns = new string[] { "「海沟底下没有退路。」", "「你听见的不是我。」", "「上来。别留在下面。」" };
            }
            else
            {
                hit  = new string[] { "「航路……封闭！」", "「偏了。回去。」" };
                sink = new string[] { "「沉一艘，航道还封着。」" };
                sunk = new string[] { "「你们的船比铁皮还脆。」" };
                turns = new string[] { "「最后一道令是守住航道。」", "「令没撤，我们就不散。」", "「回去。」" };
            }

            if (what == "playerSunk") return sunk[turn % sunk.Length];
            if (what == "sink") return sink[turn % sink.Length];
            if (what == "hit") return hit[turn % hit.Length];
            if (what == "playerSunk") return sunk[turn % sunk.Length];
            if (what == "turn") return turns[turn % turns.Length];
            return "";   // miss 等未定义情形不说话，别拿回合口白顶替
        }
    }
}
