using System;
using System.Collections.Generic;
using System.Text;

using Joy.Api;
using B = Joy.Api.Bindings;

namespace JoyGame.Net
{
    /// <summary>
    /// Cross-language test vector helper. The msgpack protocol itself now goes
    /// through the IDL-generated Joy.Api.Bindings; only the smoke test still
    /// asks for this fixed native-equivalent sequence.
    /// </summary>
    internal static class MsgPackNative
    {
        internal static byte[] TestPackVector()
        {
            JoyMsgpackPacker pk = B.JoyCodecMsgpackPackerCreate();
            try
            {
                Check(B.JoyCodecMsgpackPackArray(pk, 2));
                Check(B.JoyCodecMsgpackPackInt(pk, Protocol.CmdPlayerJoin));
                Check(B.JoyCodecMsgpackPackArray(pk, 3));
                Check(B.JoyCodecMsgpackPackInt64(pk, 0x1234567890L));
                Check(B.JoyCodecMsgpackPackInt64(pk, -5L));
                Check(B.JoyCodecMsgpackPackInt(pk, 7));
                return PackerBytes(pk);
            }
            finally
            {
                B.JoyCodecMsgpackPackerDestroy(pk);
                GC.SuppressFinalize(pk);
            }
        }

        internal static byte[] PackerBytes(JoyMsgpackPacker pk)
        {
            ulong n = B.JoyCodecMsgpackPackerSize(pk);
            if (n > int.MaxValue) throw new InvalidOperationException("Joy.MsgPack: packer too large");
            var bytes = new byte[(int)n];
            for (int i = 0; i < bytes.Length; ++i)
                bytes[i] = (byte)B.JoyCodecMsgpackPackerByteAt(pk, (ulong)i);
            return bytes;
        }

        internal static void Check(int rc)
        {
            if (rc != 0) throw new InvalidOperationException("Joy.MsgPack: pack failed (" + rc + ")");
        }
    }

    /// <summary>
    /// msgpack writer backed by the IDL-generated joy_codec_msgpack_pack_* API.
    /// int fields use pack_int (template-compatible); long fields use pack_int64.
    /// </summary>
    public sealed class MsgPackWriter : IDisposable
    {
        private JoyMsgpackPacker _packer;

        public MsgPackWriter()
        {
            _packer = B.JoyCodecMsgpackPackerCreate();
            if (_packer == null) throw new InvalidOperationException("Joy.MsgPack: packer create failed");
        }

        public byte[] ToArray()
        {
            EnsureOpen();
            return MsgPackNative.PackerBytes(_packer);
        }

        public void WriteNil() => Check(B.JoyCodecMsgpackPackNil(Packer));
        public void WriteBool(bool value) => Check(B.JoyCodecMsgpackPackBool(Packer, value ? 1 : 0));
        public void WriteArrayHeader(int count) => Check(B.JoyCodecMsgpackPackArray(Packer, (ulong)Math.Max(0, count)));

        public void WriteInt(long value)
        {
            if (value >= int.MinValue && value <= int.MaxValue)
                Check(B.JoyCodecMsgpackPackInt(Packer, (int)value));
            else
                Check(B.JoyCodecMsgpackPackInt64(Packer, value));
        }

        public void WriteInt64(long value) => Check(B.JoyCodecMsgpackPackInt64(Packer, value));

        public void WriteUInt(ulong value) => Check(B.JoyCodecMsgpackPackUint64(Packer, value));

        public void WriteString(string value)
        {
            byte[] bytes = value == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(value);
            Check(B.JoyCodecMsgpackPackStr(Packer, (ulong)bytes.Length));
            if (bytes.Length == 0) return;
            Check(B.JoyCodecMsgpackPackStrBody(Packer, bytes));
        }

        public void WriteBinary(byte[] value)
        {
            byte[] bytes = value ?? Array.Empty<byte>();
            Check(B.JoyCodecMsgpackPackBin(Packer, (ulong)bytes.Length));
            if (bytes.Length == 0) return;
            Check(B.JoyCodecMsgpackPackBinBody(Packer, bytes));
        }

        public void WriteFloat(double value) => Check(B.JoyCodecMsgpackPackF64(Packer, value));

        public void Dispose()
        {
            if (_packer == null) return;
            B.JoyCodecMsgpackPackerDestroy(_packer);
            GC.SuppressFinalize(_packer);
            _packer = null;
        }

        private JoyMsgpackPacker Packer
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

        public static MsgPackValue Parse(byte[] data)
        {
            if (data == null || data.Length == 0) return null;

            JoyMsgpackUnpacked doc = B.JoyCodecMsgpackUnpackedCreate();
            try
            {
                if (B.JoyCodecMsgpackUnpackedParse(doc, data) <= 0) return null;
                JoyMsgpackConstObject root = B.JoyCodecMsgpackUnpackedData(doc);
                return root == null ? null : Read(root, 0);
            }
            finally
            {
                B.JoyCodecMsgpackUnpackedDestroy(doc);
                GC.SuppressFinalize(doc);
            }
        }

        private static MsgPackValue Read(JoyMsgpackConstObject node, int depth)
        {
            if (depth > MaxDepth || node == null) return null;

            int type = B.JoyCodecMsgpackObjectType(node);
            switch (type)
            {
                case TypeNil:
                    return MsgPackValue.Nil();
                case TypeBool:
                    return MsgPackValue.FromBool(B.JoyCodecMsgpackObjectBoolean(node));
                case TypePositive:
                    return MsgPackValue.FromInt(unchecked((long)B.JoyCodecMsgpackObjectU64(node)));
                case TypeNegative:
                    return MsgPackValue.FromInt(B.JoyCodecMsgpackObjectI64(node));
                case TypeFloat64:
                case TypeFloat32:
                    return MsgPackValue.FromFloat(B.JoyCodecMsgpackObjectF64(node));
                case TypeStr:
                    return ReadBytes(node, MsgPackValue.ValueKind.Str);
                case TypeBin:
                    return ReadBytes(node, MsgPackValue.ValueKind.Binary);
                case TypeArray:
                    return ReadArray(node, depth);
                case TypeMap:
                    return ReadMap(node, depth);
                default:
                    return null;
            }
        }

        private static MsgPackValue ReadArray(JoyMsgpackConstObject node, int depth)
        {
            uint size = B.JoyCodecMsgpackObjectArraySize(node);
            if (size > int.MaxValue) return null;
            var items = new List<MsgPackValue>((int)size);
            for (uint i = 0; i < size; ++i)
            {
                MsgPackValue item = Read(B.JoyCodecMsgpackObjectArrayAt(node, i), depth + 1);
                if (item == null) return null;
                items.Add(item);
            }
            return MsgPackValue.FromArray(items);
        }

        private static MsgPackValue ReadMap(JoyMsgpackConstObject node, int depth)
        {
            uint size = B.JoyCodecMsgpackObjectMapSize(node);
            if (size > int.MaxValue) return null;
            var pairs = new List<KeyValuePair<MsgPackValue, MsgPackValue>>((int)size);
            for (uint i = 0; i < size; ++i)
            {
                MsgPackValue key = Read(B.JoyCodecMsgpackObjectMapKeyAt(node, i), depth + 1);
                MsgPackValue value = key == null ? null : Read(B.JoyCodecMsgpackObjectMapValueAt(node, i), depth + 1);
                if (key == null || value == null) return null;
                pairs.Add(new KeyValuePair<MsgPackValue, MsgPackValue>(key, value));
            }
            return MsgPackValue.FromMap(pairs);
        }

        private static MsgPackValue ReadBytes(JoyMsgpackConstObject node, MsgPackValue.ValueKind kind)
        {
            uint size = kind == MsgPackValue.ValueKind.Str
                ? B.JoyCodecMsgpackObjectStrSize(node)
                : B.JoyCodecMsgpackObjectBinSize(node);
            if (size > int.MaxValue) return null;
            var bytes = new byte[(int)size];
            for (int i = 0; i < bytes.Length; ++i)
            {
                bytes[i] = kind == MsgPackValue.ValueKind.Str
                    ? (byte)B.JoyCodecMsgpackObjectStrByteAt(node, (uint)i)
                    : (byte)B.JoyCodecMsgpackObjectBinByteAt(node, (uint)i);
            }
            return MsgPackValue.FromBytes(kind, bytes);
        }
    }
}
