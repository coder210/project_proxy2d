using LcgNum = Joy.Core.LcgNum;

namespace JoyGame.Numerics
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
            _native = Joy.Core.Lcg.RandomCreate(seed);
        }

        public ulong State
        {
            get => Joy.Core.Lcg.RandomGetState(_native);
            set => Joy.Core.Lcg.RandomSetState(_native, value);
        }

        public uint Next() => Joy.Core.Lcg.RandomNext(_native);

        public void Dispose()
        {
            if (_native == null) return;
            Joy.Core.Lcg.RandomDestroy(_native);
            _native = null;
        }
    }
}
