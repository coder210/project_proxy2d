using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.World;

using ProjectProxy2D.Game.Components;
namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// 世界状态 ↔ Protocol.Entity 快照的双向映射（对应模板 snapshot_system）。
    /// 「同步整个场景要同步哪些数据」看本文件即可：只取 *Component 的 Sim 段 + 必要的配置身份字段。
    /// 打包由权威端 AfterStep 调用，还原由客户端 loading 调用，两端字段集严格对称。
    /// </summary>
    internal static class SnapshotMapper
    {
        public static List<Protocol.Entity> Capture(BattleWorld world, List<Protocol.Entity> reuse = null)
        {
            List<Protocol.Entity> list = reuse ??
                new List<Protocol.Entity>(world.Players.Count + world.Enemies.Count + world.Bullets.Count);
            list.Clear();

            for (int i = 0; i < world.Players.Count; i++)
            {
                PlayerComponent p = world.Players[i];
                list.Add(new Protocol.Entity
                {
                    Id = p.Id,
                    Type = Protocol.S2CTypePlayer,
                    PositionX = p.X,
                    PositionY = p.Y,
                    Width = p.Width,
                    Height = p.Height,
                    Hp = p.Hp,
                    PlayerConv = p.Slot,
                    PlayerCharId = p.CharId,
                    Nickname = p.Nickname,
                    InvulnTicks = p.InvulnTicks,
                    KnockbackTicks = p.KnockbackTicks,
                    KnockbackVx = p.KnockbackVx,
                    KnockbackVy = p.KnockbackVy,
                });
            }

            for (int i = 0; i < world.Enemies.Count; i++)
            {
                EnemyComponent e = world.Enemies[i];
                list.Add(new Protocol.Entity
                {
                    Id = e.Id,
                    Type = Protocol.S2CTypeEnemy,
                    PositionX = e.X,
                    PositionY = e.Y,
                    Width = e.Width,
                    Height = e.Height,
                    Hp = e.Hp,
                    AiType = e.SpawnIdx,
                    InvulnTicks = e.InvulnTicks,
                    KnockbackTicks = e.KnockbackTicks,
                    KnockbackVx = e.KnockbackVx,
                    KnockbackVy = e.KnockbackVy,
                    AiTimer = e.AiTimer,
                    AiState = e.AiState,
                    AiTargetX = e.TargetX,
                    AiTargetY = e.TargetY,
                    AiAttackTimer = e.AttackTimer,
                    TargetGx = e.TargetGx,
                    TargetGy = e.TargetGy,
                    PathIndex = e.PathIndex,
                    PathDirty = e.PathDirty ? 1 : 0,
                    RepathCooldown = e.RepathCooldown,
                    Path = e.Path.ToArray(),
                });
            }

            for (int i = 0; i < world.Bullets.Count; i++)
            {
                BulletComponent b = world.Bullets[i];
                list.Add(new Protocol.Entity
                {
                    Id = b.Id,
                    Type = Protocol.S2CTypeNormal,
                    PositionX = b.X,
                    PositionY = b.Y,
                    Width = b.Width,
                    Height = b.Height,
                });
            }

            return list;
        }

        /// <summary>客户端 loading：按快照还原玩家公共段与身份/名牌。</summary>
        public static PlayerComponent RestorePlayer(Protocol.Entity e, CharacterDef def,
                                                    Fp spawnX, Fp spawnY)
        {
            var player = new PlayerComponent(e.Id, def, spawnX, spawnY)
            {
                Slot = e.PlayerConv,
                Nickname = e.Nickname,
            };
            ActorSystem.RestoreState(player, e.PositionX, e.PositionY, (int)e.Hp,
                                     e.InvulnTicks, e.KnockbackTicks, e.KnockbackVx, e.KnockbackVy);
            return player;
        }

        /// <summary>客户端 loading：按快照还原敌人公共段与 AI/寻路状态。</summary>
        public static EnemyComponent RestoreEnemy(Protocol.Entity e, LevelMap.SpawnDef[] enemyDefs)
        {
            int idx = (int)e.AiType;
            if (idx < 0 || idx >= enemyDefs.Length) idx = 0;
            var enemy = new EnemyComponent(e.Id, enemyDefs[idx], idx);
            ActorSystem.RestoreState(enemy, e.PositionX, e.PositionY, (int)e.Hp,
                                     e.InvulnTicks, e.KnockbackTicks, e.KnockbackVx, e.KnockbackVy);
            EnemySystem.RestoreState(enemy, e.AiState, e.AiTimer, e.AiTargetX, e.AiTargetY,
                                     e.AiAttackTimer, e.TargetGx, e.TargetGy,
                                     e.PathIndex, e.PathDirty != 0, e.RepathCooldown, e.Path);
            return enemy;
        }
    }
}
