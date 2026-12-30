using ProjectProxy2D.Game.Components;

namespace ProjectProxy2D.Game.Rules
{
    /// <summary>
    /// 纯几何规则：AABB 重叠、距离、攻击盒、线段-AABB 扫掠。
    /// 只做定点数学计算，不读写世界状态列表。
    /// </summary>
    internal static class GeometryRules
    {
        public static bool Overlaps(ActorComponent a, ActorComponent other)
        {
            return a.X < Sloth.Math.Fixed.Add(other.X, other.Width) &&
                   Sloth.Math.Fixed.Add(a.X, a.Width) > other.X &&
                   a.Y < Sloth.Math.Fixed.Add(other.Y, other.Height) &&
                   Sloth.Math.Fixed.Add(a.Y, a.Height) > other.Y;
        }

        /// <summary>模板 AI 用左上角坐标算距离，这里保持同一口径。</summary>
        public static Fp DistanceSqTopLeftTo(ActorComponent a, ActorComponent other)
        {
            Fp dx = Sloth.Math.Fixed.Sub(other.X, a.X);
            Fp dy = Sloth.Math.Fixed.Sub(other.Y, a.Y);
            return Sloth.Math.Fixed.Add(Sloth.Math.Fixed.Mul(dx, dx), Sloth.Math.Fixed.Mul(dy, dy));
        }

        /// <summary>攻击盒几何：起点贴住玩家碰撞盒，长度沿 attackDir。</summary>
        public static void AttackBox(PlayerComponent player, int attackDir, Fp range,
                                     out Fp left, out Fp top, out Fp width, out Fp height,
                                     out Fp unitX, out Fp unitY)
        {
            left = player.X;
            top = player.Y;
            width = player.Width;
            height = player.Height;

            unitX = 0;
            unitY = 0;
            switch (attackDir)
            {
                case 0: // 下
                    top = Sloth.Math.Fixed.Add(player.Y, player.Height);
                    height = range;
                    unitY = Sloth.Math.Fixed.One();
                    break;
                case 1: // 左
                    left = Sloth.Math.Fixed.Sub(player.X, range);
                    width = range;
                    unitX = Sloth.Math.Fixed.Sub(0, Sloth.Math.Fixed.One());
                    break;
                case 2: // 右
                    left = Sloth.Math.Fixed.Add(player.X, player.Width);
                    width = range;
                    unitX = Sloth.Math.Fixed.One();
                    break;
                default: // 上
                    top = Sloth.Math.Fixed.Sub(player.Y, range);
                    height = range;
                    unitY = Sloth.Math.Fixed.Sub(0, Sloth.Math.Fixed.One());
                    break;
            }
        }

        public static bool OverlapsBox(ActorComponent a, Fp left, Fp top, Fp width, Fp height)
        {
            return left < Sloth.Math.Fixed.Add(a.X, a.Width) &&
                   Sloth.Math.Fixed.Add(left, width) > a.X &&
                   top < Sloth.Math.Fixed.Add(a.Y, a.Height) &&
                   Sloth.Math.Fixed.Add(top, height) > a.Y;
        }

        /// <summary>Liang-Barsky 线段-AABB；全部定点，避免浮点误差。</summary>
        public static bool SegmentHitsRect(Fp ax, Fp ay, Fp bx, Fp by,
                                           Fp rx, Fp ry, Fp rw, Fp rh)
        {
            Fp t0 = 0;
            Fp t1 = Sloth.Math.Fixed.One();
            Fp dx = Sloth.Math.Fixed.Sub(bx, ax);
            Fp dy = Sloth.Math.Fixed.Sub(by, ay);

            if (!Clip(Sloth.Math.Fixed.Sub(0, dx), Sloth.Math.Fixed.Sub(ax, rx), ref t0, ref t1)) return false;
            if (!Clip(dx, Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Add(rx, rw), ax), ref t0, ref t1)) return false;
            if (!Clip(Sloth.Math.Fixed.Sub(0, dy), Sloth.Math.Fixed.Sub(ay, ry), ref t0, ref t1)) return false;
            if (!Clip(dy, Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Add(ry, rh), ay), ref t0, ref t1)) return false;
            return true;
        }

        private static bool Clip(Fp p, Fp q, ref Fp t0, ref Fp t1)
        {
            if (p == 0) return q >= 0;

            Fp r = Sloth.Math.Fixed.Div(q, p);
            if (p < 0)
            {
                if (r > t1) return false;
                if (r > t0) t0 = r;
            }
            else
            {
                if (r < t0) return false;
                if (r < t1) t1 = r;
            }
            return true;
        }
    }
}
