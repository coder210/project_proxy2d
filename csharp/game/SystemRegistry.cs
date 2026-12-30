using System;
using System.Collections.Generic;

namespace ProjectProxy2D.Game
{
    /// <summary>
    /// 逻辑帧阶段（对应模板 context.h 的 Phase）：
    /// OnStart=开局一次性、PreUpdate=帧首、OnUpdate=固定步玩法推进、PostUpdate=帧尾维护与判定。
    /// </summary>
    internal enum Phase
    {
        OnStart,
        PreUpdate,
        OnUpdate,
        PostUpdate,
    }

    /// <summary>
    /// 一条系统注册项：名字 + 所属阶段 + 统一入口（对应模板 SystemEntry）。
    /// 所有系统统一签名为 void(BattleWorld)，与模板 void(entt::registry&, Context*, float)
    /// 一样可被注册表按阶段依次驱动；顺序即语义，集中写在 BattleWorld.RegisterSystems。
    /// </summary>
    internal readonly struct SystemEntry
    {
        public readonly string Name;
        public readonly Phase Phase;
        public readonly Action<BattleWorld> Fn;

        public SystemEntry(Phase phase, string name, Action<BattleWorld> fn)
        {
            Phase = phase;
            Name = name;
            Fn = fn;
        }
    }

    /// <summary>
    /// 每局一份的系统调度注册表（对应模板 world/system_registry.h + context.h 的 add_system/run_phase）。
    /// 只持有系统清单，不持有玩法状态；随 BattleWorld 构造时装配，此后不变。
    /// </summary>
    internal sealed class SystemRegistry
    {
        public readonly List<SystemEntry> Systems = new List<SystemEntry>();

        public void Add(Phase phase, string name, Action<BattleWorld> fn)
        {
            Systems.Add(new SystemEntry(phase, name, fn));
        }

        public void RunPhase(BattleWorld world, Phase phase)
        {
            for (int i = 0; i < Systems.Count; i++)
            {
                SystemEntry sys = Systems[i];
                if (sys.Phase == phase) sys.Fn(world);
            }
        }
    }
}
