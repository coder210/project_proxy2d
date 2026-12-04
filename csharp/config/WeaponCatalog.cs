using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using JoyGame.Runtime;

namespace JoyGame.Config
{
    /// <summary>模板 systems/weapon_catalog.h 的 C# 移植（角色详情只需要 kind 与 name）。</summary>
    internal sealed class WeaponDef
    {
        public int Id;
        public string Key = "";
        public string Name = "";
        public int Kind;   // 0=远程 1=近战
    }

    internal static class WeaponCatalog
    {
        private static readonly List<WeaponDef> _defs = new List<WeaponDef>();
        private static bool _loaded;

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
                    JsonElement weapons;
                    if (!doc.RootElement.TryGetProperty("weapons", out weapons)) return;
                    foreach (JsonProperty w in weapons.EnumerateObject())
                    {
                        var d = new WeaponDef { Id = _defs.Count, Key = w.Name, Name = w.Name };
                        JsonElement v;
                        if (w.Value.TryGetProperty("name", out v) && v.ValueKind == JsonValueKind.String)
                            d.Name = v.GetString() ?? d.Key;
                        if (w.Value.TryGetProperty("kind", out v) && v.ValueKind == JsonValueKind.String)
                            d.Kind = (v.GetString() == "melee") ? 1 : 0;
                        _defs.Add(d);
                    }
                }
            }
            catch (Exception ex)
            {
                Joy.Host.log("[weapon] parse failed: " + ex.Message);
            }
        }
    }
}
