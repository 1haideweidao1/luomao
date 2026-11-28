using System;

namespace 海战棋肉鸽
{
    // ===== 评分（2026-11-25 从 MainWindow 抽成纯函数，便于无头自检与平衡模拟复用）=====
    // 设计口径：不再只奖励"走到了第几层"。
    // 旧公式 Floor*1000 + HP*150 + 藏品 + 金币，撤退照样推进层数，最优解是避战；
    // 现在击沉格、全歼场、星数是主要差距来源，全灭扣分，层数权重降到 600。
    public static class Scoring
    {
        public const int FloorWorth = 600;
        public const int SunkCellWorth = 25;
        public const int ClearWorth = 250;
        public const int StarWorth = 120;
        public const int WipePenalty = 200;
        public const int HpWorth = 150;
        public const int GoldCap = 600;

        public static int Total(RunState run)
        {
            if (run == null) return 0;
            int s = run.Floor * FloorWorth + run.HP * HpWorth + run.MiniBossBonus;
            s += run.SunkCellsTotal * SunkCellWorth + run.ClearCount * ClearWorth + run.StarCount * StarWorth;
            s -= run.WipeCount * WipePenalty;
            for (int i = 0; i < run.Relics.Count; i++) s += GameConfig.RelicValue(run.Relics[i]);
            s += Math.Min(run.Gold, GoldCap);
            return Math.Max(0, s);
        }
    }
}
