using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    // ===== 收藏品 =====

    public static class RelicPool
    {
        // 「微光雷达」原名「雷达」，与技能「雷达」同名，2026-11-25 改名以区分。
        static readonly string[] Names = {
            "铁锚", "望远镜", "信号弹", "航海日志", "海军旗", "侦察机",
            "快速装填", "海神三叉戟", "微光雷达", "舰长勋章", "黄金罗盘", "双联炮",
            "黄金舰队", "战术手册", "空袭指令", "鱼雷管", "雷达网",
            "战场指挥", "黄金罗盘·极", "舰队司令", "连环炮",
            "倒写名籍", "归墟之锚", "哑钟", "名籍正本", "起锚"
        };
        static readonly string[] Descs = {
            "本场编制+2格", "揭示敌1艘船全部格子并标在敌盘", "标出敌1艘船所在行",
            "每关结束+20金币", "每关结束+30金币", "开局扫描3×3并标在敌盘",
            "每回合最多追加1发", "每场随机击沉敌1艘船", "开局扫描3×3并标在敌盘",
            "本场编制+1格", "商店价格-30%", "首次命中后追加2格自选",
            "所有金币收益+50%", "开局标出敌所有船所在行", "每场随机攻击3x3一次",
            "本场每次击沉+30金(上限90)", "开局标出敌所有船所在行",
            "开局揭示敌1艘船全部格子并标在敌盘", "商店-50%，每关+100金币", "本场编制+2格", "每3发攻击追加1炮",
            "诅咒：敌方多一艘2格舰且我方情报失效；它指向第12层的一个名字",
            "诅咒：生命上限-1、每场预算-2；它指向通关之后的那段海",
            "诅咒：商店价格+25%；作为交换，金币收益+50%",
            "开局标出敌所有船所在行（净化）", "每场开始随机击沉敌1艘船（净化）"
        };
        static readonly string[] Lores = {
            "来自沉没的第一舰队的锚。它还在抵抗着什么，即使船早已不在。",
            "镜片上有一道裂纹。透过它看，海平面总是比实际更近一些。",
            "在无声的夜里，它是最后的呼喊。发出后，没人知道谁会看见。",
            "书页被海水泡过，字迹模糊。只有最后一页清晰：\"我们看到了\"。",
            "某支舰队的遗物。旗上的徽记已经不认得是哪个国家了。",
            "模型很轻，像纸做的。飞行时，它会告诉你一些事。",
            "老兵的肌肉记忆。他曾经在 1 秒内装填了 5 发。",
            "崭新出厂，新的不真实",
            "屏幕上有绿色的光点。有时候，它们会自己移动。",
            "颁发给那些从未返航的舰长。他们收到了它，也留住了它。",
            "指针不指北。它指向你最想去的地方。所以它一直在转。",
            "两发炮弹，一次机会。",
            "沉没的黄金舰队还在水下航行。它们会分给你一些战利品。",
            "空白页会自己写。翻到最后一页时，你会看到自己的名字。",
            "来自某个不存在的指挥部的电报。上面的日期永远是明天。",
            "管壁上刻着一行小字：\"不要回头看爆炸\"。",
            "网的另一端是谁在接收信号？没人知道。也没人敢问。",
            "你听见自己的声音在频道里下达命令。但你没有开口。",
            "你。在。哪。里。",
            "你从来没见过他。但每个舰长都说他的命令救过自己的命。",
            "三根炮管焊在一起。装填的人说，第二根永远比第一根准。",
            "上面的名字全是倒着写的。你读出一个，就少一个还记得它的人。",
            "锚沉得比船还深。握着它，你能听见海床以下还有一层海。",
            "钟不响。行商却照样给它让利——他们以为你听不见价签。",
            "倒着的名字被一一扶正。这一页，终于是活人写的。",
            "锚已起。海再也钉不住任何东西，包括你。"
        };
        static readonly bool[] Uniques = {
            true, true, false, false, false, false,
            true, true, false, false, false, true,
            false, true, true, false, true,
            true, true, false, true,
            true, true, true, true, true
        };

        public static RelicType[] All = (RelicType[])Enum.GetValues(typeof(RelicType));

        public static string Name(RelicType t) { return Names[(int)t]; }
        public static string Desc(RelicType t) { return Descs[(int)t]; }
        public static string Lore(RelicType t) { return Lores[(int)t]; }
        public static string Format(RelicType t) { return Name(t) + "（" + Desc(t) + "）"; }
        public static string FormatFull(RelicType t)
        {
            return Name(t) + "（" + Desc(t) + "）\n    " + Lore(t);
        }
        public static bool IsUnique(RelicType t) { return Uniques[(int)t]; }

        public static RelicTier Tier(RelicType t)
        {
            int i = (int)t;
            if (i >= (int)RelicType.CursedLog && i <= (int)RelicType.CursedBell) return RelicTier.Cursed;
            if (i >= (int)RelicType.PureLog) return RelicTier.Epic;   // 净化形态按史诗档计分
            if (i == (int)RelicType.ChainGun) return RelicTier.Rare;   // 连环炮按稀有档定价
            if (i <= 5) return RelicTier.Common;
            if (i <= 11) return RelicTier.Rare;
            if (i <= 16) return RelicTier.Epic;
            return RelicTier.Legendary;
        }

        public static string TierName(RelicTier t)
        {
            if (t == RelicTier.Common) return "普通";
            if (t == RelicTier.Rare) return "稀有";
            if (t == RelicTier.Epic) return "史诗";
            if (t == RelicTier.Cursed) return "诅咒";
            return "传说";
        }

        // 基准价（1 发弹药 ≈ 40 金）：普通 150 / 稀有 340 / 史诗 560 / 传说 820
        // 2026-11-30 上调：全局固定价，不随层数变；配合战后金币下调，一件藏品大约值 2 层满星收入。
        public static int BasePrice(RelicType t)
        {
            RelicTier tier = Tier(t);
            if (tier == RelicTier.Cursed) return 0;      // 诅咒不出售、不标价
            if (t == RelicType.ChainGun) return 480;
            if (tier == RelicTier.Common) return 150;
            if (tier == RelicTier.Rare) return 340;
            if (tier == RelicTier.Epic) return 560;
            return 820;
        }

        public static int Price(RelicType t) { return BasePrice(t); }

        public static List<RelicType> ByTier(RelicTier tier)
        {
            List<RelicType> list = new List<RelicType>();
            for (int i = 0; i < All.Length; i++)
                if (Tier(All[i]) == tier) list.Add(All[i]);
            return list;
        }

        // 普通随机池：只含 0..20 的非诅咒藏品。
        // 诅咒与净化形态绝不进随机掉落——诅咒只能由玩家在事件「低语」里主动接过，净化只能打出来。
        public static RelicType Random() { return (RelicType)Program.Rng.Next(0, 21); }

        public static RelicType RandomCommon()
        {
            return (RelicType)Program.Rng.Next(0, 6);
        }

        public static RelicType RandomByTierAfter(RelicTier t)
        {
            if (t == RelicTier.Common) return (RelicType)Program.Rng.Next(6, 12);
            if (t == RelicTier.Rare) return (RelicType)Program.Rng.Next(12, 17);
            if (t == RelicTier.Epic) return (RelicType)Program.Rng.Next(17, 20);
            return RelicType.IronAnchor;
        }

        public static bool CanAdd(RunState run, RelicType t)
        {
            if (!IsUnique(t)) return true;
            for (int i = 0; i < run.Relics.Count; i++)
                if (run.Relics[i] == t) return false;
            return true;
        }

        // 动态计算上场数（基础 + 收藏品加成）
        public static int GetDeployLimit(RunState run)
        {
            int limit = run.DeployLimit;
            for (int i = 0; i < run.Relics.Count; i++)
            {
                if (run.Relics[i] == RelicType.CaptainMedal) limit += 1;
                else if (run.Relics[i] == RelicType.FleetAdmiral) limit += 2;
            }
            return limit;
        }

        public static void ApplyStart(RelicType t, BattleContext ctx)
        {
            // 净化形态：效果单写，日志要用自己的名字，不能冒用原藏品
            if (t == RelicType.PureLog)
            {
                for (int i = 0; i < ctx.Enemy.Ships.Count; i++) ctx.ScanRow(ctx.Enemy.Ships[i].Cells[0].Y);
                ctx.Intel.Add("  [名籍正本] 所有敌舰所在行已标在敌盘上");
                return;
            }
            if (t == RelicType.PureAnchor)
            {
                List<ShipInfo> alivePure = new List<ShipInfo>();
                for (int i = 0; i < ctx.Enemy.Ships.Count; i++)
                    if (!ctx.Enemy.Ships[i].Sunk) alivePure.Add(ctx.Enemy.Ships[i]);
                if (alivePure.Count == 0) return;
                ShipInfo sp = alivePure[Program.Rng.Next(alivePure.Count)];
                for (int i = 0; i < sp.Cells.Count; i++) ctx.Enemy.Hit[sp.Cells[i].Y, sp.Cells[i].X] = true;
                sp.Sunk = true;
                ctx.Enemy.ShipsAlive--;
                ctx.Intel.Add("  [起锚] 海钉不住它了：开局击沉一艘敌舰！");
                return;
            }
            if (t == RelicType.IronAnchor)
            {
                ctx.BonusCells += 2;
                ctx.Intel.Add("  [铁锚] 本场上阵编制 +2 格");
            }
            else if (t == RelicType.CaptainMedal)
            {
                ctx.BonusCells += 1;
                ctx.Intel.Add("  [舰长勋章] 本场上阵编制 +1 格");
            }
            else if (t == RelicType.FleetAdmiral)
            {
                ctx.BonusCells += 2;
                ctx.Intel.Add("  [舰队司令] 本场上阵编制 +2 格");
            }
            else if (t == RelicType.Telescope)
            {
                if (ctx.Enemy.Ships.Count == 0) return;
                ShipInfo s = ctx.Enemy.Ships[Program.Rng.Next(ctx.Enemy.Ships.Count)];
                string line = "  [望远镜] 敌舰在 ";
                for (int i = 0; i < s.Cells.Count; i++)
                {
                    if (i > 0) line += "、";
                    line += Program.Col(s.Cells[i].X) + (s.Cells[i].Y + 1);
                }
                ctx.ScanShip(s);
                ctx.Intel.Add(line);
            }
            else if (t == RelicType.Flare)
            {
                if (ctx.Enemy.Ships.Count == 0) return;
                ShipInfo s = ctx.Enemy.Ships[Program.Rng.Next(ctx.Enemy.Ships.Count)];
                ctx.ScanRow(s.Cells[0].Y);
                ctx.Intel.Add("  [信号弹] 敌舰在第 " + (s.Cells[0].Y + 1) + " 行");
            }
            else if (t == RelicType.ScoutPlane)
            {
                int cx = Program.Rng.Next(Program.Size);
                int cy = Program.Rng.Next(Program.Size);
                string positions = "";
                for (int dy = 0; dy < 3; dy++)
                    for (int dx = 0; dx < 3; dx++)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if (nx >= Program.Size || ny >= Program.Size) continue;
                        if (ctx.Enemy.Ship[ny, nx])
                        {
                            if (positions.Length > 0) positions += "、";
                            positions += Program.Col(nx) + (ny + 1);
                        }
                    }
                if (positions == "")
                    ctx.Intel.Add("  [侦察机] " + Program.Col(cx) + (cy + 1) + " 附近：无舰船");
                else
                    ctx.Intel.Add("  [侦察机] " + Program.Col(cx) + (cy + 1) + " 附近：舰船在 " + positions);
                ctx.ScanArea(cx + 1, cy + 1, 1);
            }
            else if (t == RelicType.Radar)
            {
                int cx = Program.Rng.Next(Program.Size);
                int cy = Program.Rng.Next(Program.Size);
                string positions = "";
                for (int dy = 0; dy < 3; dy++)
                    for (int dx = 0; dx < 3; dx++)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if (nx >= Program.Size || ny >= Program.Size) continue;
                        if (ctx.Enemy.Ship[ny, nx])
                        {
                            if (positions.Length > 0) positions += "、";
                            positions += Program.Col(nx) + (ny + 1);
                        }
                    }
                if (positions == "")
                    ctx.Intel.Add("  [微光雷达] " + Program.Col(cx) + (cy + 1) + " 周围 3x3：无舰船");
                else
                    ctx.Intel.Add("  [微光雷达] " + Program.Col(cx) + (cy + 1) + " 周围 3x3：舰船在 " + positions);
                ctx.ScanArea(cx + 1, cy + 1, 1);
            }
            else if (t == RelicType.Trident)
            {
                List<ShipInfo> alive = new List<ShipInfo>();
                for (int i = 0; i < ctx.Enemy.Ships.Count; i++)
                    if (!ctx.Enemy.Ships[i].Sunk) alive.Add(ctx.Enemy.Ships[i]);
                if (alive.Count == 0) return;
                ShipInfo s = alive[Program.Rng.Next(alive.Count)];
                for (int i = 0; i < s.Cells.Count; i++)
                    ctx.Enemy.Hit[s.Cells[i].Y, s.Cells[i].X] = true;
                s.Sunk = true;
                ctx.Enemy.ShipsAlive--;
                ctx.Intel.Add("  [海神三叉戟] 击沉一艘敌舰！");
            }
            else if (t == RelicType.TacticalManual)
            {
                string line = "  [战术手册] 敌舰在行：";
                for (int i = 0; i < ctx.Enemy.Ships.Count; i++)
                {
                    if (i > 0) line += "、";
                    line += (ctx.Enemy.Ships[i].Cells[0].Y + 1);
                    ctx.ScanRow(ctx.Enemy.Ships[i].Cells[0].Y);
                }
                ctx.Intel.Add(line);
            }
            else if (t == RelicType.Airstrike)
            {
                int cx = Program.Rng.Next(1, Program.Size - 1);
                int cy = Program.Rng.Next(1, Program.Size - 1);
                int hits = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if (nx < 0 || nx >= Program.Size || ny < 0 || ny >= Program.Size) continue;
                        if (ctx.Enemy.Hit[ny, nx] || ctx.Enemy.Miss[ny, nx]) continue;
                        if (ctx.Enemy.Attack(nx, ny) >= 1) hits++;
                    }
                ctx.Intel.Add("  [空袭指令] " + Program.Col(cx) + (cy + 1) + " 附近命中 " + hits + " 次");
            }
            else if (t == RelicType.RadarNet)
            {
                string line = "  [雷达网] 敌舰在行：";
                for (int i = 0; i < ctx.Enemy.Ships.Count; i++)
                {
                    if (i > 0) line += "、";
                    line += (ctx.Enemy.Ships[i].Cells[0].Y + 1);
                    ctx.ScanRow(ctx.Enemy.Ships[i].Cells[0].Y);
                }
                ctx.Intel.Add(line);
            }
            else if (t == RelicType.BattleCommand)
            {
                if (ctx.Enemy.Ships.Count == 0) return;
                ShipInfo s = ctx.Enemy.Ships[Program.Rng.Next(ctx.Enemy.Ships.Count)];
                string line = "  [战场指挥] 敌舰在 ";
                for (int i = 0; i < s.Cells.Count; i++)
                {
                    if (i > 0) line += "、";
                    line += Program.Col(s.Cells[i].X) + (s.Cells[i].Y + 1);
                }
                ctx.ScanShip(s);
                ctx.Intel.Add(line);
            }
        }

        public static void ApplyEnd(RelicType t, RunState run)
        {
            if (t == RelicType.LogBook) run.Gold += 20;
            else if (t == RelicType.NavyFlag) run.Gold += 30;
            else if (t == RelicType.GoldCompassUltimate) run.Gold += 100;
        }

        public static int PriceModifier(RunState run)
        {
            bool compass = false, ultimate = false;
            for (int i = 0; i < run.Relics.Count; i++)
            {
                if (run.Relics[i] == RelicType.GoldCompass) compass = true;
                else if (run.Relics[i] == RelicType.GoldCompassUltimate) ultimate = true;
            }
            if (ultimate) return 50;
            if (compass) return 30;
            return 0;
        }

        public static int GoldModifier(RunState run)
        {
            int m = 100;
            for (int i = 0; i < run.Relics.Count; i++)
            {
                if (run.Relics[i] == RelicType.GoldFleet) m = m * 150 / 100;
                else if (run.Relics[i] == RelicType.CursedBell) m = m * 150 / 100;   // 哑钟的收益侧
            }
            return m;
        }

        // ===== 诅咒（2026-11-25）=====
        public static bool IsCursed(RelicType t) { return t >= RelicType.CursedLog && t <= RelicType.CursedBell; }
        public static bool Has(RunState run, RelicType t) { return run.Relics.Contains(t); }

        // 哑钟的诅咒侧：商店价格上浮百分比（0 = 不上浮）
        public static int PriceHike(RunState run) { return Has(run, RelicType.CursedBell) ? 25 : 0; }

        // 净化：诅咒原地变成正面形态，保留在同一个藏品位上
        public static bool Purify(RunState run, RelicType cursed, RelicType pure)
        {
            int i = run.Relics.IndexOf(cursed);
            if (i < 0) return false;
            run.Relics[i] = pure;
            if (i < run.RelicPaidPrice.Count) run.RelicPaidPrice[i] = 0;
            return true;
        }
    }
}
