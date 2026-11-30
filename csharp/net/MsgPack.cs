using System;
using System.Collections.Generic;
using System.Text;

namespace JoyGame.Net
{
    /// <summary>
    /// 最小 msgpack 编码器（对照 joy_codec_msgpack_pack_* 的语义）。
    /// joy 只把 msgpack 的 pack/unpack 留给 C 侧，IDL 未向 C# 开放，
    /// 这里按 msgpack 规范自行编码，整数用最短表示，字符串/二进制按字节长度写前缀。
    /// </summary>
    public sealed class MsgPackWriter
    {
        private readonly List<byte> _buf = new List<byte>(256);

        public byte[] ToArray() => _buf.ToArray();

        public void WriteNil() => _buf.Add(0xc0);

        public void WriteBool(bool value) => _buf.Add(value ? (byte)0xc3 : (byte)0xc2);

        public void WriteArrayHeader(int count)
        {
            if (count < 0) count = 0;
            if (count < 16)
            {
                _buf.Add((byte)(0x90 | count));
            }
            else if (count <= 0xffff)
            {
                _buf.Add(0xdc);
                WriteU16((ushort)count);
            }
            else
            {
                _buf.Add(0xdd);
                WriteU32((uint)count);
            }
        }

        /// <summary>按 int64 写整数：正负 fixint → int8/16/32/64 或 uint8/16/32。</summary>
        public void WriteInt(long value)
        {
            if (value >= 0)
            {
                if (value < 0x80) { _buf.Add((byte)value); return; }
                if (value <= 0xff) { _buf.Add(0xcc); _buf.Add((byte)value); return; }
                if (value <= 0xffff) { _buf.Add(0xcd); WriteU16((ushort)value); return; }
                if (value <= 0xffffffffL) { _buf.Add(0xce); WriteU32((uint)value); return; }
                _buf.Add(0xd3);
                WriteU64((ulong)value);
                return;
            }

            if (value >= -32) { _buf.Add((byte)(0xe0 | (value + 32))); return; }
            if (value >= sbyte.MinValue) { _buf.Add(0xd0); _buf.Add((byte)(sbyte)value); return; }
            if (value >= short.MinValue) { _buf.Add(0xd1); WriteU16((ushort)(short)value); return; }
            if (value >= int.MinValue) { _buf.Add(0xd2); WriteU32((uint)(int)value); return; }
            _buf.Add(0xd3);
            WriteU64((ulong)value);
        }

        public void WriteUInt(ulong value)
        {
            if (value <= long.MaxValue) { WriteInt((long)value); return; }
            _buf.Add(0xcf);
            WriteU64(value);
        }

        public void WriteString(string value)
        {
            byte[] bytes = value == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(value);
            WriteBinaryHeader(bytes.Length, 0xa0, 0xd9, 0xda, 0xdb);
            _buf.AddRange(bytes);
        }

        public void WriteBinary(byte[] value)
        {
            byte[] bytes = value ?? Array.Empty<byte>();
            WriteBinaryHeader(bytes.Length, -1, 0xc4, 0xc5, 0xc6);
            _buf.AddRange(bytes);
        }

        public void WriteFloat(double value)
        {
            _buf.Add(0xcb);
            ulong bits = (ulong)BitConverter.DoubleToInt64Bits(value);
            for (int i = 7; i >= 0; i--) _buf.Add((byte)(bits >> (i * 8)));
        }

        private void WriteBinaryHeader(int len, int fixBase, int tag8, int tag16, int tag32)
        {
            if (fixBase >= 0 && len < 32)
            {
                _buf.Add((byte)(fixBase | len));
            }
            else if (len <= 0xff)
            {
                _buf.Add((byte)tag8);
                _buf.Add((byte)len);
            }
            else if (len <= 0xffff)
            {
                _buf.Add((byte)tag16);
                WriteU16((ushort)len);
            }
            else
            {
                _buf.Add((byte)tag32);
                WriteU32((uint)len);
            }
        }

        private void WriteU16(ushort v)
        {
            _buf.Add((byte)(v >> 8));
            _buf.Add((byte)v);
        }

        private void WriteU32(uint v)
        {
            _buf.Add((byte)(v >> 24));
            _buf.Add((byte)(v >> 16));
            _buf.Add((byte)(v >> 8));
            _buf.Add((byte)v);
        }

        private void WriteU64(ulong v)
        {
            for (int i = 7; i >= 0; i--) _buf.Add((byte)(v >> (i * 8)));
        }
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
    /// msgpack 解包器：完整支持标准整数/浮点/字符串/二进制/数组/映射/nil。
    /// 解析失败返回 null（调用方按"非法消息"丢弃）。
    /// </summary>
    public static class MsgPack
    {
        private const int MaxDepth = 64;

        private sealed class TruncatedException : Exception
        {
        }

        public static MsgPackValue Parse(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                int offset = 0;
                return Read(data, ref offset, 0);
            }
            catch (TruncatedException)
            {
                return null;
            }
        }

        private static MsgPackValue Read(byte[] d, ref int p, int depth)
        {
            if (depth > MaxDepth || p >= d.Length) return null;

            byte tag = d[p++];

            if (tag <= 0x7f) return MsgPackValue.FromInt(tag);
            if (tag >= 0xe0) return MsgPackValue.FromInt((sbyte)tag);
            if (tag >= 0x80 && tag <= 0x8f) return ReadMap(d, ref p, tag & 0x0f, depth);
            if (tag >= 0x90 && tag <= 0x9f) return ReadArray(d, ref p, tag & 0x0f, depth);
            if (tag >= 0xa0 && tag <= 0xbf) return ReadBytes(d, ref p, tag & 0x1f, MsgPackValue.ValueKind.Str);

            switch (tag)
            {
                case 0xc0: return MsgPackValue.Nil();
                case 0xc2: return MsgPackValue.FromBool(false);
                case 0xc3: return MsgPackValue.FromBool(true);

                case 0xc4: return ReadBytes(d, ref p, ReadU8(d, ref p), MsgPackValue.ValueKind.Binary);
                case 0xc5: return ReadBytes(d, ref p, ReadU16(d, ref p), MsgPackValue.ValueKind.Binary);
                case 0xc6: return ReadBytes(d, ref p, (int)ReadU32(d, ref p), MsgPackValue.ValueKind.Binary);

                case 0xca:
                    {
                        if (p + 4 > d.Length) return null;
                        int bits = (d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3];
                        p += 4;
                        return MsgPackValue.FromFloat(BitConverter.Int32BitsToSingle(bits));
                    }
                case 0xcb:
                    {
                        if (p + 8 > d.Length) return null;
                        long bits = (long)ReadU64(d, ref p);
                        return MsgPackValue.FromFloat(BitConverter.Int64BitsToDouble(bits));
                    }

                case 0xcc: return MsgPackValue.FromInt(ReadU8(d, ref p));
                case 0xcd: return MsgPackValue.FromInt(ReadU16(d, ref p));
                case 0xce: return MsgPackValue.FromInt(ReadU32(d, ref p));
                case 0xcf: return MsgPackValue.FromInt(unchecked((long)ReadU64(d, ref p)));
                case 0xd0: return MsgPackValue.FromInt(unchecked((sbyte)ReadU8(d, ref p)));
                case 0xd1: return MsgPackValue.FromInt(unchecked((short)ReadU16(d, ref p)));
                case 0xd2: return MsgPackValue.FromInt(unchecked((int)ReadU32(d, ref p)));
                case 0xd3: return MsgPackValue.FromInt(unchecked((long)ReadU64(d, ref p)));

                case 0xd9: return ReadBytes(d, ref p, ReadU8(d, ref p), MsgPackValue.ValueKind.Str);
                case 0xda: return ReadBytes(d, ref p, ReadU16(d, ref p), MsgPackValue.ValueKind.Str);
                case 0xdb: return ReadBytes(d, ref p, (int)ReadU32(d, ref p), MsgPackValue.ValueKind.Str);

                case 0xdc: return ReadArray(d, ref p, ReadU16(d, ref p), depth);
                case 0xdd: return ReadArray(d, ref p, (int)ReadU32(d, ref p), depth);
                case 0xde: return ReadMap(d, ref p, ReadU16(d, ref p), depth);
                case 0xdf: return ReadMap(d, ref p, (int)ReadU32(d, ref p), depth);

                default:
                    return null;
            }
        }

        private static MsgPackValue ReadArray(byte[] d, ref int p, int count, int depth)
        {
            if (count < 0) return null;
            var items = new List<MsgPackValue>(count);
            for (int i = 0; i < count; i++)
            {
                MsgPackValue item = Read(d, ref p, depth + 1);
                if (item == null) return null;
                items.Add(item);
            }
            return MsgPackValue.FromArray(items);
        }

        private static MsgPackValue ReadMap(byte[] d, ref int p, int count, int depth)
        {
            if (count < 0) return null;
            var pairs = new List<KeyValuePair<MsgPackValue, MsgPackValue>>(count);
            for (int i = 0; i < count; i++)
            {
                MsgPackValue key = Read(d, ref p, depth + 1);
                MsgPackValue value = key == null ? null : Read(d, ref p, depth + 1);
                if (key == null || value == null) return null;
                pairs.Add(new KeyValuePair<MsgPackValue, MsgPackValue>(key, value));
            }
            return MsgPackValue.FromMap(pairs);
        }

        private static MsgPackValue ReadBytes(byte[] d, ref int p, int len, MsgPackValue.ValueKind kind)
        {
            if (len < 0 || p + len > d.Length) return null;
            var bytes = new byte[len];
            Array.Copy(d, p, bytes, 0, len);
            p += len;
            return MsgPackValue.FromBytes(kind, bytes);
        }

        private static byte ReadU8(byte[] d, ref int p)
        {
            if (p >= d.Length) throw new TruncatedException();
            return d[p++];
        }

        private static ushort ReadU16(byte[] d, ref int p)
        {
            if (p + 2 > d.Length) throw new TruncatedException();
            ushort v = (ushort)((d[p] << 8) | d[p + 1]);
            p += 2;
            return v;
        }

        private static uint ReadU32(byte[] d, ref int p)
        {
            if (p + 4 > d.Length) throw new TruncatedException();
            uint v = ((uint)d[p] << 24) | ((uint)d[p + 1] << 16) | ((uint)d[p + 2] << 8) | d[p + 3];
            p += 4;
            return v;
        }

        private static ulong ReadU64(byte[] d, ref int p)
        {
            if (p + 8 > d.Length) throw new TruncatedException();
            ulong v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | d[p + i];
            p += 8;
            return v;
        }
    }
}
