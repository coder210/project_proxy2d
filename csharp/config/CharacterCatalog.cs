using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using ProjectProxy2D.Render;

namespace ProjectProxy2D.Config
{
    /// <summary>攻击形态：近战、远程投射物、治疗、处决（秒杀单体）、盾撞（前冲+击退）、周身范围伤害。</summary>
    internal enum CombatMode
    {
        Melee = 0,
        Ranged = 1,
        Heal = 2,
        Execute = 3,
        Bash = 4,
        Aoe = 5,
    }

    /// <summary>
    /// 角色战斗档案：决定攻击形态，以及伤害/范围/冷却/击退/治疗量。
    /// 取自 data/characters.json 的 combat 块；缺省按武器类型回落到 GameConfig 旧手感。
    /// 所有联机端必须看到同一份数据，否则同一帧的伤害判定会不一致。
    /// </summary>
    internal sealed class CombatProfile
    {
        public CombatMode Mode = CombatMode.Melee;
        public int Damage = GameConfig.PlayerMeleeDamage;
        public float Range = GameConfig.PlayerMeleeRange;   // 近战攻击盒长度（格）
        public int Cooldown = GameConfig.MeleeCooldown;
        public float Knockback = GameConfig.KnockbackSpeed;
        public int KnockbackTicks = GameConfig.KnockbackTicks;
        public float BulletSpeed = GameConfig.BulletSpeed;
        public int BulletKind;                    // 0=箭 1=魔法弹（纯表现）
        /// <summary>穿透：命中后不消失，同一条弹道可连续击中多个敌人。</summary>
        public bool Pierce;
        public int HealAmount = 30;
        public float HealRadius = 3.0f;           // 治疗波半径（格）
        /// <summary>周身范围伤害半径（格）；仅 Aoe 形态使用。</summary>
        public float AoeRadius = 3.0f;
        /// <summary>盾撞前冲距离（格）；仅 Bash 形态使用。</summary>
        public float Dash = 1.0f;

        public bool Ranged => Mode == CombatMode.Ranged;

        /// <summary>按武器类型给出缺省档案：远程武器沿用模板箭矢参数。</summary>
        public static CombatProfile DefaultFor(string weapon)
        {
            WeaponDef wd = WeaponCatalog.FindByName(weapon ?? "");
            if (wd == null || wd.Kind != 0) return new CombatProfile();

            return new CombatProfile
            {
                Mode = CombatMode.Ranged,
                Damage = GameConfig.BulletDamage,
                Cooldown = GameConfig.BulletCooldown,
            };
        }
    }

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
        /// <summary>普攻技能（主键）。</summary>
        public CombatProfile Primary = new CombatProfile();
        /// <summary>技能键技能（副键）。</summary>
        public CombatProfile Secondary = new CombatProfile();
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
                        d.Primary = CombatProfile.DefaultFor(d.Weapon);
                        d.Secondary = CombatProfile.DefaultFor(d.Weapon);
                        if (ch.Value.TryGetProperty("primary", out v) && v.ValueKind == JsonValueKind.Object)
                            ApplyProfile(v, d.Primary);
                        if (ch.Value.TryGetProperty("secondary", out v) && v.ValueKind == JsonValueKind.Object)
                            ApplyProfile(v, d.Secondary);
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
                        Sloth.Host.log("[character] loaded data/characters.json: " + _defs.Count + " character(s)");
                        // 战斗档案进日志：联机时两端对不上会直接体现为伤害/冷却不一致。
                        for (int i = 0; i < _defs.Count; ++i)
                        {
                            LogCombat(_defs[i].Key, "primary", _defs[i].Primary);
                            LogCombat(_defs[i].Key, "secondary", _defs[i].Secondary);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[character] parse failed, using built-in defaults: " + ex.Message);
                _defs.Clear();
                AddBuiltinDefault();
            }
        }

        /// <summary>把 primary/secondary 块的可选字段覆盖到档案上；缺省字段保留武器回落值。</summary>
        private static void ApplyProfile(JsonElement e, CombatProfile combat)
        {
            JsonElement cv;
            if (e.TryGetProperty("type", out cv) && cv.ValueKind == JsonValueKind.String)
            {
                switch (cv.GetString())
                {
                    case "ranged":  combat.Mode = CombatMode.Ranged; break;
                    case "heal":    combat.Mode = CombatMode.Heal; break;
                    case "execute": combat.Mode = CombatMode.Execute; break;
                    case "bash":    combat.Mode = CombatMode.Bash; break;
                    case "aoe":     combat.Mode = CombatMode.Aoe; break;
                    default:        combat.Mode = CombatMode.Melee; break;
                }
            }
            if (e.TryGetProperty("damage", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.Damage = cv.GetInt32();
            if (e.TryGetProperty("range", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.Range = cv.GetSingle();
            if (e.TryGetProperty("cooldown", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.Cooldown = cv.GetInt32();
            if (e.TryGetProperty("knockback", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.Knockback = cv.GetSingle();
            if (e.TryGetProperty("knockback_ticks", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.KnockbackTicks = cv.GetInt32();
            if (e.TryGetProperty("bullet_speed", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.BulletSpeed = cv.GetSingle();
            if (e.TryGetProperty("bullet", out cv) && cv.ValueKind == JsonValueKind.String)
                combat.BulletKind = cv.GetString() == "bolt" ? 1 : 0;
            if (e.TryGetProperty("pierce", out cv))
                combat.Pierce = cv.ValueKind == JsonValueKind.True;
            if (e.TryGetProperty("heal", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.HealAmount = cv.GetInt32();
            if (e.TryGetProperty("heal_radius", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.HealRadius = cv.GetSingle();
            if (e.TryGetProperty("aoe_radius", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.AoeRadius = cv.GetSingle();
            if (e.TryGetProperty("dash", out cv) && cv.ValueKind == JsonValueKind.Number)
                combat.Dash = cv.GetSingle();
        }

        private static void LogCombat(string key, string slot, CombatProfile cb)
        {
            Sloth.Host.log("[character] " + key + " " + slot +
                         " mode=" + cb.Mode +
                         " dmg=" + cb.Damage +
                         " cd=" + cb.Cooldown +
                         " range=" + cb.Range +
                         " bullet=" + cb.BulletKind +
                         " speed=" + cb.BulletSpeed +
                         " pierce=" + cb.Pierce +
                         " heal=" + cb.HealAmount + "@" + cb.HealRadius +
                         " aoe_radius=" + cb.AoeRadius +
                         " dash=" + cb.Dash);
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
                SpriteDir = "sprites/characters/green/",
                Weapon = "sword",
                Color = 0xFF4394,
                Primary = CombatProfile.DefaultFor("sword"),
                Secondary = CombatProfile.DefaultFor("sword"),
            };
            d.Anims["idle"] = "idle";
            _defs.Add(d);
        }
    }
}
