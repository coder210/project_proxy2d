namespace JoyGame.Runtime
{
    /// <summary>模板的 lcg_random_*：单 uint64 状态，next 取高 32 位。</summary>
    internal sealed class Lcg
    {
        private const ulong A = 6364136223846793005UL;
        private const ulong C = 1442695040888963407UL;

        public ulong State;

        public Lcg(ulong seed)
        {
            State = seed != 0 ? seed : 0x9e3779b97f4a7c15UL;
        }

        public uint Next()
        {
            State = unchecked(A * State + C);
            return (uint)(State >> 32);
        }
    }
}
