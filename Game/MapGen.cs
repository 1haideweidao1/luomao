using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    // ===== 分支地图节点 =====
    public class MapNode
    {
        public int Id;
        public int Layer;              // 第几层（1 起）
        public int Col;                // 该层第几列
        public NodeType Type;
        public List<int> Next = new List<int>();   // 可达的下一层节点 id
        public bool Visited;

        public string Title()
        {
            switch (Type)
            {
                case NodeType.Combat: return "作战";
                case NodeType.EliteCombat: return "精英作战";
                case NodeType.Merchant: return "行商";
                case NodeType.Encounter: return "不期而遇";
                case NodeType.Trade: return "失与得";
                case NodeType.Rest: return "休整";
                case NodeType.Boss: return "守锚者";
            }
            return "?";
        }
    }

    // ===== 分支地图生成（杀戮尖塔式 DAG）=====
    public static class MapGen
    {
        // 生成整张图：起点在 Layer 0（虚拟），BOSS 固定在第 12 层与第 totalFloors 层。
        // 每层 3 个节点，节点(i,j) 可达下一层 j-1/j/j+1 列，保证全图连通、有分支也有汇合。
        public static List<MapNode> Generate(int totalFloors, int seed, out int startId)
        {
            Random rng = new Random(seed);
            List<MapNode> all = new List<MapNode>();

            // 虚拟起点：Layer 0，id = 0
            MapNode start = new MapNode { Id = 0, Layer = 0, Col = 1, Type = NodeType.Combat };
            all.Add(start);

            int id = 1;
            List<MapNode> prevLayer = new List<MapNode> { start };

            for (int layer = 1; layer <= totalFloors; layer++)
            {
                bool isBoss = (layer == GameConfig.MiniBossFloor) || (layer == totalFloors);
                int cols = isBoss ? 1 : 3;
                List<MapNode> cur = new List<MapNode>();

                for (int c = 0; c < cols; c++)
                {
                    MapNode n = new MapNode
                    {
                        Id = id++,
                        Layer = layer,
                        Col = c,
                        Type = isBoss ? NodeType.Boss : PickType(layer, c, rng)
                    };
                    cur.Add(n);
                    all.Add(n);
                }

                // 连边：上一层每个节点连向下一层相邻列；BOSS 层所有上一层节点都连向它
                for (int p = 0; p < prevLayer.Count; p++)
                {
                    MapNode pn = prevLayer[p];
                    if (isBoss)
                    {
                        pn.Next.Add(cur[0].Id);
                        continue;
                    }
                    // prevLayer 的列号映射到 0..2（起点视为中列）
                    int pc = prevLayer.Count == 1 ? 1 : p;
                    HashSet<int> targets = new HashSet<int>();
                    targets.Add(ClampCol(pc, cols));
                    if (pc - 1 >= 0) targets.Add(ClampCol(pc - 1, cols));
                    if (pc + 1 <= 2) targets.Add(ClampCol(pc + 1, cols));
                    // 保证每个节点至少一条出边
                    if (targets.Count == 0) targets.Add(ClampCol(pc, cols));
                    foreach (int t in targets) pn.Next.Add(cur[t].Id);
                }

                // 保证下一层每个节点至少有一条入边（否则会有到不了的死节点）
                if (!isBoss)
                {
                    bool[] hasIn = new bool[cols];
                    foreach (MapNode pn in prevLayer)
                        foreach (int t in pn.Next)
                            for (int c = 0; c < cols; c++) if (cur[c].Id == t) hasIn[c] = true;
                    for (int c = 0; c < cols; c++)
                        if (!hasIn[c])
                        {
                            MapNode pn = prevLayer[rng.Next(prevLayer.Count)];
                            pn.Next.Add(cur[c].Id);
                        }
                }

                prevLayer = cur;
            }

            startId = start.Id;
            return all;
        }

        static int ClampCol(int c, int cols)
        {
            if (c < 0) return 0;
            if (c >= cols) return cols - 1;
            return c;
        }

        // 节点类型按层数加权：前期作战多，中后期精英/休整/事件增多
        public static NodeType PickTypePublic(int layer, Random rng)
        {
            return PickType(layer, 0, rng);
        }

        static NodeType PickType(int layer, int col, Random rng)
        {
            int roll = rng.Next(100);
            if (layer <= 2)
            {
                // 前两层保底：作战为主，中间列给个行商
                if (col == 1 && layer == 2) return NodeType.Merchant;
                return roll < 70 ? NodeType.Combat : NodeType.Encounter;
            }
            if (roll < 34) return NodeType.Combat;
            if (roll < 48) return NodeType.EliteCombat;
            if (roll < 60) return NodeType.Merchant;
            if (roll < 76) return NodeType.Encounter;
            if (roll < 88) return NodeType.Rest;
            return NodeType.Trade;
        }

        public static MapNode Find(List<MapNode> map, int id)
        {
            for (int i = 0; i < map.Count; i++) if (map[i].Id == id) return map[i];
            return null;
        }
    }
}
