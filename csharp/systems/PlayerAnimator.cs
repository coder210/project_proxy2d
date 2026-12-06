using System;
using System.Collections.Generic;
using Joy.Api;
using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>
    /// 模板 passes/draw_player_pass.h（动画部分）+ passes/sprite_anim.h 的 C# 移植。
    ///
    /// - 动画定义/播放走本地帧状态机（SpriteAnimDef + SpriteAnim），状态顺序与模板
    ///   CharacterAnimId 对齐：idle / walk / attack / hit / death / knocked。
    /// - 素材是横向等帧精灵表：帧宽 = 图高，帧数 = 图宽 / 图高（自动探测），
    ///   帧率统一 12 FPS（素材不带帧率）。
    /// - 纯渲染层：只写自己的 SpriteAnim，不回写逻辑坐标/血量，不进快照。
    /// </summary>
    internal sealed class PlayerAnimator
    {
        public const float SpriteFps = 12.0f;
        private const int MaxClips = 16;   // 精灵表横向帧数上限（模板 SPRITE_ANIM_MAX_CLIPS）

        private readonly GameHost _app;
        private readonly CharacterDef _def;
        private readonly SpriteAnimDef _animDef = new SpriteAnimDef();
        private readonly SpriteAnim _anim = new SpriteAnim();
        private readonly Dictionary<string, Image> _images = new Dictionary<string, Image>();

        private int _sIdle, _sWalk, _sAttack, _sDeath;

        /// <summary>素材是否可用（idle 至少有一帧）。false 时调用方应退回占位画法。</summary>
        public bool Available { get; private set; }

        /// <summary>当前帧是否水平翻转（武器绘制与世界表现共用）。</summary>
        public bool FlipH => _anim.FlipH;

        /// <summary>角色帧缩放 = 目标格宽 / 当前帧高；武器按同一基准缩放。</summary>
        public float RoleScale(float cell)
        {
            SpriteClip clip;
            if (SpriteAnimMachine.TryCurrentClip(_anim, _animDef, out clip) && clip.SrcH > 0f)
                return cell / clip.SrcH;
            return cell / 64f;
        }

        public PlayerAnimator(GameHost app, CharacterDef def)
        {
            _app = app;
            _def = def;
            Build();
        }

        /// <summary>模板 sprite_anim_def()：建状态机，只有 idle/walk 有出向过渡。</summary>
        private void Build()
        {
            // 状态下标必须与 CharacterAnimId 对齐（死亡态由调用方按字符名直接切入）
            _sIdle = _animDef.AddState("idle", true);
            _sWalk = _animDef.AddState("walk", true);
            _sAttack = _animDef.AddState("attack", false);
            int sHit = _animDef.AddState("hit", false);
            _sDeath = _animDef.AddState("death", false);
            int sKnocked = _animDef.AddState("knocked", false);
            _ = sHit;

            // hit / knocked 与模板一样是"已定义但暂无触发源"的休眠状态：本场景还没有
            // 受击/击退结算点去置 trigger，日后接上结算即可播放，状态机本身不用改。
            AddClips(_sIdle, _def.AnimPath("idle"));
            AddClips(_sWalk, _def.AnimPath("walk"));
            AddClips(_sAttack, _def.AnimPath("attack"));
            AddClips(sHit, _def.AnimPath("hit"));
            AddClips(_sDeath, _def.AnimPath("death"));
            AddClips(sKnocked, _def.AnimPath("knocked"));

            Available = _animDef.States[_sIdle].Clips.Count > 0;
            _animDef.DefaultState = _sIdle;

            // 静止 ↔ 步行（按 speed 参数）
            int t = _animDef.AddTransition(_sIdle, _sWalk);
            _animDef.AddCond(t, "speed", SpriteCond.Greater, 0f);
            t = _animDef.AddTransition(_sWalk, _sIdle);
            _animDef.AddCond(t, "speed", SpriteCond.Equals, 0f);
            // 任意态 → 攻击（trigger）；攻击播完 → 回到 idle
            t = _animDef.AddTransition(-1, _sAttack);
            _animDef.AddCond(t, "attack", SpriteCond.Trigger, 0f);
            t = _animDef.AddTransition(_sAttack, _sIdle);
            _animDef.SetExitTime(t, GameConfig.AttackDuration / 20.0f);   // 20Hz 逻辑 tick
            // 任意态 → 击退（trigger）；击退播完 → 回到 idle
            t = _animDef.AddTransition(-1, sKnocked);
            _animDef.AddCond(t, "knocked", SpriteCond.Trigger, 0f);
            t = _animDef.AddTransition(sKnocked, _sIdle);
            _animDef.SetExitTime(t, GameConfig.KnockbackTicks / 20.0f);
        }

        /// <summary>
        /// 把一整条横向精灵表展开成若干 clip（每帧一个源矩形）。素材缺失时该状态无 clip，
        /// 由 CharacterDef.AnimPath 统一降级到 idle；连 idle 都没有则该状态画不出来。
        /// </summary>
        private void AddClips(int state, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            Image img = GetImage(path);
            if (img == null) return;

            float w = Bindings.JoyR2dGetImageSizeW(img);
            float h = Bindings.JoyR2dGetImageSizeH(img);
            if (h <= 0f) return;

            int frames = (int)(w / h);
            if (frames <= 0) return;
            if (frames > MaxClips) frames = MaxClips;

            for (int i = 0; i < frames; i++)
                _animDef.AddClip(state, path, 1.0f / SpriteFps, (float)i * h, 0f, h, h);
        }

        private Image GetImage(string path)
        {
            Image img;
            if (_images.TryGetValue(path, out img)) return img;
            try { img = Bindings.ImageCreate(_app.R2d, path); }
            catch (InvalidOperationException) { img = null; }
            _images[path] = img;
            return img;
        }

        /// <summary>
        /// 推进动画。speed/dir/attack/knocked 与模板 player_render_pass 的传参一致：
        /// 只有"移动中"才进 walk；向上/下移动保持上一次的左右朝向，避免抖动。
        /// </summary>
        public void Update(float dt, bool moving, int dir, bool attackTrigger, bool knockedTrigger, bool dead)
        {
            if (dead && _anim.State != _sDeath) SpriteAnimMachine.Enter(_anim, _animDef, _sDeath);

            var p = new SpriteAnimParams
            {
                Speed = (!dead && moving) ? 1f : 0f,
                Dir = dir,
                Attack = !dead && attackTrigger,
                Knocked = !dead && knockedTrigger,
            };
            SpriteAnimMachine.Update(_anim, _animDef, p, dt);

            // 图集只有朝左的一套，向右走时需要水平翻转；上/下沿用上一次朝向
            if (dir == 2) _anim.FlipH = true;        // 右
            else if (dir == 1) _anim.FlipH = false;  // 左
        }

        /// <summary>
        /// 以 (cx, cy) 为中心画当前帧。帧高 = 一格（模板：1 米），与 joy 的
        /// "负 scale = 水平翻转" 约定一致；素材缺失时什么都不画（调用方保持原样）。
        /// </summary>
        public void Draw(float cx, float cy, float cell)
        {
            SpriteClip clip;
            if (!SpriteAnimMachine.TryCurrentClip(_anim, _animDef, out clip)) return;
            Image img = GetImage(clip.Path);
            if (img == null || clip.SrcH <= 0f) return;

            float scale = cell / clip.SrcH;
            float sx = _anim.FlipH ? -scale : scale;
            Bindings.JoyR2dImageDrawExScalar(img,
                clip.SrcX, clip.SrcY, clip.SrcW, clip.SrcH,
                cx, cy, 0f, sx, scale,
                clip.SrcW * 0.5f, clip.SrcH * 0.5f);
        }
    }
}
