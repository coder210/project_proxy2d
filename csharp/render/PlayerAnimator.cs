using System;
using ProjectProxy2D.Config;
using ProjectProxy2D.Scenes;
using Image = Sloth.R2d.Image;
using R2d = Sloth.R2d.R2dRenderer;
using Animator = Sloth.Scene.Animator;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Render
{
    /// <summary>
    /// 模板 passes/draw_player_pass.h 的动画部分：状态机与帧推进现在直接用 joy 的
    /// Animator（jscene.c），本类只做三件事：
    /// - 读 characters.json 的 anims，把横向等帧精灵表切成 clip 注册给 Animator
    ///   （帧宽 = 图高，帧数 = 图宽 / 图高，统一 12 FPS）；
    /// - 每帧写入 speed / attack / knocked / dead 参数并调用 JanimatorUpdate；
    /// - 按"帧高 = 1 格、绕帧中心、沿朝向翻转"绘制，并给武器渲染提供对齐基准。
    ///
    /// 纯渲染层：不回写逻辑坐标/血量，不进快照。
    /// </summary>
    internal sealed class PlayerAnimator
    {
        public const float SpriteFps = 12.0f;
        private const int MaxClips = 16;   // 精灵表横向帧数上限（模板 SPRITE_ANIM_MAX_CLIPS）

        // joy_anim_cond_mode_t（include/joy/jtypes.h）：与 JanimatorTransitionAddCond 的 mode 对应
        private const int CondGreater = 0;
        private const int CondEquals = 2;
        private const int CondIfTrue = 4;
        private const int CondTrigger = 6;

        private readonly GameApp _app;
        private readonly CharacterDef _def;
        private readonly Animator _anim;
        private float _frameH = 64f;
        private bool _flipH;

        /// <summary>素材是否可用（idle 至少有一帧）。false 时调用方应退回占位画法。</summary>
        public bool Available { get; private set; }

        /// <summary>当前帧是否水平翻转（武器绘制与世界表现共用）。</summary>
        public bool FlipH => _flipH;

        /// <summary>角色帧缩放 = 目标格宽 / 当前帧高；武器按同一基准缩放。</summary>
        public float RoleScale(float cell) => _frameH > 0f ? cell / _frameH : cell / 64f;

        public PlayerAnimator(GameApp app, CharacterDef def)
        {
            _app = app;
            _def = def;
            _anim = Sloth.Scene.Animator.Create(app.R2d);
            Build();
        }

        /// <summary>建 joy 动画器：六个状态 + 静止/步行、攻击、击退、死亡过渡。</summary>
        private void Build()
        {
            foreach (string name in new[] { "idle", "walk", "attack", "hit", "death", "knocked" })
                Sloth.Scene.Animator.AddState(_anim, name);

            int idleFrames = AddClips("idle", "idle");
            AddClips("walk", "walk");
            AddClips("attack", "attack");
            AddClips("hit", "hit");
            AddClips("death", "death");
            AddClips("knocked", "knocked");

            Available = idleFrames > 0;
            Sloth.Scene.Animator.SetDefaultState(_anim, "idle");

            // hit 状态已定义但当前没有触发源；knocked 由 Update 的 knockedTrigger 触发。

            // 任意态 → 死亡（bool dead）：放第一条，优先于攻击/击退；死亡态无出向过渡。
            int t = Sloth.Scene.Animator.AddAnyTransition(_anim, "death");
            Sloth.Scene.Animator.TransitionAddCond(_anim, t, "dead", CondIfTrue, 0f);

            // 任意态 → 攻击（trigger），但死亡时不触发；攻击播完 → idle
            t = Sloth.Scene.Animator.AddAnyTransition(_anim, "attack");
            Sloth.Scene.Animator.TransitionAddCond(_anim, t, "attack", CondTrigger, 0f);
            Sloth.Scene.Animator.TransitionAddCond(_anim, t, "alive", CondIfTrue, 0f);
            t = Sloth.Scene.Animator.AddTransition(_anim, "attack", "idle");
            Sloth.Scene.Animator.TransitionSetExitTime(_anim, t, GameConfig.AttackDuration * GameConfig.FixedTimestep);

            // 任意态 → 击退（trigger，死亡时不触发）；播完 → idle
            t = Sloth.Scene.Animator.AddAnyTransition(_anim, "knocked");
            Sloth.Scene.Animator.TransitionAddCond(_anim, t, "knocked", CondTrigger, 0f);
            Sloth.Scene.Animator.TransitionAddCond(_anim, t, "alive", CondIfTrue, 0f);
            t = Sloth.Scene.Animator.AddTransition(_anim, "knocked", "idle");
            Sloth.Scene.Animator.TransitionSetExitTime(_anim, t, GameConfig.KnockbackTicks * GameConfig.FixedTimestep);

            // 静止 ↔ 步行（按 speed 参数）
            t = Sloth.Scene.Animator.AddTransition(_anim, "idle", "walk");
            Sloth.Scene.Animator.TransitionAddCond(_anim, t, "speed", CondGreater, 0f);
            t = Sloth.Scene.Animator.AddTransition(_anim, "walk", "idle");
            Sloth.Scene.Animator.TransitionAddCond(_anim, t, "speed", CondEquals, 0f);
        }

        /// <summary>
        /// 把一整条横向精灵表展开成若干 clip 注册给 joy。素材缺失时该状态无 clip，
        /// 由 CharacterDef.AnimPath 统一降级到 idle；连 idle 都没有则该状态画不出来。
        /// 这里临时建一张 Image 只读尺寸，纹理本身由 Animator 按路径自行缓存。
        /// </summary>
        private int AddClips(string state, string animName)
        {
            string path = _def.AnimPath(animName);
            if (string.IsNullOrEmpty(path)) return 0;

            Image img = null;
            int frames = 0;
            try
            {
                img = Sloth.R2d.Image.Create(_app.R2d, path);
                float w = Sloth.R2d.R2dRenderer.GetImageSizeW(img);
                float h = Sloth.R2d.R2dRenderer.GetImageSizeH(img);
                if (h <= 0f) return 0;

                frames = (int)(w / h);
                if (frames <= 0) return 0;
                if (frames > MaxClips) frames = MaxClips;

                for (int i = 0; i < frames; i++)
                    Sloth.Scene.Animator.StateAddClip(_anim, state, path, 1.0f / SpriteFps,
                                                   (float)i * h, 0f, h, h);
                if (state == "idle") _frameH = h;
                return frames;
            }
            catch (InvalidOperationException)
            {
                return 0;
            }
            finally
            {
                if (img != null) Sloth.R2d.Image.Destroy(img);
            }
        }

        /// <summary>
        /// 推进动画。speed/dir/attack/knocked 与模板 player_render_pass 的传参一致：
        /// 只有"移动中"才进 walk；向上/下移动保持上一次的左右朝向，避免抖动。
        /// </summary>
        public void Update(float dt, bool moving, int dir, bool attackTrigger, bool knockedTrigger, bool dead)
        {
            bool alive = !dead;
            Sloth.Scene.Animator.SetFloat(_anim, "speed", alive && moving ? 1f : 0f);
            Sloth.Scene.Animator.SetBool(_anim, "alive", alive);
            Sloth.Scene.Animator.SetBool(_anim, "dead", dead);
            if (alive && attackTrigger) Sloth.Scene.Animator.SetTrigger(_anim, "attack");
            if (alive && knockedTrigger) Sloth.Scene.Animator.SetTrigger(_anim, "knocked");

            // 复活时 joy 没有 set_state，用 set_default_state 强制切回 idle（内部会 enter_state）
            if (alive && Sloth.Scene.Animator.CurrentState(_anim) == "death")
                Sloth.Scene.Animator.SetDefaultState(_anim, "idle");

            // 图集只有朝左的一套，向右走时需要水平翻转；上/下沿用上一次朝向
            if (dir == 2) _flipH = true;        // 右
            else if (dir == 1) _flipH = false;  // 左
            Sloth.Scene.Animator.SetFlipH(_anim, _flipH);

            Sloth.Scene.Animator.Update(_anim, dt);
        }

        /// <summary>
        /// 以 (cx, cy) 为中心画当前帧。帧高 = 一格（模板：1 米）；翻转交给 Animator
        /// 的 flip_h，DrawEx 只负责缩放与原点。素材缺失时什么都不画。
        /// </summary>
        public void Draw(float cx, float cy, float cell)
        {
            if (!Available) return;
            float scale = RoleScale(cell);
            Sloth.Scene.Animator.DrawEx(_anim, cx, cy, scale, scale,
                                     _frameH * 0.5f, _frameH * 0.5f);
        }
    }
}
