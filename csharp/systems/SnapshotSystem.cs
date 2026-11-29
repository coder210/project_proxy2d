using System.Collections.Generic;
using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Net;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>
    /// 世界快照（照抄 systems/snapshot_system.h）：权威端每逻辑帧末把
    /// "所有带 Id + LogicPosition 的实体"打包进 net_session.world_snapshots，
    /// key 是 next_frame_id - 1（刚模拟完的那一帧），只保留最近 300 帧。
    /// S2C_TYPE_NORMAL 在本项目用于子弹（模板里是地图/其它实体）。
    /// </summary>
    internal static class SnapshotSystem
    {
        private const int MaxSnapshotFrames = 300;

        public static void Update(PlayState s)
        {
            var entities = new List<Protocol.Entity>(s.Players.Count + s.Enemies.Count + s.Bullets.Count);
            s.Session.NumEntities = 0;

            for (int i = 0; i < s.Players.Count; i++)
            {
                Player p = s.Players[i];
                entities.Add(new Protocol.Entity
                {
                    Id = p.Id,
                    Type = Protocol.S2CTypePlayer,
                    PositionX = p.Pos.X,
                    PositionY = p.Pos.Y,
                    Width = Fixed.FromInt(GameConfig.PlayerRadius * 2),
                    Height = Fixed.FromInt(GameConfig.PlayerRadius * 2),
                    Hp = p.Hp,
                    PlayerConv = p.Conv,
                    PlayerCharId = p.CharId,
                });
            }

            for (int i = 0; i < s.Enemies.Count; i++)
            {
                Enemy e = s.Enemies[i];
                entities.Add(new Protocol.Entity
                {
                    Id = e.Id,
                    Type = Protocol.S2CTypeEnemy,
                    PositionX = e.Pos.X,
                    PositionY = e.Pos.Y,
                    Width = Fixed.FromInt(GameConfig.EnemyRadius * 2),
                    Height = Fixed.FromInt(GameConfig.EnemyRadius * 2),
                    Hp = e.Hp,
                });
            }

            for (int i = 0; i < s.Bullets.Count; i++)
            {
                Bullet b = s.Bullets[i];
                entities.Add(new Protocol.Entity
                {
                    Id = b.Id,
                    Type = Protocol.S2CTypeNormal,
                    PositionX = b.Pos.X,
                    PositionY = b.Pos.Y,
                    Width = Fixed.FromInt(GameConfig.BulletRadius * 2),
                    Height = Fixed.FromInt(GameConfig.BulletRadius * 2),
                    PlayerConv = b.OwnerConv,
                });
            }

            s.Session.NumEntities = entities.Count;
            s.Runtime.NumEntities = entities.Count;          // 模板 snapshot_system 写 game_runtime.num_entities
            for (int i = 0; i < entities.Count && i < s.Session.Entities.Length; i++)
                s.Session.Entities[i] = entities[i];

            int frameId = s.Global.NextFrameId - 1;
            s.Session.WorldSnapshots[frameId] = Protocol.PackWorld(s.Global.NextEntityId, entities);

            if (s.Session.WorldSnapshots.Count > MaxSnapshotFrames)
            {
                foreach (int key in s.Session.WorldSnapshots.Keys)
                {
                    s.Session.WorldSnapshots.Remove(key);
                    break;
                }
            }
        }
    }
}
