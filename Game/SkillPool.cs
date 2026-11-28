using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    // ===== 技能 =====

    public static class SkillPool
    {
        // 技能是永久消耗品（2026-11-25 与用户确认）：用掉即消失，不随战斗恢复。
        // 情报类技能除了写日志，还会把结果直接标到敌方棋盘上（◆ 确认舰体 / · 已扫为空 / 整行底色）。
        // 「震深雷」原名「深水炸弹」，与同名炮弹容易混淆，故改名。
        static readonly string[] Names = { "侦察", "声呐", "空袭", "雷达", "震深雷" };
        static readonly string[] Descs = {
            "扫描光标周围 3×3，结果标在敌盘上", "标出一艘未沉敌舰所在的整行", "随机攻击 3×3 一次",
            "扫描光标所在的整行与整列", "光标格若为空，相邻 4 格也判定"
        };

        public static string Name(SkillType t) { return Names[(int)t]; }
        public static string Desc(SkillType t) { return Descs[(int)t]; }
        public static string Format(SkillType t) { return Name(t) + "（" + Desc(t) + "）"; }

        public static SkillType Random() { return (SkillType)Program.Rng.Next(5); }

        public static void Use(SkillType t, BattleContext ctx)
        {
            if (t == SkillType.Scout)
            {
                int cx = ctx.CursorX, cy = ctx.CursorY;
                string positions = "";
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if (nx < 0 || nx >= Program.Size || ny < 0 || ny >= Program.Size) continue;
                        if (ctx.Enemy.Ship[ny, nx])
                        {
                            if (positions.Length > 0) positions += "、";
                            positions += Program.Col(nx) + (ny + 1);
                        }
                    }
                string center = Program.Col(cx) + (cy + 1);
                ctx.ScanArea(cx, cy, 1);
                if (positions == "")
                    ctx.Intel.Add("  [侦察] 光标 " + center + " 周围 3x3：无舰船");
                else
                    ctx.Intel.Add("  [侦察] 光标 " + center + " 周围 3x3：舰船在 " + positions);
            }
            else if (t == SkillType.Sonar)
            {
                List<ShipInfo> alive = new List<ShipInfo>();
                for (int i = 0; i < ctx.Enemy.Ships.Count; i++)
                    if (!ctx.Enemy.Ships[i].Sunk) alive.Add(ctx.Enemy.Ships[i]);
                if (alive.Count == 0) { ctx.Intel.Add("  [声呐] 无敌舰"); return; }
                ShipInfo s = alive[Program.Rng.Next(alive.Count)];
                List<int> marked = new List<int>();
                string rows = "";
                for (int i = 0; i < s.Cells.Count; i++)
                {
                    int ry = s.Cells[i].Y;
                    ctx.ScanRow(ry);
                    if (marked.Contains(ry)) continue;
                    marked.Add(ry);
                    if (rows.Length > 0) rows += "、";
                    rows += (ry + 1);
                }
                ctx.Intel.Add("  [声呐] 敌舰在第 " + rows + " 行（已在敌盘上标色）");
            }
            else if (t == SkillType.Airstrike)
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
                ctx.Intel.Add("  [空袭] " + Program.Col(cx) + (cy + 1) + " 附近命中 " + hits + " 次");
            }
            else if (t == SkillType.Radar)
            {
                int cx = ctx.CursorX, cy = ctx.CursorY;
                string positions = "";
                for (int x = 0; x < Program.Size; x++)
                {
                    if (ctx.Enemy.Ship[cy, x])
                    {
                        if (positions.Length > 0) positions += "、";
                        positions += Program.Col(x) + (cy + 1);
                    }
                }
                for (int y = 0; y < Program.Size; y++)
                {
                    if (y == cy) continue;
                    if (ctx.Enemy.Ship[y, cx])
                    {
                        if (positions.Length > 0) positions += "、";
                        positions += Program.Col(cx) + (y + 1);
                    }
                }
                string center = Program.Col(cx) + (cy + 1);
                for (int x = 0; x < Program.Size; x++) ctx.ScanCell(x, cy);
                for (int y = 0; y < Program.Size; y++) ctx.ScanCell(cx, y);
                if (positions == "")
                    ctx.Intel.Add("  [雷达] 光标 " + center + " 所在行列：无舰船");
                else
                    ctx.Intel.Add("  [雷达] 光标 " + center + " 所在行列：舰船在 " + positions);
            }
            else if (t == SkillType.DepthCharge)
            {
                int cx = ctx.CursorX, cy = ctx.CursorY;
                if (ctx.Enemy.Hit[cy, cx] || ctx.Enemy.Miss[cy, cx]) { ctx.Intel.Add("  [深水炸弹] 目标格已攻击"); return; }
                int r = ctx.Enemy.Attack(cx, cy);
                if (r == 0)
                {
                    if (cx > 0 && !ctx.Enemy.Hit[cy, cx - 1] && !ctx.Enemy.Miss[cy, cx - 1]) ctx.Enemy.Attack(cx - 1, cy);
                    if (cx < Program.Size - 1 && !ctx.Enemy.Hit[cy, cx + 1] && !ctx.Enemy.Miss[cy, cx + 1]) ctx.Enemy.Attack(cx + 1, cy);
                    if (cy > 0 && !ctx.Enemy.Hit[cy - 1, cx] && !ctx.Enemy.Miss[cy - 1, cx]) ctx.Enemy.Attack(cx, cy - 1);
                    if (cy < Program.Size - 1 && !ctx.Enemy.Hit[cy + 1, cx] && !ctx.Enemy.Miss[cy + 1, cx]) ctx.Enemy.Attack(cx, cy + 1);
                }
                ctx.Intel.Add("  [深水炸弹] " + Program.Col(cx) + (cy + 1) + " 已引爆");
            }
        }
    }
}
