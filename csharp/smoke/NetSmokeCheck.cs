using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

using ProjectProxy2D.Net;

namespace ProjectProxy2D.Smoke
{
    /// <summary>
    /// 网络底层自检（只在 --net-smoke 下运行）：
    ///   1) msgpack 编解码往返；
    ///   2) 协议 C2S / S2C loading / command 的打包解包往返；
    ///   3) 状态指纹与模板公式逐字节一致；
    ///   4) 真实 WebSocket 回环：客户端连服务端、收 CONNECTED、互发消息；
    ///   5) joy sys UDP 回环：bind / sendto / Sloth.Sys.Socket.Recvfrom（局域网发现用的同一套 API）。
    /// </summary>
    internal static class NetSmokeCheck
    {
        internal static bool Passed { get; private set; }
        internal static string Detail { get; private set; } = "not-run";

        // 模板公式 MD5("1:0:0,2:10:20,")
        private const string ChecksumVector = "22f16b98ad50f7500ed405e024ba013d";

        internal static void Run()
        {
            string stage = "init";
            try
            {
                stage = "msgpack";
                if (!CheckMsgPack(out string mpDetail)) { Fail(stage, mpDetail); return; }

                stage = "protocol";
                if (!CheckProtocol(out string protoDetail)) { Fail(stage, protoDetail); return; }

                stage = "checksum";
                if (!CheckChecksum(out string sumDetail)) { Fail(stage, sumDetail); return; }

                stage = "loopback";
                if (!CheckLoopback(out string loopDetail)) { Fail(stage, loopDetail); return; }

                stage = "lan-udp";
                if (!CheckLanUdp(out string lanDetail)) { Fail(stage, lanDetail); return; }

                Passed = true;
                Detail = "msgpack=" + mpDetail + " proto=" + protoDetail +
                         " sum=" + sumDetail + " loopback=" + loopDetail +
                         " lan=" + lanDetail;
                Sloth.Host.log("[net-smoke] PASS " + Detail);
            }
            catch (Exception ex)
            {
                Fail(stage, ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void Fail(string stage, string detail)
        {
            Passed = false;
            Detail = stage + ": " + detail;
            Sloth.Host.log("[net-smoke] FAIL " + Detail);
            Sloth.Host.set_exit_code(1);
        }

        // ============================================================
        // msgpack
        // ============================================================
        private static bool CheckMsgPack(out string detail)
        {
            using var w = new MsgPackWriter();
            w.WriteArrayHeader(6);
            w.WriteInt(-1);
            w.WriteInt(-300);
            w.WriteInt(70000);
            w.WriteInt(4294967296L);
            w.WriteString("abc");
            w.WriteNil();

            MsgPackValue v = MsgPack.Parse(w.ToArray());
            bool roundtrip = v != null && v.IsArray && v.Count == 6
                             && v.At(0).AsInt() == -1
                             && v.At(1).AsInt() == -300
                             && v.At(2).AsInt() == 70000
                             && v.At(3).AsInt() == 4294967296L
                             && v.At(4).AsString() == "abc"
                             && v.At(5).IsNil;

            // Cross-language vector: native C++ pack vs managed protocol pack.
            byte[] native = MsgPackNative.TestPackVector();
            byte[] managed = Protocol.PackC2S(Protocol.CmdPlayerJoin,
                                              0x1234567890L, -5L, 0, 0, 7);
            bool vector = native.Length == managed.Length;
            for (int i = 0; vector && i < native.Length; i++)
                vector = native[i] == managed[i];

            MsgPackValue nv = MsgPack.Parse(native);
            vector = vector && nv != null && nv.IsArray && nv.Count == 2
                     && nv.At(0).AsInt() == Protocol.CmdPlayerJoin
                     && nv.At(1).IsArray && nv.At(1).Count == 3
                     && nv.At(1).At(0).AsInt() == 0x1234567890L
                     && nv.At(1).At(1).AsInt() == -5
                     && nv.At(1).At(2).AsInt() == 7;

            bool ok = roundtrip && vector;
            detail = ok ? "ok" : (roundtrip ? "native-vector-mismatch" : "roundtrip-mismatch");
            return ok;
        }

        // ============================================================
        // 协议往返
        // ============================================================
        private static bool CheckProtocol(out string detail)
        {
            var entities = new List<Protocol.Entity>
            {
                new Protocol.Entity
                {
                    Id = 1, Type = Protocol.S2CTypePlayer,
                    PositionX = 123456789012L, PositionY = -987654321L,
                    Width = 16, Height = 24, Hp = 100,
                    PlayerConv = 1000, PlayerCharId = 2, Nickname = "小明",
                    AiType = -1, InvulnTicks = 9, KnockbackTicks = 4,
                    KnockbackVx = 12, KnockbackVy = -8,
                    AiTimer = 7, AiState = 1,
                    AiTargetX = -5, AiTargetY = 6,
                },
                new Protocol.Entity
                {
                    Id = 2, Type = Protocol.S2CTypeEnemy,
                    PositionX = -1, PositionY = 2,
                    Width = 20, Height = 20, Hp = 30,
                    PlayerConv = 0, PlayerCharId = 0,
                    AiType = 4, InvulnTicks = 2, KnockbackTicks = 6,
                    KnockbackVx = -3, KnockbackVy = 7,
                    AiTimer = 11, AiState = 2,
                    AiTargetX = 8, AiTargetY = -9,
                },
            };

            byte[] loading = Protocol.PackS2CLoading(1000, 42, 99, entities, 12345, -77L, 6, 3, 4);
            var parsed = new List<Protocol.Entity>();
            int n = Protocol.UnpackLoading(loading, out Protocol.LoadingInfo info, parsed, 512);
            bool loadingOk = n == 2 && info.Conv == 1000 && info.FrameId == 42
                             && info.NextEntityId == 99 && info.Seed == 12345
                             && info.RandomState == -77L && info.EnemyQuota == 6
                             && info.NextSpawnIdx == 3 && info.Kills == 4
                             && parsed[0].Id == 1 && parsed[0].Type == Protocol.S2CTypePlayer
                             && parsed[0].PositionX == 123456789012L
                             && parsed[0].PositionY == -987654321L
                             && parsed[0].Width == 16 && parsed[0].Height == 24
                             && parsed[0].Hp == 100 && parsed[0].PlayerConv == 1000
                             && parsed[0].PlayerCharId == 2 && parsed[0].Nickname == "小明"
                             && parsed[0].AiType == -1
                             && parsed[0].InvulnTicks == 9 && parsed[0].KnockbackTicks == 4
                             && parsed[0].KnockbackVx == 12 && parsed[0].KnockbackVy == -8
                             && parsed[0].AiTimer == 7 && parsed[0].AiState == 1
                             && parsed[0].AiTargetX == -5 && parsed[0].AiTargetY == 6
                             && parsed[1].Id == 2 && parsed[1].Type == Protocol.S2CTypeEnemy
                             && parsed[1].AiType == 4 && parsed[1].InvulnTicks == 2
                             && parsed[1].KnockbackTicks == 6 && parsed[1].KnockbackVx == -3
                             && parsed[1].KnockbackVy == 7;

            var joins = new List<Protocol.PlayerJoin>
            {
                new Protocol.PlayerJoin { Conv = 1000, PositionX = 5, PositionY = -6, CharId = 3, Nickname = "小红" },
            };
            var leaves = new List<Protocol.PlayerLeave> { new Protocol.PlayerLeave { Conv = 999 } };
            var inputs = new List<Protocol.PlayerInput>
            {
                new Protocol.PlayerInput { Conv = 1000, Dir = 5, Attack = 1, YawQ = 200 },
            };
            byte[] command = Protocol.PackS2CCommand(7, joins, leaves, inputs, "abcdef");
            var rJoins = new List<Protocol.PlayerJoin>();
            var rLeaves = new List<Protocol.PlayerLeave>();
            var rInputs = new List<Protocol.PlayerInput>();
            int commandFrame = Protocol.UnpackCommand(command, rJoins, 32, rLeaves, 32, rInputs, 64,
                                                      out string checksum);
            bool commandOk = commandFrame == 7 && checksum == "abcdef"
                             && rJoins.Count == 1 && rJoins[0].Conv == 1000
                             && rJoins[0].PositionX == 5 && rJoins[0].PositionY == -6
                             && rJoins[0].CharId == 3 && rJoins[0].Nickname == "小红"
                             && rLeaves.Count == 1 && rLeaves[0].Conv == 999
                             && rInputs.Count == 1 && rInputs[0].Conv == 1000
                             && rInputs[0].Dir == 5 && rInputs[0].Attack == 1
                             && rInputs[0].YawQ == 200;

            byte[] joinPacket = Protocol.PackC2S(Protocol.CmdPlayerJoin, 1234567890123L, -42, 0, 0, 4,
                                                 nickname: "玩家A");
            bool joinParsed = Protocol.UnpackC2S(joinPacket, out int cmd1, out long jx, out long jy,
                                                 out int dir1, out int atk1, out int cid, out int yaw1,
                                                 out string nick1);
            byte[] inputPacket = Protocol.PackC2S(Protocol.CmdPlayerInput, 0, 0,
                                                  Protocol.InputLeft | Protocol.InputRight,
                                                  1, 0, 128);
            bool inputParsed = Protocol.UnpackC2S(inputPacket, out int cmd2, out long ix, out long iy,
                                                  out int dir2, out int atk2, out int cid2, out int yaw2,
                                                  out string nick2);
            bool c2sOk = joinParsed && cmd1 == Protocol.CmdPlayerJoin
                         && jx == 1234567890123L && jy == -42 && cid == 4 && nick1 == "玩家A"
                         && inputParsed && cmd2 == Protocol.CmdPlayerInput
                         && dir2 == (Protocol.InputLeft | Protocol.InputRight) && atk2 == 1
                         && yaw2 == 128 && ix == 0 && iy == 0;

            bool ok = loadingOk && commandOk && c2sOk;
            detail = "loading=" + loadingOk + " command=" + commandOk + " c2s=" + c2sOk;
            return ok;
        }

        // ============================================================
        // 状态指纹
        // ============================================================
        private static bool CheckChecksum(out string detail)
        {
            var entries = new List<ChecksumEntry>
            {
                new ChecksumEntry(2, 10, 20),
                new ChecksumEntry(1, 0, 0),
            };
            string sum = StateChecksum.Compute(entries);
            string list = StateChecksum.EntriesString(entries);

            var inputs = new List<Protocol.PlayerInput>
            {
                new Protocol.PlayerInput { Conv = 1000, Dir = 1, Attack = 1 },
            };
            string serverFp = StateChecksum.ServerInputFingerprint(inputs);
            string clientFp = StateChecksum.ClientInputFingerprint(inputs);

            bool ok = sum == ChecksumVector
                      && list == "1,0,0;2,10,20;"
                      && serverFp == "1000:1:1;"
                      && clientFp == "1000:1:1:";

            detail = ok ? sum : (sum + " list=" + list);
            return ok;
        }

        // ============================================================
        // 真实 WebSocket 回环
        // ============================================================
        private static bool CheckLoopback(out string detail)
        {
            NetServer server = null;
            NetClient client = null;
            int port = 0;
            try
            {
                for (int p = 32123; p <= 32127; p++)
                {
                    server = NetFactory.CreateServer(NetServerType.WebSocket, "127.0.0.1", p);
                    if (server != null) { port = p; break; }
                }
                if (server == null)
                {
                    detail = "server create failed";
                    return false;
                }

                client = NetFactory.CreateClient(NetClientType.WebSocket, "127.0.0.1", port);
                if (client == null)
                {
                    detail = "client create failed port=" + port;
                    return false;
                }

                byte[] joinPacket = Protocol.PackC2S(Protocol.CmdPlayerJoin, 111, -222, 0, 0, 3);
                var inputs = new List<Protocol.PlayerInput>
                {
                    new Protocol.PlayerInput { Conv = 1000, Dir = 2, Attack = 1, YawQ = 64 },
                };
                byte[] commandPacket = Protocol.PackS2CCommand(9, null, null, inputs, "loopback");

                bool clientConnected = false;
                bool serverSawJoin = false;
                bool clientSawCommand = false;
                bool joinSent = false;

                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 3000 && !(serverSawJoin && clientSawCommand))
                {
                    server.Update();
                    client.Update();

                    while (server.Poll(out NetEvent ev))
                    {
                        if (ev.Type != NetEventType.Message || ev.Data == null || serverSawJoin) continue;
                        if (!Protocol.UnpackC2S(ev.Data, out int cmd, out long x, out long y,
                                                out int dir, out int atk, out int cid, out int yaw,
                                                out string nick))
                            continue;
                        if (cmd == Protocol.CmdPlayerJoin && x == 111 && y == -222 && cid == 3)
                        {
                            serverSawJoin = true;
                            server.Send(ev.Conv, commandPacket);
                        }
                    }

                    while (client.Poll(out NetEvent ev))
                    {
                        if (ev.Type == NetEventType.Connected)
                        {
                            clientConnected = true;
                        }
                        else if (ev.Type == NetEventType.Message && ev.Data != null && !clientSawCommand)
                        {
                            var rJoins = new List<Protocol.PlayerJoin>();
                            var rLeaves = new List<Protocol.PlayerLeave>();
                            var rInputs = new List<Protocol.PlayerInput>();
                            int frame = Protocol.UnpackCommand(ev.Data, rJoins, 32, rLeaves, 32,
                                                               rInputs, 64, out string sum);
                            if (frame == 9 && sum == "loopback" && rInputs.Count == 1
                                && rInputs[0].Conv == 1000 && rInputs[0].YawQ == 64)
                            {
                                clientSawCommand = true;
                            }
                        }
                    }

                    if (clientConnected && !joinSent)
                    {
                        joinSent = client.Send(joinPacket) > 0;
                    }

                    if (!(serverSawJoin && clientSawCommand)) Thread.Sleep(5);
                }

                detail = "port=" + port + " connected=" + clientConnected +
                         " join=" + serverSawJoin + " command=" + clientSawCommand;
                return clientConnected && serverSawJoin && clientSawCommand;
            }
            finally
            {
                client?.Dispose();
                server?.Dispose();
                // 显式销毁后强制终结：若 Destroy 与生成类终结器重复释放，这里会直接崩。
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }

        // ============================================================
        // joy sys UDP 回环（局域网房间发现同一条链路）
        // ============================================================
        private static bool CheckLanUdp(out string detail)
        {
            long listen = -1;
            long tx = -1;
            const string text = "JOYROOM|1|7777|1|8|1|smoke";
            try
            {
                int port = 0;
                for (int p = 32140; p <= 32144 && port == 0; p++)
                {
                    listen = Sloth.Sys.Socket.Udp();
                    if (listen < 0) { detail = "udp socket failed"; return false; }
                    Sloth.Sys.Socket.SetSockReuseaddr(listen);
                    if (Sloth.Sys.Socket.Bind(listen, "127.0.0.1", p)) port = p;
                    else { Sloth.Sys.Socket.Closesocket(listen); listen = -1; }
                }
                if (port == 0) { detail = "bind failed"; return false; }

                // 与模板一致：1ms 收超时，保证 recvfrom 不会阻塞主线程。
                Sloth.Sys.Socket.SetSockRcvtimeo(listen, 1);
                Sloth.Sys.Socket.SetSockAccpettimeo(listen, 1);

                tx = Sloth.Sys.Socket.Udp();
                if (tx < 0) { detail = "udp tx socket failed"; return false; }

                int len = System.Text.Encoding.UTF8.GetByteCount(text);
                int sent = Sloth.Sys.Socket.Sendto(tx, text, len, "127.0.0.1", port);
                if (sent != len) { detail = "sendto=" + sent; return false; }

                long deadline = (long)Sloth.Core.App.GetTicks() + 500;
                while ((long)Sloth.Core.App.GetTicks() <= deadline)
                {
                    var recv = Sloth.Sys.Socket.Recvfrom(listen, 1024, 128);
                    int n = recv.Ret;
                    if (n <= 0) continue;
                    string got = System.Text.Encoding.UTF8.GetString(recv.Buf, 0, n);
                    bool ok = got == text && recv.Ip == "127.0.0.1" && recv.Port > 0;
                    detail = "port=" + port + " bytes=" + n + " ip=" + recv.Ip + " from=" + recv.Port;
                    return ok;
                }
                detail = "timeout port=" + port;
                return false;
            }
            finally
            {
                if (tx >= 0) Sloth.Sys.Socket.Closesocket(tx);
                if (listen >= 0) Sloth.Sys.Socket.Closesocket(listen);
            }
        }
    }
}
