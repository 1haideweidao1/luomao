using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    public class ShellData
    {
        public ShellType Type;
        public string Name, Desc;
        public int Price, Ammo, CurrentAmmo;
    }

    public class RunState
    {
        public int HP, MaxHP, Gold, Floor;
        public int TotalFloors = GameConfig.ShortRunFloors;  // 本局航程层数：12 或 24
        public int FreeRefresh = 0;                         // 白给的货架刷新次数（小 BOSS 奖励）
        public int MiniBossBonus = 0;                       // 已获得的小 BOSS 评分加成
        public int DeployLimit = 5;
        public int CapBonus = 0;                            // 招募累计的编制加成（格）
        public int AmmoBonus = 0;                           // 商店弹药补给：下一场预算加成
        public List<int> Fleet = new List<int>();
        public List<SkillType> Skills = new List<SkillType>();
        public List<RelicType> Relics = new List<RelicType>();
        public List<int> RelicPaidPrice = new List<int>();   // 与 Relics 对齐：买入价，0 表示白给
        public List<ShellData> Shells = new List<ShellData>();

        // ===== 结局线索（三结局判定用） =====
        public int MemoryShards = 0;        // 名籍：事件/精英战/特定藏品收集
        public int LanternClue = 0;         // 记录员线索
        public int OldZhouClue = 0;         // 周潜线索
        public int TideCrystal = 0;         // 本局获得的沉银（局外养成资源，结算时入账）

        // ===== 战斗表现累计（2026-11-25，评分不再只看推进层数）=====
        public int SunkCellsTotal = 0;      // 累计击沉的敌舰格数
        public int ClearCount = 0;          // 全歼场数
        public int StarCount = 0;           // 累计星数（1~3/场）
        public int BattleCount = 0;         // 打过的战斗场数
        public int WipeCount = 0;           // 全灭（重伤返航）次数

        // 归墟海沟（隐藏航程）：0 = 未开启；1/2 = 强化战；3 = 终点岑
        public int TrenchStage = 0;
        // 岑之前的前奏进度（2026-11-27）：0=未开始 1=精英战 2=补给 3=行商 4=走完
        // 只用于续玩时回到正确的那一步；战斗中退出会落到这一步的开头重来
        public int TrenchPrelude = 0;

        // ===== 分支地图（杀戮尖塔式） =====
        public int MapSeed = 0;             // 本局地图种子
        public int CurrentNode = -1;        // 当前所在节点 id（-1 = 未进图）
        public string MapPath = "";         // 已走路径，节点 id 用逗号分隔

        public int ItemCount { get { return Relics.Count + Skills.Count; } }

        public int FleetCells()
        {
            int sum = 0;
            for (int i = 0; i < Fleet.Count; i++) sum += Fleet[i];
            return sum;
        }

        public int DeployCapNow(int floor) { return GameConfig.DeployCap(floor) + CapBonus; }
    }

    public class BattleContext
    {
        public Board Player, Enemy;
        public RunState Run;
        public int CursorX, CursorY;
        public int ShotCount = 0;
        public bool TwinCannonUsed = false;
        public int TorpedoGold = 0;
        public List<string> Intel = new List<string>();

        public int ShotsUsed = 0;          // 已打出的弹药格数（预算口径）
        public int Budget = 0;             // 本场弹药预算
        public int BonusCells = 0;         // 铁锚：本场编制 +2 格
        public int TwinFreeShots = 0;      // 双联炮：首次命中后不耗弹药的自选追加格数
        public int LastResult = -100;
        public int ShellIdx = -1;          // 当前选中的炮弹（-1 = 普通炮）
        public int RepairK = 0;            // 修复舰：每被命中 K 次恢复 1 格
        public bool ReturnAfterSkill = false;
        public Action HelpAction = null;
        public string Hint = "";
        public Point Guide = null;
        public bool HideSkills = false;
        public bool HideShells = false;
        public bool ReturnAfterHelp = false;   // 教程代打后让 BattlePhase 返回
        public bool TutorialMode = false;      // 教程海域抬头
        public string StageTag = "";           // 战斗抬头覆写（小 BOSS / 终局）

        // ===== 情报落盘（2026-11-25）=====
        // 旧版侦察类技能/藏品只把结果写进右侧日志（Intel），棋盘不留痕迹，
        // 玩家得自己拿纸笔记，10 个情报道具约等于没有。现在三类情报各有棋盘记号：
        //   Mark     已确认的舰体格 → 金色 ◆（最高价值：这格一定有船）
        //   Seen     扫过但没有船的海域 → 淡青 ·（排除法，避免重复扫）
        //   RowState 整行情报：0 未知 / 1 该行还有舰体 / 2 该行没有 → 整行底色
        // 精英「雾幕」会把这些记号清掉，形成对情报流的克制。
        public bool[,] Mark;
        public bool[,] Seen;
        public int[] RowState;

        public void AllocIntel(int size)
        {
            Mark = new bool[size, size];
            Seen = new bool[size, size];
            RowState = new int[size];
        }

        public void ClearIntel()
        {
            if (Mark != null) Array.Clear(Mark, 0, Mark.Length);
            if (Seen != null) Array.Clear(Seen, 0, Seen.Length);
            if (RowState != null) Array.Clear(RowState, 0, RowState.Length);
        }

        // 扫一格：没船的记 Seen，有船且尚未命中的记 Mark。已打过的格子不再标。
        public void ScanCell(int x, int y)
        {
            if (Mark == null || Enemy == null) return;
            if (x < 0 || y < 0 || x >= Enemy.Size || y >= Enemy.Size) return;
            if (Enemy.Hit[y, x] || Enemy.Miss[y, x]) return;
            if (Enemy.Ship[y, x]) Mark[y, x] = true;
            else Seen[y, x] = true;
        }

        // 区域扫描（侦察 / 雷达 / 侦察机的 3×3）
        public void ScanArea(int cx, int cy, int radius)
        {
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                    ScanCell(cx + dx, cy + dy);
        }

        // 整舰揭示（望远镜 / 战场指挥）
        public void ScanShip(ShipInfo s)
        {
            if (s == null) return;
            for (int i = 0; i < s.Cells.Count; i++) ScanCell(s.Cells[i].X, s.Cells[i].Y);
        }

        // 整行情报（声呐 / 照明弹 / 战术手册 / 雷达网）：只给"这行还有没有船"，不精确到格。
        public void ScanRow(int y)
        {
            if (RowState == null || Enemy == null) return;
            if (y < 0 || y >= Enemy.Size) return;
            bool any = false;
            for (int x = 0; x < Enemy.Size; x++)
                if (Enemy.Ship[y, x] && !Enemy.Hit[y, x]) { any = true; break; }
            RowState[y] = any ? 1 : 2;
        }
    }

    public class BattleResult
    {
        public int EnemySunk, EnemyAlive, Stars, SunkCells;
        public int ShotsUsed, Budget;
        public BattleOutcome Outcome;
        public bool PlayerWiped;

        public double U { get { return Budget <= 0 ? 1.0 : (double)ShotsUsed / Budget; } }
    }
}
