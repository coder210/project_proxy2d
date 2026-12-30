using System.Collections.Generic;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Game.Rules
{
    /// <summary>
    /// 模板 pathfind_astar 的移植：4 方向、二叉堆、固定邻居顺序 {右,左,下,上}。
    /// 返回值是格子索引序列（不含起点、含终点），索引 = y * Width + x。
    /// </summary>
    internal static class PathFinder
    {
        private static readonly int[] DirX = { 1, -1, 0, 0 };
        private static readonly int[] DirY = { 0, 0, 1, -1 };

        public static List<int> Find(LevelMap map, int sx, int sy, int tx, int ty)
        {
            var result = new List<int>();
            if (!Walkable(map, sx, sy) || !Walkable(map, tx, ty)) return result;

            int w = map.Width;
            int h = map.Height;
            int n = w * h;
            int start = sy * w + sx;
            int goal = ty * w + tx;

            var g = new int[n];
            var f = new int[n];
            var came = new int[n];
            var closed = new bool[n];
            var inOpen = new bool[n];
            var heap = new int[n];

            for (int i = 0; i < n; i++)
            {
                g[i] = int.MaxValue / 2;
                f[i] = int.MaxValue / 2;
                came[i] = -1;
            }

            int heapLen = 0;

            void HeapUp(int i)
            {
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (f[heap[p]] <= f[heap[i]]) break;
                    int t = heap[i];
                    heap[i] = heap[p];
                    heap[p] = t;
                    i = p;
                }
            }

            void HeapDown(int i)
            {
                for (;;)
                {
                    int l = i * 2 + 1;
                    int r = i * 2 + 2;
                    int m = i;
                    if (l < heapLen && f[heap[l]] < f[heap[m]]) m = l;
                    if (r < heapLen && f[heap[r]] < f[heap[m]]) m = r;
                    if (m == i) break;
                    int t = heap[i];
                    heap[i] = heap[m];
                    heap[m] = t;
                    i = m;
                }
            }

            g[start] = 0;
            f[start] = Heuristic(sx, sy, tx, ty);
            heap[heapLen++] = start;
            inOpen[start] = true;

            while (heapLen > 0)
            {
                int cur = heap[0];
                inOpen[cur] = false;
                heap[0] = heap[--heapLen];
                if (heapLen > 0) HeapDown(0);

                if (cur == goal)
                {
                    int node = cur;
                    while (node != start && node >= 0)
                    {
                        result.Add(node);
                        node = came[node];
                    }
                    result.Reverse();
                    return result;
                }

                closed[cur] = true;
                int cx = cur % w;
                int cy = cur / w;

                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + DirX[d];
                    int ny = cy + DirY[d];
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;

                    int ni = ny * w + nx;
                    if (!Walkable(map, nx, ny) || closed[ni]) continue;

                    int ng = g[cur] + 1;
                    if (ng >= g[ni]) continue;

                    g[ni] = ng;
                    f[ni] = ng + Heuristic(nx, ny, tx, ty);
                    came[ni] = cur;

                    if (!inOpen[ni])
                    {
                        inOpen[ni] = true;
                        heap[heapLen++] = ni;
                        HeapUp(heapLen - 1);
                    }
                    else
                    {
                        for (int i = 0; i < heapLen; i++)
                        {
                            if (heap[i] == ni)
                            {
                                HeapUp(i);
                                break;
                            }
                        }
                    }
                }
            }

            return result;
        }

        private static bool Walkable(LevelMap map, int gx, int gy)
        {
            return gx >= 0 && gy >= 0 && gx < map.Width && gy < map.Height &&
                   !map.Collidable(gx, gy);
        }

        private static int Heuristic(int sx, int sy, int tx, int ty)
        {
            return (sx > tx ? sx - tx : tx - sx) + (sy > ty ? sy - ty : ty - sy);
        }
    }
}
