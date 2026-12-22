// SDL3 scancode 常用键（值与 SDL_Scancode 枚举一致，C 侧直接透传）
namespace ProjectProxy2D.Input
{
    internal static class Scancodes
    {
        public const int A = 4;
        public const int D = 7;
        public const int J = 13;
        public const int R = 21;
        public const int S = 22;
        public const int W = 26;
        public const int Num1 = 30;
        public const int Num2 = 31;
        public const int Num3 = 32;
        public const int Num4 = 33;
        public const int Num5 = 34;
        public const int Num6 = 35;
        public const int Num7 = 36;
        public const int Num8 = 37;
        public const int Num9 = 38;
        public const int Num0 = 39;

        /// <summary>数字 0-9 → SDL scancode：1..9 是 30..38，0 单独在 39。</summary>
        public static int DigitKey(int digit)
        {
            return digit == 0 ? Num0 : Num1 + digit - 1;
        }
        public const int Return = 40;
        public const int Escape = 41;
        public const int Backspace = 42;
        public const int Space = 44;
        public const int F1 = 58;
        public const int Period = 55;
        public const int Right = 79;
        public const int Left = 80;
        public const int Down = 81;
        public const int Up = 82;
        public const int AcBack = 282;   // SDL_SCANCODE_AC_BACK（安卓返回键）
    }
}
