using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>
    /// 模板 systems/map_def.h + spawn_def.h 的 C# 移植：
    /// 关卡网格、碰撞层（tilemap 矩形栅格化）、玩家/敌人出生格、
    /// level_enemy_defs / level_enemy_total / map_player_spawn。
    /// 逻辑坐标仍用 fp_t（32 位小数），但单位改成"格"：一格 = One，
    /// 与模板一致（模板 1 格 = 1 米，PIXELS_PER_METER 只影响渲染）。
    /// </summary>
    internal sealed class GameWorld
    {
        public const int MaxCells = 4096;
        public const int MaxSpawns = 256;
        public const int LevelCount = 8;

        public int Width;
        public int Height;
        public readonly char[] Grid = new char[MaxCells];
        public int PlayerCell = -1;
        public readonly int[] EnemyCells = new int[MaxSpawns];
        public int EnemyCount;
        public int Level = -1;

        private static readonly GameWorld[] Cache = new GameWorld[LevelCount + 1];

        public static GameWorld Load(int level)
        {
            if (level < 1 || level > LevelCount) level = 1;
            if (Cache[level] != null) return Cache[level];

            var w = new GameWorld { Level = level };
            string path = AssetPaths.Resolve(
                Path.Combine("levels", "level" + level.ToString(CultureInfo.InvariantCulture) + ".tmj"));
            if (!File.Exists(path))
            {
                // 与模板 map_load_level 的 "missing" 分支一致：空网格、玩家出生 (0.5,0.5)
                w.Width = 1;
                w.Height = 1;
                w.Grid[0] = '.';
                Cache[level] = w;
                return w;
            }

            using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path)))
            {
                JsonElement root = doc.RootElement;
                w.Width = root.GetProperty("width").GetInt32();
                w.Height = root.GetProperty("height").GetInt32();
                int tileW = root.GetProperty("tilewidth").GetInt32();
                int tileH = root.GetProperty("tileheight").GetInt32();
                int total = w.Width * w.Height;
                for (int i = 0; i < total && i < MaxCells; i++) w.Grid[i] = '.';

                foreach (JsonElement layer in root.GetProperty("layers").EnumerateArray())
                {
                    string name = layer.GetProperty("name").GetString() ?? "";
                    string type = layer.GetProperty("type").GetString() ?? "";
                    if (type == "objectgroup")
                    {
                        if (name == "Collision" || name == "Collsion" || name == "collision")
                            w.Rasterize(layer, tileW, tileH);
                        else if (name == "Player" || name == "player" || name == "spawn")
                            w.ParseSpawns(layer, tileW, tileH, false);
                        else if (name == "Enemy" || name == "enemy" || name == "Emeny")
                            w.ParseSpawns(layer, tileW, tileH, true);
                    }
                }
            }
            Cache[level] = w;
            return w;
        }

        private void Rasterize(JsonElement layer, int tileW, int tileH)
        {
            foreach (JsonElement o in layer.GetProperty("objects").EnumerateArray())
            {
                float x = o.GetProperty("x").GetSingle();
                float y = o.GetProperty("y").GetSingle();
                float ow = o.GetProperty("width").GetSingle();
                float oh = o.GetProperty("height").GetSingle();
                int c0 = (int)Math.Floor(x / tileW);
                int r0 = (int)Math.Floor(y / tileH);
                int c1 = (int)Math.Ceiling((x + ow) / tileW);
                int r1 = (int)Math.Ceiling((y + oh) / tileH);
                if (c0 < 0) c0 = 0;
                if (r0 < 0) r0 = 0;
                if (c1 > Width) c1 = Width;
                if (r1 > Height) r1 = Height;
                for (int r = r0; r < r1; r++)
                    for (int c = c0; c < c1; c++)
                        Grid[r * Width + c] = '#';
            }
        }

        private void ParseSpawns(JsonElement layer, int tileW, int tileH, bool enemy)
        {
            foreach (JsonElement o in layer.GetProperty("objects").EnumerateArray())
            {
                float cx = o.GetProperty("x").GetSingle();
                float cy = o.GetProperty("y").GetSingle();
                if (!o.TryGetProperty("point", out _))
                {
                    cx += o.GetProperty("width").GetSingle() * 0.5f;
                    cy += o.GetProperty("height").GetSingle() * 0.5f;
                }
                int col = (int)Math.Floor(cx / tileW);
                int row = (int)Math.Floor(cy / tileH);
                if (col < 0) col = 0;
                if (row < 0) row = 0;
                if (col >= Width) col = Width - 1;
                if (row >= Height) row = Height - 1;
                int cell = row * Width + col;
                if (enemy)
                {
                    if (EnemyCount < MaxSpawns) EnemyCells[EnemyCount++] = cell;
                }
                else PlayerCell = cell;
            }
        }

        public char At(int gx, int gy)
        {
            if (gx < 0 || gy < 0 || gx >= Width || gy >= Height) return '#';
            return Grid[gy * Width + gx];
        }

        public bool Collidable(int gx, int gy) => At(gx, gy) == '#';

        public static int EnemyTotal(int level)
        {
            if (level < 1 || level > LevelCount) return 100;
            return 100;
        }

        /// <summary>SpawnDef：每关敌人出生点（格心 fp），巡逻/侦测/攻击半径同模板。</summary>
        public struct SpawnDef
        {
            public long X;
            public long Y;
            public long PatrolRadius;
            public long DetectRadius;
            public long AttackRadius;
        }

        public SpawnDef[] EnemyDefs()
        {
            int n = Math.Min(EnemyCount, MaxSpawns);
            var defs = new SpawnDef[n];
            for (int i = 0; i < n; i++)
            {
                int cell = EnemyCells[i];
                int cx = cell % Width;
                int cy = cell / Width;
                defs[i] = new SpawnDef
                {
                    X = Fixed.FromFloat(cx + 0.5f),
                    Y = Fixed.FromFloat(cy + 0.5f),
                    PatrolRadius = Fixed.FromFloat(3.0f),
                    DetectRadius = Fixed.FromFloat(6.0f),
                    AttackRadius = Fixed.FromFloat(1.5f),
                };
            }
            return defs;
        }

        public void PlayerSpawn(out long x, out long y)
        {
            if (PlayerCell < 0)
            {
                x = Fixed.FromFloat(0.5f);
                y = Fixed.FromFloat(0.5f);
                return;
            }
            x = Fixed.FromFloat((PlayerCell % Width) + 0.5f);
            y = Fixed.FromFloat((PlayerCell / Width) + 0.5f);
        }
    }
}
