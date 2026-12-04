using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using JoyGame.Runtime;

namespace JoyGame.Config
{
    /// <summary>模板 systems/character_catalog.h 的 C# 移植：唯一真源是 data/characters.json。</summary>
    internal sealed class CharacterDef
    {
        public int Id;
        public string Key = "";
        public string Name = "";
        public int MaxHp = 100;
        public float MoveSpeed = 2.4f;
        public string SpriteDir = "";
        public string Weapon = "";
        public uint Color = 0xFF4394;
        public readonly Dictionary<string, string> Anims = new Dictionary<string, string>();

        public string AnimPath(string anim)
        {
            string file;
            if (!Anims.TryGetValue(anim, out file) || string.IsNullOrEmpty(file))
                Anims.TryGetValue("idle", out file);
            if (string.IsNullOrEmpty(file)) return "";
            string dir = SpriteDir;
            if (dir.Length > 0 && dir[dir.Length - 1] != '/') dir += "/";
            return dir + file + ".png";
        }
    }

    internal static class CharacterCatalog
    {
        public const int MaxCharacters = 16;
        private static readonly List<CharacterDef> _defs = new List<CharacterDef>();
        private static bool _loaded;

        public static IReadOnlyList<CharacterDef> All
        {
            get { EnsureLoaded(); return _defs; }
        }

        public static CharacterDef Default
        {
            get { EnsureLoaded(); return _defs[0]; }
        }

        public static CharacterDef Get(int index)
        {
            EnsureLoaded();
            if (index < 0 || index >= _defs.Count) index = 0;
            return _defs[index];
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            AddBuiltinDefault();
            try
            {
                string path = AssetPaths.Resolve("data/characters.json");
                if (!File.Exists(path)) return;
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path)))
                {
                    var parsed = new List<CharacterDef>();
                    foreach (JsonProperty ch in doc.RootElement.EnumerateObject())
                    {
                        if (ch.Value.ValueKind != JsonValueKind.Object) continue;
                        var d = new CharacterDef { Id = parsed.Count, Key = ch.Name, Name = ch.Name };
                        JsonElement v;
                        if (ch.Value.TryGetProperty("name", out v) && v.ValueKind == JsonValueKind.String)
                            d.Name = v.GetString() ?? d.Key;
                        if (ch.Value.TryGetProperty("sprite_dir", out v) && v.ValueKind == JsonValueKind.String)
                            d.SpriteDir = v.GetString() ?? "";
                        if (ch.Value.TryGetProperty("weapon", out v) && v.ValueKind == JsonValueKind.String)
                            d.Weapon = v.GetString() ?? "";
                        if (ch.Value.TryGetProperty("color", out v) && v.ValueKind == JsonValueKind.String)
                        {
                            string hex = (v.GetString() ?? "").Replace("0x", "");
                            uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out d.Color);
                        }
                        if (ch.Value.TryGetProperty("stats", out v))
                        {
                            JsonElement hp, speed;
                            if (v.TryGetProperty("hp", out hp) && hp.ValueKind == JsonValueKind.Number) d.MaxHp = hp.GetInt32();
                            if (v.TryGetProperty("speed", out speed) && speed.ValueKind == JsonValueKind.Number) d.MoveSpeed = speed.GetSingle();
                        }
                        if (ch.Value.TryGetProperty("anims", out v))
                        {
                            foreach (JsonProperty av in v.EnumerateObject())
                                if (av.Value.ValueKind == JsonValueKind.String) d.Anims[av.Name] = av.Value.GetString() ?? "";
                        }
                        parsed.Add(d);
                        if (parsed.Count >= MaxCharacters) break;
                    }
                    if (parsed.Count > 0)
                    {
                        _defs.Clear();
                        _defs.AddRange(parsed);
                        Joy.Host.log("[character] loaded data/characters.json: " + _defs.Count + " character(s)");
                    }
                }
            }
            catch (Exception ex)
            {
                Joy.Host.log("[character] parse failed, using built-in defaults: " + ex.Message);
                _defs.Clear();
                AddBuiltinDefault();
            }
        }

        private static void AddBuiltinDefault()
        {
            var d = new CharacterDef
            {
                Id = 0,
                Key = "warrior",
                Name = "战士",
                MaxHp = 140,
                MoveSpeed = 2.4f,
                SpriteDir = "sprites/characters/survivor_a/",
                Weapon = "sword",
                Color = 0xFF4394,
            };
            d.Anims["idle"] = "idle";
            d.Anims["walk"] = "run";
            d.Anims["attack"] = "";
            d.Anims["hit"] = "hit";
            d.Anims["death"] = "death";
            d.Anims["knocked"] = "knocked";
            _defs.Add(d);
        }
    }
}
