using System;
using System.Collections.Generic;

namespace ProjectProxy2D.Net
{
    /// <summary>
    /// 冒险游戏帧同步协议（逐条移植模板 protocol.h，msgpack 载荷字节级兼容）。
    /// [cmd, payload] / [S2C_CMD_*, payload]，字段顺序与模板 pack_* / unpack_* 完全一致。
    /// </summary>
    public static class Protocol
    {
        // ================================ 输入位掩码 ================================
        public const int InputUp = 1 << 0;
        public const int InputDown = 1 << 1;
        public const int InputLeft = 1 << 2;
        public const int InputRight = 1 << 3;
        public const int InputAttack = 1 << 4;
        /// <summary>技能键（副技能）；与 InputAttack 一起编码进 inputAttack 字段的 1/2 动作值。</summary>
        public const int InputSkill = 1 << 5;
        public const int InputDirMask = InputUp | InputDown | InputLeft | InputRight;

        // ================================ C2S 命令 ================================
        public const int CmdUnknown = 0;
        public const int CmdPlayerJoin = 1;
        public const int CmdPlayerLeave = 2;
        public const int CmdPlayerInput = 3;
        public const int CmdPlayerHeart = 4;
        public const int CmdLoading = 5;

        // ================================ S2C 命令 ================================
        public const int S2CCmdNone = 0;
        public const int S2CCmdLoading = 1;
        public const int S2CCmdCommand = 2;

        // ============================== S2C 实体类型 ==============================
        public const int S2CTypeNormal = 0;
        public const int S2CTypePlayer = 1;
        public const int S2CTypeEnemy = 2;

        // ========================= 鼠标瞄准角量化（随输入同步）=========================
        // 0..254 → 0°..360°（约 1.41°/档）；255 = 无瞄准数据（渲染回退到"朝向"）。
        public const int AimYawMax = 254;
        public const int AimYawInvalid = 255;

        // ============================ 协议结构体 ============================

        public sealed class PlayerJoin
        {
            public int Conv;
            public Fp PositionX;
            public Fp PositionY;
            public int CharId;
            public string Nickname = string.Empty;
        }

        public sealed class PlayerLeave
        {
            public int Conv;
        }

        public sealed class PlayerInput
        {
            public int ClientSeq;
            public int Conv;
            public int Dir;
            public int Attack;
            public int YawQ = AimYawInvalid;
        }

        public sealed class Entity
        {
            public int Id;
            public int Type;
            public Fp PositionX;
            public Fp PositionY;
            public Fp Width;
            public Fp Height;
            public long Hp;               // 整数血量，非定点
            public int PlayerConv;
            public int PlayerCharId;
            public string Nickname = string.Empty;   // 仅玩家实体有效，供 loading 快照还原头顶名牌
            public long AiType;           // 枚举值，非定点
            // ActorComponent 的 Sim 段：无敌/击退状态随快照下发，避免中途 loading 偏移。
            public int InvulnTicks;
            public int KnockbackTicks;
            public Fp KnockbackVx;
            public Fp KnockbackVy;
            public int AiTimer;
            public int AiState;
            public Fp AiTargetX;
            public Fp AiTargetY;
            // 寻路内部状态：只在 loading 快照里下发，保证客户端从同一帧继续模拟。
            public int AiAttackTimer;
            public int TargetGx;
            public int TargetGy;
            public int PathIndex;
            public int PathDirty;
            public int RepathCooldown;
            public int[] Path;
        }

        /// <summary>实体快照数组定长（PackEntity/UnpackEntity 共用，防止字段增删漏改）。</summary>
        public const int EntityFieldCount = 26;

        // ======================== 辅助函数 ========================

        /// <summary>从 keycode 提取方向索引 (0=下, 1=左, 2=右, 3=上)。</summary>
        public static int InputToDir(int keycode)
        {
            if ((keycode & InputDown) != 0) return 0;
            if ((keycode & InputLeft) != 0) return 1;
            if ((keycode & InputRight) != 0) return 2;
            if ((keycode & InputUp) != 0) return 3;
            return 0;
        }

        public static bool HasDir(int keycode) => (keycode & InputDirMask) != 0;

        public static int AimYawQuantize(float deg)
        {
            if (deg < 0.0f) deg += 360.0f;
            int q = (int)(deg * 255.0f / 360.0f);
            if (q < 0) q = 0;
            else if (q > AimYawMax) q = AimYawMax;
            return q;
        }

        public static float AimYawDegrees(int q) => q * 360.0f / 255.0f;

        // ======================== msgpack 打包 ========================

        private static void PackEntity(MsgPackWriter pk, Entity e)
        {
            int pathLen = e.Path != null ? e.Path.Length : 0;
            pk.WriteArrayHeader(EntityFieldCount);
            pk.WriteInt(e.Id);
            pk.WriteInt(e.Type);
            pk.WriteInt64(e.PositionX);
            pk.WriteInt64(e.PositionY);
            pk.WriteInt64(e.Width);
            pk.WriteInt64(e.Height);
            pk.WriteInt64(e.Hp);
            pk.WriteInt(e.PlayerConv);
            pk.WriteInt(e.PlayerCharId);
            pk.WriteInt64(e.AiType);
            pk.WriteInt(e.InvulnTicks);
            pk.WriteInt(e.KnockbackTicks);
            pk.WriteInt64(e.KnockbackVx);
            pk.WriteInt64(e.KnockbackVy);
            pk.WriteInt(e.AiTimer);
            pk.WriteInt(e.AiState);
            pk.WriteInt64(e.AiTargetX);
            pk.WriteInt64(e.AiTargetY);
            pk.WriteInt(e.AiAttackTimer);
            pk.WriteInt(e.TargetGx);
            pk.WriteInt(e.TargetGy);
            pk.WriteInt(e.PathIndex);
            pk.WriteInt(e.PathDirty);
            pk.WriteInt(e.RepathCooldown);
            pk.WriteArrayHeader(pathLen);
            for (int i = 0; i < pathLen; i++) pk.WriteInt(e.Path[i]);
            // 末尾追加昵称：仅在玩家实体里填，其他实体写空串，保持数组定长 EntityFieldCount。
            pk.WriteString(e.Nickname ?? string.Empty);
        }

        private static void PackJoin(MsgPackWriter pk, PlayerJoin j)
        {
            pk.WriteArrayHeader(5);
            pk.WriteInt(j.Conv);
            pk.WriteInt64(j.PositionX);
            pk.WriteInt64(j.PositionY);
            pk.WriteInt(j.CharId);
            pk.WriteString(j.Nickname ?? string.Empty);
        }

        private static void PackLeave(MsgPackWriter pk, PlayerLeave l)
        {
            pk.WriteArrayHeader(1);
            pk.WriteInt(l.Conv);
        }

        private static void PackInput(MsgPackWriter pk, PlayerInput i)
        {
            pk.WriteArrayHeader(4);
            pk.WriteInt(i.Conv);
            pk.WriteInt(i.Dir);
            pk.WriteInt(i.Attack);
            pk.WriteInt(i.YawQ);
        }

        /// <summary>C2S 打包: [cmd, payload]。join 末尾可选追加昵称，兼容旧 3 字段包。</summary>
        public static byte[] PackC2S(int cmd, Fp joinX, Fp joinY, int inputDir, int inputAttack,
                                     int charId = 0, int inputYaw = AimYawInvalid,
                                     string nickname = null)
        {
            using var pk = new MsgPackWriter();
            pk.WriteArrayHeader(2);
            pk.WriteInt(cmd);
            if (cmd == CmdPlayerJoin)
            {
                pk.WriteArrayHeader(nickname == null ? 3 : 4);
                pk.WriteInt64(joinX);
                pk.WriteInt64(joinY);
                pk.WriteInt(charId);
                if (nickname != null) pk.WriteString(nickname);
            }
            else if (cmd == CmdPlayerInput)
            {
                pk.WriteArrayHeader(3);
                pk.WriteInt(inputDir);
                pk.WriteInt(inputAttack);
                pk.WriteInt(inputYaw);
            }
            else
            {
                pk.WriteNil();
            }
            return pk.ToArray();
        }

        /// <summary>S2C 世界快照打包: [world_eid, [entity...]]。</summary>
        public static byte[] PackWorld(int entityId, IReadOnlyList<Entity> entities, int count)
        {
            using var pk = new MsgPackWriter();
            pk.WriteArrayHeader(2);
            pk.WriteInt(entityId);
            int n = entities == null ? 0 : Math.Min(count, entities.Count);
            pk.WriteArrayHeader(n);
            for (int i = 0; i < n; i++) PackEntity(pk, entities[i]);
            return pk.ToArray();
        }

        /// <summary>
        /// S2C loading 打包:
        /// [S2C_CMD_LOADING, [conv, frame_id, [world_eid, [entity...]], seed, random_state,
        ///                     enemy_quota, next_spawn_idx, kills]]
        /// 末三项是模板之外的增量：客户端只有拿到快照帧的刷怪记账，才能与服务端跑同一套维持逻辑。
        /// </summary>
        public static byte[] PackS2CLoading(int conv, int frameId, int worldEid,
                                            IReadOnlyList<Entity> entities, int seed, long randomState,
                                            int enemyQuota = 0, int nextSpawnIdx = 0, int kills = 0)
        {
            using var pk = new MsgPackWriter();
            pk.WriteArrayHeader(2);
            pk.WriteInt(S2CCmdLoading);
            pk.WriteArrayHeader(8);
            pk.WriteInt(conv);
            pk.WriteInt(frameId);
            pk.WriteArrayHeader(2);
            pk.WriteInt(worldEid);
            int ec = entities == null ? 0 : entities.Count;
            pk.WriteArrayHeader(ec);
            for (int i = 0; i < ec; i++) PackEntity(pk, entities[i]);
            pk.WriteInt(seed);
            pk.WriteInt64(randomState);
            // 客户端要与服务端跑同一套敌人维持逻辑，必须拿到快照帧的生成计数。
            pk.WriteInt(enemyQuota);
            pk.WriteInt(nextSpawnIdx);
            pk.WriteInt(kills);
            return pk.ToArray();
        }

        /// <summary>S2C command 打包: [S2C_CMD_COMMAND, [frame_id, joins, leaves, inputs, checksum]]。</summary>
        public static byte[] PackS2CCommand(int frameId,
                                            IReadOnlyList<PlayerJoin> joins,
                                            IReadOnlyList<PlayerLeave> leaves,
                                            IReadOnlyList<PlayerInput> inputs,
                                            string checksum)
        {
            using var pk = new MsgPackWriter();
            pk.WriteArrayHeader(2);
            pk.WriteInt(S2CCmdCommand);
            pk.WriteArrayHeader(5);
            pk.WriteInt(frameId);

            int jn = joins == null ? 0 : joins.Count;
            pk.WriteArrayHeader(jn);
            for (int i = 0; i < jn; i++) PackJoin(pk, joins[i]);

            int ln = leaves == null ? 0 : leaves.Count;
            pk.WriteArrayHeader(ln);
            for (int i = 0; i < ln; i++) PackLeave(pk, leaves[i]);

            int inCount = inputs == null ? 0 : inputs.Count;
            pk.WriteArrayHeader(inCount);
            for (int i = 0; i < inCount; i++) PackInput(pk, inputs[i]);

            pk.WriteString(checksum ?? string.Empty);
            return pk.ToArray();
        }

        // ======================== msgpack 解包 ========================

        private static long IntAt(MsgPackValue array, int index)
        {
            if (array == null || !array.IsArray || index >= array.Count) return 0;
            MsgPackValue v = array.At(index);
            return v == null ? 0 : v.AsInt();
        }

        private static string StringAt(MsgPackValue array, int index)
        {
            if (array == null || !array.IsArray || index >= array.Count) return string.Empty;
            MsgPackValue v = array.At(index);
            return v == null ? string.Empty : (v.AsString() ?? string.Empty);
        }

        private static void UnpackEntity(MsgPackValue o, Entity e)
        {
            if (e == null || o == null || !o.IsArray || o.Count < 10) return;
            e.Id = (int)IntAt(o, 0);
            e.Type = (int)IntAt(o, 1);
            e.PositionX = IntAt(o, 2);
            e.PositionY = IntAt(o, 3);
            e.Width = IntAt(o, 4);
            e.Height = IntAt(o, 5);
            e.Hp = IntAt(o, 6);
            e.PlayerConv = (int)IntAt(o, 7);
            e.PlayerCharId = (int)IntAt(o, 8);
            e.AiType = IntAt(o, 9);
            e.InvulnTicks = (int)IntAt(o, 10);
            e.KnockbackTicks = (int)IntAt(o, 11);
            e.KnockbackVx = IntAt(o, 12);
            e.KnockbackVy = IntAt(o, 13);
            e.AiTimer = (int)IntAt(o, 14);
            e.AiState = (int)IntAt(o, 15);
            e.AiTargetX = IntAt(o, 16);
            e.AiTargetY = IntAt(o, 17);
            e.AiAttackTimer = (int)IntAt(o, 18);
            e.TargetGx = (int)IntAt(o, 19);
            e.TargetGy = (int)IntAt(o, 20);
            e.PathIndex = (int)IntAt(o, 21);
            e.PathDirty = (int)IntAt(o, 22);
            e.RepathCooldown = (int)IntAt(o, 23);

            MsgPackValue pathVal = o.Count > 24 ? o.At(24) : null;
            if (pathVal != null && pathVal.IsArray && pathVal.Count > 0)
            {
                e.Path = new int[pathVal.Count];
                for (int i = 0; i < pathVal.Count; i++) e.Path[i] = (int)IntAt(pathVal, i);
            }
            else
            {
                e.Path = null;
            }

            e.Nickname = o.Count > 25 ? StringAt(o, 25) : string.Empty;
        }

        /// <summary>解包 S2C 世界快照: [eid, [entity...]]，返回实体数。</summary>
        public static int UnpackWorld(byte[] data, out int eid, List<Entity> entities, int maxEntities)
        {
            eid = 0;
            if (entities == null) return 0;
            entities.Clear();

            MsgPackValue root = MsgPack.Parse(data);
            if (root == null || !root.IsArray || root.Count < 2) return 0;

            eid = (int)IntAt(root, 0);
            MsgPackValue arr = root.At(1);
            if (arr == null || !arr.IsArray) return 0;

            int n = Math.Min(arr.Count, maxEntities);
            for (int i = 0; i < n; i++)
            {
                var e = new Entity();
                UnpackEntity(arr.At(i), e);
                entities.Add(e);
            }
            return n;
        }

        /// <summary>
        /// loading 快照的头部信息。实体列表单独传参，避免把大集合塞进结构体反复拷贝。
        /// </summary>
        public struct LoadingInfo
        {
            public int Conv;
            public int FrameId;
            public int NextEntityId;
            public int Seed;
            public long RandomState;
            public int EnemyQuota;
            public int NextSpawnIdx;
            public int Kills;
        }

        /// <summary>
        /// 解包 S2C loading 消息，返回实体数（失败 -1）。
        /// 头部字段通过 LoadingInfo 返回，实体写入 entities。
        /// </summary>
        public static int UnpackLoading(byte[] data, out LoadingInfo info,
                                        List<Entity> entities, int maxEntities)
        {
            info = default;
            if (entities == null) return -1;
            entities.Clear();

            MsgPackValue root = MsgPack.Parse(data);
            if (root == null || !root.IsArray || root.Count < 2) return -1;
            MsgPackValue pl = root.At(1);
            if (pl == null || !pl.IsArray || pl.Count < 4) return -1;

            info.Conv = (int)IntAt(pl, 0);
            info.FrameId = (int)IntAt(pl, 1);

            MsgPackValue w = pl.At(2);
            if (w == null || !w.IsArray || w.Count < 2) return -1;

            info.NextEntityId = (int)IntAt(w, 0);
            MsgPackValue arr = w.At(1);
            if (arr == null || !arr.IsArray) return -1;

            int n = Math.Min(arr.Count, maxEntities);
            for (int i = 0; i < n; i++)
            {
                var e = new Entity();
                UnpackEntity(arr.At(i), e);
                entities.Add(e);
            }

            info.Seed = (int)IntAt(pl, 3);
            if (pl.Count >= 5) info.RandomState = IntAt(pl, 4);
            if (pl.Count >= 6) info.EnemyQuota = (int)IntAt(pl, 5);
            if (pl.Count >= 7) info.NextSpawnIdx = (int)IntAt(pl, 6);
            if (pl.Count >= 8) info.Kills = (int)IntAt(pl, 7);
            return n;
        }

        private static void ReadCommandPayload(MsgPackValue pl, int index, int max,
                                               List<PlayerJoin> joins, List<PlayerLeave> leaves,
                                               List<PlayerInput> inputs)
        {
            if (pl == null || index >= pl.Count) return;
            MsgPackValue a = pl.At(index);
            if (a == null || !a.IsArray) return;

            int n = Math.Min(a.Count, max);
            for (int i = 0; i < n; i++)
            {
                MsgPackValue o = a.At(i);
                if (o == null || !o.IsArray) continue;

                if (joins != null)
                {
                    if (o.Count < 4) continue;
                    joins.Add(new PlayerJoin
                    {
                        Conv = (int)IntAt(o, 0),
                        PositionX = IntAt(o, 1),
                        PositionY = IntAt(o, 2),
                        CharId = (int)IntAt(o, 3),
                        Nickname = o.Count >= 5 ? StringAt(o, 4) : string.Empty,
                    });
                }
                else if (leaves != null)
                {
                    if (o.Count < 1) continue;
                    leaves.Add(new PlayerLeave { Conv = (int)IntAt(o, 0) });
                }
                else if (inputs != null)
                {
                    if (o.Count < 3) continue;
                    inputs.Add(new PlayerInput
                    {
                        Conv = (int)IntAt(o, 0),
                        Dir = (int)IntAt(o, 1),
                        Attack = (int)IntAt(o, 2),
                        YawQ = o.Count >= 4 ? (int)IntAt(o, 3) : AimYawInvalid,
                    });
                }
            }
        }

        /// <summary>
        /// 解包 S2C command 消息，返回 frameId（失败 -1）。
        /// joins/leaves/inputs 会被清空后填充，各自最多 max 条。
        /// </summary>
        public static int UnpackCommand(byte[] data,
                                        List<PlayerJoin> joins, int maxJoins,
                                        List<PlayerLeave> leaves, int maxLeaves,
                                        List<PlayerInput> inputs, int maxInputs,
                                        out string checksum)
        {
            checksum = string.Empty;
            joins?.Clear();
            leaves?.Clear();
            inputs?.Clear();

            MsgPackValue root = MsgPack.Parse(data);
            if (root == null || !root.IsArray || root.Count < 2) return -1;
            MsgPackValue pl = root.At(1);
            if (pl == null || !pl.IsArray || pl.Count < 5) return -1;

            int frameId = (int)IntAt(pl, 0);
            ReadCommandPayload(pl, 1, maxJoins, joins, null, null);
            ReadCommandPayload(pl, 2, maxLeaves, null, leaves, null);
            ReadCommandPayload(pl, 3, maxInputs, null, null, inputs);

            MsgPackValue c = pl.At(4);
            if (c != null) checksum = c.AsString();
            return frameId;
        }

        /// <summary>解包 C2S 消息: [cmd, payload]，返回是否成功。</summary>
        public static bool UnpackC2S(byte[] data,
                                     out int cmd, out Fp joinX, out Fp joinY,
                                     out int inputDir, out int inputAttack,
                                     out int charId, out int inputYaw,
                                     out string nickname)
        {
            cmd = CmdUnknown;
            joinX = 0;
            joinY = 0;
            inputDir = 0;
            inputAttack = 0;
            charId = 0;
            inputYaw = AimYawInvalid;
            nickname = string.Empty;

            MsgPackValue root = MsgPack.Parse(data);
            if (root == null || !root.IsArray || root.Count < 2) return false;

            cmd = (int)IntAt(root, 0);
            MsgPackValue payload = root.At(1);
            if (payload == null || !payload.IsArray) return true;

            switch (cmd)
            {
                case CmdPlayerJoin:
                    if (payload.Count >= 2)
                    {
                        joinX = IntAt(payload, 0);
                        joinY = IntAt(payload, 1);
                    }
                    if (payload.Count >= 3) charId = (int)IntAt(payload, 2);
                    if (payload.Count >= 4) nickname = StringAt(payload, 3);
                    break;

                case CmdPlayerInput:
                    if (payload.Count >= 2)
                    {
                        inputDir = (int)IntAt(payload, 0);
                        inputAttack = (int)IntAt(payload, 1);
                    }
                    inputYaw = payload.Count >= 3 ? (int)IntAt(payload, 2) : AimYawInvalid;
                    break;
            }
            return true;
        }
    }
}
