using Joy.Api;

namespace JoyGame.Runtime
{
    /// <summary>
    /// joy LcgRandom 的薄封装：算法与状态全部在 joy 侧，C# 只保留
    /// State / Next 两个调用形状，避免帧同步业务代码感知句柄类型。
    /// </summary>
    internal sealed class Lcg : System.IDisposable
    {
        private LcgNum _native;

        public Lcg(ulong seed)
        {
            _native = Bindings.LcgRandomCreate(seed);
        }

        public ulong State
        {
            get => Bindings.LcgRandomGetState(_native);
            set => Bindings.LcgRandomSetState(_native, value);
        }

        public uint Next() => Bindings.LcgRandomNext(_native);

        public void Dispose()
        {
            if (_native == null) return;
            Bindings.LcgRandomDestroy(_native);
            _native = null;
        }
    }
}
