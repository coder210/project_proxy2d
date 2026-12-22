using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ProjectProxy2D.Render;

namespace ProjectProxy2D.Config
{
    /// <summary>模板 systems/weapon_catalog.h 的 C# 移植：武器合图 + 每把武器的持握表现。</summary>
    internal sealed class WeaponDef
    {
        public int Id;
        public string Key = "";
        public string Name = "";
        public int Row;    // 合图行号（64x64 网格）
        public int Col;    // 合图列号
        public int Kind;   // 0=远程 1=近战

        // 手持表现（模板 draw_held_weapon 用）：hold_dx 兼作握点绕角色旋转的半径（米），
        // hold_dy 为垂直手高（米）。hold_angle 是图集原生朝向修正（竖放武器 -90）。
        public float HoldScale = 0.6f;
        public float HoldDx = 0.5f;
        public float HoldDy = 0.25f;
        public float HoldAngle = 0f;

        // 握点：武器格内像素坐标（素材上"手握的位置"），<0 用格中心。
        public float GripX = -1f;
        public float GripY = -1f;

        // 手部偏移（格内像素，随武器朝向旋转）：只移动画出来的手，不动武器。
        public float HandDx;
        public float HandDy;
    }

    internal static class WeaponCatalog
    {
        private const float DefaultCellPx = 64f;

        private static readonly List<WeaponDef> _defs = new List<WeaponDef>();
        private static bool _loaded;

        /// <summary>武器合图路径（整表共享）。</summary>
        public static string AtlasPath { get; private set; } = "sprites/weapons/weapons.png";

        /// <summary>合图单个格子的像素尺寸。</summary>
        public static float CellPx { get; private set; } = DefaultCellPx;

        public static WeaponDef FindByName(string key)
        {
            EnsureLoaded();
            for (int i = 0; i < _defs.Count; i++)
                if (_defs[i].Key == key) return _defs[i];
            return null;
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                string path = AssetPaths.Resolve("data/weapons.json");
                if (!File.Exists(path)) return;
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path)))
                {
                    JsonElement root = doc.RootElement;
                    JsonElement v;

                    if (root.TryGetProperty("atlas", out v) && v.ValueKind == JsonValueKind.String)
                    {
                        string atlas = v.GetString();
                        if (!string.IsNullOrEmpty(atlas)) AtlasPath = atlas;
                    }
                    if (root.TryGetProperty("cell_px", out v) && v.ValueKind == JsonValueKind.Number)
                    {
                        float cell = v.GetSingle();
                        if (cell > 0f) CellPx = cell;
                    }

                    JsonElement weapons;
                    if (!root.TryGetProperty("weapons", out weapons)) return;
                    foreach (JsonProperty w in weapons.EnumerateObject())
                    {
                        if (w.Value.ValueKind != JsonValueKind.Object) continue;

                        var d = new WeaponDef { Id = _defs.Count, Key = w.Name, Name = w.Name };
                        if (w.Value.TryGetProperty("name", out v) && v.ValueKind == JsonValueKind.String)
                            d.Name = v.GetString() ?? d.Key;
                        if (w.Value.TryGetProperty("row", out v) && v.ValueKind == JsonValueKind.Number)
                            d.Row = v.GetInt32();
                        if (w.Value.TryGetProperty("col", out v) && v.ValueKind == JsonValueKind.Number)
                            d.Col = v.GetInt32();

                        if (w.Value.TryGetProperty("hold_scale", out v) && v.ValueKind == JsonValueKind.Number)
                        {
                            float n = v.GetSingle();
                            if (n > 0f) d.HoldScale = n;
                        }
                        if (w.Value.TryGetProperty("hold_dx", out v) && v.ValueKind == JsonValueKind.Number)
                            d.HoldDx = v.GetSingle();
                        if (w.Value.TryGetProperty("hold_dy", out v) && v.ValueKind == JsonValueKind.Number)
                            d.HoldDy = v.GetSingle();
                        if (w.Value.TryGetProperty("hold_angle", out v) && v.ValueKind == JsonValueKind.Number)
                            d.HoldAngle = v.GetSingle();

                        if (w.Value.TryGetProperty("grip_x", out v) && v.ValueKind == JsonValueKind.Number)
                            d.GripX = v.GetSingle();
                        if (w.Value.TryGetProperty("grip_y", out v) && v.ValueKind == JsonValueKind.Number)
                            d.GripY = v.GetSingle();

                        if (w.Value.TryGetProperty("hand_dx", out v) && v.ValueKind == JsonValueKind.Number)
                            d.HandDx = v.GetSingle();
                        if (w.Value.TryGetProperty("hand_dy", out v) && v.ValueKind == JsonValueKind.Number)
                            d.HandDy = v.GetSingle();

                        if (w.Value.TryGetProperty("kind", out v) && v.ValueKind == JsonValueKind.String)
                            d.Kind = (v.GetString() == "melee") ? 1 : 0;

                        _defs.Add(d);
                    }
                }
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[weapon] parse failed: " + ex.Message);
            }
        }
    }
}
