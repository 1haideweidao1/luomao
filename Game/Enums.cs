using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    // ===== 枚举 =====

    public enum SkillType { Scout, Sonar, Airstrike, Radar, DepthCharge }
    public enum RelicType
    {
        IronAnchor, Telescope, Flare, LogBook, NavyFlag, ScoutPlane,
        FastReload, Trident, Radar, CaptainMedal, GoldCompass, TwinCannon,
        GoldFleet, TacticalManual, Airstrike, TorpedoTube, RadarNet,
        BattleCommand, GoldCompassUltimate, FleetAdmiral, ChainGun,
        // ===== 诅咒藏品（2026-11-25）：带明确负面效果，但指向隐藏内容 =====
        // 只通过事件「低语」由玩家主动选择获得，不进商店与普通掉落池。
        CursedLog,        // 倒写名籍 → 第 12 层换成隐藏 BOSS「倒写者」
        CursedAnchor,     // 归墟之锚 → 通关后追加「归墟海沟」与最终 BOSS「岑」
        CursedBell,       // 哑钟：纯经济向诅咒，不关联 BOSS
        // ===== 诅咒净化后的形态 =====
        PureLog,          // 名籍正本：击败倒写者后由倒写名籍净化而来
        PureAnchor        // 起锚：击败岑后由归墟之锚净化而来
    }
    public enum ShellType { Cross, Scatter, Torpedo, DepthCharge, Chain }
    public enum RelicTier { Common, Rare, Epic, Legendary, Cursed }
    // 守锚者与隐藏 BOSS。None = 非 BOSS 战
    public enum BossKind { None, Iron12, Zero, Scribe, Cen }
    public enum NodeType { Combat, EliteCombat, Merchant, Encounter, Trade, Rest, Boss }
    public enum BattleOutcome { Cleared, Retreated, Wiped }
    public enum EndingKind { None, Home, Stay, Awaken, Lose }
}
