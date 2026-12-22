using System;
using NetMessage = Sloth.Net.NetMessage;
using Netclient = Sloth.Net.Netclient;
using Netserver = Sloth.Net.Netserver;

namespace ProjectProxy2D.Net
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
    /// 服务端封装（joy_net_netserver_*）。收发均走 IDL 生成 API：
    /// 发送参数用 byteArrayIn 标注，消息拷贝用 byteArrayOut 标注。
    /// </summary>
    public sealed class NetServer : IDisposable
    {
        private Sloth.Net.Netserver _handle;
        private Sloth.Net.NetMessage _message;
        private bool _disposed;

        internal NetServer(Sloth.Net.Netserver handle)
        {
            _handle = handle ?? throw new ArgumentNullException(nameof(handle));
            _message = Sloth.Net.Net.NetmessageCreate();
        }

        public int ConnectionCount =>
            _handle == null ? 0 : Sloth.Net.Netserver.ConnectionCount(_handle);

        public void Update()
        {
            if (_handle == null) return;
            Sloth.Net.Netserver.Update(_handle);
        }

        /// <summary>轮询一条事件；没有事件返回 false（对应模板 while (poll) 循环）。</summary>
        public bool Poll(out NetEvent ev)
        {
            ev = null;
            if (_handle == null || _message == null) return false;
            if (!Sloth.Net.Netserver.PollMessage(_handle, _message)) return false;

            int type = Sloth.Net.Net.NetmessageGetType(_message);
            int conv = Sloth.Net.Net.NetmessageGetConv(_message);
            byte[] data = CopyPayload();

            Sloth.Net.Net.NetmessageFreeData(_message);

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
            Sloth.Net.Netserver.Send(_handle, conv, data);
        }

        public void Broadcast(byte[] data)
        {
            if (_handle == null || data == null || data.Length == 0) return;
            Sloth.Net.Netserver.Broadcast(_handle, data);
        }

        public void Offline(int conv)
        {
            if (_handle == null) return;
            Sloth.Net.Netserver.Offline(_handle, conv);
        }

        private byte[] CopyPayload()
        {
            int len = Sloth.Net.Net.NetmessageGetLen(_message);
            if (len <= 0) return null;
            var copied = Sloth.Net.Net.NetmessageCopyData(_message, (ulong)len);
            return copied.Ret > 0 ? copied.Buf : null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_handle != null)
            {
                // 句柄由 joy_obj 注册并带析构器；显式 destroy 后必须抑制生成类的终结器，
                // 否则 GC 时 Release 会再次释放同一指针（double free）。
                Sloth.Net.Netserver.Destroy(_handle);
                GC.SuppressFinalize(_handle);
                _handle = null;
            }
            if (_message != null)
            {
                Sloth.Net.Net.NetmessageDestroy(_message);
                GC.SuppressFinalize(_message);
                _message = null;
            }
        }
    }

    /// <summary>客户端封装（joy_net_netclient_*）。</summary>
    public sealed class NetClient : IDisposable
    {
        private Sloth.Net.Netclient _handle;
        private Sloth.Net.NetMessage _message;
        private bool _disposed;

        internal NetClient(Sloth.Net.Netclient handle)
        {
            _handle = handle ?? throw new ArgumentNullException(nameof(handle));
            _message = Sloth.Net.Net.NetmessageCreate();
        }

        public void Update()
        {
            if (_handle == null) return;
            Sloth.Net.Netclient.Update(_handle);
        }

        public bool Poll(out NetEvent ev)
        {
            ev = null;
            if (_handle == null || _message == null) return false;
            if (!Sloth.Net.Netclient.PollMessage(_handle, _message)) return false;

            int type = Sloth.Net.Net.NetmessageGetType(_message);
            int conv = Sloth.Net.Net.NetmessageGetConv(_message);
            byte[] data = CopyPayload();

            Sloth.Net.Net.NetmessageFreeData(_message);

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
            return Sloth.Net.Netclient.Send(_handle, data);
        }

        private byte[] CopyPayload()
        {
            int len = Sloth.Net.Net.NetmessageGetLen(_message);
            if (len <= 0) return null;
            var copied = Sloth.Net.Net.NetmessageCopyData(_message, (ulong)len);
            return copied.Ret > 0 ? copied.Buf : null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_handle != null)
            {
                Sloth.Net.Netclient.Destroy(_handle);
                GC.SuppressFinalize(_handle);
                _handle = null;
            }
            if (_message != null)
            {
                Sloth.Net.Net.NetmessageDestroy(_message);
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
                return new NetServer(Sloth.Net.Netserver.Create((int)type, ip ?? "0.0.0.0", port));
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[net] server create failed: " + ex.Message);
                return null;
            }
        }

        public static NetClient CreateClient(NetClientType type, string host, int port)
        {
            try
            {
                return new NetClient(Sloth.Net.Netclient.Create((int)type, host ?? "127.0.0.1", port));
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[net] client create failed: " + ex.Message);
                return null;
            }
        }
    }
}
