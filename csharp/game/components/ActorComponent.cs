namespace ProjectProxy2D.Game.Components
{
    /// <summary>
    /// 所有逻辑实体的纯数据基类（取代原 Actor 的数据部分）。
    /// 坐标约定：X/Y 是碰撞盒左上角，全部 Q32.32 定点。
    /// 本类只有字段与只读派生属性，不引用任何 System/Rules。
    /// </summary>
    internal abstract class ActorComponent
    {
        protected static readonly Fp Half = Sloth.Math.Fixed.FromFloat(0.5f);

        // ── 身份与坐标：Sim 段（进快照/校验和）──
        public int Id;                 // NextEntityId 分配的实体 ID；快照/校验和按它关联
        public Fp X;
        public Fp Y;

        // ── 表现/派生段：渲染插值用，不进快照 ──
        public Fp PrevX;
        public Fp PrevY;

        // ── 碰撞盒尺寸：配置段（构造期确定，两端一致，不进快照）──
        public Fp Width;
        public Fp Height;

        // ── 生命与状态：Sim 段 ──
        public int Hp;
        public int MaxHp;
        public int InvulnTicks;        // 出生/受击无敌剩余 tick
        public int FaceDir = 1;        // 0=下 1=左 2=右 3=上（纯表现，不进快照）

        // ── 击退：Sim 段 ──
        public int KnockbackTicks;     // 剩余击退 tick；>0 时每帧按速度位移并衰减
        public Fp KnockbackVx;         // 击退速度，单位：格/秒
        public Fp KnockbackVy;

        public bool Dead => Hp <= 0;
        public Fp CenterX => Sloth.Math.Fixed.Add(X, Sloth.Math.Fixed.Mul(Width, Half));
        public Fp CenterY => Sloth.Math.Fixed.Add(Y, Sloth.Math.Fixed.Mul(Height, Half));
    }
}
