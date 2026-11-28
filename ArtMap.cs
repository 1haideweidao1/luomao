using 海战棋肉鸽;

namespace HaiZhanRogue.Wpf
{
    // 枚举 → 图标文件名的唯一映射表。
    // 只在这里写死文件名，其它地方一律调这里的方法，避免同一个藏品在两个界面用到不同图。
    public static class ArtMap
    {
        public const string Dir = "icons/";

        public static string Relic(RelicType t)
        {
            switch (t)
            {
                case RelicType.IronAnchor: return Dir + "relic_iron_anchor.png";
                case RelicType.Telescope: return Dir + "relic_telescope.png";
                case RelicType.Flare: return Dir + "relic_flare.png";
                case RelicType.LogBook: return Dir + "relic_logbook.png";
                case RelicType.NavyFlag: return Dir + "relic_navy_flag.png";
                case RelicType.ScoutPlane: return Dir + "relic_scout_plane.png";
                case RelicType.FastReload: return Dir + "relic_fast_reload.png";
                case RelicType.Trident: return Dir + "relic_trident.png";
                case RelicType.Radar: return Dir + "relic_radar.png";
                case RelicType.CaptainMedal: return Dir + "relic_medal.png";
                case RelicType.GoldCompass: return Dir + "relic_compass.png";
                case RelicType.TwinCannon: return Dir + "relic_twin_cannon.png";
                case RelicType.GoldFleet: return Dir + "relic_gold_fleet.png";
                case RelicType.TacticalManual: return Dir + "relic_tactics.png";
                case RelicType.Airstrike: return Dir + "relic_airstrike.png";
                case RelicType.TorpedoTube: return Dir + "relic_torpedo_tube.png";
                case RelicType.RadarNet: return Dir + "relic_radar_net.png";
                case RelicType.BattleCommand: return Dir + "relic_command.png";
                case RelicType.GoldCompassUltimate: return Dir + "relic_compass_max.png";
                case RelicType.FleetAdmiral: return Dir + "relic_admiral.png";
                case RelicType.ChainGun: return Dir + "relic_chain_cannon.png";
                // 诅咒与净化：同物不同态，各有独立图（诅咒暗红、净化冷青），玩家能看出"被污染"与"被清理"
                case RelicType.CursedLog: return Dir + "relic_cursed_log.png";
                case RelicType.CursedAnchor: return Dir + "relic_cursed_anchor.png";
                case RelicType.CursedBell: return Dir + "relic_cursed_bell.png";
                case RelicType.PureLog: return Dir + "relic_pure_log.png";
                case RelicType.PureAnchor: return Dir + "relic_pure_anchor.png";
            }
            return null;
        }

        public static string Skill(SkillType t)
        {
            switch (t)
            {
                case SkillType.Scout: return Dir + "skill_scout.png";
                case SkillType.Sonar: return Dir + "skill_sonar.png";
                case SkillType.Airstrike: return Dir + "skill_airstrike.png";
                case SkillType.Radar: return Dir + "skill_radar.png";
                case SkillType.DepthCharge: return Dir + "skill_depthcharge.png";
            }
            return null;
        }

        // 连环炮已改成藏品形态、不出售，所以这里没有它
        public static string Shell(ShellType t)
        {
            switch (t)
            {
                case ShellType.Cross: return Dir + "shell_cross.png";
                case ShellType.Scatter: return Dir + "shell_scatter.png";
                case ShellType.Torpedo: return Dir + "shell_torpedo.png";
                case ShellType.DepthCharge: return Dir + "shell_depthcharge.png";
            }
            return null;
        }

        public static string Node(NodeType t)
        {
            switch (t)
            {
                case NodeType.Combat: return Dir + "node_fight.png";
                case NodeType.EliteCombat: return Dir + "node_elite.png";
                case NodeType.Merchant: return Dir + "node_shop.png";
                case NodeType.Encounter: return Dir + "node_event.png";
                case NodeType.Trade: return Dir + "node_trade.png";
                case NodeType.Rest: return Dir + "node_rest.png";
                case NodeType.Boss: return Dir + "node_boss.png";
            }
            return null;
        }

        // 角色立绘：key 用 CharacterBio 的 who（alan/zhou/iron/first/lantern），兼容新名
        public static string Char(string who)
        {
            switch (who)
            {
                case "alan": case "cen": return "char/cen.png";
                case "zhou": return "char/zhou.png";
                case "iron": case "no12": return "char/no12.png";
                case "first": case "zero": return "char/zero.png";
            }
            return "char/recorder.png";
        }

        // 守锚者立绘：12 层第 12 号，终局零号
        public static string Boss(int floor)
        {
            return floor >= 24 ? "boss/zero.png" : "boss/no12.png";
        }

        // 按 BOSS 种类取立绘：四个 BOSS 各有独立战斗立绘（同机位、同光位、900×1200）
        public static string BossPortrait(BossKind kind)
        {
            switch (kind)
            {
                case BossKind.Scribe: return "boss/recorder.png";
                case BossKind.Cen: return "boss/cen.png";
                case BossKind.Zero: return "boss/zero.png";
                case BossKind.Iron12: return "boss/no12.png";
            }
            return null;
        }

        // 敌方装备图标（精英场两条装备带用）：与玩家藏品的冷青金调分开，统一暗红
        public static string Gear(int kind)
        {
            switch (kind)
            {
                case 0: return Dir + "gear_anchor.png";
                case 1: return Dir + "gear_radarnet.png";
                case 2: return Dir + "gear_depthcharge.png";
                case 3: return Dir + "gear_sonar.png";
                default: return Dir + "gear_fog.png";
            }
        }

        // 结局插画：kind 传 home/stay/awaken/lose
        public static string Ending(string kind)
        {
            return "ending/" + kind + ".jpg";
        }

        // 评级印章：1/2/3 颗星
        public static string Stamp(int stars)
        {
            if (stars < 1) stars = 1;
            if (stars > 3) stars = 3;
            return Dir + "stamp_" + stars + ".png";
        }

        // 分队徽记：抽象几何那六张，顺序与 SquadPool.Apply 的 idx 严格一致
        public static string Squad(int idx)
        {
            switch (idx)
            {
                case 0: return Dir + "squad_command.png";
                case 1: return Dir + "squad_logistics.png";
                case 2: return Dir + "squad_assault.png";
                case 3: return Dir + "squad_fortress.png";
                case 4: return Dir + "squad_breakthrough.png";
                case 5: return Dir + "squad_collector.png";
            }
            return null;
        }

        // 航程背景：两张同构图的难度插画，12 层 / 24 层
        public static string RouteBg(int floors)
        {
            return floors >= 24 ? "bg/route24.jpg" : "bg/route12.jpg";
        }

        // 行商：单张全屏插画
        public const string ShopBg = "bg/shop.jpg";

        // 不期而遇：六个事件各一张全屏插画，id 与 BeginEvent 里的事件顺序一致
        public static string EventBg(int id)
        {
            switch (id)
            {
                case 1: return "bg/ev_rust.jpg";
                case 2: return "bg/ev_wreck.jpg";
                case 3: return "bg/ev_buoy.jpg";
                case 4: return "bg/ev_voice.jpg";
                case 5: return "bg/ev_tide.jpg";
                case 6: return "bg/ev_voice.jpg";   // 低语：诅咒藏品事件
            }
            return "bg/ev_crate.jpg";
        }

        // 小尺寸显示（≤32px）优先用现成的 _48 版本，缩放比一次到位更干净
        public static string Small(string rel)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            int dot = rel.LastIndexOf('.');
            if (dot < 0) return rel;
            string small = rel.Substring(0, dot) + "_48" + rel.Substring(dot);
            return Art.Has(small) ? small : rel;
        }
    }
}
