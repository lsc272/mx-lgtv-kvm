using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace TvScreenControl
{
    internal static class Program
    {
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;
        private const uint ES_DISPLAY_REQUIRED = 0x00000002;
        private const long MaxLogBytes = 524288;

        private static readonly Regex ReturnValueTrueRegex =
            new Regex("\"returnValue\"\\s*:\\s*true", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex StateValueRegex =
            new Regex("\"state\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex IpFieldRegex =
            new Regex("\"(?:IP|ip)\"\\s*:\\s*\"(\\d+\\.\\d+\\.\\d+\\.\\d+)\"", RegexOptions.Compiled);
        private static readonly Regex DefaultFieldRegex =
            new Regex("\"default\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex MacAddressRegex =
            new Regex("\\b([0-9A-Fa-f]{2}(?:[:-][0-9A-Fa-f]{2}){5})\\b", RegexOptions.Compiled);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool LockWorkStation();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetThreadExecutionState(uint esFlags);

        private sealed class TvStatus
        {
            public string Power;
            public string State;
            public string Raw;
        }

        private sealed class ActionResult
        {
            public bool Ok;
            public string Raw;
        }

        private sealed class TvNetInfo
        {
            public string Ip;
            public List<string> Macs;
        }

        private static int Main(string[] args)
        {
            string mode = "screen";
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
                    mode = a.Trim().ToLowerInvariant();
                }
            }

            string lgtvCli = Environment.GetEnvironmentVariable("LGTVCLI_BIN");
            if (string.IsNullOrEmpty(lgtvCli))
            {
                lgtvCli = @"C:\Program Files\LGTV Companion\LGTVcli.exe";
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string logDir = Path.Combine(localAppData, @"CleverSwitch\Logs");
            string logFile = Path.Combine(logDir, "tv_screen_control.log");

            try { Directory.CreateDirectory(logDir); } catch { }

            TvNetInfo netInfo = LoadTvNetInfo(device);

            if (mode == "status")
            {
                TvStatus st = File.Exists(lgtvCli) ? GetTvPowerState(lgtvCli, device, netInfo.Ip) : new TvStatus { Power = "off", State = "", Raw = "LGTVcli missing" };
                Console.WriteLine(string.Format("power={0} state={1} ip={2} macs={3} raw={4}",
                    st.Power, st.State, netInfo.Ip ?? "", string.Join(",", netInfo.Macs.ToArray()), st.Raw));
                return 0;
            }

            if (mode == "wol")
            {
                string wolSummary;
                bool ok = SendNativeWol(netInfo, out wolSummary);
                Console.WriteLine(wolSummary);
                return ok ? 0 : 1;
            }

            if (!File.Exists(lgtvCli))
            {
                WriteLog(logFile, "[ERROR] LGTVcli.exe not found: " + lgtvCli);
                return 1;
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

                try
                {
                    RotateLogIfNeeded(logFile);

                    TvStatus st = GetTvPowerState(lgtvCli, device, netInfo.Ip);
                    string tag = string.Format("({0}/{1})", st.Power, st.State);

                    if (mode == "screen")
                    {
                        if (st.Power != "on")
                        {
                            string wolSummary;
                            bool wolOk = SendNativeWol(netInfo, out wolSummary);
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
                            ActionResult res = InvokeTvAction(lgtvCli, device, "-screenOff", 1);
                            if (res.Ok)
                            {
                                if (lockOnScreenOff)
                                {
                                    LockWorkStation();
                                    WriteLog(logFile, "[OK] mode=screen status=" + tag + " -> -screenOff + Windows lock: " + res.Raw);
                                }
                                else
                                {
                                    WriteLog(logFile, "[OK] mode=screen status=" + tag + " -> -screenOff (no lock): " + res.Raw);
                                }
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=screen status=" + tag + " -> -screenOff failed: " + res.Raw);
                            return 1;
                        }
                        else
                        {
                            ActionResult res = InvokeTvAction(lgtvCli, device, "-screenOn", 1);
                            if (res.Ok)
                            {
                                WakeWindowsDisplay();
                                WriteLog(logFile, "[OK] mode=screen status=" + tag + " -> -screenOn + wake display: " + res.Raw);
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=screen status=" + tag + " -> -screenOn failed: " + res.Raw);
                            return 1;
                        }
                    }
                    else
                    {
                        if (st.Power == "on")
                        {
                            ActionResult res = InvokeTvAction(lgtvCli, device, "-powerOff", 1);
                            if (res.Ok)
                            {
                                if (lockOnScreenOff)
                                {
                                    LockWorkStation();
                                    WriteLog(logFile, "[OK] mode=power status=" + tag + " -> -powerOff + Windows lock: " + res.Raw);
                                }
                                else
                                {
                                    WriteLog(logFile, "[OK] mode=power status=" + tag + " -> -powerOff (no lock): " + res.Raw);
                                }
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=power status=" + tag + " -> -powerOff failed: " + res.Raw);
                            return 1;
                        }
                        else
                        {
                            string wolSummary;
                            bool wolOk = SendNativeWol(netInfo, out wolSummary);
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
                finally
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
            }
        }

        private static TvNetInfo LoadTvNetInfo(string deviceId)
        {
            TvNetInfo info = new TvNetInfo();
            info.Ip = null;
            info.Macs = new List<string>();
            HashSet<string> seenMacs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1) Read LGTV Companion config.json (ProgramData)
            string lgtvcCfg = @"C:\ProgramData\LGTV Companion\config.json";
            if (File.Exists(lgtvcCfg))
            {
                try
                {
                    string txt = File.ReadAllText(lgtvcCfg, Encoding.UTF8);
                    string scope = ExtractJsonSection(txt, deviceId);
                    if (string.IsNullOrEmpty(scope)) scope = txt;

                    Match ipMatch = IpFieldRegex.Match(scope);
                    if (ipMatch.Success && string.IsNullOrEmpty(info.Ip))
                    {
                        info.Ip = ipMatch.Groups[1].Value;
                    }
                    foreach (Match m in MacAddressRegex.Matches(scope))
                    {
                        AddUniqueMac(m.Groups[1].Value, seenMacs, info.Macs);
                    }
                }
                catch { }
            }

            // 2) Also read lgtvremote devices.json (contains both wired MAC and wifi_mac if present)
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string lgtvRemoteCfg = Path.Combine(userProfile, @".config\lgtvremote\devices.json");
            if (File.Exists(lgtvRemoteCfg))
            {
                try
                {
                    string txt = File.ReadAllText(lgtvRemoteCfg, Encoding.UTF8);
                    string targetKey = info.Ip;
                    if (string.IsNullOrEmpty(targetKey))
                    {
                        Match defMatch = DefaultFieldRegex.Match(txt);
                        if (defMatch.Success) targetKey = defMatch.Groups[1].Value;
                    }
                    string scope = !string.IsNullOrEmpty(targetKey) ? ExtractJsonSection(txt, targetKey) : null;
                    if (string.IsNullOrEmpty(scope)) scope = txt;

                    Match ipMatch = IpFieldRegex.Match(scope);
                    if (ipMatch.Success && string.IsNullOrEmpty(info.Ip))
                    {
                        info.Ip = ipMatch.Groups[1].Value;
                    }
                    foreach (Match m in MacAddressRegex.Matches(scope))
                    {
                        AddUniqueMac(m.Groups[1].Value, seenMacs, info.Macs);
                    }
                }
                catch { }
            }

            return info;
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

        private static void AddUniqueMac(string rawMac, HashSet<string> seen, List<string> list)
        {
            string norm = rawMac.Replace("-", ":").ToUpperInvariant();
            if (norm.Length == 17 && seen.Add(norm))
            {
                list.Add(norm);
            }
        }

        private static bool IsTcpPortOpen(string ip, int port, int timeoutMs)
        {
            if (string.IsNullOrEmpty(ip)) return true;
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(ip, port, null, null);
                    try
                    {
                        bool signaled = ar.AsyncWaitHandle.WaitOne(timeoutMs, false);
                        if (!signaled) return false;
                        client.EndConnect(ar);
                        return true;
                    }
                    finally
                    {
                        try { ar.AsyncWaitHandle.Close(); } catch { }
                    }
                }
            }
            catch
            {
                return false;
            }
        }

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

        private static bool SendNativeWol(TvNetInfo netInfo, out string summary)
        {
            if (netInfo.Macs.Count == 0)
            {
                summary = "no TV MAC addresses found in config";
                return false;
            }

            List<IPAddress> targets = new List<IPAddress>();
            if (!string.IsNullOrEmpty(netInfo.Ip))
            {
                string[] parts = netInfo.Ip.Split('.');
                IPAddress subnetBc;
                if (parts.Length == 4 && IPAddress.TryParse(parts[0] + "." + parts[1] + "." + parts[2] + ".255", out subnetBc))
                {
                    targets.Add(subnetBc);
                }
                IPAddress directIp;
                if (IPAddress.TryParse(netInfo.Ip, out directIp))
                {
                    targets.Add(directIp);
                }
            }
            targets.Add(IPAddress.Broadcast);

            List<IPAddress> localIps = GetLocalLanAddresses(netInfo.Ip);
            if (localIps.Count == 0) localIps.Add(IPAddress.Any);

            int[] ports = new int[] { 9, 7 };
            int sentCount = 0;

            // Send 3 quick bursts (0ms, 250ms, 500ms) for Wi-Fi WOL reliability without long blocking
            for (int burst = 0; burst < 3; burst++)
            {
                foreach (IPAddress localIp in localIps)
                {
                    try
                    {
                        using (UdpClient udp = new UdpClient(new IPEndPoint(localIp, 0)))
                        {
                            udp.EnableBroadcast = true;
                            foreach (string mac in netInfo.Macs)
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
                string.Join(",", netInfo.Macs.ToArray()),
                string.Join(",", localIps.ConvertAll(delegate(IPAddress a) { return a.ToString(); }).ToArray()));
            return sentCount > 0;
        }

        private static string RunLgtvCli(string lgtvCli, string arguments, int timeoutMs)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = lgtvCli;
            psi.Arguments = arguments;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            using (Process p = Process.Start(psi))
            {
                if (p == null) return string.Empty;

                StringBuilder stdoutSb = new StringBuilder();
                StringBuilder stderrSb = new StringBuilder();
                object sync = new object();

                p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null)
                    {
                        lock (sync) { stdoutSb.Append(e.Data).Append(' '); }
                    }
                };
                p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null)
                    {
                        lock (sync) { stderrSb.Append(e.Data).Append(' '); }
                    }
                };

                p.BeginOutputReadLine();
                p.BeginErrorReadLine();

                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    return "timeout";
                }
                // Flush remaining asynchronous output callbacks
                p.WaitForExit();

                string combined;
                lock (sync)
                {
                    combined = (stdoutSb.ToString() + " " + stderrSb.ToString())
                        .Replace("\r", " ")
                        .Replace("\n", " ")
                        .Trim();
                }
                return combined;
            }
        }

        private static TvStatus GetTvPowerState(string lgtvCli, string device, string tvIp)
        {
            TvStatus st = new TvStatus();
            st.Power = "off";
            st.State = string.Empty;
            st.Raw = string.Empty;

            // Fast TCP 3001 probe: tolerate Wi-Fi DTIM wakeup (~1.2s) while failing fast when TV is off
            if (!IsTcpPortOpen(tvIp, 3001, 1200))
            {
                st.Raw = "tcp:3001 unreachable";
                return st;
            }

            string raw = RunLgtvCli(lgtvCli, "-request com.webos.service.tvpower/power/getPowerState " + device, 5000);
            st.Raw = raw;

            if (ReturnValueTrueRegex.IsMatch(raw))
            {
                Match m = StateValueRegex.Match(raw);
                if (m.Success)
                {
                    string state = m.Groups[1].Value.Trim().ToLowerInvariant();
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
            }
            return st;
        }

        private static ActionResult InvokeTvAction(string lgtvCli, string device, string actionArg, int retries)
        {
            string lastRaw = string.Empty;
            for (int attempt = 0; attempt <= retries; attempt++)
            {
                lastRaw = RunLgtvCli(lgtvCli, actionArg + " " + device, 8000);
                if (ReturnValueTrueRegex.IsMatch(lastRaw))
                {
                    ActionResult ok = new ActionResult();
                    ok.Ok = true;
                    ok.Raw = lastRaw;
                    return ok;
                }
                if (attempt < retries)
                {
                    Thread.Sleep(500);
                }
            }
            ActionResult fail = new ActionResult();
            fail.Ok = false;
            fail.Raw = lastRaw;
            return fail;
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
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + Environment.NewLine;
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
