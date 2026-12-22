using System;
using System.Collections.Generic;
using System.Text;

using SlothMsgpackPacker = Sloth.Codec.SlothMsgpackPacker;

namespace ProjectProxy2D.Net
{
    /// <summary>
    /// Cross-language test vector helper. The msgpack protocol itself now goes
    /// through the IDL-generated Sloth.Codec.Msgpack; only the smoke test still
    /// asks for this fixed native-equivalent sequence.
    /// </summary>
    internal static class MsgPackNative
    {
        internal static byte[] TestPackVector()
        {
            SlothMsgpackPacker pk = Sloth.Codec.Msgpack.PackerCreate();
            try
            {
                Check(Sloth.Codec.Msgpack.PackArray(pk, 2));
                Check(Sloth.Codec.Msgpack.PackInt(pk, Protocol.CmdPlayerJoin));
                Check(Sloth.Codec.Msgpack.PackArray(pk, 3));
                Check(Sloth.Codec.Msgpack.PackInt64(pk, 0x1234567890L));
                Check(Sloth.Codec.Msgpack.PackInt64(pk, -5L));
                Check(Sloth.Codec.Msgpack.PackInt(pk, 7));
                return PackerBytes(pk);
            }
            finally
            {
                Sloth.Codec.Msgpack.PackerDestroy(pk);
                GC.SuppressFinalize(pk);
            }
        }

        internal static byte[] PackerBytes(SlothMsgpackPacker pk)
        {
            ulong n = Sloth.Codec.Msgpack.PackerSize(pk);
            if (n > int.MaxValue) throw new InvalidOperationException("Sloth.MsgPack: packer too large");
            var bytes = new byte[(int)n];
            for (int i = 0; i < bytes.Length; ++i)
                bytes[i] = (byte)Sloth.Codec.Msgpack.PackerByteAt(pk, (ulong)i);
            return bytes;
        }

        internal static void Check(int rc)
        {
            if (rc != 0) throw new InvalidOperationException("Sloth.MsgPack: pack failed (" + rc + ")");
        }
    }

    /// <summary>
    /// msgpack writer backed by the IDL-generated joy_codec_msgpack_pack_* API.
    /// int fields use pack_int (template-compatible); long fields use pack_int64.
    /// </summary>
    public sealed class MsgPackWriter : IDisposable
    {
        private SlothMsgpackPacker _packer;

        public MsgPackWriter()
        {
            _packer = Sloth.Codec.Msgpack.PackerCreate();
            if (_packer == null) throw new InvalidOperationException("Sloth.MsgPack: packer create failed");
        }

        public byte[] ToArray()
        {
            EnsureOpen();
            return MsgPackNative.PackerBytes(_packer);
        }

        public void WriteNil() => Check(Sloth.Codec.Msgpack.PackNil(Packer));
        public void WriteBool(bool value) => Check(Sloth.Codec.Msgpack.PackBool(Packer, value ? 1 : 0));
        public void WriteArrayHeader(int count) => Check(Sloth.Codec.Msgpack.PackArray(Packer, (ulong)Math.Max(0, count)));

        public void WriteInt(long value)
        {
            if (value >= int.MinValue && value <= int.MaxValue)
                Check(Sloth.Codec.Msgpack.PackInt(Packer, (int)value));
            else
                Check(Sloth.Codec.Msgpack.PackInt64(Packer, value));
        }

        public void WriteInt64(long value) => Check(Sloth.Codec.Msgpack.PackInt64(Packer, value));

        public void WriteUInt(ulong value) => Check(Sloth.Codec.Msgpack.PackUint64(Packer, value));

        public void WriteString(string value)
        {
            byte[] bytes = value == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(value);
            Check(Sloth.Codec.Msgpack.PackStr(Packer, (ulong)bytes.Length));
            if (bytes.Length == 0) return;
            Check(Sloth.Codec.Msgpack.PackStrBody(Packer, bytes));
        }

        public void WriteBinary(byte[] value)
        {
            byte[] bytes = value ?? Array.Empty<byte>();
            Check(Sloth.Codec.Msgpack.PackBin(Packer, (ulong)bytes.Length));
            if (bytes.Length == 0) return;
            Check(Sloth.Codec.Msgpack.PackBinBody(Packer, bytes));
        }

        public void WriteFloat(double value) => Check(Sloth.Codec.Msgpack.PackF64(Packer, value));

        public void Dispose()
        {
            if (_packer == null) return;
            Sloth.Codec.Msgpack.PackerDestroy(_packer);
            GC.SuppressFinalize(_packer);
            _packer = null;
        }

        private SlothMsgpackPacker Packer
        {
            get
            {
                EnsureOpen();
                return _packer;
            }
        }

        private void EnsureOpen()
        {
            if (_packer == null) throw new ObjectDisposedException(nameof(MsgPackWriter));
        }

        private static void Check(int rc) => MsgPackNative.Check(rc);
    }

    /// <summary>解包后的 msgpack 值（只保留协议用得到的数组/整数/字符串/nil）。</summary>
    public sealed class MsgPackValue
    {
        public enum ValueKind
        {
            Nil,
            Bool,
            Int,
            Float,
            Str,
            Binary,
            Array,
            Map,
        }

        private readonly ValueKind _kind;
        private readonly long _int;
        private readonly double _float;
        private readonly bool _bool;
        private readonly byte[] _bytes;
        private readonly List<MsgPackValue> _items;
        private readonly List<KeyValuePair<MsgPackValue, MsgPackValue>> _pairs;

        private MsgPackValue(ValueKind kind, long i, double f, bool b, byte[] bytes,
                             List<MsgPackValue> items,
                             List<KeyValuePair<MsgPackValue, MsgPackValue>> pairs)
        {
            _kind = kind;
            _int = i;
            _float = f;
            _bool = b;
            _bytes = bytes;
            _items = items;
            _pairs = pairs;
        }

        public ValueKind Kind => _kind;
        public bool IsArray => _kind == ValueKind.Array;
        public bool IsNil => _kind == ValueKind.Nil;
        public int Count => _items != null ? _items.Count : (_pairs != null ? _pairs.Count : 0);

        public MsgPackValue At(int index)
        {
            if (_items == null || index < 0 || index >= _items.Count) return null;
            return _items[index];
        }

        public long AsInt()
        {
            if (_kind == ValueKind.Int) return _int;
            if (_kind == ValueKind.Bool) return _bool ? 1 : 0;
            if (_kind == ValueKind.Float) return (long)_float;
            return 0;
        }

        public double AsFloat()
        {
            if (_kind == ValueKind.Float) return _float;
            if (_kind == ValueKind.Int) return _int;
            return 0.0;
        }

        public bool AsBool()
        {
            if (_kind == ValueKind.Bool) return _bool;
            if (_kind == ValueKind.Int) return _int != 0;
            return false;
        }

        public byte[] AsBytes() => _bytes ?? Array.Empty<byte>();

        public string AsString() => _bytes == null ? string.Empty : Encoding.UTF8.GetString(_bytes);

        internal static MsgPackValue Nil() => new MsgPackValue(ValueKind.Nil, 0, 0, false, null, null, null);
        internal static MsgPackValue FromBool(bool v) => new MsgPackValue(ValueKind.Bool, 0, 0, v, null, null, null);
        internal static MsgPackValue FromInt(long v) => new MsgPackValue(ValueKind.Int, v, 0, false, null, null, null);
        internal static MsgPackValue FromFloat(double v) => new MsgPackValue(ValueKind.Float, 0, v, false, null, null, null);
        internal static MsgPackValue FromBytes(ValueKind kind, byte[] v) => new MsgPackValue(kind, 0, 0, false, v, null, null);
        internal static MsgPackValue FromArray(List<MsgPackValue> items) => new MsgPackValue(ValueKind.Array, 0, 0, false, null, items, null);
        internal static MsgPackValue FromMap(List<KeyValuePair<MsgPackValue, MsgPackValue>> pairs) => new MsgPackValue(ValueKind.Map, 0, 0, false, null, null, pairs);
    }

    /// <summary>
    /// msgpack 解包器：通过 IDL 开放的 joy_codec_msgpack_unpacked_* 解析，失败返回 null。
    /// </summary>
    public static class MsgPack
    {
        private const int MaxDepth = 64;
        private const int TypeNil = 0x00;
        private const int TypeBool = 0x01;
        private const int TypePositive = 0x02;
        private const int TypeNegative = 0x03;
        private const int TypeFloat64 = 0x04;
        private const int TypeStr = 0x05;
        private const int TypeArray = 0x06;
        private const int TypeMap = 0x07;
        private const int TypeBin = 0x08;
        private const int TypeFloat32 = 0x0a;

        /// <summary>
        /// 纯托管解包。网络命令帧每 50ms 解析一次，走 native 节点 API 会为每个子节点
        /// 注册句柄且只能等 GC finalizer 释放，句柄池很快耗尽（CAPACITY）；
        /// 这里直接按 msgpack 规范读字节，避免句柄分配。
        /// </summary>
        public static MsgPackValue Parse(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            int pos = 0;
            try
            {
                return ReadValue(data, ref pos, 0);
            }
            catch (FormatException)
            {
                return null;
            }
        }

        /// <summary>
        /// 只读取数组首元素的整数（命令码分派用），不构建整棵值树。
        /// 数据不是"首元素为整数的数组"时返回 false。
        /// </summary>
        public static bool TryPeekFirstInt(byte[] data, out int value)
        {
            value = 0;
            if (data == null || data.Length == 0) return false;
            int pos = 0;
            byte b = data[pos++];

            int count;
            if (b >= 0x90 && b <= 0x9f)
            {
                count = b & 0x0f;
            }
            else if (b == 0xdc && data.Length >= pos + 2)
            {
                count = (data[pos] << 8) | data[pos + 1];
                pos += 2;
            }
            else if (b == 0xdd && data.Length >= pos + 4)
            {
                count = (data[pos] << 24) | (data[pos + 1] << 16) |
                        (data[pos + 2] << 8) | data[pos + 3];
                pos += 4;
            }
            else
            {
                return false;
            }

            if (count < 1 || pos >= data.Length) return false;
            return ReadIntAt(data, ref pos, out value);
        }

        /// <summary>从当前位置读一个整数；越界或类型不符返回 false。</summary>
        private static bool ReadIntAt(byte[] d, ref int pos, out int value)
        {
            value = 0;
            if (pos >= d.Length) return false;
            byte b = d[pos++];

            if (b <= 0x7f) { value = b; return true; }
            if (b >= 0xe0) { value = (sbyte)b; return true; }

            switch (b)
            {
                case 0xcc:
                    if (pos + 1 > d.Length) return false;
                    value = d[pos];
                    pos += 1;
                    return true;
                case 0xcd:
                    if (pos + 2 > d.Length) return false;
                    value = (d[pos] << 8) | d[pos + 1];
                    pos += 2;
                    return true;
                case 0xce:
                    if (pos + 4 > d.Length) return false;
                    value = (int)ReadU32At(d, pos);
                    pos += 4;
                    return true;
                case 0xcf:
                    if (pos + 8 > d.Length) return false;
                    value = unchecked((int)ReadU64At(d, pos));
                    pos += 8;
                    return true;
                case 0xd0:
                    if (pos + 1 > d.Length) return false;
                    value = (sbyte)d[pos];
                    pos += 1;
                    return true;
                case 0xd1:
                    if (pos + 2 > d.Length) return false;
                    value = (short)((d[pos] << 8) | d[pos + 1]);
                    pos += 2;
                    return true;
                case 0xd2:
                    if (pos + 4 > d.Length) return false;
                    value = (int)ReadU32At(d, pos);
                    pos += 4;
                    return true;
                case 0xd3:
                    if (pos + 8 > d.Length) return false;
                    value = unchecked((int)ReadU64At(d, pos));
                    pos += 8;
                    return true;
                default:
                    return false;
            }
        }

        private static uint ReadU32At(byte[] d, int pos)
        {
            return ((uint)d[pos] << 24) | ((uint)d[pos + 1] << 16) |
                   ((uint)d[pos + 2] << 8) | d[pos + 3];
        }

        private static ulong ReadU64At(byte[] d, int pos)
        {
            return ((ulong)d[pos] << 56) | ((ulong)d[pos + 1] << 48) |
                   ((ulong)d[pos + 2] << 40) | ((ulong)d[pos + 3] << 32) |
                   ((ulong)d[pos + 4] << 24) | ((ulong)d[pos + 5] << 16) |
                   ((ulong)d[pos + 6] << 8) | d[pos + 7];
        }

        private static MsgPackValue ReadValue(byte[] d, ref int pos, int depth)
        {
            if (depth > MaxDepth || pos >= d.Length) return null;
            byte b = d[pos++];

            if (b <= 0x7f) return MsgPackValue.FromInt(b);
            if (b >= 0xe0) return MsgPackValue.FromInt((sbyte)b);
            if (b >= 0x80 && b <= 0x8f) return ReadMap(d, ref pos, b & 0x0f, depth);
            if (b >= 0x90 && b <= 0x9f) return ReadArray(d, ref pos, b & 0x0f, depth);
            if (b >= 0xa0 && b <= 0xbf) return ReadStr(d, ref pos, b & 0x1f);

            switch (b)
            {
                case 0xc0: return MsgPackValue.Nil();
                case 0xc2: return MsgPackValue.FromBool(false);
                case 0xc3: return MsgPackValue.FromBool(true);
                case 0xc4: return ReadBin(d, ref pos, ReadU8(d, ref pos));
                case 0xc5: return ReadBin(d, ref pos, ReadU16(d, ref pos));
                case 0xc6: return ReadBin(d, ref pos, ReadU32(d, ref pos));
                case 0xca: return MsgPackValue.FromFloat(ReadF32(d, ref pos));
                case 0xcb: return MsgPackValue.FromFloat(BitConverter.Int64BitsToDouble((long)ReadU64(d, ref pos)));
                case 0xcc: return MsgPackValue.FromInt(ReadU8(d, ref pos));
                case 0xcd: return MsgPackValue.FromInt(ReadU16(d, ref pos));
                case 0xce: return MsgPackValue.FromInt(ReadU32(d, ref pos));
                case 0xcf: return MsgPackValue.FromInt(unchecked((long)ReadU64(d, ref pos)));
                case 0xd0: return MsgPackValue.FromInt((sbyte)ReadU8(d, ref pos));
                case 0xd1: return MsgPackValue.FromInt((short)ReadU16(d, ref pos));
                case 0xd2: return MsgPackValue.FromInt((int)ReadU32(d, ref pos));
                case 0xd3: return MsgPackValue.FromInt((long)ReadU64(d, ref pos));
                case 0xd9: return ReadStr(d, ref pos, ReadU8(d, ref pos));
                case 0xda: return ReadStr(d, ref pos, ReadU16(d, ref pos));
                case 0xdb: return ReadStr(d, ref pos, ReadU32(d, ref pos));
                case 0xdc: return ReadArray(d, ref pos, ReadU16(d, ref pos), depth);
                case 0xdd: return ReadArray(d, ref pos, ReadU32(d, ref pos), depth);
                case 0xde: return ReadMap(d, ref pos, ReadU16(d, ref pos), depth);
                case 0xdf: return ReadMap(d, ref pos, ReadU32(d, ref pos), depth);
                default: return null;
            }
        }

        private static MsgPackValue ReadArray(byte[] d, ref int pos, int count, int depth)
        {
            if (count < 0 || count > d.Length) return null;
            var items = new List<MsgPackValue>(count);
            for (int i = 0; i < count; ++i)
            {
                MsgPackValue item = ReadValue(d, ref pos, depth + 1);
                if (item == null) return null;
                items.Add(item);
            }
            return MsgPackValue.FromArray(items);
        }

        private static MsgPackValue ReadMap(byte[] d, ref int pos, int count, int depth)
        {
            if (count < 0 || count > d.Length) return null;
            var pairs = new List<KeyValuePair<MsgPackValue, MsgPackValue>>(count);
            for (int i = 0; i < count; ++i)
            {
                MsgPackValue key = ReadValue(d, ref pos, depth + 1);
                MsgPackValue value = ReadValue(d, ref pos, depth + 1);
                if (key == null || value == null) return null;
                pairs.Add(new KeyValuePair<MsgPackValue, MsgPackValue>(key, value));
            }
            return MsgPackValue.FromMap(pairs);
        }

        private static MsgPackValue ReadStr(byte[] d, ref int pos, int size)
            => ReadBlob(d, ref pos, size, MsgPackValue.ValueKind.Str);

        private static MsgPackValue ReadBin(byte[] d, ref int pos, int size)
            => ReadBlob(d, ref pos, size, MsgPackValue.ValueKind.Binary);

        private static MsgPackValue ReadBlob(byte[] d, ref int pos, int size, MsgPackValue.ValueKind kind)
        {
            RaiseIfOutOfRange(d, pos, size);
            var bytes = new byte[size];
            Buffer.BlockCopy(d, pos, bytes, 0, size);
            pos += size;
            return MsgPackValue.FromBytes(kind, bytes);
        }

        private static byte ReadU8(byte[] d, ref int pos)
        {
            RaiseIfOutOfRange(d, pos, 1);
            return d[pos++];
        }

        private static int ReadU16(byte[] d, ref int pos)
        {
            RaiseIfOutOfRange(d, pos, 2);
            int v = (d[pos] << 8) | d[pos + 1];
            pos += 2;
            return v;
        }

        private static int ReadU32(byte[] d, ref int pos)
        {
            RaiseIfOutOfRange(d, pos, 4);
            int v = (d[pos] << 24) | (d[pos + 1] << 16) | (d[pos + 2] << 8) | d[pos + 3];
            pos += 4;
            return v;
        }

        private static ulong ReadU64(byte[] d, ref int pos)
        {
            RaiseIfOutOfRange(d, pos, 8);
            ulong v = 0;
            for (int i = 0; i < 8; ++i) v = (v << 8) | d[pos + i];
            pos += 8;
            return v;
        }

        private static double ReadF32(byte[] d, ref int pos)
            => BitConverter.Int32BitsToSingle(ReadU32(d, ref pos));

        private static void RaiseIfOutOfRange(byte[] d, int pos, int size)
        {
            if (size < 0 || pos < 0 || pos + size > d.Length)
                throw new FormatException("msgpack truncated");
        }
    }
}
