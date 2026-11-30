using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    // ===== 数值配置（v1：平衡与经济重做，依据 02-平衡与经济-可执行数值方案.md）=====

    public static class GameConfig
    {
        public const int Floors = 24;              // 数值表长度 = 最长航程层数
        public const int ShortRunFloors = 12;      // 短航程：第 12 层小 BOSS 落幕
        public const int MiniBossFloor = 12;       // 小 BOSS 层（两种航程都存在）
        public const int MaxSkills = 3;       // 技能持有上限；藏品不设上限（2026-11-19 起）
        public const int ShopSlots = 3;
        public const int MaxGold = 9999;
        public const int RefreshPrice = 60;
        public const int RefreshLimit = 2;
        public const int SellPercent = 40;
        // 战后招募候选（2026-11-30）：原来固定 2/3/4 格各一艘，人人拿最大的 4 格，选择是假的。
        // 现在候选里可能出现 5 格舰，出现率 40%；没出就只能 2/3/4 里挑。
        public const int RecruitMaxCells = 5;
        public const int RecruitMaxChance = 40;
        // 招募失败率（%）：2 格 0、3 格 20、4 格 40、5 格 60，也就是成功率 100 / 80 / 60 / 40。
        // 期望格数 2.0 / 2.4 / 2.4 / 2.0 —— 3、4 格最划算，5 格是纯赌，选大的不再白赚。
        public static int RecruitFailChance(int cells)
        {
            if (cells <= 2) return 0;
            if (cells == 3) return 20;
            if (cells == 4) return 40;
            return 60;
        }
        // BOSS 绝活间隔（2026-11-26 收紧：后期 BOSS 更强）
        public const int BossTurnGap = 6;    // 一阶段：每 6 回合一次绝活（原 8）
        public const int BossTurnGap2 = 3;   // 二阶段（半血后）：每 3 回合
        public const int BossTurnGap3 = 2;   // 三阶段（仅岑，残血）：每 2 回合

        // 每个 BOSS 自带的亲卫格数（2026-11-26：给后期 BOSS 实打实的血量）
        public static int BossGuard(BossKind kind)
        {
            switch (kind)
            {
                case BossKind.Cen: return 3;
                case BossKind.Zero: return 3;
                case BossKind.Scribe: return 2;
                default: return 2;
            }
        }
        // 敌方"凭感觉打一枪"的概率（%）。2026-11-25 加入：密度 AI 不再每炮理论最优，
        // 也不再读取玩家剩余舰长，双方信息对等。调大 = 敌人更笨。
        public const int EnemyRandomShotPct = 20;

        // 双航程奖励口径（13-24 层扩展，见 05 文档）
        // 战后金币（2026-11-30）：改成全局固定基准，不再随层数、击沉数变化。
        // 起手式 40 + 10×层 + 20×击沉 后期到 672，跟藏品固定价一样是两条互不相交的曲线，所以统一成一条。
        // 星级系数（1.6/1.2/0.8）、精英 ×2.2、撤退折半仍照旧叠在上面。
        public const int BattleBaseGold = 190;
        public const int MiniBossHpHeal = 3;        // 小 BOSS 后回血（仅全航程生效）
        public const int MiniBossAmmoBonus = 6;     // 小 BOSS 后下一层弹药预算加成
        public const int MiniBossScoreBonus = 1200; // 小 BOSS 通过计入评分
        public const int ClearBonusShort = 5000;    // 短航程通关加成
        public const int ClearBonusLong = 12000;    // 全航程通关加成
        public const int FinalBossGold = 1478;      // 全航程终局赏金

        static readonly int[] SizeTab =
        {
            6, 6, 6, 7, 7, 8, 8, 8, 9, 9, 10, 10,
            11, 11, 11, 11, 11, 11, 12, 12, 12, 12, 12, 12
        };

        static readonly int[][] FleetTab =
        {
            new int[] { 3 },          new int[] { 3, 2 },        new int[] { 4, 2 },
            new int[] { 4, 3 },       new int[] { 4, 3, 2 },     new int[] { 5, 3, 2 },
            new int[] { 5, 4, 2 },    new int[] { 5, 4, 4 },     new int[] { 5, 4, 3 },
            new int[] { 5, 4, 3, 2 }, new int[] { 5, 4, 3, 2 }, new int[] { 5, 4, 3, 3, 2 },
            new int[] { 5, 5, 4, 4 },        new int[] { 5, 5, 4, 4, 2 },
            new int[] { 5, 5, 5, 4, 2 },     new int[] { 5, 5, 5, 5, 2 },
            new int[] { 5, 4, 4, 4, 4, 2 },  new int[] { 5, 5, 5, 4, 4, 2 },
            new int[] { 5, 5, 5, 5, 3, 2 },  new int[] { 5, 5, 5, 5, 4, 2 },
            new int[] { 5, 5, 5, 5, 5, 2 },  new int[] { 5, 5, 5, 5, 5, 3 },
            new int[] { 5, 5, 5, 5, 4, 4, 2 }, new int[] { 5, 5, 5, 5, 5, 4, 2 }
        };

        static readonly int[] AmmoTab =
        {
            12, 18, 18, 22, 30, 34, 38, 41, 46, 51, 59, 65,
            70, 78, 80, 88, 92, 94, 104, 106, 108, 108, 112, 114
        };

        static readonly int[] CapTab =
        {
            7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12,
            13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24
        };

        // 修复舰：每被命中 K 次恢复 1 格，K 越小回得越快。
        // 2026-11-25 修复：旧表前 6 层全是 0（代码里 k<=0 直接判定"本场不带修复"），
        // 新手期一格损伤都修不回来；而且 K 若大于我方总格数（前期只有 7 格），
        // 玩家还没修出第一格就已经全灭，同样形同虚设。所以前期必须给到 4~6 这一档。
        static readonly int[] RepairTab =
        {
            4, 4, 4, 5, 5, 5, 6, 6, 6, 6, 5, 5,
            4, 4, 4, 3, 3, 3, 3, 3, 3, 3, 3, 3
        };

        static int Idx(int floor)
        {
            if (floor < 1) return 0;
            if (floor > Floors) return Floors - 1;
            return floor - 1;
        }

        public static int BoardSize(int floor) { return SizeTab[Idx(floor)]; }
        public static int[] EnemyFleet(int floor) { return (int[])FleetTab[Idx(floor)].Clone(); }
        public static int AmmoBudget(int floor) { return AmmoTab[Idx(floor)]; }
        public static int DeployCap(int floor) { return CapTab[Idx(floor)]; }
        public static int RepairK(int floor) { return RepairTab[Idx(floor)]; }

        public static int EnemyCells(int floor)
        {
            int[] f = FleetTab[Idx(floor)];
            int sum = 0;
            for (int i = 0; i < f.Length; i++) sum += f[i];
            return sum;
        }

        public static int EnemyCount(int floor) { return FleetTab[Idx(floor)].Length; }

        // 标价（2026-11-27 全局统一）：原来按层数 ×（1 + 0.10 ×（层 - 1））上浮，同一件藏品
        // 第 1 层 100%、第 24 层 330%，归墟（第 27 层）更贵。现在标价与层数无关，
        // 只由藏品档次、罗盘折扣与哑钟涨价决定。
        // floor 参数保留是为了不动调用点，但已不参与计算。
        public static int PriceAt(int basePrice, int floor)
        {
            return basePrice < 1 ? 1 : basePrice;
        }

        public static int ApplyDiscount(int price, int discountPercent)
        {
            int d = discountPercent;
            if (d < 0) d = 0;
            if (d > 50) d = 50;
            int p = price * (100 - d) / 100;
            int min = price / 2;
            if (p < min) p = min;
            return p < 1 ? 1 : p;
        }

        // 弹药补给（2026-11-27 统一）：原 60 + 15 × 层，第 1 层 75、第 24 层 420，同一项服务差 5.6 倍。
        // 现在固定 120（约等于原来第 4 层的档位），行商在哪个节点都是这个价。
        public static int AmmoRefillPrice(int floor) { return 120; }

        public static string StarText(int stars)
        {
            if (stars <= 0) return "☆";
            return new string('★', stars);
        }

        public static int RatingCoefTenth(int stars)
        {
            if (stars >= 3) return 160;
            if (stars == 2) return 120;
            return 80;
        }

        // 普通作战掉藏品概率（2026-11-27 下调）：三星 40 / 二星 30 / 一星 20，不再给 75/50/25。
        // 精英直接给到 100：原来 elite 走 +20 加成，打完清场还有 5%~45% 空手，精英的价值不稳。
        // 调用点在作用域里已经用 `_elite ||` 短路，这里的 elite 分支保证任何调用方式语义一致。
        public static int DropChance(int stars, bool elite)
        {
            if (elite) return 100;
            if (stars >= 3) return 40;
            if (stars == 2) return 30;
            if (stars == 1) return 20;
            return 0;
        }

        // 生命代价：★★★ 不掉；★★ f1-f3 不掉；☆撤退 -2；✕覆没 -3
        public static int HpCost(int stars, BattleOutcome outcome, int floor)
        {
            if (outcome == BattleOutcome.Wiped) return 3;
            if (outcome == BattleOutcome.Retreated) return 2;
            if (stars >= 3) return 0;
            if (stars == 2) return floor <= 3 ? 0 : 1;
            return 1;
        }

        public static int RelicValue(RelicType t)
        {
            RelicTier tier = RelicPool.Tier(t);
            if (tier == RelicTier.Cursed) return 0;   // 诅咒本身不算资产，净化之后才计分
            if (tier == RelicTier.Common) return 50;
            if (tier == RelicTier.Rare) return 120;
            if (tier == RelicTier.Epic) return 220;
            return 380;
        }
    }
}
