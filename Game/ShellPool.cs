using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    // ===== 炮弹 =====

    public static class ShellPool
    {
        public static ShellData Make(ShellType t)
        {
            ShellData s = new ShellData { Type = t };
            if (t == ShellType.Cross) { s.Name = "十字炮"; s.Desc = "目标+上下左右共5格"; s.Price = 90; s.Ammo = 1; }
            else if (t == ShellType.Scatter) { s.Name = "散弹炮"; s.Desc = "目标+随机另1格"; s.Price = 70; s.Ammo = 3; }
            else if (t == ShellType.Torpedo) { s.Name = "鱼雷"; s.Desc = "目标所在整行"; s.Price = 220; s.Ammo = 1; }
            else if (t == ShellType.DepthCharge) { s.Name = "深水炸弹"; s.Desc = "若为空，相邻4格也判定"; s.Price = 90; s.Ammo = 2; }
            else { s.Name = "连环炮"; s.Desc = "已改为收藏品形态，不出售"; s.Price = 0; s.Ammo = 0; }
            s.CurrentAmmo = s.Ammo;
            return s;
        }

        static readonly ShellType[] Sellable = {
            ShellType.Cross, ShellType.Scatter, ShellType.Torpedo, ShellType.DepthCharge
        };

        public static ShellType Random()
        {
            return Sellable[Program.Rng.Next(Sellable.Length)];
        }

        static int Hit(Board e, int x, int y)
        {
            if (x < 0 || y < 0 || x >= Program.Size || y >= Program.Size) return 0;
            int r = e.Attack(x, y);
            return r >= 1 ? 1 : 0;
        }

        // 聚合结果：2 = 本次射击击沉了敌舰；1 = 至少命中一格；0 = 全部未中
        public static int Fire(ShellType t, Board enemy, int x, int y)
        {
            int aliveBefore = enemy.ShipsAlive;
            int hits = 0;

            if (t == ShellType.Cross)
            {
                hits += Hit(enemy, x, y);
                hits += Hit(enemy, x - 1, y);
                hits += Hit(enemy, x + 1, y);
                hits += Hit(enemy, x, y - 1);
                hits += Hit(enemy, x, y + 1);
            }
            else if (t == ShellType.Scatter)
            {
                hits += Hit(enemy, x, y);
                int rx = -1, ry = -1;
                for (int tries = 0; tries < 200; tries++)
                {
                    int tx = Program.Rng.Next(Program.Size);
                    int ty = Program.Rng.Next(Program.Size);
                    if (!enemy.Hit[ty, tx] && !enemy.Miss[ty, tx]) { rx = tx; ry = ty; break; }
                }
                if (rx >= 0) hits += Hit(enemy, rx, ry);
            }
            else if (t == ShellType.Torpedo)
            {
                for (int i = 0; i < Program.Size; i++) hits += Hit(enemy, i, y);
            }
            else if (t == ShellType.DepthCharge)
            {
                int first = enemy.Attack(x, y);
                if (first >= 1) hits++;
                if (first == 0)
                {
                    hits += Hit(enemy, x - 1, y);
                    hits += Hit(enemy, x + 1, y);
                    hits += Hit(enemy, x, y - 1);
                    hits += Hit(enemy, x, y + 1);
                }
            }

            if (enemy.ShipsAlive < aliveBefore) return 2;
            if (hits > 0) return 1;
            return 0;
        }
    }
}
