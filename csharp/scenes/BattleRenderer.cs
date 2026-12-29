using ProjectProxy2D.Render;
using ProjectProxy2D.Render.Passes;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// GameScene 的战场绘制编排器：按模板 passes/ 的固定顺序逐个调用渲染 pass，
    /// 各 pass 只读 RenderView、共享同一个 BattleRenderContext（纯渲染状态），
    /// 不接触 BattleWorld/Player/Enemy/Bullet，不修改任何逻辑状态。
    /// </summary>
    internal sealed class BattleRenderer
    {
        private readonly BattleRenderContext _ctx;

        /// <summary>模板 ctx->show_debug_hud：默认关闭，F1 切换；关闭时只保留右上角剩余敌人纸片。</summary>
        public bool ShowDebugHud
        {
            get => _ctx.ShowDebugHud;
            set => _ctx.ShowDebugHud = value;
        }

        public BattleRenderer(GameApp app)
        {
            _ctx = new BattleRenderContext(app);
        }

        /// <summary>每次进关卡重置纯渲染状态；不动逻辑世界。</summary>
        public void Reset()
        {
            _ctx.Reset();
        }

        /// <summary>动画瓦片计时；暂停时也继续走，与旧实现一致。</summary>
        public void AdvanceTime(float dt)
        {
            _ctx.ElapsedSeconds += dt;
        }

        /// <summary>模板 player_render_pass 的动画推进，交给 PlayerPass。</summary>
        public void UpdateAnimation(float dt, RenderView view, int localMask)
        {
            PlayerPass.UpdateAnimation(_ctx, dt, view, localMask);
        }

        /// <summary>模板 camera_follow_pass，交给 CameraFollowPass。</summary>
        public void UpdateCamera(RenderView view)
        {
            CameraFollowPass.Update(_ctx, view);
        }

        /// <summary>按固定顺序执行各渲染 pass（Foreground 必须在实体之前）。</summary>
        public void Render(RenderView view)
        {
            if (view == null) return;
            MapPass.Draw(_ctx, view);
            if (view.Map != null)
            {
                PlayerPass.Draw(_ctx, view);
                EnemyPass.Draw(_ctx, view);
                BulletPass.Draw(_ctx, view);
                BurstPass.Draw(_ctx, view);
                if (_ctx.App.Settings.ShowCollision) CollisionDebugPass.Draw(_ctx, view);
            }
            EnemyCounterHudPass.Draw(_ctx, view);
            if (!_ctx.ShowDebugHud) return;
            FpsPass.Draw(_ctx, view);
            PlayerStatusHudPass.Draw(_ctx, view);
            FrameDisplayPass.Draw(_ctx, view);
        }

        /// <summary>释放纯渲染缓存（动画/武器贴图句柄随 visual 一起释放）。</summary>
        public void Destroy()
        {
            _ctx.DisposeVisuals();
        }
    }
}
