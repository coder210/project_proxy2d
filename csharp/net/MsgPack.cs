using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace JoyGame.Net
{
    /// <summary>
    /// Joy msgpack native bridge. The IDL generator excludes the codec API
    /// (void*, callback, opaque objects), so JoyEntry passes the internal-call
    /// lookup pointer here and the protocol talks to the C++ implementation.
    /// </summary>
    internal static unsafe class MsgPackNative
    {
        private static delegate* unmanaged[Cdecl]<byte*, void*> s_lookup;
        private static delegate* unmanaged[Cdecl]<ulong> s_packer_create;
        private static delegate* unmanaged[Cdecl]<ulong, void> s_packer_destroy;
        private static delegate* unmanaged[Cdecl]<ulong, int> s_packer_size;
        private static delegate* unmanaged[Cdecl]<ulong, byte*, int, int> s_copy_packed;

        private static delegate* unmanaged[Cdecl]<ulong, int> s_pack_nil;
        private static delegate* unmanaged[Cdecl]<ulong, int, int> s_pack_bool;
        private static delegate* unmanaged[Cdecl]<ulong, int, int> s_pack_int;
        private static delegate* unmanaged[Cdecl]<ulong, long, int> s_pack_int64;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, int> s_pack_uint64;
        private static delegate* unmanaged[Cdecl]<ulong, uint, int> s_pack_array;
        private static delegate* unmanaged[Cdecl]<ulong, uint, int> s_pack_str_header;
        private static delegate* unmanaged[Cdecl]<ulong, byte*, int, int> s_pack_str_body;
        private static delegate* unmanaged[Cdecl]<ulong, uint, int> s_pack_bin_header;
        private static delegate* unmanaged[Cdecl]<ulong, byte*, int, int> s_pack_bin_body;
        private static delegate* unmanaged[Cdecl]<ulong, double, int> s_pack_f64;

        private static delegate* unmanaged[Cdecl]<byte*, int, ulong> s_unpack_parse;
        private static delegate* unmanaged[Cdecl]<ulong, void> s_unpack_destroy;
        private static delegate* unmanaged[Cdecl]<ulong, ulong> s_unpack_root;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, int> s_object_type;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, uint> s_array_size;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, uint, ulong> s_array_at;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, uint> s_map_size;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, uint, ulong> s_map_key_at;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, uint, ulong> s_map_value_at;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, uint> s_value_bytes_size;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, byte*, int, int> s_copy_value_bytes;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, long> s_object_i64;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, ulong> s_object_u64;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, int> s_object_bool;
        private static delegate* unmanaged[Cdecl]<ulong, ulong, double> s_object_f64;
        private static delegate* unmanaged[Cdecl]<byte*, int, int> s_test_pack_vector;

        private static bool s_inited;

        internal static void Init(IntPtr lookupFn)
        {
            if (s_inited) return;
            if (lookupFn == IntPtr.Zero) throw new InvalidOperationException("Joy.MsgPack: null lookup fn");

            s_lookup = (delegate* unmanaged[Cdecl]<byte*, void*>)lookupFn;
            s_packer_create = (delegate* unmanaged[Cdecl]<ulong>)Lookup("Joy.MsgPack::packer_create");
            s_packer_destroy = (delegate* unmanaged[Cdecl]<ulong, void>)Lookup("Joy.MsgPack::packer_destroy");
            s_packer_size = (delegate* unmanaged[Cdecl]<ulong, int>)Lookup("Joy.MsgPack::packer_size");
            s_copy_packed = (delegate* unmanaged[Cdecl]<ulong, byte*, int, int>)Lookup("Joy.MsgPack::copy_packed");

            s_pack_nil = (delegate* unmanaged[Cdecl]<ulong, int>)Lookup("Joy.MsgPack::pack_nil");
            s_pack_bool = (delegate* unmanaged[Cdecl]<ulong, int, int>)Lookup("Joy.MsgPack::pack_bool");
            s_pack_int = (delegate* unmanaged[Cdecl]<ulong, int, int>)Lookup("Joy.MsgPack::pack_int");
            s_pack_int64 = (delegate* unmanaged[Cdecl]<ulong, long, int>)Lookup("Joy.MsgPack::pack_int64");
            s_pack_uint64 = (delegate* unmanaged[Cdecl]<ulong, ulong, int>)Lookup("Joy.MsgPack::pack_uint64");
            s_pack_array = (delegate* unmanaged[Cdecl]<ulong, uint, int>)Lookup("Joy.MsgPack::pack_array");
            s_pack_str_header = (delegate* unmanaged[Cdecl]<ulong, uint, int>)Lookup("Joy.MsgPack::pack_str_header");
            s_pack_str_body = (delegate* unmanaged[Cdecl]<ulong, byte*, int, int>)Lookup("Joy.MsgPack::pack_str_body");
            s_pack_bin_header = (delegate* unmanaged[Cdecl]<ulong, uint, int>)Lookup("Joy.MsgPack::pack_bin_header");
            s_pack_bin_body = (delegate* unmanaged[Cdecl]<ulong, byte*, int, int>)Lookup("Joy.MsgPack::pack_bin_body");
            s_pack_f64 = (delegate* unmanaged[Cdecl]<ulong, double, int>)Lookup("Joy.MsgPack::pack_f64");

            s_unpack_parse = (delegate* unmanaged[Cdecl]<byte*, int, ulong>)Lookup("Joy.MsgPack::unpack_parse");
            s_unpack_destroy = (delegate* unmanaged[Cdecl]<ulong, void>)Lookup("Joy.MsgPack::unpack_destroy");
            s_unpack_root = (delegate* unmanaged[Cdecl]<ulong, ulong>)Lookup("Joy.MsgPack::unpack_root");
            s_object_type = (delegate* unmanaged[Cdecl]<ulong, ulong, int>)Lookup("Joy.MsgPack::object_type");
            s_array_size = (delegate* unmanaged[Cdecl]<ulong, ulong, uint>)Lookup("Joy.MsgPack::array_size");
            s_array_at = (delegate* unmanaged[Cdecl]<ulong, ulong, uint, ulong>)Lookup("Joy.MsgPack::array_at");
            s_map_size = (delegate* unmanaged[Cdecl]<ulong, ulong, uint>)Lookup("Joy.MsgPack::map_size");
            s_map_key_at = (delegate* unmanaged[Cdecl]<ulong, ulong, uint, ulong>)Lookup("Joy.MsgPack::map_key_at");
            s_map_value_at = (delegate* unmanaged[Cdecl]<ulong, ulong, uint, ulong>)Lookup("Joy.MsgPack::map_value_at");
            s_value_bytes_size = (delegate* unmanaged[Cdecl]<ulong, ulong, uint>)Lookup("Joy.MsgPack::value_bytes_size");
            s_copy_value_bytes = (delegate* unmanaged[Cdecl]<ulong, ulong, byte*, int, int>)Lookup("Joy.MsgPack::copy_value_bytes");
            s_object_i64 = (delegate* unmanaged[Cdecl]<ulong, ulong, long>)Lookup("Joy.MsgPack::object_i64");
            s_object_u64 = (delegate* unmanaged[Cdecl]<ulong, ulong, ulong>)Lookup("Joy.MsgPack::object_u64");
            s_object_bool = (delegate* unmanaged[Cdecl]<ulong, ulong, int>)Lookup("Joy.MsgPack::object_bool");
            s_object_f64 = (delegate* unmanaged[Cdecl]<ulong, ulong, double>)Lookup("Joy.MsgPack::object_f64");
            s_test_pack_vector = (delegate* unmanaged[Cdecl]<byte*, int, int>)Lookup("Joy.MsgPack::test_pack_vector");

            s_inited = true;
        }

        private static void* Lookup(string name)
        {
            byte* p = (byte*)Marshal.StringToCoTaskMemUTF8(name);
            try
            {
                void* fn = s_lookup(p);
                if (fn == null) throw new EntryPointNotFoundException("Joy msgpack call not registered: " + name);
                return fn;
            }
            finally
            {
                Marshal.FreeCoTaskMem((IntPtr)p);
            }
        }

        internal static ulong PackerCreate() => s_packer_create();
        internal static void PackerDestroy(ulong h) => s_packer_destroy(h);
        internal static int PackerSize(ulong h) => s_packer_size(h);
        internal static int CopyPacked(ulong h, byte* dst, int cap) => s_copy_packed(h, dst, cap);

        internal static int PackNil(ulong h) => s_pack_nil(h);
        internal static int PackBool(ulong h, bool value) => s_pack_bool(h, value ? 1 : 0);
        internal static int PackInt(ulong h, int value) => s_pack_int(h, value);
        internal static int PackInt64(ulong h, long value) => s_pack_int64(h, value);
        internal static int PackUInt64(ulong h, ulong value) => s_pack_uint64(h, value);
        internal static int PackArray(ulong h, uint count) => s_pack_array(h, count);
        internal static int PackStrHeader(ulong h, uint len) => s_pack_str_header(h, len);
        internal static int PackStrBody(ulong h, byte* data, int len) => s_pack_str_body(h, data, len);
        internal static int PackBinHeader(ulong h, uint len) => s_pack_bin_header(h, len);
        internal static int PackBinBody(ulong h, byte* data, int len) => s_pack_bin_body(h, data, len);
        internal static int PackF64(ulong h, double value) => s_pack_f64(h, value);

        internal static ulong UnpackParse(byte* data, int len) => s_unpack_parse(data, len);
        internal static void UnpackDestroy(ulong h) => s_unpack_destroy(h);
        internal static ulong UnpackRoot(ulong h) => s_unpack_root(h);
        internal static int ObjectType(ulong doc, ulong node) => s_object_type(doc, node);
        internal static uint ArraySize(ulong doc, ulong node) => s_array_size(doc, node);
        internal static ulong ArrayAt(ulong doc, ulong node, uint index) => s_array_at(doc, node, index);
        internal static uint MapSize(ulong doc, ulong node) => s_map_size(doc, node);
        internal static ulong MapKeyAt(ulong doc, ulong node, uint index) => s_map_key_at(doc, node, index);
        internal static ulong MapValueAt(ulong doc, ulong node, uint index) => s_map_value_at(doc, node, index);
        internal static uint ValueBytesSize(ulong doc, ulong node) => s_value_bytes_size(doc, node);
        internal static int CopyValueBytes(ulong doc, ulong node, byte* dst, int cap) => s_copy_value_bytes(doc, node, dst, cap);
        internal static long ObjectI64(ulong doc, ulong node) => s_object_i64(doc, node);
        internal static ulong ObjectU64(ulong doc, ulong node) => s_object_u64(doc, node);
        internal static bool ObjectBool(ulong doc, ulong node) => s_object_bool(doc, node) != 0;
        internal static double ObjectF64(ulong doc, ulong node) => s_object_f64(doc, node);

        internal static byte[] TestPackVector()
        {
            int len = s_test_pack_vector(null, 0);
            if (len <= 0) throw new InvalidOperationException("Joy.MsgPack: native vector failed");
            byte[] bytes = new byte[len];
            int written;
            fixed (byte* p = bytes) written = s_test_pack_vector(p, len);
            if (written < 0) throw new InvalidOperationException("Joy.MsgPack: native vector copy failed");
            if (written != len) Array.Resize(ref bytes, written);
            return bytes;
        }
    }

    /// <summary>
    /// msgpack writer backed by joy_codec_msgpack_pack_* via MsgPackNative.
    /// int fields use pack_int (template-compatible); long fields use pack_int64.
    /// </summary>
    public sealed unsafe class MsgPackWriter : IDisposable
    {
        private ulong _handle;

        public MsgPackWriter()
        {
            _handle = MsgPackNative.PackerCreate();
            if (_handle == 0) throw new InvalidOperationException("Joy.MsgPack: packer create failed");
        }

        public byte[] ToArray()
        {
            EnsureOpen();
            int len = MsgPackNative.PackerSize(_handle);
            if (len < 0) throw new InvalidOperationException("Joy.MsgPack: packer size failed");
            byte[] bytes = new byte[len];
            if (len > 0)
            {
                int copied;
                fixed (byte* p = bytes) copied = MsgPackNative.CopyPacked(_handle, p, len);
                if (copied < 0) throw new InvalidOperationException("Joy.MsgPack: packer copy failed");
                if (copied != len) Array.Resize(ref bytes, copied);
            }
            return bytes;
        }

        public void WriteNil() => Check(MsgPackNative.PackNil(_handle));
        public void WriteBool(bool value) => Check(MsgPackNative.PackBool(_handle, value));
        public void WriteArrayHeader(int count) => Check(MsgPackNative.PackArray(_handle, (uint)Math.Max(0, count)));

        public void WriteInt(long value)
        {
            EnsureOpen();
            if (value >= int.MinValue && value <= int.MaxValue)
                Check(MsgPackNative.PackInt(_handle, (int)value));
            else
                Check(MsgPackNative.PackInt64(_handle, value));
        }

        public void WriteInt64(long value) => Check(MsgPackNative.PackInt64(_handle, value));

        public void WriteUInt(ulong value) => Check(MsgPackNative.PackUInt64(_handle, value));

        public void WriteString(string value)
        {
            EnsureOpen();
            byte[] bytes = value == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(value);
            Check(MsgPackNative.PackStrHeader(_handle, (uint)bytes.Length));
            if (bytes.Length == 0) return;
            fixed (byte* p = bytes) Check(MsgPackNative.PackStrBody(_handle, p, bytes.Length));
        }

        public void WriteBinary(byte[] value)
        {
            EnsureOpen();
            byte[] bytes = value ?? Array.Empty<byte>();
            Check(MsgPackNative.PackBinHeader(_handle, (uint)bytes.Length));
            if (bytes.Length == 0) return;
            fixed (byte* p = bytes) Check(MsgPackNative.PackBinBody(_handle, p, bytes.Length));
        }

        public void WriteFloat(double value) => Check(MsgPackNative.PackF64(_handle, value));

        public void Dispose()
        {
            if (_handle == 0) return;
            MsgPackNative.PackerDestroy(_handle);
            _handle = 0;
        }

        private void EnsureOpen()
        {
            if (_handle == 0) throw new ObjectDisposedException(nameof(MsgPackWriter));
        }

        private void Check(int rc)
        {
            EnsureOpen();
            if (rc != 0) throw new InvalidOperationException("Joy.MsgPack: pack failed (" + rc + ")");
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
    /// msgpack 解包器：通过 joy_codec_msgpack_unpack_* 解析，失败返回 null。
    /// </summary>
    public static unsafe class MsgPack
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

            ulong doc;
            fixed (byte* p = data) doc = MsgPackNative.UnpackParse(p, data.Length);
            if (doc == 0) return null;

            try
            {
                ulong root = MsgPackNative.UnpackRoot(doc);
                return root == 0 ? null : Read(doc, root, 0);
            }
            finally
            {
                MsgPackNative.UnpackDestroy(doc);
            }
        }

        private static MsgPackValue Read(ulong doc, ulong node, int depth)
        {
            if (depth > MaxDepth || node == 0) return null;

            int type = MsgPackNative.ObjectType(doc, node);
            switch (type)
            {
                case TypeNil:
                    return MsgPackValue.Nil();
                case TypeBool:
                    return MsgPackValue.FromBool(MsgPackNative.ObjectBool(doc, node));
                case TypePositive:
                    return MsgPackValue.FromInt(unchecked((long)MsgPackNative.ObjectU64(doc, node)));
                case TypeNegative:
                    return MsgPackValue.FromInt(MsgPackNative.ObjectI64(doc, node));
                case TypeFloat64:
                case TypeFloat32:
                    return MsgPackValue.FromFloat(MsgPackNative.ObjectF64(doc, node));
                case TypeStr:
                    return ReadBytes(doc, node, MsgPackValue.ValueKind.Str);
                case TypeBin:
                    return ReadBytes(doc, node, MsgPackValue.ValueKind.Binary);
                case TypeArray:
                    return ReadArray(doc, node, depth);
                case TypeMap:
                    return ReadMap(doc, node, depth);
                default:
                    return null;
            }
        }

        private static MsgPackValue ReadArray(ulong doc, ulong node, int depth)
        {
            uint size = MsgPackNative.ArraySize(doc, node);
            if (size > int.MaxValue) return null;
            var items = new List<MsgPackValue>((int)size);
            for (uint i = 0; i < size; i++)
            {
                MsgPackValue item = Read(doc, MsgPackNative.ArrayAt(doc, node, i), depth + 1);
                if (item == null) return null;
                items.Add(item);
            }
            return MsgPackValue.FromArray(items);
        }

        private static MsgPackValue ReadMap(ulong doc, ulong node, int depth)
        {
            uint size = MsgPackNative.MapSize(doc, node);
            if (size > int.MaxValue) return null;
            var pairs = new List<KeyValuePair<MsgPackValue, MsgPackValue>>((int)size);
            for (uint i = 0; i < size; i++)
            {
                MsgPackValue key = Read(doc, MsgPackNative.MapKeyAt(doc, node, i), depth + 1);
                MsgPackValue value = key == null ? null : Read(doc, MsgPackNative.MapValueAt(doc, node, i), depth + 1);
                if (key == null || value == null) return null;
                pairs.Add(new KeyValuePair<MsgPackValue, MsgPackValue>(key, value));
            }
            return MsgPackValue.FromMap(pairs);
        }

        private static MsgPackValue ReadBytes(ulong doc, ulong node, MsgPackValue.ValueKind kind)
        {
            uint size = MsgPackNative.ValueBytesSize(doc, node);
            if (size > int.MaxValue) return null;
            byte[] bytes = new byte[(int)size];
            if (bytes.Length > 0)
            {
                int copied;
                fixed (byte* p = bytes) copied = MsgPackNative.CopyValueBytes(doc, node, p, bytes.Length);
                if (copied < 0) return null;
            }
            return MsgPackValue.FromBytes(kind, bytes);
        }
    }
}
