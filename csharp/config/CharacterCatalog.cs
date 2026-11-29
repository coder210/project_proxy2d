namespace JoyGame.Config
{
    internal enum WeaponKind
    {
        Ranged = 0,
        Melee = 1,
    }

    /// <summary>一个可选角色的数值与展示信息。</summary>
    internal sealed class CharacterDef
    {
        public string Id;
        public string NameZh;
        public string NameEn;
        public string DescZh;
        public string DescEn;
        public float MaxHealth;
        public float Speed;
        public float FireInterval;
        public WeaponKind Weapon;
        public int ColorR;
        public int ColorG;
        public int ColorB;

        public string Name(bool cjk) => cjk ? NameZh : NameEn;
        public string Desc(bool cjk) => cjk ? DescZh : DescEn;
    }

    /// <summary>选角数据源。默认角色必须与 GameConfig 的原数值一致，避免改变冒烟手感。</summary>
    internal static class CharacterCatalog
    {
        public static readonly CharacterDef[] All =
        {
            new CharacterDef
            {
                Id = "ranger",
                NameZh = "游侠", NameEn = "Ranger",
                DescZh = "均衡型远程单位。",
                DescEn = "Balanced ranged fighter.",
                MaxHealth = 100f, Speed = 130f, FireInterval = 0.16f,
                Weapon = WeaponKind.Ranged,
                ColorR = 110, ColorG = 210, ColorB = 150,
            },
            new CharacterDef
            {
                Id = "mage",
                NameZh = "法师", NameEn = "Mage",
                DescZh = "高射速，血量偏低。",
                DescEn = "Fast fire, lower health.",
                MaxHealth = 80f, Speed = 120f, FireInterval = 0.12f,
                Weapon = WeaponKind.Ranged,
                ColorR = 120, ColorG = 170, ColorB = 255,
            },
            new CharacterDef
            {
                Id = "guardian",
                NameZh = "守卫", NameEn = "Guardian",
                DescZh = "高血量，移速较慢。",
                DescEn = "High health, slow speed.",
                MaxHealth = 140f, Speed = 105f, FireInterval = 0.20f,
                Weapon = WeaponKind.Ranged,
                ColorR = 255, ColorG = 170, ColorB = 110,
            },
        };

        public static CharacterDef Default => All[0];

        /// <summary>按角色 id（协议里的 char_id 即数组下标）取定义；越界回落到默认角色。</summary>
        public static CharacterDef Get(int index)
        {
            return index >= 0 && index < All.Length ? All[index] : Default;
        }

        public static int IndexOf(CharacterDef def)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (ReferenceEquals(All[i], def)) return i;
            }
            return 0;
        }
    }
}
