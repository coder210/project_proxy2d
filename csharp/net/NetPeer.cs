using System;

namespace JoyGame.Net
{
    /// <summary>服务端类型，值对齐 joy jtypes.h 的 joy_net_server_type。</summary>
    public enum NetServerType
    {
        Kcp = 0,
        Tcp = 1,
        WebSocket = 2,
    }

    /// <summary>客户端类型，值对齐 joy jtypes.h 的 joy_net_client_type。</summary>
    public enum NetClientType
    {
        Tcp = 0,
        Kcp = 1,
        WebSocket = 2,
    }

    /// <summary>网络事件类型，值对齐 joy_net_event_type_k。</summary>
    public enum NetEventType
    {
        Connected = 0x1,
        Disconnected = 0x2,
        Message = 0x3,
    }

    /// <summary>轮询到的单条网络事件（消息载荷已拷贝成 byte[]）。</summary>
    public sealed class NetEvent
    {
        public NetEventType Type;
        public int Conv;
        public byte[] Data;
    }

    /// <summary>
    /// 服务端封装（joy_net_netserver_*）。发送走 NetExt 的字节流桥，
    /// 因为 IDL 生成的 string 参数会被 UTF-8 重新编码而破坏 msgpack 载荷。
    /// </summary>
    public sealed class NetServer : IDisposable
    {
        private Joy.Api.Netserver _handle;
        private Joy.Api.NetMessage _message;
        private byte[] _buffer = new byte[4096];
        private bool _disposed;

        internal NetServer(Joy.Api.Netserver handle)
        {
            _handle = handle ?? throw new ArgumentNullException(nameof(handle));
            _message = Joy.Api.Bindings.NetmessageCreate();
        }

        public int ConnectionCount =>
            _handle == null ? 0 : Joy.Api.Bindings.NetserverConnectionCount(_handle);

        public void Update()
        {
            if (_handle == null) return;
            Joy.Api.Bindings.NetserverUpdate(_handle);
        }

        /// <summary>轮询一条事件；没有事件返回 false（对应模板 while (poll) 循环）。</summary>
        public bool Poll(out NetEvent ev)
        {
            ev = null;
            if (_handle == null || _message == null) return false;
            if (!Joy.Api.Bindings.NetserverPollMessage(_handle, _message)) return false;

            int type = Joy.Api.Bindings.NetmessageGetType(_message);
            int conv = Joy.Api.Bindings.NetmessageGetConv(_message);
            byte[] data = CopyPayload();

            Joy.Api.Bindings.NetmessageFreeData(_message);

            ev = new NetEvent
            {
                Type = (NetEventType)type,
                Conv = conv,
                Data = data,
            };
            return true;
        }

        public void Send(int conv, byte[] data)
        {
            if (_handle == null || data == null || data.Length == 0) return;
            Joy.Api.NetExt.SendServer(_handle, conv, data);
        }

        public void Broadcast(byte[] data)
        {
            if (_handle == null || data == null || data.Length == 0) return;
            Joy.Api.NetExt.Broadcast(_handle, data);
        }

        public void Offline(int conv)
        {
            if (_handle == null) return;
            Joy.Api.Bindings.NetserverOffline(_handle, conv);
        }

        private byte[] CopyPayload()
        {
            int len = Joy.Api.Bindings.NetmessageGetLen(_message);
            if (len <= 0) return null;
            if (_buffer.Length < len) _buffer = new byte[len];

            int n = Joy.Api.NetExt.CopyMessageData(_message, _buffer);
            if (n <= 0) return null;
            int copy = Math.Min(n, _buffer.Length);
            var data = new byte[copy];
            Array.Copy(_buffer, data, copy);
            return data;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_handle != null)
            {
                // 句柄由 joy_obj 注册并带析构器；显式 destroy 后必须抑制生成类的终结器，
                // 否则 GC 时 Release 会再次释放同一指针（double free）。
                Joy.Api.Bindings.NetserverDestroy(_handle);
                GC.SuppressFinalize(_handle);
                _handle = null;
            }
            if (_message != null)
            {
                Joy.Api.Bindings.NetmessageDestroy(_message);
                GC.SuppressFinalize(_message);
                _message = null;
            }
        }
    }

    /// <summary>客户端封装（joy_net_netclient_*）。</summary>
    public sealed class NetClient : IDisposable
    {
        private Joy.Api.Netclient _handle;
        private Joy.Api.NetMessage _message;
        private byte[] _buffer = new byte[4096];
        private bool _disposed;

        internal NetClient(Joy.Api.Netclient handle)
        {
            _handle = handle ?? throw new ArgumentNullException(nameof(handle));
            _message = Joy.Api.Bindings.NetmessageCreate();
        }

        public void Update()
        {
            if (_handle == null) return;
            Joy.Api.Bindings.NetclientUpdate(_handle);
        }

        public bool Poll(out NetEvent ev)
        {
            ev = null;
            if (_handle == null || _message == null) return false;
            if (!Joy.Api.Bindings.NetclientPollMessage(_handle, _message)) return false;

            int type = Joy.Api.Bindings.NetmessageGetType(_message);
            int conv = Joy.Api.Bindings.NetmessageGetConv(_message);
            byte[] data = CopyPayload();

            Joy.Api.Bindings.NetmessageFreeData(_message);

            ev = new NetEvent
            {
                Type = (NetEventType)type,
                Conv = conv,
                Data = data,
            };
            return true;
        }

        /// <summary>发送二进制载荷；返回发送长度，失败 -1。</summary>
        public int Send(byte[] data)
        {
            if (_handle == null || data == null || data.Length == 0) return -1;
            return Joy.Api.NetExt.SendClient(_handle, data);
        }

        private byte[] CopyPayload()
        {
            int len = Joy.Api.Bindings.NetmessageGetLen(_message);
            if (len <= 0) return null;
            if (_buffer.Length < len) _buffer = new byte[len];

            int n = Joy.Api.NetExt.CopyMessageData(_message, _buffer);
            if (n <= 0) return null;
            int copy = Math.Min(n, _buffer.Length);
            var data = new byte[copy];
            Array.Copy(_buffer, data, copy);
            return data;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_handle != null)
            {
                Joy.Api.Bindings.NetclientDestroy(_handle);
                GC.SuppressFinalize(_handle);
                _handle = null;
            }
            if (_message != null)
            {
                Joy.Api.Bindings.NetmessageDestroy(_message);
                GC.SuppressFinalize(_message);
                _message = null;
            }
        }
    }

    /// <summary>
    /// 建链工厂（模板 netserver_create / netclient_create）。
    /// 失败返回 null 而不是抛异常：调用方按模板的 null 判断处理。
    /// </summary>
    public static class NetFactory
    {
        public static NetServer CreateServer(NetServerType type, string ip, int port)
        {
            try
            {
                return new NetServer(Joy.Api.Bindings.NetserverCreate((int)type, ip ?? "0.0.0.0", port));
            }
            catch (Exception ex)
            {
                Joy.Host.log("[net] server create failed: " + ex.Message);
                return null;
            }
        }

        public static NetClient CreateClient(NetClientType type, string host, int port)
        {
            try
            {
                return new NetClient(Joy.Api.Bindings.NetclientCreate((int)type, host ?? "127.0.0.1", port));
            }
            catch (Exception ex)
            {
                Joy.Host.log("[net] client create failed: " + ex.Message);
                return null;
            }
        }
    }
}
