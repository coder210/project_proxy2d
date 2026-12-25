using System;
using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.Render;
using ProjectProxy2D.World;
using Font = Sloth.R2d.Font;
using Image = Sloth.R2d.Image;
using R2d = Sloth.R2d.R2dRenderer;
using TilemapRender = Sloth.Scene.TilemapRender;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// PlayScene 的战场绘制与相机（模板 draw_map_pass / draw_player_pass / draw_enemy_pass /
    /// draw_bullet_pass / frame_display_pass 的移植）：
    /// 瓦片地图、玩家/敌人/箭、HUD、调试文字，以及 30Hz 逻辑帧之间的位置插值。
    /// 只读 RenderView，不接触 MatchState/Player/Enemy/Bullet，不修改任何逻辑状态。
    /// </summary>
    internal sealed class BattleRenderer
    {
        // 玩家序列帧动画：纯渲染，不进逻辑/快照。每个玩家（本地 + 远端）各一份，按实体 Id 缓存。
        private sealed class PlayerVisual
        {
            public PlayerAnimator Anim;
            public HeldWeaponRenderer Weapon;
            public bool PrevAttack;
        }

        // 语义：1 格 = 1 米。玩家可见本体与碰撞盒都取 0.8 格，
        // 避免以后只改视觉或只改碰撞导致两者错位。
        private const float PlayerSizeCells = 0.8f;
        // 玩家贴图是 64x64，不透明本体只有 43x42（约占画布 0.67），四周是透明留白。
        // 目标：可见本体 = 一格宽度的 80%（0.8 * 16 = 12.8 px），
        // 所以绘制尺寸要按 "目标占比 / 本体占比" 反推，而不是直接用 0.8 格去画。
        // 这段只服务于"没有序列帧素材时"的占位画法。
        private const float PlayerBodyRatio = 43.0f / 64.0f;
        private const float PlayerVisibleCells = PlayerSizeCells;
        private const float PlayerDrawCells = PlayerVisibleCells / PlayerBodyRatio;   // ≈ 1.19 格
        private const float EnemyDrawCells = 1.0f;

        private readonly GameApp _app;
        private readonly HpBarRenderer _hpBars;
        private readonly Dictionary<int, PlayerVisual> _visuals =
            new Dictionary<int, PlayerVisual>();
        private readonly List<int> _staleIds = new List<int>();

        private int _faceDir = 1;
        private bool _prevAttack;
        private float _elapsedSeconds;   // 传给渲染器，用于动画瓦片取帧

        // joy tilemap 瓦片层渲染器（懒建）：模板 draw_map_pass 一次性画完整张地图，
        // Background/Foreground 都在角色之下，实体永远盖住草、栅栏等点缀。
        private TilemapRender _tileRender;
        private bool _tileRenderFailed;

        // 飞行中的箭贴图：tilesheet.png row9 col7（448,576,64x64），懒加载失败则退回线段画法。
        private Image _arrowImage;
        private bool _arrowImageTried;

        private float _camX;
        private float _camY;

        /// <summary>模板 ctx->show_debug_hud：默认关闭，F1 切换；关闭时只保留右上角剩余敌人纸片。</summary>
        public bool ShowDebugHud;

        private float Scale => _app.Height / 320.0f;

        public BattleRenderer(GameApp app)
        {
            _app = app;
            _hpBars = new HpBarRenderer(app);
        }

        /// <summary>每次进关卡重置纯渲染状态；不动逻辑世界。</summary>
        public void Reset()
        {
            DisposeVisuals();
            _tileRender = null;
            _tileRenderFailed = false;
            _arrowImage = null;
            _arrowImageTried = false;
            _faceDir = 1;
            _prevAttack = false;
            _elapsedSeconds = 0f;
            _camX = 0f;
            _camY = 0f;
        }

        /// <summary>动画瓦片计时；暂停时也继续走，与旧实现一致。</summary>
        public void AdvanceTime(float dt)
        {
            _elapsedSeconds += dt;
        }

        /// <summary>
        /// 模板 player_render_pass 里的动画推进：参数只取"是否在移动 / 朝向 / 攻击沿"，
        /// 用渲染帧 dt 推进（12 FPS 取帧），不写回任何逻辑状态。
        /// 攻击 trigger 取按键/触屏的按下沿（松开再按才算一次），避免按住时反复重置。
        /// </summary>
        public void UpdateAnimation(float dt, RenderView view, int localMask)
        {
            if (view == null) return;

            int moveMask = localMask & Protocol.InputDirMask;
            // 只按左右改变朝向；上下沿用上一次朝向，避免上下走时左右抖动（与模板一致）。
            if ((moveMask & Protocol.InputRight) != 0) _faceDir = 2;
            else if ((moveMask & Protocol.InputLeft) != 0) _faceDir = 1;

            bool localAttackHeld = (localMask & Protocol.InputAttack) != 0;
            bool localAttackTrigger = localAttackHeld && !_prevAttack;
            _prevAttack = localAttackHeld;

            for (int i = 0; i < view.Players.Count; i++)
            {
                ViewPlayer p = view.Players[i];
                PlayerVisual visual = EnsureVisual(p);
                if (visual?.Anim == null) continue;

                if (p == view.LocalPlayer)
                {
                    visual.Anim.Update(dt, moveMask != 0, _faceDir,
                                       localAttackTrigger, false, p.Dead);
                }
                else
                {
                    // 远端玩家：用命令帧写入的逻辑状态驱动动画。
                    bool attacking = p.AttackTimer > 0 && !p.Dead;
                    bool trigger = attacking && !visual.PrevAttack;
                    visual.PrevAttack = attacking;
                    visual.Anim.Update(dt, p.MoveBits != 0, p.FaceDir, trigger, false, p.Dead);
                }
            }
        }

        /// <summary>相机跟随"插值后"的玩家；客户端在 loading/join 完成前先把地图摆到中间。</summary>
        public void UpdateCamera(RenderView view)
        {
            if (view == null || view.Map == null) return;
            float cell = GameConfig.PixelsPerCell * Scale;
            float mapW = view.Map.Width * cell;
            float mapH = view.Map.Height * cell;

            ViewPlayer focus = view.LocalPlayer;
            if (focus == null && view.Players.Count > 0) focus = view.Players[0];
            if (focus == null)
            {
                _camX = mapW > _app.Width ? (mapW - _app.Width) * 0.5f : 0f;
                _camY = mapH > _app.Height ? (mapH - _app.Height) * 0.5f : 0f;
                return;
            }

            // 视图坐标已经是插值后的 float，相机不再碰定点数。
            float px = focus.CenterX * cell;
            float py = focus.CenterY * cell;

            _camX = mapW > _app.Width ? Clamp(px - _app.Width * 0.5f, 0f, mapW - _app.Width)
                                     : (mapW - _app.Width) * 0.5f;
            _camY = mapH > _app.Height ? Clamp(py - _app.Height * 0.5f, 0f, mapH - _app.Height)
                                      : (mapH - _app.Height) * 0.5f;
        }

        public void Render(RenderView view)
        {
            DrawMap(view);
            if (_app.Settings.ShowCollision) DrawCollision(view);
            DrawHud(view);
        }

        /// <summary>释放纯渲染缓存（动画/武器贴图句柄随 visual 一起释放）。</summary>
        public void Destroy()
        {
            DisposeVisuals();
        }

        /// <summary>释放每个玩家 visual 持有的武器贴图句柄，避免重开对局累积 Image 句柄。</summary>
        private void DisposeVisuals()
        {
            foreach (KeyValuePair<int, PlayerVisual> kv in _visuals)
            {
                kv.Value.Weapon?.Destroy();
            }
            _visuals.Clear();
        }

        private static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        private PlayerVisual EnsureVisual(ViewPlayer p)
        {
            // 键必须用 Slot：RemoveStaleVisuals 按视图里的 Slot 判断，
            // 而 Player.Id 是 entity id（单机里是 11），按 Id 存会每帧被误判为离场并重建。
            if (_visuals.TryGetValue(p.Slot, out PlayerVisual visual)) return visual;

            CharacterDef def = CharacterCatalog.Get(p.CharId);
            visual = new PlayerVisual
            {
                Anim = new PlayerAnimator(_app, def),
                Weapon = new HeldWeaponRenderer(_app, def),
            };
            _visuals[p.Slot] = visual;
            return visual;
        }

        /// <summary>清理已离场玩家的动画缓存，避免长时间房间内字典无限增长。</summary>
        private void RemoveStaleVisuals(RenderView view)
        {
            if (_visuals.Count == 0) return;
            _staleIds.Clear();
            foreach (KeyValuePair<int, PlayerVisual> kv in _visuals)
            {
                bool stillPresent = false;
                for (int i = 0; i < view.Players.Count; i++)
                {
                    if (view.Players[i].Slot == kv.Key) { stillPresent = true; break; }
                }
                if (!stillPresent) _staleIds.Add(kv.Key);
            }
            for (int i = 0; i < _staleIds.Count; i++)
            {
                if (_visuals.TryGetValue(_staleIds[i], out PlayerVisual stale))
                {
                    stale.Weapon?.Destroy();
                    _visuals.Remove(_staleIds[i]);
                }
            }
        }

        private void DrawMap(RenderView view)
        {
            float s = Scale;
            float cell = GameConfig.PixelsPerCell * s;
            // 模板 draw_map_pass：画瓦片前先整屏铺纯白作为地面底色，
            // Background 层的空瓦片透明处透出的就是这层白色（不是 UI 的米白纸色）。
            Painter.Fill(_app, 0f, 0f, _app.Width, _app.Height, 255, 255, 255, 255);

            LevelMap map = view.Map;
            if (map == null) return;

            // 有图集时由 joy 的 tilemap 渲染器画瓦片层（动画瓦片按 _elapsedSeconds 取帧）；
            // 缺图时退回“碰撞格涂墨 + 网格线”的占位画法，避免渲染器退化成洋红占位块。
            // 模板 draw_map_pass 是整张地图一次画完，因此 Foreground 也必须在实体之前。
            bool tiles = DrawTileLayer(map, "Background", cell);
            if (tiles)
            {
                DrawTileLayer(map, "Foreground", cell);
            }
            else
            {
                DrawGridPlaceholder(map, cell);
            }

            RemoveStaleVisuals(view);

            // 玩家实体（本地 + 远端）都按视图里插值后的位置绘制。
            for (int i = 0; i < view.Players.Count; i++)
            {
                ViewPlayer player = view.Players[i];
                PlayerVisual visual = EnsureVisual(player);
                if (visual?.Anim == null) continue;

                float playerPx = player.CenterX * cell - _camX;
                float playerPy = player.CenterY * cell - _camY;
                bool hasSprite = visual.Anim.Available;
                float roleScale = hasSprite ? visual.Anim.RoleScale(cell) : cell / 64f;

                // 模板绘制顺序：攻击必在身前；待机时近战垫在身后（肩后竖举），
                // 远程(弓)持于身前画在身前，保证不同角色的武器始终可见。
                bool attacking = player.AttackTimer > 0 && !player.Dead;
                bool weaponFront = attacking || player.WeaponKind == 0;
                if (hasSprite && visual.Weapon != null && !weaponFront)
                    visual.Weapon.Draw(player, playerPx, playerPy, roleScale, cell,
                                       visual.Anim.FlipH);

                if (hasSprite)
                {
                    // 模板 draw_player_pass：帧高 = 1 格，绕帧中心绘制，朝右时水平翻转
                    visual.Anim.Draw(playerPx, playerPy, cell);
                }
                else
                {
                    // 序列帧素材缺失时才退回旧的静态色块/整图绘制
                    Painter.Sprite(_app, _app.Content.PlayerImage, playerPx, playerPy,
                                   cell * PlayerDrawCells,
                                   UiPalette.PlayerR, UiPalette.PlayerG, UiPalette.PlayerB);
                }

                if (hasSprite && visual.Weapon != null && weaponFront)
                    visual.Weapon.Draw(player, playerPx, playerPy, roleScale, cell,
                                       visual.Anim.FlipH);

                // 玩家血条与敌人一致：水平悬浮在精灵正上方（约 1 格高处）。
                _hpBars.DrawPlayer(player, playerPx, playerPy, cell, cell);
            }

            // 敌人实体：模板 draw_enemy_pass 的占位表现（贴图缺失时退回墨色方块）。
            for (int i = 0; i < view.Enemies.Count; i++)
            {
                ViewEnemy enemy = view.Enemies[i];
                if (enemy.Dead) continue;

                // 敌人同样使用插值后的位置，消除 30Hz 逻辑步进的顿挫。
                float ex = enemy.CenterX * cell - _camX;
                float ey = enemy.CenterY * cell - _camY;
                Painter.Sprite(_app, _app.Content.EnemyImage, ex, ey,
                               cell * EnemyDrawCells, 40, 40, 45);

                // 模板 draw_enemy_pass：与玩家同款胶囊血条，水平悬浮在精灵正上方。
                _hpBars.DrawEnemy(enemy, ex, ey, cell, cell * EnemyDrawCells);
            }

            // 飞行中的箭：模板 draw_bullet_pass 的 tilesheet row9 col7 箭贴图，
            // 按速度方向旋转（贴图箭尖朝上，旋转角 = 速度角 + 90°）。
            Image arrow = GetArrowImage();
            for (int i = 0; i < view.Bullets.Count; i++)
            {
                ViewBullet bullet = view.Bullets[i];
                float x1 = bullet.CenterX * cell - _camX;
                float y1 = bullet.CenterY * cell - _camY;

                if (arrow != null || bullet.Kind == 1)
                {
                    if (bullet.Kind == 1)
                    {
                        // 魔法弹：亮紫方块 + 白色内芯（不套箭贴图）。
                        float side = cell * 0.45f;
                        Painter.Fill(_app, x1 - side * 0.5f, y1 - side * 0.5f, side, side, 196, 138, 255, 235);
                        float core = side * 0.45f;
                        Painter.Fill(_app, x1 - core * 0.5f, y1 - core * 0.5f, core, core, 255, 244, 255, 255);
                        continue;
                    }

                    float vx = bullet.Vx;
                    float vy = bullet.Vy;
                    float ang = (vx == 0f && vy == 0f)
                        ? 0f
                        : (float)Math.Atan2(vy, vx) + (float)(Math.PI * 0.5);
                    float scale = cell / 64f;   // 箭贴图 1 米 = 1 格
                    Sloth.R2d.R2dRenderer.ImageDrawExScalar(arrow, 448f, 576f, 64f, 64f,
                        x1, y1, ang, scale, scale, 32f, 32f);
                }
                else
                {
                    // 图集缺失时的替代画法：上一帧中心到当前帧中心的线段
                    float x0 = bullet.PrevCenterX * cell - _camX;
                    float y0 = bullet.PrevCenterY * cell - _camY;
                    Painter.Line(_app, x0, y0, x1, y1,
                                 UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB, 255);
                }
            }

            // 扩散波：以施法者为中心的方框，随进度向外扩散并淡出。
            // 治疗波绿色、周身范围伤害橙红，共用一套特效队列。
            for (int i = 0; i < view.Bursts.Count; i++)
            {
                ViewHealBurst burst = view.Bursts[i];
                float bx = burst.X * cell - _camX;
                float by = burst.Y * cell - _camY;
                float p = burst.Progress;   // 0 → 1
                float half = burst.Radius * cell * (0.25f + 0.75f * p);
                int alpha = (int)(220f * (1f - p));
                if (alpha <= 0) continue;
                if (burst.IsAoe)
                    Painter.Stroke(_app, bx - half, by - half, half * 2f, half * 2f,
                                   230, 110, 60, alpha);
                else
                    Painter.Stroke(_app, bx - half, by - half, half * 2f, half * 2f,
                                   90, 230, 140, alpha);
            }
        }

        /// <summary>
        /// 碰撞框叠加层：ShowCollision 开启时画出地图碰撞格、玩家/敌人/子弹的碰撞盒。
        /// 坐标与逻辑侧一致（Center 是碰撞盒中心，尺寸见 Player/Enemy/Bullet 的 Width/Height）。
        /// </summary>
        private void DrawCollision(RenderView view)
        {
            LevelMap map = view.Map;
            if (map == null) return;
            float s = Scale;
            float cell = GameConfig.PixelsPerCell * s;

            // 地图阻挡格：与 DrawGridPlaceholder 同口径只画可见范围
            int gx0 = Math.Max(0, (int)Math.Floor(_camX / cell));
            int gy0 = Math.Max(0, (int)Math.Floor(_camY / cell));
            int gx1 = Math.Min(map.Width - 1, (int)Math.Ceiling((_camX + _app.Width) / cell));
            int gy1 = Math.Min(map.Height - 1, (int)Math.Ceiling((_camY + _app.Height) / cell));
            for (int gy = gy0; gy <= gy1; gy++)
            {
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    if (!map.Collidable(gx, gy)) continue;
                    Painter.Stroke(_app, gx * cell - _camX, gy * cell - _camY, cell, cell,
                                   200, 60, 50, 200);
                }
            }

            // 玩家碰撞盒（0.8 格，中心 = CenterX/CenterY）
            float playerSide = PlayerSizeCells * cell;
            for (int i = 0; i < view.Players.Count; i++)
            {
                ViewPlayer p = view.Players[i];
                if (p.Dead) continue;
                float cx = p.CenterX * cell - _camX;
                float cy = p.CenterY * cell - _camY;
                Painter.Stroke(_app, cx - playerSide * 0.5f, cy - playerSide * 0.5f,
                               playerSide, playerSide, 40, 120, 220, 230);
            }

            // 敌人碰撞盒（0.65625 x 0.46875 格）
            float ew = 0.65625f * cell, eh = 0.46875f * cell;
            for (int i = 0; i < view.Enemies.Count; i++)
            {
                ViewEnemy e = view.Enemies[i];
                if (e.Dead) continue;
                float cx = e.CenterX * cell - _camX;
                float cy = e.CenterY * cell - _camY;
                Painter.Stroke(_app, cx - ew * 0.5f, cy - eh * 0.5f, ew, eh,
                               220, 90, 40, 230);
            }

            // 子弹碰撞盒（魔法弹正方形，箭为细长矩形）
            for (int i = 0; i < view.Bullets.Count; i++)
            {
                ViewBullet b = view.Bullets[i];
                float bw = (b.Kind == 1 ? GameConfig.BulletHitWid * 2f : GameConfig.BulletHitWid) * cell;
                float bh = (b.Kind == 1 ? GameConfig.BulletHitWid * 2f : GameConfig.BulletHitLen) * cell;
                float cx = b.CenterX * cell - _camX;
                float cy = b.CenterY * cell - _camY;
                Painter.Stroke(_app, cx - bw * 0.5f, cy - bh * 0.5f, bw, bh,
                               150, 60, 200, 230);
            }
        }

        /// <summary>懒加载飞行箭贴图（tilesheet.png）；失败返回 null，调用方退回线段画法。</summary>
        private Image GetArrowImage()
        {
            if (_arrowImageTried) return _arrowImage;
            _arrowImageTried = true;
            try { _arrowImage = Sloth.R2d.Image.Create(_app.R2d, "tilesheet.png"); }
            catch (InvalidOperationException) { _arrowImage = null; }
            return _arrowImage;
        }

        /// <summary>
        /// 借 joy 的 tilemap 渲染器画一层瓦片。返回 false 表示这一帧画不了瓦片
        /// （无图集 / 渲染器建不出来 / 该层不存在），调用方据此退回占位画法。
        /// </summary>
        private bool DrawTileLayer(LevelMap map, string layerName, float cell)
        {
            if (_tileRenderFailed || map == null || map.Tilemap == null || !map.TileArtAvailable)
                return false;

            if (_tileRender == null)
            {
                try
                {
                    _tileRender = Sloth.Scene.TilemapRender.Create(_app.R2d, AssetPaths.TileBase, null, null);
                }
                catch (InvalidOperationException)
                {
                    _tileRenderFailed = true;
                    return false;
                }
            }

            // 每格画布像素随窗口缩放变化，逐帧同步；相机是画布像素偏移。
            Sloth.Scene.TilemapRender.SetTilePx(_tileRender, cell);
            return Sloth.Scene.TilemapRender.Layer(_tileRender, map.Tilemap, layerName,
                                                _camX, _camY, (uint)(_elapsedSeconds * 1000f));
        }

        /// <summary>没有瓦片图时的占位画法：碰撞格涂墨 + 淡色网格线。</summary>
        private void DrawGridPlaceholder(LevelMap map, float cell)
        {
            int gx0 = Math.Max(0, (int)Math.Floor(_camX / cell));
            int gy0 = Math.Max(0, (int)Math.Floor(_camY / cell));
            int gx1 = Math.Min(map.Width - 1, (int)Math.Ceiling((_camX + _app.Width) / cell));
            int gy1 = Math.Min(map.Height - 1, (int)Math.Ceiling((_camY + _app.Height) / cell));

            for (int gy = gy0; gy <= gy1; gy++)
            {
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    if (map.At(gx, gy) != '#') continue;
                    float px = gx * cell - _camX;
                    float py = gy * cell - _camY;
                    Painter.Fill(_app, px, py, cell, cell,
                                 UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
                }
            }

            // 淡色网格线（16px/格，按逻辑分辨率缩放）
            float mapW = map.Width * cell;
            float mapH = map.Height * cell;
            for (int gx = 0; gx <= map.Width; gx++)
            {
                float px = gx * cell - _camX;
                if (px < 0f || px > _app.Width) continue;
                Painter.Line(_app, px, Math.Max(0f, -_camY), px,
                             Math.Min(_app.Height, mapH - _camY),
                             UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 150);
            }
            for (int gy = 0; gy <= map.Height; gy++)
            {
                float py = gy * cell - _camY;
                if (py < 0f || py > _app.Height) continue;
                Painter.Line(_app, Math.Max(0f, -_camX), py,
                             Math.Min(_app.Width, mapW - _camX), py,
                             UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 150);
            }
        }

        private void DrawHud(RenderView view)
        {
            if (view == null) return;
            float s = Scale;

            int total = view.EnemyTotal;
            int remaining = total - view.Kills;
            if (remaining < 0) remaining = 0;
            if (remaining > total) remaining = total;
            string counter = "剩余 " + remaining + " / " + total;
            Font font = _app.Content.FontSmall;
            if (font != null)
            {
                int tw = TextWidth(font, counter);
                const float padX = 8f;
                const float padY = 3f;
                float w = tw + padX * 2f * s;
                float h = (14f + padY * 2f) * s;
                // 暂停按钮：右上角 36x36、边距 8；敌人纸片放在它正下方，右对齐。
                float x = _app.Width - w - 8f * s;
                float y = (8f + 36f + 8f) * s;

                Painter.Fill(_app, x + 1.5f * s, y + 1.5f * s, w, h, 0, 0, 0, 25);
                Painter.Fill(_app, x, y, w, h, 250, 248, 242, 150);
                Painter.Stroke(_app, x, y, w, h, 70, 70, 80, 150);
                Painter.Fill(_app, x, y, 3f * s, h, 200, 60, 50, 200);

                // 剩余数量少时用朱砂色，提醒快清完了。
                int tr = remaining <= 10 ? 190 : 40;
                int tg = remaining <= 10 ? 50 : 40;
                int tb = remaining <= 10 ? 40 : 45;
                Painter.Text(_app, counter, x + padX * s, y + padY * s, tr, tg, tb);
            }

            // 技能冷却：普攻(Space/A) 与技能(J/X) 各自独立计时，就绪时显示 READY。
            ViewPlayer localPlayer = view.LocalPlayer;
            if (localPlayer != null)
            {
                string primary = localPlayer.PrimaryCooldown > 0
                    ? Fmt1(localPlayer.PrimaryCooldown * GameConfig.FixedTimestep) + "s" : "READY";
                string skill = localPlayer.SkillCooldown > 0
                    ? Fmt1(localPlayer.SkillCooldown * GameConfig.FixedTimestep) + "s" : "READY";
                DrawTextShadowed("普攻:" + primary + "  技能:" + skill, 8f * s, 52f * s);
            }

            if (!ShowDebugHud) return;

            // 模板 draw_fps_pass：顶行 FPS @ (8,4)；0.5s 均值刷新在 GameApp::Tick 里。
            DrawTextShadowed("FPS: " + (int)(_app.Fps + 0.5f), 8f * s, 4f * s);

            // 模板 player_status_hud_pass：@ (8,20)。POS 用视图里已经算好的实体中心（格）。
            string status;
            if (localPlayer == null)
            {
                status = "HP: --  POS:(--, --)  ST: --";
            }
            else
            {
                string pos = "POS:(" + Fmt1(localPlayer.CenterX) + ", " +
                             Fmt1(localPlayer.CenterY) + ")";
                if (localPlayer.Dead)
                {
                    // 模板：respawn_timer / 逻辑帧率 → 秒
                    status = "HP: 0/" + localPlayer.MaxHp + "  " + pos + "  ST:DEAD 重生" +
                             Fmt1(localPlayer.DeathTimer * GameConfig.FixedTimestep) + "s";
                }
                else
                {
                    string st = localPlayer.AttackTimer > 0 ? "ATTACK"
                              : (localPlayer.MoveBits != 0 ? "WALK" : "IDLE");
                    string dir = localPlayer.FaceDir == 0 ? "D"
                               : localPlayer.FaceDir == 1 ? "L"
                               : localPlayer.FaceDir == 2 ? "R" : "U";
                    status = "HP: " + localPlayer.Hp + "/" + localPlayer.MaxHp + "  " + pos +
                             "  ST:" + st + " " + dir;
                }
            }
            DrawTextShadowed(status, 8f * s, 20f * s);

            // 模板 frame_display_pass：@ (8,36)。Enemies 只数存活敌人（模板死亡实体立即销毁）。
            DrawTextShadowed("Frame: " + view.LogicTicks + "  LogicFPS: " + view.LogicFps +
                             "  Enemies: " + view.AliveEnemies + "  EID: " + view.NextEntityId,
                             8f * s, 36f * s);
        }

        /// <summary>调试 HUD 的定点小数格式，固定用 '.' 小数点（模板 printf 的 %.1f）。</summary>
        private static string Fmt1(float v)
        {
            return v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>模板 jtext_printf_scaled 的 1px 白色描边（暗/亮背景都可读）。</summary>
        private void DrawTextShadowed(string text, float x, float y)
        {
            Font font = _app.Content.FontSmall;
            if (font == null || string.IsNullOrEmpty(text)) return;
            Sloth.R2d.Text.Printx(_app.R2d, font, text, 255u, 255u, 255u, 170u, x + 1f, y + 1f);
            Sloth.R2d.Text.Printx(_app.R2d, font, text, 60u, 60u, 70u, 235u, x, y);
        }

        private int TextWidth(Font font, string text)
        {
            if (font == null || string.IsNullOrEmpty(text)) return 0;
            return Sloth.R2d.R2dRenderer.TextMeasureW(_app.R2d, font, text);
        }
    }
}
