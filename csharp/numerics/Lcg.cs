using LcgNum = Sloth.Core.LcgNum;

namespace ProjectProxy2D.Numerics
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
            _native = Sloth.Core.Lcg.RandomCreate(seed);
        }

        public ulong State
        {
            get => Sloth.Core.Lcg.RandomGetState(_native);
            set => Sloth.Core.Lcg.RandomSetState(_native, value);
        }

        public uint Next() => Sloth.Core.Lcg.RandomNext(_native);

        public void Dispose()
        {
            if (_native == null) return;
            Sloth.Core.Lcg.RandomDestroy(_native);
            _native = null;
        }
    }
}
