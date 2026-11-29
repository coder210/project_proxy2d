using JoyGame.Config;

namespace JoyGame.Components
{
    /// <summary>子弹：模板 bullet_component，速度 fp（格/秒），伤害 int，寿命 tick。</summary>
    internal sealed class Bullet
    {
        public int Id;
        public readonly LogicPosition Pos;
        public long Vx;
        public long Vy;
        public int Damage = GameConfig.BulletDamage;
        public int LifeTicks = GameConfig.BulletLifeTicks;
        public int FromPlayer = 1;
        public int SourceConv;

        public Bullet(long x, long y)
        {
            Pos = new LogicPosition(x, y);
        }
    }
}
