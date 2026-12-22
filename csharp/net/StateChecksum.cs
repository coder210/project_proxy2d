using System.Collections.Generic;
using System.Text;

namespace ProjectProxy2D.Net
{
    /// <summary>状态指纹条目：所有带 Id + LogicPosition 的实体（玩家/敌人/子弹）。</summary>
    public readonly struct ChecksumEntry
    {
        public readonly int Id;
        public readonly Fp X;
        public readonly Fp Y;

        public ChecksumEntry(int id, Fp x, Fp y)
        {
            Id = id;
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// 帧同步校验记录（移植模板 ChecksumRecord，用于落盘后 diff）：
    /// frame_id / checksum / inputs / entities。
    /// </summary>
    public sealed class ChecksumRecord
    {
        public int FrameId;
        public string Checksum = string.Empty;
        public string Inputs = string.Empty;
        public string Entities = string.Empty;
    }

    /// <summary>
    /// 帧同步状态指纹（逐字节移植模板 systems/state_checksum.h）：
    /// 按 id 升序拼接 "%d:%lld:%lld," 后取 MD5 小写 hex，两端必须完全一致。
    /// </summary>
    public static class StateChecksum
    {
        /// <summary>计算玩家/实体状态 MD5（32 位小写 hex）。</summary>
        public static string Compute(List<ChecksumEntry> entries)
        {
            if (entries == null) return string.Empty;
            entries.Sort((a, b) => a.Id.CompareTo(b.Id));

            var sb = new StringBuilder(entries.Count * 24);
            for (int i = 0; i < entries.Count; i++)
            {
                ChecksumEntry e = entries[i];
                sb.Append(e.Id).Append(':').Append(e.X).Append(':').Append(e.Y).Append(',');
            }

            string text = sb.ToString();
            // joy 的 md5x 直接产出 32 位小写 hex；容量含结尾 '\0'，与 C 侧模板一致。
            var md5 = Sloth.Core.Utils.Md5x(text, (ulong)Encoding.UTF8.GetByteCount(text), 33);
            return md5.Ret == 32 ? md5.Output : string.Empty;
        }

        /// <summary>把实体列表编成 "id,x,y;..."（按 id 升序），用于校验记录落盘。</summary>
        public static string EntriesString(List<ChecksumEntry> entries)
        {
            if (entries == null) return string.Empty;
            entries.Sort((a, b) => a.Id.CompareTo(b.Id));

            var sb = new StringBuilder(entries.Count * 20);
            for (int i = 0; i < entries.Count; i++)
            {
                ChecksumEntry e = entries[i];
                sb.Append(e.Id).Append(',').Append(e.X).Append(',').Append(e.Y).Append(';');
            }
            return sb.ToString();
        }

        /// <summary>服务端本帧实际输入指纹 "conv:dir:atk;..."（模板 server 侧格式）。</summary>
        public static string ServerInputFingerprint(IReadOnlyList<Protocol.PlayerInput> inputs)
        {
            if (inputs == null) return string.Empty;
            var sb = new StringBuilder(inputs.Count * 12);
            for (int i = 0; i < inputs.Count; i++)
            {
                Protocol.PlayerInput p = inputs[i];
                sb.Append(p.Conv).Append(':').Append(p.Dir).Append(':').Append(p.Attack).Append(';');
            }
            return sb.ToString();
        }

        /// <summary>客户端收到的输入指纹 "conv:dir:atk:..."（模板 client 侧格式）。</summary>
        public static string ClientInputFingerprint(IReadOnlyList<Protocol.PlayerInput> inputs)
        {
            if (inputs == null) return string.Empty;
            var sb = new StringBuilder(inputs.Count * 12);
            for (int i = 0; i < inputs.Count; i++)
            {
                Protocol.PlayerInput p = inputs[i];
                sb.Append(p.Conv).Append(':').Append(p.Dir).Append(':').Append(p.Attack).Append(':');
            }
            return sb.ToString();
        }
    }
}
