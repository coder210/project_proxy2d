using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Components
{
    /// <summary>敌人：模板 enemy_component + ai_component + health_component + path_component。</summary>
    internal sealed class Enemy
    {
        public int Id;
        public readonly LogicPosition Pos;

        public int Hp = GameConfig.EnemyMaxHp;
        public int MaxHp = GameConfig.EnemyMaxHp;
        public int SpawnIdx;
        public long SpawnX;
        public long SpawnY;

        public long PatrolCenterX;
        public long PatrolCenterY;
        public long PatrolRadius;
        public long DetectRadius;
        public long AttackRadius;
        public int AiState;                  // 0=巡逻 1=追击 2=攻击
        public int AiTimer;
        public long TargetX;
        public long TargetY;

        public int Dir;                      // 0=下 1=左 2=右 3=上
        public int AttackTimer;

        public int RecomputeCooldown;
        public bool PathDirty;
        public int[] Path = new int[1024];
        public int PathLen;
        public int NextIndex;

        public bool HasApproached(long px, long py)
        {
            long sx = Fixed.Sub(SpawnX, px), sy = Fixed.Sub(SpawnY, py);
            long nx = Fixed.Sub(Pos.X, px), ny = Fixed.Sub(Pos.Y, py);
            long before = Fixed.Sqrt(Fixed.Add(Fixed.Mul(sx, sx), Fixed.Mul(sy, sy)));
            long now = Fixed.Sqrt(Fixed.Add(Fixed.Mul(nx, nx), Fixed.Mul(ny, ny)));
            return now < Fixed.Sub(before, Fixed.FromFloat(0.2f));
        }

        public Enemy(long x, long y)
        {
            Pos = new LogicPosition(x, y);
            SpawnX = x;
            SpawnY = y;
            PatrolCenterX = x;
            PatrolCenterY = y;
            TargetX = x;
            TargetY = y;
        }
    }
}
