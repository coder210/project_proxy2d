namespace JoyGame.Config
{
    /// <summary>一个关卡的刷怪与场地参数。</summary>
    internal sealed class LevelDef
    {
        public int Id;
        public string NameZh;
        public string NameEn;
        public string DescZh;
        public string DescEn;
        public int EnemyQuota;
        public float SpawnIntervalBase;
        public float SpawnIntervalMin;
        public float EnemySpeedBonus;
        public int BgR;
        public int BgG;
        public int BgB;

        public string Name(bool cjk) => cjk ? NameZh : NameEn;
        public string Desc(bool cjk) => cjk ? DescZh : DescEn;
    }

    /// <summary>
    /// 关卡数据源。默认关卡沿用 GameConfig 的刷怪参数（1.3s / 0.45s），
    /// 这样冒烟路径不会因为移植 UI 而改变行为。
    /// </summary>
    internal static class LevelCatalog
    {
        public static readonly LevelDef[] All =
        {
            new LevelDef
            {
                Id = 1,
                NameZh = "训练场", NameEn = "Training Ground",
                DescZh = "敌人数量少，适合熟悉操作。",
                DescEn = "Few enemies, good for learning the controls.",
                EnemyQuota = 20,
                SpawnIntervalBase = 1.3f, SpawnIntervalMin = 0.45f,
                EnemySpeedBonus = 0f,
                BgR = 16, BgG = 18, BgB = 26,
            },
            new LevelDef
            {
                Id = 2,
                NameZh = "遗迹", NameEn = "Ruins",
                DescZh = "刷怪更快，敌人略微加速。",
                DescEn = "Faster spawns and slightly quicker enemies.",
                EnemyQuota = 35,
                SpawnIntervalBase = 1.0f, SpawnIntervalMin = 0.35f,
                EnemySpeedBonus = 4f,
                BgR = 22, BgG = 18, BgB = 28,
            },
            new LevelDef
            {
                Id = 3,
                NameZh = "深渊", NameEn = "Abyss",
                DescZh = "高压关卡，敌人多且移动迅速。",
                DescEn = "High pressure: many fast enemies.",
                EnemyQuota = 50,
                SpawnIntervalBase = 0.8f, SpawnIntervalMin = 0.28f,
                EnemySpeedBonus = 8f,
                BgR = 28, BgG = 14, BgB = 18,
            },
        };

        public static LevelDef Default => All[0];
    }
}
