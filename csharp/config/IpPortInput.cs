using System;
using System.Globalization;

namespace ProjectProxy2D.Config
{
    /// <summary>
    /// 网络设置页的纯文本校验与本机 IP 枚举：与场景控件解耦，便于独立测试。
    /// IPv4 输入规则留在业务层——控件只负责通用文本编辑，不内嵌 IP 语法。
    /// </summary>
    internal static class IpPortInput
    {
        /// <summary>允许输入过程中的前缀（"192." / "192.168.2."），完整地址要求四段且每段 0..255。</summary>
        public static bool IsIpv4Prefix(string text)
        {
            if (text.Length == 0) return true;
            string[] parts = text.Split('.');
            if (parts.Length > 4) return false;
            for (int i = 0; i < parts.Length; i++)
            {
                string octet = parts[i];
                // 末尾点是正在输入下一段，允许；中间空段（"1..2"）不允许。
                if (octet.Length == 0) return i == parts.Length - 1;
                if (octet.Length > 3) return false;
                if (!TryOctet(octet, out int value) || value > 255) return false;
            }
            return true;
        }

        public static bool IsIpv4Address(string text)
        {
            string[] parts = text.Split('.');
            if (parts.Length != 4) return false;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0 || parts[i].Length > 3) return false;
                if (!TryOctet(parts[i], out int value) || value > 255) return false;
            }
            return true;
        }

        public static bool IsPortPrefix(string text)
        {
            if (text.Length == 0 || text.Length > 5) return false;
            int value = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch < '0' || ch > '9') return false;
                value = value * 10 + (ch - '0');
            }
            return value <= 65535;
        }

        private static bool TryOctet(string s, out int value)
        {
            value = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch < '0' || ch > '9') return false;
                value = value * 10 + (ch - '0');
            }
            return true;
        }

        /// <summary>枚举本机 IP；无网卡时回退 127.0.0.1。</summary>
        public static int LocalIps(string[] outItems, int max)
        {
            int n = 0;
            try
            {
                int count = Sloth.Sys.Socket.GetLocalIpCount();
                for (int i = 0; i < count && n < max; i++)
                {
                    // JOY_MAX_IP = 127，这里按整个缓冲区容量取，避免长接口名被截断。
                    var item = Sloth.Sys.Socket.GetLocalIp(i, 128);
                    if (item.Ret <= 0 || string.IsNullOrEmpty(item.Buf)) continue;
                    outItems[n++] = item.Buf;
                }
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[settings] local ip lookup failed: " + ex.Message);
            }
            if (n == 0) { outItems[0] = "127.0.0.1"; n = 1; }
            return n;
        }

        public static int DigitOf(Input.InputFrame input)
        {
            for (int d = 0; d < 10; d++)
                if (input.GetKeyWasPressed(Input.Scancodes.DigitKey(d))) return d;
            return -1;
        }

        public static string Text(Sloth.R2d.ComboboxInput ci) =>
            Sloth.R2d.ComboboxInput.GetText(ci) ?? string.Empty;

        public static string Text(Sloth.R2d.Inputbox ti) =>
            Sloth.R2d.Inputbox.GetText(ti) ?? string.Empty;
    }
}
