using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ProjectProxy2D.Render;
using Tilemap = Sloth.Scene.Tilemap;
using TilemapObjectLayer = Sloth.Scene.TilemapObjectLayer;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.World
{
    /// <summary>
    /// 模板 systems/map_def.h + spawn_def.h 的 C# 移植：
    /// 关卡网格、碰撞层（tilemap 矩形栅格化）、玩家/敌人出生格、
    /// level_enemy_defs / level_enemy_total / map_player_spawn。
    /// .tmj 解析走 joy 的 tilemap 加载器，本类只把对象层转成字符格网；
    /// 逻辑坐标仍用 fp_t（32 位小数），但单位改成"格"：一格 = One，
    /// 与模板一致（模板 1 格 = 1 米，PIXELS_PER_METER 只影响渲染）。
    /// </summary>
    internal sealed class LevelMap
    {
        public const int MaxCells = 4096;
        public const int MaxSpawns = 256;
        public const int LevelCount = 8;

        // JTILEMAP_SHAPE_POINT（include/joy/jdefs.h）：Tiled 的 "point" 对象在 joy 里 shape=4。
        private const int ShapePoint = 4;

        public int Width;
        public int Height;
        public readonly char[] Grid = new char[MaxCells];
        public int PlayerCell = -1;
        public readonly int[] EnemyCells = new int[MaxSpawns];
        public int EnemyCount;
        public int Level = -1;

        private static readonly LevelMap[] Cache = new LevelMap[LevelCount + 1];

        /// <summary>joy 解析出的 tilemap：保留给瓦片层渲染用（关卡常驻缓存，不显式 destroy）。</summary>
        public Tilemap Tilemap { get; private set; }

        /// <summary>图集文件是否就位。缺图时 joy 会画洋红占位块，这种情况下退回字符格网绘制。</summary>
        public bool TileArtAvailable { get; private set; }

        public static LevelMap Load(int level)
        {
            if (level < 1 || level > LevelCount) level = 1;
            if (Cache[level] != null) return Cache[level];

            var w = new LevelMap { Level = level };
            string path = AssetPaths.Resolve(
                Path.Combine("levels", "level" + level.ToString(CultureInfo.InvariantCulture) + ".tmj"));
            // .tmj 的解析交给 joy 的 Tiled JSON 加载器（joy_scene_tilemap_load_file_json），
            // 本类只负责把对象层栅格化成游戏用的字符格网。
            Tilemap tm = null;
            if (File.Exists(path))
            {
                try
                {
                    tm = Sloth.Scene.Tilemap.LoadFileJson(path);
                }
                catch (InvalidOperationException)
                {
                    tm = null;      // 读不到 / 解析失败：按模板的 missing 分支处理
                }
            }

            if (tm == null)
            {
                // 与模板 map_load_level 的 "missing" 分支一致：空网格、玩家出生 (0.5,0.5)
                w.Width = 1;
                w.Height = 1;
                w.Grid[0] = '.';
                Cache[level] = w;
                return w;
            }

            w.Width = Sloth.Scene.Tilemap.GetWidth(tm);
            w.Height = Sloth.Scene.Tilemap.GetHeight(tm);
            int tileW = Sloth.Scene.Tilemap.GetTilewidth(tm);
            int tileH = Sloth.Scene.Tilemap.GetTileheight(tm);
            int total = w.Width * w.Height;
            for (int i = 0; i < total && i < MaxCells; i++) w.Grid[i] = '.';

            w.Rasterize(FindObjectLayer(tm, "Collision", "Collsion", "collision"), tileW, tileH);
            w.ParseSpawns(FindObjectLayer(tm, "Player", "player", "spawn"), tileW, tileH, false);
            // 本仓库关卡沿用模板的拼写 "Emeny"；把它放第一位，命中即不产生失败日志。
            w.ParseSpawns(FindObjectLayer(tm, "Emeny", "Enemy", "enemy"), tileW, tileH, true);

            // 句柄留给渲染器（PlayScene 用 JtilemapRenderLayer 画 Background/Foreground）。
            w.Tilemap = tm;
            // 本工程的关卡都引用 ../tilesheet.png（渲染器清洗后是 tilesheet.png）。
            w.TileArtAvailable = File.Exists(AssetPaths.Resolve("tilesheet.png"));

            Cache[level] = w;
            return w;
        }

        /// <summary>按候选名找对象层。joy 的 find 未命中会抛异常，这里转成 null。</summary>
        private static TilemapObjectLayer FindObjectLayer(Tilemap tm, params string[] names)
        {
            foreach (string name in names)
            {
                try
                {
                    return Sloth.Scene.Tilemap.FindObjectLayer(tm, name);
                }
                catch (InvalidOperationException)
                {
                }
            }
            return null;
        }

        private void Rasterize(TilemapObjectLayer layer, int tileW, int tileH)
        {
            if (layer == null || tileW <= 0 || tileH <= 0) return;
            int count = Sloth.Scene.Scene.SlothSceneTilemapObjectLayerGetCount(layer);
            for (int i = 0; i < count; i++)
            {
                var o = Sloth.Scene.Scene.SlothSceneTilemapObjectLayerGet(layer, i);
                if (!o.Found) continue;
                int c0 = (int)Math.Floor(o.X / tileW);
                int r0 = (int)Math.Floor(o.Y / tileH);
                int c1 = (int)Math.Ceiling((o.X + o.Width) / tileW);
                int r1 = (int)Math.Ceiling((o.Y + o.Height) / tileH);
                if (c0 < 0) c0 = 0;
                if (r0 < 0) r0 = 0;
                if (c1 > Width) c1 = Width;
                if (r1 > Height) r1 = Height;
                for (int r = r0; r < r1; r++)
                    for (int c = c0; c < c1; c++)
                        Grid[r * Width + c] = '#';
            }
        }

        private void ParseSpawns(TilemapObjectLayer layer, int tileW, int tileH, bool enemy)
        {
            if (layer == null || tileW <= 0 || tileH <= 0) return;
            int count = Sloth.Scene.Scene.SlothSceneTilemapObjectLayerGetCount(layer);
            for (int i = 0; i < count; i++)
            {
                var o = Sloth.Scene.Scene.SlothSceneTilemapObjectLayerGet(layer, i);
                if (!o.Found) continue;
                float cx = o.X;
                float cy = o.Y;
                if (o.Shape != ShapePoint)      // 非 point 对象：取矩形中心
                {
                    cx += o.Width * 0.5f;
                    cy += o.Height * 0.5f;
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
            public Fp X;
            public Fp Y;
            public Fp PatrolRadius;
            public Fp DetectRadius;
            public Fp AttackRadius;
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
                    X = Sloth.Math.Fixed.FromFloat(cx + 0.5f),
                    Y = Sloth.Math.Fixed.FromFloat(cy + 0.5f),
                    PatrolRadius = Sloth.Math.Fixed.FromFloat(3.0f),
                    DetectRadius = Sloth.Math.Fixed.FromFloat(6.0f),
                    AttackRadius = Sloth.Math.Fixed.FromFloat(1.5f),
                };
            }
            return defs;
        }

        public void PlayerSpawn(out Fp x, out Fp y)
        {
            if (PlayerCell < 0)
            {
                x = Sloth.Math.Fixed.FromFloat(0.5f);
                y = Sloth.Math.Fixed.FromFloat(0.5f);
                return;
            }
            x = Sloth.Math.Fixed.FromFloat((PlayerCell % Width) + 0.5f);
            y = Sloth.Math.Fixed.FromFloat((PlayerCell / Width) + 0.5f);
        }
    }
}
