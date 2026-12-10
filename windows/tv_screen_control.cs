using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace TvScreenControl
{
    internal static class Program
    {
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;
        private const uint ES_DISPLAY_REQUIRED = 0x00000002;
        private const long MaxLogBytes = 524288;
        private const int ResolveTimeoutMs = 1000;
        private const int ConnectTimeoutMs = 1100;
        private const int SendTimeoutMs = 3000;
        private const int ReceiveTimeoutMs = 3000;

        private static readonly Stopwatch GlobalWatch = Stopwatch.StartNew();

        private const string UnsignedPermissionsJson =
            "[\"APP_TO_APP\",\"CHECK_BLUETOOTH_DEVICE\",\"CLOSE\",\"CONTROL_AUDIO\",\"CONTROL_BLUETOOTH\"," +
            "\"CONTROL_DISPLAY\",\"CONTROL_FAVORITE_GROUP\",\"CONTROL_INPUT_JOYSTICK\",\"CONTROL_INPUT_MEDIA_PLAYBACK\"," +
            "\"CONTROL_INPUT_MEDIA_RECORDING\",\"CONTROL_INPUT_TEXT\",\"CONTROL_INPUT_TV\",\"CONTROL_MOUSE_AND_KEYBOARD\"," +
            "\"CONTROL_POWER\",\"CONTROL_RECORDING\",\"CONTROL_TIMER_INFO\",\"CONTROL_TV_SCREEN\",\"CONTROL_TV_STANBY\"," +
            "\"CONTROL_USER_INFO\",\"LAUNCH\",\"LAUNCH_WEBAPP\",\"READ_APP_STATUS\",\"READ_COUNTRY_INFO\"," +
            "\"READ_CURRENT_CHANNEL\",\"READ_INPUT_DEVICE_LIST\",\"READ_INSTALLED_APPS\",\"READ_LGE_SDX\"," +
            "\"READ_LGE_TV_INPUT_EVENTS\",\"READ_NETWORK_STATE\",\"READ_NOTIFICATIONS\",\"READ_POWER_STATE\"," +
            "\"READ_RECORDING_LIST\",\"READ_RECORDING_SCHEDULE\",\"READ_RECORDING_STATE\",\"READ_RUNNING_APPS\"," +
            "\"READ_SETTINGS\",\"READ_TV_CHANNEL_LIST\",\"READ_TV_CURRENT_TIME\",\"READ_UPDATE_INFO\",\"SEARCH\"," +
            "\"STB_INTERNAL_CONNECTION\",\"TEST_OPEN\",\"TEST_PROTECTED\",\"TEST_SECURE\",\"UPDATE_FROM_REMOTE_APP\"," +
            "\"WRITE_NOTIFICATION_ALERT\",\"WRITE_NOTIFICATION_TOAST\",\"WRITE_RECORDING_LIST\",\"WRITE_RECORDING_SCHEDULE\",\"WRITE_SETTINGS\"]";

        private const string SignedManifestJson =
            "{\"manifestVersion\":1,\"appVersion\":\"1.1\",\"signed\":{\"created\":\"20140509\",\"appId\":\"com.lge.test\"," +
            "\"vendorId\":\"com.lge\",\"localizedAppNames\":{\"\":\"LG Remote App\"},\"localizedVendorNames\":{\"\":\"LG Electronics\"}," +
            "\"permissions\":[\"TEST_SECURE\",\"CONTROL_INPUT_TEXT\",\"CONTROL_MOUSE_AND_KEYBOARD\",\"READ_INSTALLED_APPS\"," +
            "\"READ_LGE_SDX\",\"READ_NOTIFICATIONS\",\"SEARCH\",\"WRITE_SETTINGS\",\"WRITE_NOTIFICATION_ALERT\",\"CONTROL_POWER\"," +
            "\"READ_CURRENT_CHANNEL\",\"READ_RUNNING_APPS\",\"READ_UPDATE_INFO\",\"UPDATE_FROM_REMOTE_APP\",\"READ_LGE_TV_INPUT_EVENTS\"," +
            "\"READ_TV_CURRENT_TIME\"],\"serial\":\"2f930e2d2cfe083771f68e4fe7bb07\"},\"permissions\":[\"LAUNCH\",\"LAUNCH_WEBAPP\"," +
            "\"APP_TO_APP\",\"CLOSE\",\"TEST_OPEN\",\"TEST_PROTECTED\",\"CONTROL_AUDIO\",\"CONTROL_DISPLAY\",\"CONTROL_INPUT_JOYSTICK\"," +
            "\"CONTROL_INPUT_MEDIA_RECORDING\",\"CONTROL_INPUT_MEDIA_PLAYBACK\",\"CONTROL_INPUT_TV\",\"CONTROL_MOUSE_AND_KEYBOARD\"," +
            "\"CONTROL_INPUT_TEXT\",\"CONTROL_POWER\",\"READ_APP_STATUS\",\"READ_CURRENT_CHANNEL\",\"READ_INPUT_DEVICE_LIST\"," +
            "\"READ_NETWORK_STATE\",\"READ_RUNNING_APPS\",\"READ_TV_CHANNEL_LIST\",\"WRITE_NOTIFICATION_TOAST\",\"READ_POWER_STATE\"," +
            "\"READ_COUNTRY_INFO\",\"READ_SETTINGS\",\"CONTROL_TV_SCREEN\",\"CONTROL_TV_STANBY\",\"CONTROL_FAVORITE_GROUP\"," +
            "\"CONTROL_USER_INFO\",\"CHECK_BLUETOOTH_DEVICE\",\"CONTROL_BLUETOOTH\",\"CONTROL_TIMER_INFO\",\"STB_INTERNAL_CONNECTION\"," +
            "\"CONTROL_RECORDING\",\"READ_RECORDING_STATE\",\"WRITE_RECORDING_LIST\",\"READ_RECORDING_LIST\",\"READ_RECORDING_SCHEDULE\"," +
            "\"WRITE_RECORDING_SCHEDULE\"],\"signatures\":[{\"signatureVersion\":1,\"signature\":" +
            "\"eyJhbGdvcml0aG0iOiJSU0EtU0hBMjU2Iiwia2V5SWQiOiJ0ZXN0LXNpZ25pbmctY2VydCIsInNpZ25hdHVyZVZlcnNpb24iOjF9." +
            "hrVRgjCwXVvE2OOSpDZ58hR+59aFNwYDyjQgKk3auukd7pcegmE2CzPCa0bJ0ZsRAcKkCTJrWo5iDzNhMBWRyaMOv5zWSrthlf7G128qvIlpMT0YNY+" +
            "n/FaOHE73uLrS/g7swl3/qH/BGFG2Hu4RlL48eb3lLKqTt2xKHdCs6Cd4RMfJPYnzgvI4BNrFUKsjkcu+WD4OO2A27Pq1n50cMchmcaXadJhGrOqH5YmHdOCj" +
            "5NSHzJYrsW0HPlpuAx/ECMeIZYDh6RMqaFM2DXzdKX9NmmyqzJ3o/0lkk/N97gfVRLW5hA29yeAwaCViZNCP8iC9aO0q9fQojoa7NQnAtw==\"}]}";

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool LockWorkStation();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetThreadExecutionState(uint esFlags);

        internal sealed class KeyCandidate
        {
            public string Key;
            public bool PreferUnsigned;
        }

        internal sealed class TvConfig
        {
            public string Ip;
            public List<string> Macs;
            public List<KeyCandidate> Keys;
        }

        private sealed class TvStatus
        {
            public string Power;
            public string State;
            public string Raw;
        }

        private sealed class SsapException : Exception
        {
            public bool IsUnavailable;
            public SsapException(string message, bool isUnavailable) : base(message)
            {
                IsUnavailable = isUnavailable;
            }
        }

        // Native Windows WinHTTP WebSocket client (zero .NET System.Net / machine.config overhead)
        private sealed class WinHttpWebSocket : IDisposable
        {
            private const uint WINHTTP_ACCESS_TYPE_NO_PROXY = 1;
            private const uint WINHTTP_FLAG_SECURE = 0x00800000;
            private const uint WINHTTP_OPTION_SECURITY_FLAGS = 31;
            private const uint WINHTTP_OPTION_UPGRADE_TO_WEB_SOCKET = 114;
            private const uint SECURITY_FLAG_IGNORE_ALL = 0x00003300;
            private const int BUF_UTF8_MESSAGE = 2;
            private const int BUF_UTF8_FRAGMENT = 3;
            private const int BUF_CLOSE = 4;

            [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr WinHttpOpen(string ua, uint accessType, string proxy, string bypass, uint flags);

            [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr WinHttpConnect(IntPtr hSession, string server, ushort port, uint reserved);

            [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr WinHttpOpenRequest(IntPtr hConnect, string verb, string path, string version, string referrer, IntPtr acceptTypes, uint flags);

            [DllImport("winhttp.dll", SetLastError = true)]
            private static extern bool WinHttpSetTimeouts(IntPtr hInternet, int resolve, int connect, int send, int receive);

            [DllImport("winhttp.dll", SetLastError = true)]
            private static extern bool WinHttpSetOption(IntPtr hInternet, uint option, IntPtr buffer, uint bufLen);

            [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern bool WinHttpSendRequest(IntPtr hRequest, string headers, uint headersLen, IntPtr opt, uint optLen, uint totalLen, IntPtr ctx);

            [DllImport("winhttp.dll", SetLastError = true)]
            private static extern bool WinHttpReceiveResponse(IntPtr hRequest, IntPtr reserved);

            [DllImport("winhttp.dll", SetLastError = true)]
            private static extern IntPtr WinHttpWebSocketCompleteUpgrade(IntPtr hRequest, IntPtr ctx);

            [DllImport("winhttp.dll", SetLastError = true)]
            private static extern uint WinHttpWebSocketSend(IntPtr hWs, int bufType, byte[] data, uint len);

            [DllImport("winhttp.dll", SetLastError = true)]
            private static extern uint WinHttpWebSocketReceive(IntPtr hWs, byte[] buf, uint len, out uint bytesRead, out int bufType);

            [DllImport("winhttp.dll", SetLastError = true)]
            private static extern uint WinHttpWebSocketClose(IntPtr hWs, ushort status, IntPtr reason, uint reasonLen);

            [DllImport("winhttp.dll", SetLastError = true)]
            private static extern bool WinHttpCloseHandle(IntPtr h);

            private IntPtr _hSession;
            private IntPtr _hConnect;
            private IntPtr _hWs;
            private readonly byte[] _recvBuf = new byte[8192];
            private bool _disposed;

            public static WinHttpWebSocket Connect(string ip, ushort port, int connectTimeoutMs, int receiveTimeoutMs)
            {
                IntPtr hSession = IntPtr.Zero;
                IntPtr hConnect = IntPtr.Zero;
                IntPtr hRequest = IntPtr.Zero;
                IntPtr hWs = IntPtr.Zero;

                try
                {
                    hSession = WinHttpOpen("LGWebOSControl/2.0", WINHTTP_ACCESS_TYPE_NO_PROXY, null, null, 0);
                    if (hSession == IntPtr.Zero)
                    {
                        throw new SsapException("WinHttpOpen failed: " + Marshal.GetLastWin32Error(), true);
                    }

                    WinHttpSetTimeouts(hSession, ResolveTimeoutMs, connectTimeoutMs, SendTimeoutMs, receiveTimeoutMs);

                    hConnect = WinHttpConnect(hSession, ip, port, 0);
                    if (hConnect == IntPtr.Zero)
                    {
                        throw new SsapException("WinHttpConnect failed: " + Marshal.GetLastWin32Error(), true);
                    }

                    hRequest = WinHttpOpenRequest(hConnect, "GET", "/", null, null, IntPtr.Zero, WINHTTP_FLAG_SECURE);
                    if (hRequest == IntPtr.Zero)
                    {
                        throw new SsapException("WinHttpOpenRequest failed: " + Marshal.GetLastWin32Error(), true);
                    }

                    IntPtr pFlags = Marshal.AllocHGlobal(4);
                    try
                    {
                        Marshal.WriteInt32(pFlags, unchecked((int)SECURITY_FLAG_IGNORE_ALL));
                        WinHttpSetOption(hRequest, WINHTTP_OPTION_SECURITY_FLAGS, pFlags, 4);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pFlags);
                    }

                    if (!WinHttpSetOption(hRequest, WINHTTP_OPTION_UPGRADE_TO_WEB_SOCKET, IntPtr.Zero, 0))
                    {
                        throw new SsapException("WinHttpSetOption(WebSocket) failed: " + Marshal.GetLastWin32Error(), true);
                    }

                    if (!WinHttpSendRequest(hRequest, null, 0, IntPtr.Zero, 0, 0, IntPtr.Zero))
                    {
                        throw new SsapException("WinHttpSendRequest failed: " + Marshal.GetLastWin32Error(), true);
                    }

                    if (!WinHttpReceiveResponse(hRequest, IntPtr.Zero))
                    {
                        throw new SsapException("WinHttpReceiveResponse failed: " + Marshal.GetLastWin32Error(), true);
                    }

                    hWs = WinHttpWebSocketCompleteUpgrade(hRequest, IntPtr.Zero);
                    WinHttpCloseHandle(hRequest);
                    hRequest = IntPtr.Zero;

                    if (hWs == IntPtr.Zero)
                    {
                        throw new SsapException("WinHttpWebSocketCompleteUpgrade failed: " + Marshal.GetLastWin32Error(), true);
                    }

                    return new WinHttpWebSocket(hSession, hConnect, hWs);
                }
                catch
                {
                    if (hRequest != IntPtr.Zero) WinHttpCloseHandle(hRequest);
                    if (hWs != IntPtr.Zero) WinHttpCloseHandle(hWs);
                    if (hConnect != IntPtr.Zero) WinHttpCloseHandle(hConnect);
                    if (hSession != IntPtr.Zero) WinHttpCloseHandle(hSession);
                    throw;
                }
            }

            private WinHttpWebSocket(IntPtr hSession, IntPtr hConnect, IntPtr hWs)
            {
                _hSession = hSession;
                _hConnect = hConnect;
                _hWs = hWs;
            }

            public void SendText(string text)
            {
                byte[] data = Encoding.UTF8.GetBytes(text);
                uint err = WinHttpWebSocketSend(_hWs, BUF_UTF8_MESSAGE, data, (uint)data.Length);
                if (err != 0)
                {
                    throw new IOException("WinHttpWebSocketSend error " + err);
                }
            }

            public string RecvText()
            {
                MemoryStream ms = null;
                try
                {
                    while (true)
                    {
                        uint bytesRead;
                        int bufType;
                        uint err = WinHttpWebSocketReceive(_hWs, _recvBuf, (uint)_recvBuf.Length, out bytesRead, out bufType);
                        if (err != 0)
                        {
                            throw new IOException("WinHttpWebSocketReceive error " + err);
                        }
                        if (bufType == BUF_CLOSE)
                        {
                            return null;
                        }
                        if (bufType == BUF_UTF8_MESSAGE && ms == null)
                        {
                            return Encoding.UTF8.GetString(_recvBuf, 0, (int)bytesRead);
                        }
                        if (ms == null) ms = new MemoryStream((int)bytesRead * 2);
                        if (bytesRead > 0) ms.Write(_recvBuf, 0, (int)bytesRead);
                        if (bufType == BUF_UTF8_MESSAGE)
                        {
                            return Encoding.UTF8.GetString(ms.ToArray());
                        }
                        if (bufType != BUF_UTF8_FRAGMENT)
                        {
                            // Binary message/fragment ignored in text SSAP protocol
                            if (ms.Length > 4 * 1024 * 1024) throw new IOException("WebSocket message too large");
                        }
                    }
                }
                finally
                {
                    if (ms != null) ms.Dispose();
                }
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_hWs != IntPtr.Zero)
                {
                    try { WinHttpWebSocketClose(_hWs, 1000, IntPtr.Zero, 0); } catch { }
                    WinHttpCloseHandle(_hWs);
                    _hWs = IntPtr.Zero;
                }
                if (_hConnect != IntPtr.Zero)
                {
                    WinHttpCloseHandle(_hConnect);
                    _hConnect = IntPtr.Zero;
                }
                if (_hSession != IntPtr.Zero)
                {
                    WinHttpCloseHandle(_hSession);
                    _hSession = IntPtr.Zero;
                }
            }
        }

        private sealed class SsapClient : IDisposable
        {
            private WinHttpWebSocket _ws;
            private int _seq;

            public static SsapClient Open(TvConfig cfg)
            {
                if (string.IsNullOrEmpty(cfg.Ip))
                {
                    throw new SsapException("TV IP not configured", false);
                }
                if (cfg.Keys.Count == 0)
                {
                    throw new SsapException("No TV client_key/SessionKey found in config", false);
                }

                string lastErr = "unknown registration error";
                bool anySocketOpened = false;

                foreach (KeyCandidate cand in cfg.Keys)
                {
                    bool[] modes = cand.PreferUnsigned ? new bool[] { true, false } : new bool[] { false, true };
                    foreach (bool unsignedMode in modes)
                    {
                        WinHttpWebSocket ws = null;
                        bool regAnswered = false;
                        try
                        {
                            ws = WinHttpWebSocket.Connect(cfg.Ip, 3001, ConnectTimeoutMs, ReceiveTimeoutMs);
                            anySocketOpened = true;

                            string regId = "reg_1";
                            string manifest = unsignedMode
                                ? "{\"manifestVersion\":1,\"appVersion\":\"1.1\",\"permissions\":" + UnsignedPermissionsJson + "}"
                                : SignedManifestJson;
                            string regMsg =
                                "{\"type\":\"register\",\"id\":\"" + regId + "\",\"payload\":{" +
                                "\"forcePairing\":false,\"pairingType\":\"PROMPT\",\"client-key\":\"" +
                                EscapeJson(cand.Key) + "\",\"manifest\":" + manifest + "}}";

                            ws.SendText(regMsg);

                            Stopwatch sw = Stopwatch.StartNew();
                            while (sw.ElapsedMilliseconds < ReceiveTimeoutMs)
                            {
                                string raw = ws.RecvText();
                                if (raw == null)
                                {
                                    throw new SsapException("TV closed socket before registration reply (standby)", true);
                                }

                                if (!string.Equals(ExtractJsonString(raw, "id"), regId, StringComparison.Ordinal))
                                {
                                    continue;
                                }

                                regAnswered = true;
                                string msgType = (ExtractJsonString(raw, "type") ?? "").ToLowerInvariant();

                                if ((msgType == "registered" || msgType == "response") &&
                                    !string.IsNullOrEmpty(ExtractJsonString(raw, "client-key")))
                                {
                                    return new SsapClient(ws);
                                }

                                if (msgType == "error")
                                {
                                    lastErr = ExtractJsonString(raw, "error") ?? raw;
                                    ws.Dispose();
                                    ws = null;
                                    break;
                                }

                                if (raw.IndexOf("PROMPT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    raw.IndexOf("PIN", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    lastErr = "Key rejected (TV requested re-pairing)";
                                    ws.Dispose();
                                    ws = null;
                                    break;
                                }
                            }

                            if (ws != null)
                            {
                                lastErr = "Registration timed out";
                                ws.Dispose();
                                ws = null;
                            }
                        }
                        catch (SsapException ex)
                        {
                            if (ws != null) { try { ws.Dispose(); } catch { } }
                            if (ex.IsUnavailable && (!anySocketOpened || !regAnswered))
                            {
                                throw;
                            }
                            lastErr = ex.Message;
                        }
                        catch (Exception ex)
                        {
                            if (ws != null) { try { ws.Dispose(); } catch { } }
                            if (!regAnswered)
                            {
                                throw new SsapException("TV dropped socket during registration (standby): " + ex.Message, true);
                            }
                            lastErr = ex.Message;
                        }
                    }
                }

                throw new SsapException("Registration failed: " + lastErr, !anySocketOpened);
            }

            private SsapClient(WinHttpWebSocket ws)
            {
                _ws = ws;
            }

            public string Request(string uri, string payloadJson)
            {
                _seq++;
                string reqId = "req_" + _seq;
                string msg = string.IsNullOrEmpty(payloadJson)
                    ? "{\"type\":\"request\",\"id\":\"" + reqId + "\",\"uri\":\"" + uri + "\"}"
                    : "{\"type\":\"request\",\"id\":\"" + reqId + "\",\"uri\":\"" + uri + "\",\"payload\":" + payloadJson + "}";

                _ws.SendText(msg);

                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < ReceiveTimeoutMs)
                {
                    string raw = _ws.RecvText();
                    if (raw == null) return null;
                    if (string.Equals(ExtractJsonString(raw, "id"), reqId, StringComparison.Ordinal))
                    {
                        return raw;
                    }
                }
                return null;
            }

            public void Dispose()
            {
                if (_ws != null)
                {
                    _ws.Dispose();
                    _ws = null;
                }
            }
        }

        // Kept in a separate static class so System.Net.Sockets / NetworkInformation are only JIT-loaded when WOL runs
        private static class WolSender
        {
            private static byte[] BuildMagicPacket(string mac)
            {
                string hex = mac.Replace(":", "").Replace("-", "");
                if (hex.Length != 12) return null;

                byte[] macBytes = new byte[6];
                for (int i = 0; i < 6; i++)
                {
                    macBytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
                }

                byte[] packet = new byte[102];
                for (int i = 0; i < 6; i++) packet[i] = 0xFF;
                for (int i = 0; i < 16; i++)
                {
                    Buffer.BlockCopy(macBytes, 0, packet, 6 + i * 6, 6);
                }
                return packet;
            }

            private static List<IPAddress> GetLocalLanAddresses(string tvIp)
            {
                List<IPAddress> matched = new List<IPAddress>();
                List<IPAddress> all = new List<IPAddress>();
                string tvPrefix = null;
                if (!string.IsNullOrEmpty(tvIp))
                {
                    string[] parts = tvIp.Split('.');
                    if (parts.Length == 4) tvPrefix = parts[0] + "." + parts[1] + "." + parts[2] + ".";
                }

                try
                {
                    foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (nic.OperationalStatus != OperationalStatus.Up) continue;
                        if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                        IPInterfaceProperties props = nic.GetIPProperties();
                        foreach (UnicastIPAddressInformation uni in props.UnicastAddresses)
                        {
                            if (uni.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                            string ipStr = uni.Address.ToString();
                            all.Add(uni.Address);
                            if (tvPrefix != null && ipStr.StartsWith(tvPrefix))
                            {
                                matched.Add(uni.Address);
                            }
                        }
                    }
                }
                catch { }

                return matched.Count > 0 ? matched : all;
            }

            public static bool Send(TvConfig cfg, out string summary)
            {
                if (cfg.Macs.Count == 0)
                {
                    summary = "no TV MAC addresses found in config";
                    return false;
                }

                List<IPAddress> targets = new List<IPAddress>();
                if (!string.IsNullOrEmpty(cfg.Ip))
                {
                    string[] parts = cfg.Ip.Split('.');
                    IPAddress subnetBc;
                    if (parts.Length == 4 && IPAddress.TryParse(parts[0] + "." + parts[1] + "." + parts[2] + ".255", out subnetBc))
                    {
                        targets.Add(subnetBc);
                    }
                    IPAddress directIp;
                    if (IPAddress.TryParse(cfg.Ip, out directIp))
                    {
                        targets.Add(directIp);
                    }
                }
                targets.Add(IPAddress.Broadcast);

                List<IPAddress> localIps = GetLocalLanAddresses(cfg.Ip);
                if (localIps.Count == 0) localIps.Add(IPAddress.Any);

                int[] ports = new int[] { 9, 7 };
                int sentCount = 0;

                for (int burst = 0; burst < 3; burst++)
                {
                    foreach (IPAddress localIp in localIps)
                    {
                        try
                        {
                            using (UdpClient udp = new UdpClient(new IPEndPoint(localIp, 0)))
                            {
                                udp.EnableBroadcast = true;
                                foreach (string mac in cfg.Macs)
                                {
                                    byte[] packet = BuildMagicPacket(mac);
                                    if (packet == null) continue;
                                    foreach (IPAddress target in targets)
                                    {
                                        foreach (int port in ports)
                                        {
                                            try
                                            {
                                                udp.Send(packet, packet.Length, new IPEndPoint(target, port));
                                                sentCount++;
                                            }
                                            catch { }
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    if (burst < 2) Thread.Sleep(250);
                }

                summary = string.Format("sent {0} WOL packets for macs=[{1}] via [{2}]",
                    sentCount,
                    string.Join(",", cfg.Macs.ToArray()),
                    string.Join(",", localIps.ConvertAll(delegate(IPAddress a) { return a.ToString(); }).ToArray()));
                return sentCount > 0;
            }
        }

        private static int Main(string[] args)
        {
            string mode = null;
            string switchArg = null;
            string device = "Device1";
            bool noLock = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--no-lock" || a == "-NoLock")
                {
                    noLock = true;
                }
                else if ((a == "--device" || a == "-Device") && i + 1 < args.Length)
                {
                    device = args[++i];
                }
                else if (!a.StartsWith("-"))
                {
                    if (mode == null) mode = a.Trim().ToLowerInvariant();
                    else if (switchArg == null) switchArg = a.Trim();
                }
            }

            if (mode == null)
            {
                string csEvent = Environment.GetEnvironmentVariable("CLEVERSWITCH_EVENT");
                mode = string.Equals(csEvent, "switch", StringComparison.OrdinalIgnoreCase) ? "switch" : "screen";
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string logDir = Path.Combine(localAppData, @"CleverSwitch\Logs");
            string logFile = Path.Combine(logDir, "tv_screen_control.log");

            try { Directory.CreateDirectory(logDir); } catch { }

            TvConfig cfg = LoadTvConfig(device);

            if (mode == "status")
            {
                SsapClient client = null;
                try
                {
                    TvStatus st = OpenAndQueryPowerState(cfg, out client);
                    Console.WriteLine(string.Format("power={0} state={1} elapsed={2}ms ip={3} macs={4} raw={5}",
                        st.Power, st.State, GlobalWatch.ElapsedMilliseconds,
                        cfg.Ip ?? "", string.Join(",", cfg.Macs.ToArray()), st.Raw));
                    return 0;
                }
                finally
                {
                    if (client != null) client.Dispose();
                }
            }

            if (mode == "wol")
            {
                string wolSummary;
                bool ok = WolSender.Send(cfg, out wolSummary);
                Console.WriteLine(string.Format("elapsed={0}ms {1}", GlobalWatch.ElapsedMilliseconds, wolSummary));
                return ok ? 0 : 1;
            }

            if (mode == "switch")
            {
                return RunSwitchMode(cfg, switchArg, logFile);
            }

            if (mode != "screen" && mode != "power")
            {
                WriteLog(logFile, "[ERROR] unknown mode: " + mode);
                return 2;
            }

            bool lockOnScreenOff = !noLock && Environment.GetEnvironmentVariable("LOCK_ON_SCREEN_OFF") != "0";

            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\OpenLogiTvScreenControl", out createdNew))
            {
                if (!createdNew)
                {
                    WriteLog(logFile, "[SKIP] mode=" + mode + " reason=busy");
                    return 0;
                }

                SsapClient client = null;
                try
                {
                    RotateLogIfNeeded(logFile);

                    TvStatus st = OpenAndQueryPowerState(cfg, out client);
                    string tag = string.Format("({0}/{1})", st.Power, st.State);

                    if (mode == "screen")
                    {
                        if (st.Power != "on")
                        {
                            if (client != null) { client.Dispose(); client = null; }
                            string wolSummary;
                            bool wolOk = WolSender.Send(cfg, out wolSummary);
                            WakeWindowsDisplay();
                            if (wolOk)
                            {
                                WriteLog(logFile, "[OK] mode=screen status=" + tag + " -> native WOL + wake display: " + wolSummary);
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=screen status=" + tag + " -> native WOL failed: " + wolSummary);
                            return 1;
                        }

                        if (st.State == "active" || st.State == "screen saver")
                        {
                            string detail;
                            if (TurnOffScreenOnClient(client, out detail))
                            {
                                if (lockOnScreenOff)
                                {
                                    LockWorkStation();
                                    WriteLog(logFile, "[OK] mode=screen status=" + tag + " -> screen-off + Windows lock: " + detail);
                                }
                                else
                                {
                                    WriteLog(logFile, "[OK] mode=screen status=" + tag + " -> screen-off (no lock): " + detail);
                                }
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=screen status=" + tag + " -> " + detail);
                            return 1;
                        }
                        else
                        {
                            string detail;
                            if (TurnOnScreenOnClient(client, out detail))
                            {
                                WakeWindowsDisplay();
                                WriteLog(logFile, "[OK] mode=screen status=" + tag + " -> screen-on + wake display: " + detail);
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=screen status=" + tag + " -> " + detail);
                            return 1;
                        }
                    }
                    else
                    {
                        if (st.Power == "on")
                        {
                            string detail;
                            if (TurnOffPowerOnClient(client, out detail))
                            {
                                if (lockOnScreenOff)
                                {
                                    LockWorkStation();
                                    WriteLog(logFile, "[OK] mode=power status=" + tag + " -> power-off + Windows lock: " + detail);
                                }
                                else
                                {
                                    WriteLog(logFile, "[OK] mode=power status=" + tag + " -> power-off (no lock): " + detail);
                                }
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=power status=" + tag + " -> " + detail);
                            return 1;
                        }
                        else
                        {
                            if (client != null) { client.Dispose(); client = null; }
                            string wolSummary;
                            bool wolOk = WolSender.Send(cfg, out wolSummary);
                            WakeWindowsDisplay();
                            if (wolOk)
                            {
                                WriteLog(logFile, "[OK] mode=power status=" + tag + " -> native WOL + wake display: " + wolSummary);
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=power status=" + tag + " -> native WOL failed: " + wolSummary);
                            return 1;
                        }
                    }
                }
                catch (Exception ex)
                {
                    WriteLog(logFile, "[ERROR] mode=" + mode + " exception: " + ex.Message);
                    return 1;
                }
                finally
                {
                    if (client != null) { try { client.Dispose(); } catch { } }
                    try { mutex.ReleaseMutex(); } catch { }
                }
            }
        }

        private static int RunSwitchMode(TvConfig cfg, string explicitArg, string logFile)
        {
            string inputId = ResolveHdmiInput(explicitArg);
            if (string.IsNullOrEmpty(inputId))
            {
                if (string.IsNullOrEmpty(explicitArg)) return 0;
                WriteLog(logFile, "[ERROR] mode=switch invalid input: " + explicitArg);
                return 2;
            }

            RotateLogIfNeeded(logFile);

            string lastErr = "no response";
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                SsapClient client = null;
                try
                {
                    client = SsapClient.Open(cfg);
                    string raw = client.Request("ssap://tv/switchInput", "{\"inputId\":\"" + inputId + "\"}");
                    if (!string.IsNullOrEmpty(raw) && HasReturnValueTrue(raw))
                    {
                        WriteLog(logFile, string.Format("[OK] mode=switch -> {0} (attempt={1})", inputId, attempt));
                        return 0;
                    }
                    lastErr = string.IsNullOrEmpty(raw) ? "empty response" : raw;
                }
                catch (Exception ex)
                {
                    lastErr = ex.Message;
                }
                finally
                {
                    if (client != null) { try { client.Dispose(); } catch { } }
                }

                if (attempt < 2) Thread.Sleep(400);
            }

            WriteLog(logFile, string.Format("[ERROR] mode=switch -> {0} failed after retry: {1}", inputId, lastErr));
            return 1;
        }

        private static string ResolveHdmiInput(string explicitArg)
        {
            if (!string.IsNullOrEmpty(explicitArg))
            {
                string s = explicitArg.Trim().ToUpperInvariant();
                if (s == "1" || s == "2" || s == "3" || s == "4") return "HDMI_" + s;
                if (s == "HDMI_1" || s == "HDMI_2" || s == "HDMI_3" || s == "HDMI_4") return s;
                if (s == "HDMI1" || s == "HDMI2" || s == "HDMI3" || s == "HDMI4") return "HDMI_" + s.Substring(4);
                return null;
            }

            string host = Environment.GetEnvironmentVariable("CLEVERSWITCH_TARGET_HOST");
            if (host != null) host = host.Trim();
            if (host == "1") return "HDMI_1";
            if (host == "2") return "HDMI_2";
            return null;
        }

        private static TvStatus OpenAndQueryPowerState(TvConfig cfg, out SsapClient client)
        {
            client = null;
            TvStatus st = new TvStatus();
            st.Power = "off";
            st.State = string.Empty;
            st.Raw = string.Empty;

            try
            {
                client = SsapClient.Open(cfg);
            }
            catch (Exception ex)
            {
                st.Raw = ex.Message;
                return st;
            }

            try
            {
                string raw = client.Request("ssap://com.webos.service.tvpower/power/getPowerState", null);
                st.Raw = raw ?? string.Empty;
                if (!string.IsNullOrEmpty(raw))
                {
                    string stateVal = ExtractJsonString(raw, "state");
                    if (!string.IsNullOrEmpty(stateVal))
                    {
                        string state = stateVal.Trim().ToLowerInvariant();
                        st.State = state;
                        if ((state.Contains("standby") || state.Contains("suspend") || state.Contains("off")) && state != "screen off")
                        {
                            st.Power = "standby";
                        }
                        else
                        {
                            st.Power = "on";
                        }
                    }
                    else if (HasReturnValueTrue(raw))
                    {
                        st.Power = "on";
                    }
                }
            }
            catch (Exception ex)
            {
                st.Raw = ex.Message;
                if (client != null) { try { client.Dispose(); } catch { } client = null; }
            }

            return st;
        }

        private static bool TurnOffScreenOnClient(SsapClient client, out string detail)
        {
            string raw = client.Request("ssap://com.webos.service.tvpower/power/turnOffScreen", null);
            if (!string.IsNullOrEmpty(raw) && HasReturnValueTrue(raw))
            {
                detail = "turnOffScreen ok";
                return true;
            }

            // Fallback for older webOS firmware
            try
            {
                string raw2 = client.Request(
                    "ssap://settings/setSystemSettings",
                    "{\"category\":\"picture\",\"settings\":{\"energySaving\":\"screen_off\"}}");
                if (!string.IsNullOrEmpty(raw2) && HasReturnValueTrue(raw2))
                {
                    detail = "energySaving=screen_off ok";
                    return true;
                }
                detail = "turnOffScreen rejected: " + (raw ?? "null") + " | fallback: " + (raw2 ?? "null");
                return false;
            }
            catch (Exception ex)
            {
                detail = "turnOffScreen rejected: " + (raw ?? "null") + " | fallback error: " + ex.Message;
                return false;
            }
        }

        private static bool TurnOnScreenOnClient(SsapClient client, out string detail)
        {
            string raw = client.Request("ssap://com.webos.service.tvpower/power/turnOnScreen", null);
            if (string.IsNullOrEmpty(raw) || HasReturnValueTrue(raw))
            {
                detail = "turnOnScreen ok";
                return true;
            }

            // Fallback for older webOS firmware
            try
            {
                string raw2 = client.Request(
                    "ssap://settings/setSystemSettings",
                    "{\"category\":\"picture\",\"settings\":{\"energySaving\":\"off\"}}");
                if (!string.IsNullOrEmpty(raw2) && HasReturnValueTrue(raw2))
                {
                    detail = "energySaving=off ok";
                    return true;
                }
                detail = "turnOnScreen rejected: " + raw + " | fallback: " + (raw2 ?? "null");
                return false;
            }
            catch (Exception ex)
            {
                detail = "turnOnScreen rejected: " + raw + " | fallback error: " + ex.Message;
                return false;
            }
        }

        private static bool TurnOffPowerOnClient(SsapClient client, out string detail)
        {
            try
            {
                string raw = client.Request("ssap://system/turnOff", null);
                if (raw == null || HasReturnValueTrue(raw))
                {
                    detail = "turnOff ok";
                    return true;
                }
                detail = "turnOff rejected: " + raw;
                return false;
            }
            catch (IOException)
            {
                detail = "turnOff sent (socket closed)";
                return true;
            }
        }

        private static bool HasReturnValueTrue(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            int idx = json.IndexOf("\"returnValue\"", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return false;
            int colon = json.IndexOf(':', idx + 13);
            if (colon < 0) return false;
            int pos = colon + 1;
            while (pos < json.Length && char.IsWhiteSpace(json[pos])) pos++;
            return pos + 4 <= json.Length &&
                   string.Compare(json, pos, "true", 0, 4, StringComparison.OrdinalIgnoreCase) == 0;
        }

        private static string ExtractJsonString(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return null;
            string token = "\"" + key + "\"";
            int searchPos = 0;
            while (searchPos < json.Length)
            {
                int idx = json.IndexOf(token, searchPos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return null;
                int pos = idx + token.Length;
                while (pos < json.Length && char.IsWhiteSpace(json[pos])) pos++;
                if (pos >= json.Length || json[pos] != ':')
                {
                    searchPos = idx + token.Length;
                    continue;
                }
                pos++;
                while (pos < json.Length && char.IsWhiteSpace(json[pos])) pos++;
                if (pos >= json.Length || json[pos] != '"')
                {
                    searchPos = pos;
                    continue;
                }
                pos++;
                StringBuilder sb = new StringBuilder();
                bool esc = false;
                while (pos < json.Length)
                {
                    char c = json[pos++];
                    if (esc)
                    {
                        sb.Append(c);
                        esc = false;
                    }
                    else if (c == '\\')
                    {
                        esc = true;
                    }
                    else if (c == '"')
                    {
                        return sb.ToString();
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                return null;
            }
            return null;
        }

        private static bool? ExtractJsonBool(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return null;
            string token = "\"" + key + "\"";
            int idx = json.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;
            int colon = json.IndexOf(':', idx + token.Length);
            if (colon < 0) return null;
            int pos = colon + 1;
            while (pos < json.Length && char.IsWhiteSpace(json[pos])) pos++;
            if (pos + 4 <= json.Length && string.Compare(json, pos, "true", 0, 4, StringComparison.OrdinalIgnoreCase) == 0) return true;
            if (pos + 5 <= json.Length && string.Compare(json, pos, "false", 0, 5, StringComparison.OrdinalIgnoreCase) == 0) return false;
            return null;
        }

        private static void CollectMacsFromText(string text, HashSet<string> seen, List<string> list)
        {
            if (string.IsNullOrEmpty(text) || text.Length < 17) return;
            for (int i = 0; i <= text.Length - 17; i++)
            {
                char sep = text[i + 2];
                if (sep != ':' && sep != '-') continue;
                if (text[i + 5] != sep || text[i + 8] != sep || text[i + 11] != sep || text[i + 14] != sep) continue;
                if (i > 0 && IsHexDigit(text[i - 1])) continue;
                if (i + 17 < text.Length && IsHexDigit(text[i + 17])) continue;

                bool ok = true;
                for (int g = 0; g < 6; g++)
                {
                    if (!IsHexDigit(text[i + g * 3]) || !IsHexDigit(text[i + g * 3 + 1]))
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok)
                {
                    string mac = text.Substring(i, 17).Replace("-", ":").ToUpperInvariant();
                    if (seen.Add(mac)) list.Add(mac);
                    i += 16;
                }
            }
        }

        private static bool IsHexDigit(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        private static TvConfig LoadTvConfig(string deviceId)
        {
            TvConfig cfg = new TvConfig();
            cfg.Ip = null;
            cfg.Macs = new List<string>();
            cfg.Keys = new List<KeyCandidate>();
            HashSet<string> seenMacs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenKeys = new HashSet<string>(StringComparer.Ordinal);

            // 1) Read lgtvremote devices.json (client_key, unsigned flag, wired MAC + wifi_mac)
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string lgtvRemoteCfg = Path.Combine(userProfile, @".config\lgtvremote\devices.json");
            if (File.Exists(lgtvRemoteCfg))
            {
                try
                {
                    string txt = File.ReadAllText(lgtvRemoteCfg, Encoding.UTF8);
                    string targetKey = ExtractJsonString(txt, "default");
                    string scope = !string.IsNullOrEmpty(targetKey) ? ExtractJsonSection(txt, targetKey) : null;
                    if (string.IsNullOrEmpty(scope)) scope = txt;

                    string ipVal = ExtractJsonString(scope, "ip");
                    if (!string.IsNullOrEmpty(ipVal) && string.IsNullOrEmpty(cfg.Ip)) cfg.Ip = ipVal;

                    bool? uFlag = ExtractJsonBool(scope, "lg_uses_unsigned_registration");
                    bool preferUnsigned = uFlag.HasValue ? uFlag.Value : true;

                    string ck = ExtractJsonString(scope, "client_key");
                    AddUniqueKey(ck, preferUnsigned, seenKeys, cfg.Keys);
                    CollectMacsFromText(scope, seenMacs, cfg.Macs);
                }
                catch { }
            }

            // 2) Also read LGTV Companion config.json (IP, SessionKey, MAC)
            string lgtvcCfg = @"C:\ProgramData\LGTV Companion\config.json";
            if (File.Exists(lgtvcCfg))
            {
                try
                {
                    string txt = File.ReadAllText(lgtvcCfg, Encoding.UTF8);
                    string scope = ExtractJsonSection(txt, deviceId);
                    if (string.IsNullOrEmpty(scope)) scope = txt;

                    string ipVal = ExtractJsonString(scope, "IP");
                    if (!string.IsNullOrEmpty(ipVal) && string.IsNullOrEmpty(cfg.Ip)) cfg.Ip = ipVal;

                    string sk = ExtractJsonString(scope, "SessionKey");
                    AddUniqueKey(sk, true, seenKeys, cfg.Keys);
                    CollectMacsFromText(scope, seenMacs, cfg.Macs);
                }
                catch { }
            }

            return cfg;
        }

        private static string ExtractJsonSection(string json, string key)
        {
            string marker = "\"" + key + "\"";
            int idx = json.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;
            int braceStart = json.IndexOf('{', idx);
            if (braceStart < 0) return null;

            int depth = 0;
            bool inString = false;
            bool escaped = false;
            for (int i = braceStart; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') { inString = true; continue; }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return json.Substring(braceStart, i - braceStart + 1);
                    }
                }
            }
            return null;
        }

        private static void AddUniqueKey(string key, bool preferUnsigned, HashSet<string> seen, List<KeyCandidate> list)
        {
            if (string.IsNullOrEmpty(key)) return;
            string trimmed = key.Trim();
            if (trimmed.Length > 0 && seen.Add(trimmed))
            {
                KeyCandidate cand = new KeyCandidate();
                cand.Key = trimmed;
                cand.PreferUnsigned = preferUnsigned;
                list.Add(cand);
            }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static void WakeWindowsDisplay()
        {
            try
            {
                SetThreadExecutionState(ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED);
            }
            catch { }
        }

        private static void WriteLog(string logFile, string message)
        {
            try
            {
                string line = string.Format("{0} ({1}ms) {2}{3}",
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    GlobalWatch.ElapsedMilliseconds,
                    message,
                    Environment.NewLine);
                File.AppendAllText(logFile, line, new UTF8Encoding(false));
            }
            catch { }
        }

        private static void RotateLogIfNeeded(string logFile)
        {
            try
            {
                FileInfo fi = new FileInfo(logFile);
                if (fi.Exists && fi.Length > MaxLogBytes)
                {
                    string[] lines = File.ReadAllLines(logFile, Encoding.UTF8);
                    int keep = Math.Min(200, lines.Length);
                    string[] tail = new string[keep];
                    Array.Copy(lines, lines.Length - keep, tail, 0, keep);
                    File.WriteAllLines(logFile, tail, new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }
}
