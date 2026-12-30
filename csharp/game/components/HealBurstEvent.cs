namespace ProjectProxy2D.Game.Components
{
    /// <summary>
    /// 逻辑 → 渲染的治疗波表现事件。纯数据：只携带 Fp 坐标/半径和逻辑期数，
    /// 生命周期与 float 进度由渲染侧的 RenderEffectQueue 管理。
    /// </summary>
    internal readonly struct HealBurstEvent
    {
        public readonly Fp X;
        public readonly Fp Y;
        public readonly Fp Radius;
        public readonly int LifeTicks;
        /// <summary>false=治疗波（绿），true=周身范围伤害（橙红）。</summary>
        public readonly bool IsAoe;

        public HealBurstEvent(Fp x, Fp y, Fp radius, int lifeTicks, bool isAoe = false)
        {
            X = x;
            Y = y;
            Radius = radius;
            LifeTicks = lifeTicks;
            IsAoe = isAoe;
        }
    }
}
