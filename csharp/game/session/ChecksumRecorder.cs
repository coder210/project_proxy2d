using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;

namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 帧同步状态指纹的计算、比对与落盘（对应模板 state_checksum.h + VerifyFrameSync）。
    /// 权威端打包命令帧前记录本帧指纹，客户端在 ApplyFrame 前用同一公式重算比对；
    /// 不一致只打 [CHECKSUM] MISMATCH 日志，退出时按模板格式落盘供双端 diff。
    /// </summary>
    internal sealed class ChecksumRecorder
    {
        private const int MaxEntities = 512;

        private readonly List<ChecksumEntry> _entries = new List<ChecksumEntry>(MaxEntities);
        private readonly List<ChecksumRecord> _records = new List<ChecksumRecord>();

        /// <summary>与模板 CollectEntries 一致：玩家/敌人/子弹的 Id + 左上角坐标。</summary>
        private List<ChecksumEntry> CollectEntries(BattleWorld world)
        {
            _entries.Clear();
            for (int i = 0; i < world.Players.Count; i++)
                _entries.Add(new ChecksumEntry(world.Players[i].Id,
                                               world.Players[i].X,
                                               world.Players[i].Y));
            for (int i = 0; i < world.Enemies.Count; i++)
                _entries.Add(new ChecksumEntry(world.Enemies[i].Id,
                                               world.Enemies[i].X,
                                               world.Enemies[i].Y));
            for (int i = 0; i < world.Bullets.Count; i++)
                _entries.Add(new ChecksumEntry(world.Bullets[i].Id,
                                               world.Bullets[i].X,
                                               world.Bullets[i].Y));
            return _entries;
        }

        /// <summary>权威端：模拟前算指纹并记录本帧输入，返回随命令帧下发的 checksum。</summary>
        public string RecordAuthoritative(int frameId, BattleWorld world,
                                          IReadOnlyList<Protocol.PlayerInput> packInputs)
        {
            List<ChecksumEntry> entries = CollectEntries(world);
            string checksum = StateChecksum.Compute(entries);
            _records.Add(new ChecksumRecord
            {
                FrameId = frameId,
                Checksum = checksum,
                Inputs = StateChecksum.ServerInputFingerprint(packInputs),
                Entities = StateChecksum.EntriesString(entries),
            });
            return checksum;
        }

        /// <summary>客户端：模拟前用同一公式重算并落盘，与权威端记录同帧 diff；不一致只记日志。</summary>
        public void VerifyClient(int frameId, string serverChecksum, BattleWorld world,
                                 IReadOnlyList<Protocol.PlayerInput> frameInputs)
        {
            List<ChecksumEntry> entries = CollectEntries(world);
            string local = StateChecksum.Compute(entries);
            _records.Add(new ChecksumRecord
            {
                FrameId = frameId,
                Checksum = local,
                Inputs = StateChecksum.ClientInputFingerprint(frameInputs),
                Entities = StateChecksum.EntriesString(entries),
            });

            if (local != serverChecksum)
            {
                Sloth.Host.log("[CHECKSUM] frame=" + frameId + " MISMATCH server=" +
                             serverChecksum + " local=" + local);
            }
        }

        /// <summary>模板退出逻辑：表头 frame/checksum/inputs/entities，Tab 分隔；无记录不生成文件。</summary>
        public void WriteLog(string logTag)
        {
            if (_records.Count == 0) return;
            try
            {
                var sb = new System.Text.StringBuilder(_records.Count * 96);
                sb.Append("frame\tchecksum\tinputs\tentities\n");
                for (int i = 0; i < _records.Count; i++)
                {
                    ChecksumRecord r = _records[i];
                    sb.Append(r.FrameId).Append('\t')
                      .Append(r.Checksum).Append('\t')
                      .Append(r.Inputs).Append('\t')
                      .Append(r.Entities).Append('\n');
                }
                AssetPaths.WriteText(AssetPaths.Resolve(logTag), sb.ToString());
                Sloth.Host.log("[net] checksum log written: " + logTag +
                             " records=" + _records.Count);
            }
            catch (System.Exception ex)
            {
                Sloth.Host.log("[net] checksum log FAILED: " + ex.Message);
            }
        }
    }
}
