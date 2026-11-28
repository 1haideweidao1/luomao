using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    // ===== 棋盘 =====

    public class Point
    {
        public int X, Y;
        public Point(int x, int y) { X = x; Y = y; }
    }

    public class ShipInfo
    {
        public int Length;
        public bool Sunk;
        public List<Point> Cells = new List<Point>();
    }

    public class Board
    {
        public bool[,] Ship, Hit, Miss;
        public int ShipsAlive;
        public List<ShipInfo> Ships = new List<ShipInfo>();

        public int Size { get { return Program.Size; } }

        public Board()
        {
            int s = Program.Size;
            Ship = new bool[s, s];
            Hit = new bool[s, s];
            Miss = new bool[s, s];
        }

        public int Attack(int x, int y)
        {
            if (Hit[y, x] || Miss[y, x]) return -1;
            if (!Ship[y, x]) { Miss[y, x] = true; return 0; }

            Hit[y, x] = true;
            for (int i = 0; i < Ships.Count; i++)
            {
                ShipInfo s = Ships[i];
                if (s.Sunk) continue;

                bool found = false;
                for (int j = 0; j < s.Cells.Count; j++)
                    if (s.Cells[j].X == x && s.Cells[j].Y == y) { found = true; break; }
                if (!found) continue;

                bool allHit = true;
                for (int j = 0; j < s.Cells.Count; j++)
                    if (!Hit[s.Cells[j].Y, s.Cells[j].X]) { allHit = false; break; }

                if (allHit) { s.Sunk = true; ShipsAlive--; return 2; }
                return 1;
            }
            return 1;
        }

        public void PlaceEnemy(int[] lengths)
        {
            for (int i = 0; i < Program.Size; i++)
                for (int j = 0; j < Program.Size; j++)
                    Ship[i, j] = false;

            Ships.Clear();
            ShipsAlive = 0;

            for (int n = 0; n < lengths.Length; n++)
            {
                int len = lengths[n];
                bool placed = false;
                int guard = 0;

                while (!placed && guard < 10000)
                {
                    guard++;
                    bool horiz = Program.Rng.Next(2) == 0;
                    int x = Program.Rng.Next(Program.Size);
                    int y = Program.Rng.Next(Program.Size);
                    int dx = horiz ? 1 : 0, dy = horiz ? 0 : 1;
                    int endX = x + dx * (len - 1), endY = y + dy * (len - 1);
                    if (endX >= Program.Size || endY >= Program.Size) continue;

                    bool ok = true;
                    for (int i = 0; i < len; i++)
                        if (Ship[y + dy * i, x + dx * i]) { ok = false; break; }
                    if (!ok) continue;

                    ShipInfo info = new ShipInfo { Length = len };
                    for (int i = 0; i < len; i++)
                    {
                        int sx = x + dx * i, sy = y + dy * i;
                        Ship[sy, sx] = true;
                        info.Cells.Add(new Point(sx, sy));
                    }
                    Ships.Add(info);
                    ShipsAlive++;
                    placed = true;
                }
            }
        }
        // 教程用：按给定坐标放置敌舰（不走随机）
        public void PlaceEnemyAt(List<Point>[] ships)
        {
            for (int i = 0; i < Program.Size; i++)
                for (int j = 0; j < Program.Size; j++)
                    Ship[i, j] = false;

            Ships.Clear();
            ShipsAlive = 0;

            for (int n = 0; n < ships.Length; n++)
            {
                ShipInfo info = new ShipInfo { Length = ships[n].Count };
                for (int i = 0; i < ships[n].Count; i++)
                {
                    Point p = ships[n][i];
                    Ship[p.Y, p.X] = true;
                    info.Cells.Add(new Point(p.X, p.Y));
                }
                Ships.Add(info);
                ShipsAlive++;
            }
        }
    }
}
