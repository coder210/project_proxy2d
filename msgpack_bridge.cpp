// C# <-> Joy msgpack bridge.
//
// The IDL generator excludes joy_codec_msgpack_* (void*, callback, opaque
// objects). This file registers a small internal-call bridge so the managed
// protocol can use the native msgpack implementation instead of hand-writing
// bytes in C#. The template project is not modified.

#include <cstdint>
#include <cstring>
#include <vector>

#include <msgpack/object.h>
#include <msgpack/pack.h>
#include <joy/joy.h>

#include "third_party/joy/modules/cs/joy_csharp.h"

namespace
{
        struct PackerWrap
        {
                std::vector<uint8_t> bytes;
                joy_msgpack_packer_t pk;
        };

        struct UnpackWrap
        {
                std::vector<char> input;
                joy_msgpack_unpacked_t unpacked;
        };

        int write_bytes(void* data, const char* buf, size_t len)
        {
                PackerWrap* w = static_cast<PackerWrap*>(data);
                if (!w || len == 0) return 0;
                if (!buf) return -1;
                const uint8_t* first = reinterpret_cast<const uint8_t*>(buf);
                w->bytes.insert(w->bytes.end(), first, first + len);
                return 0;
        }

        PackerWrap* as_packer(uint64_t h)
        {
                return h ? reinterpret_cast<PackerWrap*>(static_cast<uintptr_t>(h)) : nullptr;
        }

        UnpackWrap* as_unpack(uint64_t h)
        {
                return h ? reinterpret_cast<UnpackWrap*>(static_cast<uintptr_t>(h)) : nullptr;
        }

        const msgpack_object* as_object(uint64_t node)
        {
                return node ? reinterpret_cast<const msgpack_object*>(static_cast<uintptr_t>(node)) : nullptr;
        }

        uint64_t handle_of(const void* p)
        {
                return static_cast<uint64_t>(reinterpret_cast<uintptr_t>(p));
        }

        msgpack_packer as_msgpack_packer(joy_msgpack_packer_t* pk)
        {
                msgpack_packer p;
                p.data = pk->data;
                p.callback = reinterpret_cast<msgpack_packer_write>(pk->callback);
                return p;
        }

        int32_t copy_out(const std::vector<uint8_t>& src, uint8_t* out, int32_t cap)
        {
                int32_t len = static_cast<int32_t>(src.size());
                if (out && cap > 0 && len > 0)
                {
                        int32_t n = len < cap ? len : cap;
                        std::memcpy(out, src.data(), static_cast<size_t>(n));
                }
                return len;
        }

        extern "C"
        {
                uint64_t p2d_packer_create(void)
                {
                        PackerWrap* w = new PackerWrap();
                        joy_codec_msgpack_packer_init(&w->pk, w, write_bytes);
                        return handle_of(w);
                }

                void p2d_packer_destroy(uint64_t h)
                {
                        delete as_packer(h);
                }

                int32_t p2d_packer_size(uint64_t h)
                {
                        PackerWrap* w = as_packer(h);
                        return w ? static_cast<int32_t>(w->bytes.size()) : -1;
                }

                int32_t p2d_copy_packed(uint64_t h, uint8_t* out, int32_t cap)
                {
                        PackerWrap* w = as_packer(h);
                        return w ? copy_out(w->bytes, out, cap) : -1;
                }

                int32_t p2d_pack_nil(uint64_t h)
                {
                        PackerWrap* w = as_packer(h);
                        return w ? joy_codec_msgpack_pack_nil(&w->pk) : -1;
                }

                int32_t p2d_pack_bool(uint64_t h, int32_t value)
                {
                        PackerWrap* w = as_packer(h);
                        if (!w) return -1;
                        msgpack_packer p = as_msgpack_packer(&w->pk);
                        return value ? msgpack_pack_true(&p) : msgpack_pack_false(&p);
                }

                int32_t p2d_pack_int(uint64_t h, int32_t value)
                {
                        PackerWrap* w = as_packer(h);
                        return w ? joy_codec_msgpack_pack_int(&w->pk, value) : -1;
                }

                int32_t p2d_pack_int64(uint64_t h, int64_t value)
                {
                        PackerWrap* w = as_packer(h);
                        return w ? joy_codec_msgpack_pack_int64(&w->pk, value) : -1;
                }

                int32_t p2d_pack_uint64(uint64_t h, uint64_t value)
                {
                        PackerWrap* w = as_packer(h);
                        return w ? joy_codec_msgpack_pack_uint64(&w->pk, value) : -1;
                }

                int32_t p2d_pack_array(uint64_t h, uint32_t count)
                {
                        PackerWrap* w = as_packer(h);
                        return w ? joy_codec_msgpack_pack_array(&w->pk, static_cast<size_t>(count)) : -1;
                }

                int32_t p2d_pack_str_header(uint64_t h, uint32_t len)
                {
                        PackerWrap* w = as_packer(h);
                        return w ? joy_codec_msgpack_pack_str(&w->pk, static_cast<size_t>(len)) : -1;
                }

                int32_t p2d_pack_str_body(uint64_t h, const uint8_t* data, int32_t len)
                {
                        PackerWrap* w = as_packer(h);
                        if (!w || len < 0) return -1;
                        if (len == 0) return 0;
                        if (!data) return -1;
                        return joy_codec_msgpack_pack_str_body(&w->pk, data, static_cast<size_t>(len));
                }

                int32_t p2d_pack_bin_header(uint64_t h, uint32_t len)
                {
                        PackerWrap* w = as_packer(h);
                        if (!w) return -1;
                        msgpack_packer p = as_msgpack_packer(&w->pk);
                        return msgpack_pack_bin(&p, static_cast<size_t>(len));
                }

                int32_t p2d_pack_bin_body(uint64_t h, const uint8_t* data, int32_t len)
                {
                        PackerWrap* w = as_packer(h);
                        if (!w || len < 0) return -1;
                        if (len == 0) return 0;
                        if (!data) return -1;
                        msgpack_packer p = as_msgpack_packer(&w->pk);
                        return msgpack_pack_bin_body(&p, data, static_cast<size_t>(len));
                }

                int32_t p2d_pack_f64(uint64_t h, double value)
                {
                        PackerWrap* w = as_packer(h);
                        if (!w) return -1;
                        msgpack_packer p = as_msgpack_packer(&w->pk);
                        return msgpack_pack_double(&p, value);
                }

                uint64_t p2d_unpack_parse(const uint8_t* data, int32_t len)
                {
                        if (!data || len <= 0) return 0;
                        UnpackWrap* w = new UnpackWrap();
                        w->input.assign(reinterpret_cast<const char*>(data),
                                        reinterpret_cast<const char*>(data) + len);
                        joy_codec_msgpack_unpacked_init(&w->unpacked);
                        size_t off = 0;
                        int ret = joy_codec_msgpack_unpack_next(&w->unpacked, w->input.data(),
                                                                w->input.size(), &off);
                        if (ret <= 0 || !w->unpacked.data)
                        {
                                joy_codec_msgpack_unpacked_destroy(&w->unpacked);
                                delete w;
                                return 0;
                        }
                        return handle_of(w);
                }

                void p2d_unpack_destroy(uint64_t h)
                {
                        UnpackWrap* w = as_unpack(h);
                        if (!w) return;
                        joy_codec_msgpack_unpacked_destroy(&w->unpacked);
                        delete w;
                }

                uint64_t p2d_unpack_root(uint64_t h)
                {
                        UnpackWrap* w = as_unpack(h);
                        return w ? handle_of(w->unpacked.data) : 0;
                }

                int32_t p2d_object_type(uint64_t h, uint64_t node)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        return o ? static_cast<int32_t>(o->type) : 0;
                }

                uint32_t p2d_array_size(uint64_t h, uint64_t node)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        if (!o || o->type != MSGPACK_OBJECT_ARRAY) return 0;
                        return static_cast<uint32_t>(o->via.array.size);
                }

                uint64_t p2d_array_at(uint64_t h, uint64_t node, uint32_t index)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        if (!o || o->type != MSGPACK_OBJECT_ARRAY || index >= o->via.array.size) return 0;
                        return handle_of(&o->via.array.ptr[index]);
                }

                uint32_t p2d_map_size(uint64_t h, uint64_t node)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        if (!o || o->type != MSGPACK_OBJECT_MAP) return 0;
                        return static_cast<uint32_t>(o->via.map.size);
                }

                uint64_t p2d_map_key_at(uint64_t h, uint64_t node, uint32_t index)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        if (!o || o->type != MSGPACK_OBJECT_MAP || index >= o->via.map.size) return 0;
                        return handle_of(&o->via.map.ptr[index].key);
                }

                uint64_t p2d_map_value_at(uint64_t h, uint64_t node, uint32_t index)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        if (!o || o->type != MSGPACK_OBJECT_MAP || index >= o->via.map.size) return 0;
                        return handle_of(&o->via.map.ptr[index].val);
                }

                uint32_t p2d_value_bytes_size(uint64_t h, uint64_t node)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        if (!o) return 0;
                        if (o->type == MSGPACK_OBJECT_STR) return static_cast<uint32_t>(o->via.str.size);
                        if (o->type == MSGPACK_OBJECT_BIN) return static_cast<uint32_t>(o->via.bin.size);
                        return 0;
                }

                int32_t p2d_copy_value_bytes(uint64_t h, uint64_t node, uint8_t* out, int32_t cap)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        if (!o) return -1;
                        const char* src = nullptr;
                        uint32_t size = 0;
                        if (o->type == MSGPACK_OBJECT_STR)
                        {
                                src = o->via.str.ptr;
                                size = static_cast<uint32_t>(o->via.str.size);
                        }
                        else if (o->type == MSGPACK_OBJECT_BIN)
                        {
                                src = o->via.bin.ptr;
                                size = static_cast<uint32_t>(o->via.bin.size);
                        }
                        else
                        {
                                return -1;
                        }
                        if (out && cap > 0 && size > 0 && src)
                        {
                                int32_t n = static_cast<int32_t>(size < static_cast<uint32_t>(cap)
                                                                     ? size : static_cast<uint32_t>(cap));
                                std::memcpy(out, src, static_cast<size_t>(n));
                        }
                        return static_cast<int32_t>(size);
                }

                int64_t p2d_object_i64(uint64_t h, uint64_t node)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        return o ? o->via.i64 : 0;
                }

                uint64_t p2d_object_u64(uint64_t h, uint64_t node)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        return o ? o->via.u64 : 0;
                }

                int32_t p2d_object_bool(uint64_t h, uint64_t node)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        return o && o->via.boolean ? 1 : 0;
                }

                double p2d_object_f64(uint64_t h, uint64_t node)
                {
                        (void)h;
                        const msgpack_object* o = as_object(node);
                        return o ? o->via.f64 : 0.0;
                }

                // Fixed C2S join vector, identical to template pack_c2s(1, 0x1234567890, -5, 0, 0, 7).
                int32_t p2d_test_pack_vector(uint8_t* out, int32_t cap)
                {
                        PackerWrap w;
                        joy_codec_msgpack_packer_init(&w.pk, &w, write_bytes);
                        joy_codec_msgpack_pack_array(&w.pk, 2);
                        joy_codec_msgpack_pack_int(&w.pk, 1);
                        joy_codec_msgpack_pack_array(&w.pk, 3);
                        joy_codec_msgpack_pack_int64(&w.pk, 0x1234567890LL);
                        joy_codec_msgpack_pack_int64(&w.pk, -5);
                        joy_codec_msgpack_pack_int(&w.pk, 7);
                        return copy_out(w.bytes, out, cap);
                }
        }
}

extern "C" void csopen_proxy2d_msgpack(void)
{
        csx_register_internal_call("Joy.MsgPack::packer_create", (const void*)p2d_packer_create);
        csx_register_internal_call("Joy.MsgPack::packer_destroy", (const void*)p2d_packer_destroy);
        csx_register_internal_call("Joy.MsgPack::packer_size", (const void*)p2d_packer_size);
        csx_register_internal_call("Joy.MsgPack::copy_packed", (const void*)p2d_copy_packed);

        csx_register_internal_call("Joy.MsgPack::pack_nil", (const void*)p2d_pack_nil);
        csx_register_internal_call("Joy.MsgPack::pack_bool", (const void*)p2d_pack_bool);
        csx_register_internal_call("Joy.MsgPack::pack_int", (const void*)p2d_pack_int);
        csx_register_internal_call("Joy.MsgPack::pack_int64", (const void*)p2d_pack_int64);
        csx_register_internal_call("Joy.MsgPack::pack_uint64", (const void*)p2d_pack_uint64);
        csx_register_internal_call("Joy.MsgPack::pack_array", (const void*)p2d_pack_array);
        csx_register_internal_call("Joy.MsgPack::pack_str_header", (const void*)p2d_pack_str_header);
        csx_register_internal_call("Joy.MsgPack::pack_str_body", (const void*)p2d_pack_str_body);
        csx_register_internal_call("Joy.MsgPack::pack_bin_header", (const void*)p2d_pack_bin_header);
        csx_register_internal_call("Joy.MsgPack::pack_bin_body", (const void*)p2d_pack_bin_body);
        csx_register_internal_call("Joy.MsgPack::pack_f64", (const void*)p2d_pack_f64);

        csx_register_internal_call("Joy.MsgPack::unpack_parse", (const void*)p2d_unpack_parse);
        csx_register_internal_call("Joy.MsgPack::unpack_destroy", (const void*)p2d_unpack_destroy);
        csx_register_internal_call("Joy.MsgPack::unpack_root", (const void*)p2d_unpack_root);
        csx_register_internal_call("Joy.MsgPack::object_type", (const void*)p2d_object_type);
        csx_register_internal_call("Joy.MsgPack::array_size", (const void*)p2d_array_size);
        csx_register_internal_call("Joy.MsgPack::array_at", (const void*)p2d_array_at);
        csx_register_internal_call("Joy.MsgPack::map_size", (const void*)p2d_map_size);
        csx_register_internal_call("Joy.MsgPack::map_key_at", (const void*)p2d_map_key_at);
        csx_register_internal_call("Joy.MsgPack::map_value_at", (const void*)p2d_map_value_at);
        csx_register_internal_call("Joy.MsgPack::value_bytes_size", (const void*)p2d_value_bytes_size);
        csx_register_internal_call("Joy.MsgPack::copy_value_bytes", (const void*)p2d_copy_value_bytes);
        csx_register_internal_call("Joy.MsgPack::object_i64", (const void*)p2d_object_i64);
        csx_register_internal_call("Joy.MsgPack::object_u64", (const void*)p2d_object_u64);
        csx_register_internal_call("Joy.MsgPack::object_bool", (const void*)p2d_object_bool);
        csx_register_internal_call("Joy.MsgPack::object_f64", (const void*)p2d_object_f64);
        csx_register_internal_call("Joy.MsgPack::test_pack_vector", (const void*)p2d_test_pack_vector);
}
