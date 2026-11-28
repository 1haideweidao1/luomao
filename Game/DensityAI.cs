using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    // ===== 密度 AI =====

    public static class DensityAI
    {
        public static void PickBest(Board player, out int bx, out int by)
        {
            int size = Program.Size;

            // ===== 2026-11-25：敌方不再开全知 =====
            // 旧版这里只统计"尚未被击沉的舰长"，等于 AI 随时知道玩家还剩哪些船，
            // 而玩家对敌方只能看到艘数和格数——信息单向透明，是新手期被打穿的根因之一。
            // 现在改成双方对等：AI 知道玩家出航时的舰队构成，但不随击沉更新。
            // 另加一档随机扰动：一定概率凭感觉打一枪，避免每炮都是理论最优。
            if (Program.Rng.Next(100) < GameConfig.EnemyRandomShotPct)
            {
                List<(int x, int y)> blind = new List<(int x, int y)>();
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        if (!player.Hit[y, x] && !player.Miss[y, x]) blind.Add((x, y));
                if (blind.Count > 0)
                {
                    var b = blind[Program.Rng.Next(blind.Count)];
                    bx = b.x; by = b.y;
                    return;
                }
            }

            List<int> remaining = new List<int>();
            for (int i = 0; i < player.Ships.Count; i++)
                remaining.Add(player.Ships[i].Length);

            int[,] score = new int[size, size];

            for (int r = 0; r < remaining.Count; r++)
            {
                int len = remaining[r];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x <= size - len; x++)
                        if (CanPlace(player, x, y, len, true))
                            for (int i = 0; i < len; i++)
                                if (!player.Hit[y, x + i]) score[y, x + i]++;
                for (int x = 0; x < size; x++)
                    for (int y = 0; y <= size - len; y++)
                        if (CanPlace(player, x, y, len, false))
                            for (int i = 0; i < len; i++)
                                if (!player.Hit[y + i, x]) score[y + i, x]++;
            }

            int max = -1;
            List<(int x, int y)> cands = new List<(int x, int y)>();
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (player.Hit[y, x] || player.Miss[y, x]) continue;
                    if (score[y, x] > max) { max = score[y, x]; cands.Clear(); cands.Add((x, y)); }
                    else if (score[y, x] == max) cands.Add((x, y));
                }

            var pick = cands[Program.Rng.Next(cands.Count)];
            bx = pick.x;
            by = pick.y;
        }

        static bool CanPlace(Board p, int x, int y, int len, bool h)
        {
            for (int i = 0; i < len; i++)
            {
                int nx = h ? x + i : x, ny = h ? y : y + i;
                if (p.Miss[ny, nx]) return false;
            }
            return true;
        }
    }
}
