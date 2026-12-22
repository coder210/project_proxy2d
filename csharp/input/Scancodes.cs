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

        // 设置页捕获/显示常用的补充键（值与 SDL_Scancode 一致）
        public const int B = 5;
        public const int C = 6;
        public const int E = 8;
        public const int F = 9;
        public const int G = 10;
        public const int H = 11;
        public const int I = 12;
        public const int K = 14;
        public const int L = 15;
        public const int M = 16;
        public const int N = 17;
        public const int O = 18;
        public const int P = 19;
        public const int Q = 20;
        public const int T = 23;
        public const int U = 24;
        public const int V = 25;
        public const int X = 27;
        public const int Y = 28;
        public const int Z = 29;
        public const int Tab = 43;
        public const int Minus = 45;
        public const int EqualsKey = 46;
        public const int Comma = 54;
        public const int Slash = 56;
        public const int CapsLock = 57;
        public const int LeftCtrl = 224;
        public const int LeftShift = 225;
        public const int LeftAlt = 226;
        public const int RightCtrl = 228;
        public const int RightShift = 229;
        public const int RightAlt = 230;

        /// <summary>设置页显示用名称；当前 slothlite 未开放 SDL_GetScancodeName，这里只做展示映射。</summary>
        public static string Name(int scancode)
        {
            switch (scancode)
            {
                case A: return "A";
                case B: return "B";
                case C: return "C";
                case D: return "D";
                case E: return "E";
                case F: return "F";
                case G: return "G";
                case H: return "H";
                case I: return "I";
                case J: return "J";
                case K: return "K";
                case L: return "L";
                case M: return "M";
                case N: return "N";
                case O: return "O";
                case P: return "P";
                case Q: return "Q";
                case R: return "R";
                case S: return "S";
                case T: return "T";
                case U: return "U";
                case V: return "V";
                case W: return "W";
                case X: return "X";
                case Y: return "Y";
                case Z: return "Z";
                case Return: return "回车";
                case Escape: return "Esc";
                case Backspace: return "退格";
                case Tab: return "Tab";
                case Space: return "空格";
                case Minus: return "-";
                case EqualsKey: return "=";
                case Comma: return ",";
                case Period: return ".";
                case Slash: return "/";
                case CapsLock: return "CapsLock";
                case LeftCtrl: return "左Ctrl";
                case LeftShift: return "左Shift";
                case LeftAlt: return "左Alt";
                case RightCtrl: return "右Ctrl";
                case RightShift: return "右Shift";
                case RightAlt: return "右Alt";
                case AcBack: return "返回键";
                case Right: return "→";
                case Left: return "←";
                case Down: return "↓";
                case Up: return "↑";
                case F1: return "F1";
            }
            if (scancode >= Num1 && scancode <= Num9) return (scancode - Num1 + 1).ToString();
            if (scancode == Num0) return "0";
            return "Key(" + scancode + ")";
        }
    }
}
