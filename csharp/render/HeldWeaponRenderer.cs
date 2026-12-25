using System;
using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Game;
using ProjectProxy2D.Net;
using ProjectProxy2D.Scenes;
using Image = Sloth.R2d.Image;
using R2d = Sloth.R2d.R2dRenderer;

namespace ProjectProxy2D.Render
{
    /// <summary>
    /// 模板 passes/draw_player_pass.h 的 draw_held_weapon() 移植：
    /// 每个角色按 characters.json 的 weapon 字段固定持有不同武器，
    /// 按 weapons.json 的 row/col 裁 64x64 合图、绕 grip 握点旋转，
    /// hold_scale/hold_dx/hold_dy/hold_angle 控制大小、握距与手高。
    /// 近战攻击沿基角 ±75° 挥扫，远程拉弓后撤；纯渲染，不参与逻辑与快照。
    /// </summary>
    internal sealed class HeldWeaponRenderer
    {
        private const float Pi = 3.14159265f;
        private const float HoldDistScale = 1.35f;     // 武器整体沿瞄准方向推离角色
        private const float MeleeSwingHalfDeg = 75f;
        private const float BowCellPx = 64f;
        private const float BowCellY = 576f;           // tilesheet.png 第 9 行
        private const float BowWithArrowX = 320f;
        private const float BowNoArrowX = 384f;

        private readonly GameApp _app;
        private readonly Dictionary<string, Image> _images = new Dictionary<string, Image>();
        private readonly string _handPath;

        public HeldWeaponRenderer(GameApp app, CharacterDef def)
        {
            _app = app;
            _handPath = HandPathOf(def);
        }

        /// <summary>选人界面等无 Player 场景使用：只借用图像缓存，握点路径由 DrawPreview 传入。</summary>
        public HeldWeaponRenderer(GameApp app)
        {
            _app = app;
        }

        private static string HandPathOf(CharacterDef def)
        {
            string dir = def?.SpriteDir ?? "";
            if (dir.Length > 0 && dir[dir.Length - 1] != '/') dir += "/";
            return dir + "hand.png";
        }

        /// <summary>
        /// 在角色中心 (cx, cy) 处绘制其固定武器。roleScale 与角色帧同基准，
        /// pixelsPerMeter 用于把 weapons.json 的米制握距换算到当前画布。
        /// </summary>
        public void Draw(ViewPlayer player, float cx, float cy, float roleScale,
                         float pixelsPerMeter, bool flipH)
        {
            if (player == null) return;
            WeaponDef wd = player.WeaponInfo;
            if (wd == null) return;

            string atlas = WeaponCatalog.AtlasPath;
            if (string.IsNullOrEmpty(atlas)) return;
            Image img = GetImage(atlas);
            if (img == null) return;

            // 与选人立绘一致：近战武器统一放大到约 0.9 的有效占格，
            // 否则长剑/匕首在战斗格（16px）里只有几像素，相对角色显得过小。
            float scaleMul = wd.Kind == 0 ? 1f : Math.Clamp(0.90f / wd.HoldScale, 1f, 2f);
            float scale = roleScale * wd.HoldScale * scaleMul;

            bool hasAim = player.AimYaw >= 0 && player.AimYaw <= Protocol.AimYawMax;
            // 无瞄准数据时：弓保持竖举（270°）；近战按朝向横持，
            // 避免原先竖举在肩后时小尺寸剑尖压在头顶、看起来像插在角色身上。
            float aim = hasAim ? Protocol.AimYawDegrees(player.AimYaw)
                               : (wd.Kind == 0 ? 270f : (flipH ? 180f : 0f));
            float reach = 1f;
            bool useArrow = player.ArrowGoneTicks == 0;
            bool attacking = player.AttackTimer > 0;

            if (attacking)
            {
                // 远程或已有瞄准数据时沿瞄准方向；否则近战沿用攻击锁定的 4 向。
                float baseAim = (wd.Kind == 0 || hasAim) ? aim : DirToAngleDeg(player.AttackDir);
                float p = 1f - (float)player.AttackTimer / GameConfig.AttackDuration;
                CombatProfile combat = player.AttackSkill == 1 ? player.Secondary : player.Primary;

                if (combat.Mode == CombatMode.Execute)
                {
                    // 刺客处决：不挥扫，沿朝向直刺——中段快速送出、随后收回。
                    aim = baseAim;
                    reach = 1f + 0.55f * (float)Math.Sin(p * Pi);
                }
                else if (combat.Mode == CombatMode.Bash)
                {
                    // 战士盾撞：水平前推，冲势比普攻更远。
                    aim = baseAim;
                    reach = 1f + 0.70f * (float)Math.Sin(p * Pi);
                }
                else if (combat.Mode == CombatMode.Heal || combat.Mode == CombatMode.Aoe)
                {
                    // 法师治疗 / 周身范围伤害：法杖小幅前举再落回，不做挥砍。
                    aim = baseAim;
                    reach = 1f + 0.25f * (float)Math.Sin(p * Pi);
                }
                else if (combat.Mode == CombatMode.Ranged && wd.Kind != 0)
                {
                    // 法杖魔弹：法杖前刺施法，不走弓的拉弦姿态。
                    aim = baseAim;
                    reach = 1f + 0.40f * (float)Math.Sin(p * Pi);
                }
                else if (wd.Kind == 1)
                {
                    // 近战：沿基角 ±75° 挥扫，ease-out（起手快、收势慢），并带握点前刺脉冲。
                    float e = 1f - (1f - p) * (1f - p);
                    aim = baseAim - MeleeSwingHalfDeg + 2f * MeleeSwingHalfDeg * e;
                    reach = 1f + 0.30f * (float)Math.Sin(p * Pi);
                }
                else
                {
                    // 远程(弓)：前 SHOOT_DRAW_TICKS 撒放(0→1)，其余回位(1→0)。
                    int elapsed = GameConfig.AttackDuration - player.AttackTimer;
                    float drawAmt;
                    if (elapsed <= GameConfig.ShootDrawTicks)
                    {
                        drawAmt = (float)elapsed / GameConfig.ShootDrawTicks;
                    }
                    else
                    {
                        int rec = GameConfig.AttackDuration - GameConfig.ShootDrawTicks;
                        drawAmt = rec > 0 ? (float)player.AttackTimer / rec : 0f;
                    }
                    if (drawAmt < 0f) drawAmt = 0f;
                    else if (drawAmt > 1f) drawAmt = 1f;
                    reach = 1.15f - 0.47f * drawAmt;   // 后撤：1.15 → 0.68 → 1.15
                    aim = baseAim;                     // 弓始终指向瞄准方向，不挥扫
                }
            }

            float rad = aim * Pi / 180f;
            float cos = (float)Math.Cos(rad);
            float sin = (float)Math.Sin(rad);
            float rr = wd.HoldDx * pixelsPerMeter * reach;
            float ry = wd.HoldDy * pixelsPerMeter;

            float px;
            float py;
            if (!attacking)
            {
                // 待机：沿朝向/瞄准方向正前方持握（弓始终可见）。
                px = cx + cos * rr * 1.15f * HoldDistScale;
                py = cy + sin * rr * 1.15f * HoldDistScale;
            }
            else
            {
                // 攻击：近战带手高侧移；远程只沿瞄准方向前后移动。
                float perp = wd.Kind == 0 ? 0f : ry;
                px = cx + cos * rr * HoldDistScale - sin * perp;
                py = cy + sin * rr * HoldDistScale + cos * perp;
            }

            float angle = (aim - wd.HoldAngle) * Pi / 180f;

            DrawAt(wd, _handPath, img, px, py, angle, scale, roleScale, useArrow);
        }

        /// <summary>
        /// 选人界面：不依赖 Player 的固定待机姿态。aimDeg 为朝向角（0=右、180=左），
        /// reachScale 在列表小图里收拢握距，scaleMul 用来放大偏小的近战武器。
        /// </summary>
        public void DrawPreview(CharacterDef def, WeaponDef wd, float cx, float cy,
                                float roleScale, float pixelsPerMeter, float aimDeg,
                                float reachScale, float scaleMul, bool drawHand)
        {
            if (wd == null) return;
            string atlas = WeaponCatalog.AtlasPath;
            if (string.IsNullOrEmpty(atlas)) return;
            Image img = GetImage(atlas);
            if (img == null) return;

            float scale = roleScale * wd.HoldScale * scaleMul;
            float rad = aimDeg * Pi / 180f;
            float rr = wd.HoldDx * pixelsPerMeter * reachScale;
            // 与战斗中的待机持握同一公式：沿朝向前方推离角色。
            float px = cx + (float)Math.Cos(rad) * rr * 1.15f * HoldDistScale;
            float py = cy + (float)Math.Sin(rad) * rr * 1.15f * HoldDistScale;
            float angle = (aimDeg - wd.HoldAngle) * Pi / 180f;

            DrawAt(wd, drawHand ? HandPathOf(def) : null, img,
                   px, py, angle, scale, roleScale, true);
        }

        /// <summary>画武器格与握持的手；handPath 为 null 时只画武器。</summary>
        private void DrawAt(WeaponDef wd, string handPath, Image atlas,
                            float px, float py, float angle, float scale,
                            float roleScale, bool useArrow)
        {
            // 取武器格子：近战用 weapons.png；远程(弓)优先用 tilesheet 的有箭/无箭两帧。
            float srcX = wd.Col * WeaponCatalog.CellPx;
            float srcY = wd.Row * WeaponCatalog.CellPx;
            float srcW = WeaponCatalog.CellPx;
            float srcH = WeaponCatalog.CellPx;
            Image wimg = atlas;
            if (wd.Kind == 0)
            {
                Image tsimg = GetImage("tilesheet.png");
                if (tsimg != null)
                {
                    wimg = tsimg;
                    srcX = useArrow ? BowWithArrowX : BowNoArrowX;
                    srcY = BowCellY;
                    srcW = BowCellPx;
                    srcH = BowCellPx;
                }
            }

            float originX = wd.GripX >= 0f ? wd.GripX : srcW * 0.5f;
            float originY = wd.GripY >= 0f ? wd.GripY : srcH * 0.5f;
            Sloth.R2d.R2dRenderer.ImageDrawExScalar(wimg, srcX, srcY, srcW, srcH,
                px, py, angle, scale, scale, originX, originY);

            if (handPath == null) return;

            // 手：角色目录下的 hand.png 画在握点上，盖住武器。
            Image hand = GetImage(handPath);
            if (hand == null) return;
            float hw = Sloth.R2d.R2dRenderer.GetImageSizeW(hand);
            float hh = Sloth.R2d.R2dRenderer.GetImageSizeH(hand);
            if (hw <= 0f || hh <= 0f) return;

            float handX = px;
            float handY = py;
            if (wd.HandDx != 0f || wd.HandDy != 0f)
            {
                float hc = (float)Math.Cos(angle);
                float hs = (float)Math.Sin(angle);
                float lx = wd.HandDx * scale;
                float ly = wd.HandDy * scale;
                handX = px + lx * hc - ly * hs;
                handY = py + lx * hs + ly * hc;
            }
            DrawHand(hand, hw, hh, handX, handY, roleScale);

            // 拉弦手：弓搭箭时在弦的 V 形顶点再画一只手（素材实测格内 (32,50)）。
            if (wd.Kind == 0 && useArrow)
            {
                float ndx = (32f - originX) * scale;
                float ndy = (50f - originY) * scale;
                float hc = (float)Math.Cos(angle);
                float hs = (float)Math.Sin(angle);
                float sx = px + ndx * hc - ndy * hs;
                float sy = py + ndx * hs + ndy * hc;
                DrawHand(hand, hw, hh, sx, sy, roleScale);
            }
        }

        private static void DrawHand(Image hand, float hw, float hh,
                                     float x, float y, float scale)
        {
            Sloth.R2d.R2dRenderer.ImageDrawExScalar(hand, 0f, 0f, hw, hh,
                x, y, 0f, scale, scale, hw * 0.5f, hh * 0.5f);
        }

        /// <summary>dir（0=下 1=左 2=右 3=上）→ 世界角（度，0=右、顺时针为正）。</summary>
        private static float DirToAngleDeg(int dir)
        {
            switch (dir)
            {
                case 0: return 90f;    // 下
                case 1: return 180f;   // 左
                case 2: return 0f;     // 右
                case 3: return 270f;   // 上
                default: return 0f;
            }
        }

        private Image GetImage(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            Image img;
            if (_images.TryGetValue(path, out img)) return img;
            try { img = Sloth.R2d.Image.Create(_app.R2d, path); }
            catch (InvalidOperationException) { img = null; }
            _images[path] = img;
            return img;
        }

        /// <summary>释放本渲染器创建的 Image 句柄（谁创建谁销毁）。</summary>
        public void Destroy()
        {
            foreach (Image img in _images.Values)
            {
                if (img == null) continue;
                GC.SuppressFinalize(img);
                Sloth.R2d.Image.Destroy(img);
            }
            _images.Clear();
        }
    }
}
