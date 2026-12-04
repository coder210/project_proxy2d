using System;
using System.Collections.Generic;

namespace JoyGame.Components
{
    /// <summary>
    /// 模板 passes/sprite_anim.h 的 C# 移植：精灵序列帧状态机。
    /// 纯渲染表现，不参与帧同步、不进快照。
    ///
    /// 为什么模板自己实现而不用 joy 的动画 API：joy 的 animator 只提供"原坐标原尺寸直接画"，
    /// 不暴露当前 clip 的源矩形；玩家贴图要按格缩放、原点居中、水平镜像，所以保留一份
    /// 最小状态机（状态 / clip / 默认态 / 过渡），行为与模板一致：
    ///   - 过渡可按参数比较、trigger，或设 exit_time（非循环态播满即切）
    ///   - 非循环态播到末帧停住（死亡态由外部强制切入）
    /// </summary>
    internal struct SpriteClip
    {
        public string Path;      // 运行时相对路径（纹理由 PlayerAnimator 缓存）
        public float SrcX, SrcY, SrcW, SrcH;
        public float Duration;   // 本帧时长（秒）
    }

    internal sealed class SpriteState
    {
        public string Name = "";
        public bool Loop;
        public readonly List<SpriteClip> Clips = new List<SpriteClip>();
    }

    internal enum SpriteCond
    {
        Greater = 0,   // param > threshold
        Less,
        Equals,        // float 带 epsilon
        NotEquals,
        IfTrue,        // 布尔参数
        IfFalse,
        Trigger,       // trigger 由调用方按帧边沿给出
    }

    internal struct SpriteTransition
    {
        public int From;          // -1 = 任意态（Any State）
        public int To;
        public string Param;
        public SpriteCond Cond;
        public float Threshold;
        public float ExitTime;    // >=0：当前态播满该时长即切（不看条件）；<0 表示未设置
    }

    internal sealed class SpriteAnimDef
    {
        public readonly List<SpriteState> States = new List<SpriteState>();
        public readonly List<SpriteTransition> Transitions = new List<SpriteTransition>();
        public int DefaultState = -1;

        public int AddState(string name, bool loop)
        {
            States.Add(new SpriteState { Name = name, Loop = loop });
            return States.Count - 1;
        }

        public void AddClip(int state, string path, float duration,
                            float srcX, float srcY, float srcW, float srcH)
        {
            if (state < 0 || state >= States.Count) return;
            States[state].Clips.Add(new SpriteClip
            {
                Path = path ?? "",
                SrcX = srcX,
                SrcY = srcY,
                SrcW = srcW,
                SrcH = srcH,
                Duration = duration > 0f ? duration : 0.1f,
            });
        }

        public int AddTransition(int from, int to)
        {
            Transitions.Add(new SpriteTransition { From = from, To = to, ExitTime = -1f });
            return Transitions.Count - 1;
        }

        public void AddCond(int index, string param, SpriteCond cond, float threshold)
        {
            if (index < 0 || index >= Transitions.Count) return;
            SpriteTransition t = Transitions[index];
            t.Param = param ?? "";
            t.Cond = cond;
            t.Threshold = threshold;
            Transitions[index] = t;
        }

        public void SetExitTime(int index, float seconds)
        {
            if (index < 0 || index >= Transitions.Count) return;
            SpriteTransition t = Transitions[index];
            t.ExitTime = seconds;
            Transitions[index] = t;
        }
    }

    /// <summary>过渡条件读取的参数集合（与模板 sprite_anim_params 一致）。</summary>
    internal struct SpriteAnimParams
    {
        public float Speed;
        public int Dir;
        public bool Attack;
        public bool Knocked;
    }

    /// <summary>每实体运行时状态。</summary>
    internal sealed class SpriteAnim
    {
        public int State = -1;
        public int Frame;
        public float FrameElapsed;
        public float StateElapsed;
        public bool FlipH;
    }

    internal static class SpriteAnimMachine
    {
        private const float Eps = 1e-5f;

        private static float ParamValue(in SpriteAnimParams p, string name)
        {
            if (name == "speed") return p.Speed;
            if (name == "dir") return p.Dir;
            if (name == "attack") return p.Attack ? 1f : 0f;
            if (name == "knocked") return p.Knocked ? 1f : 0f;
            return 0f;
        }

        private static bool CondOk(in SpriteTransition t, in SpriteAnimParams p)
        {
            float v = ParamValue(p, t.Param);
            switch (t.Cond)
            {
                case SpriteCond.Greater: return v > t.Threshold;
                case SpriteCond.Less: return v < t.Threshold;
                case SpriteCond.Equals: return Math.Abs(v - t.Threshold) <= Eps;
                case SpriteCond.NotEquals: return Math.Abs(v - t.Threshold) > Eps;
                case SpriteCond.IfTrue: return v != 0f;
                case SpriteCond.IfFalse: return v == 0f;
                case SpriteCond.Trigger: return v != 0f;
                default: return false;
            }
        }

        public static void Enter(SpriteAnim a, SpriteAnimDef def, int state)
        {
            if (state < 0 || state >= def.States.Count) return;
            if (a.State == state) return;
            a.State = state;
            a.Frame = 0;
            a.FrameElapsed = 0f;
            a.StateElapsed = 0f;
        }

        public static void Update(SpriteAnim a, SpriteAnimDef def, in SpriteAnimParams p, float dt)
        {
            if (def.States.Count == 0) return;
            if (a.State < 0 || a.State >= def.States.Count)
                Enter(a, def, def.DefaultState >= 0 ? def.DefaultState : 0);
            if (a.State < 0 || a.State >= def.States.Count) return;

            a.StateElapsed += dt;

            // 1) 任意态过渡（优先级高）
            for (int i = 0; i < def.Transitions.Count; i++)
            {
                SpriteTransition t = def.Transitions[i];
                if (t.From != -1 || t.To == a.State) continue;
                if (t.To < 0 || t.To >= def.States.Count) continue;
                if (CondOk(t, p)) { Enter(a, def, t.To); return; }
            }

            // 2) 当前态出发的过渡：设了 exit_time 的按时间切，其余按条件切
            for (int i = 0; i < def.Transitions.Count; i++)
            {
                SpriteTransition t = def.Transitions[i];
                if (t.From != a.State) continue;
                if (t.To < 0 || t.To >= def.States.Count) continue;
                bool byTime = t.ExitTime >= 0f && a.StateElapsed >= t.ExitTime;
                if (byTime || (t.ExitTime < 0f && CondOk(t, p))) { Enter(a, def, t.To); return; }
            }

            // 3) 推进帧
            SpriteState st = def.States[a.State];
            if (st.Clips.Count == 0) return;
            if (a.Frame < 0 || a.Frame >= st.Clips.Count) a.Frame = 0;

            a.FrameElapsed += dt;
            for (;;)
            {
                float dur = st.Clips[a.Frame].Duration;
                if (a.FrameElapsed < dur) break;
                a.FrameElapsed -= dur;
                if (a.Frame + 1 < st.Clips.Count)
                {
                    a.Frame++;
                }
                else if (st.Loop)
                {
                    a.Frame = 0;
                }
                else
                {
                    a.FrameElapsed = 0f;   // 非循环态停在末帧
                    break;
                }
            }
        }

        public static bool TryCurrentClip(SpriteAnim a, SpriteAnimDef def, out SpriteClip clip)
        {
            clip = default;
            if (a.State < 0 || a.State >= def.States.Count) return false;
            SpriteState st = def.States[a.State];
            if (st.Clips.Count == 0) return false;
            int idx = (a.Frame < 0 || a.Frame >= st.Clips.Count) ? 0 : a.Frame;
            clip = st.Clips[idx];
            return true;
        }
    }
}
