using System;
using System.Diagnostics;
using System.IO;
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

            if (!File.Exists(lgtvCli))
            {
                WriteLog(logFile, "[ERROR] LGTVcli.exe not found: " + lgtvCli);
                return 1;
            }

            if (mode == "status")
            {
                TvStatus st = GetTvPowerState(lgtvCli, device);
                Console.WriteLine(string.Format("power={0} state={1} raw={2}", st.Power, st.State, st.Raw));
                return 0;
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

                    TvStatus st = GetTvPowerState(lgtvCli, device);
                    string tag = string.Format("({0}/{1})", st.Power, st.State);

                    if (mode == "screen")
                    {
                        if (st.Power != "on")
                        {
                            ActionResult res = InvokeTvAction(lgtvCli, device, "-powerOn", 0);
                            if (res.Ok)
                            {
                                WakeWindowsDisplay();
                                WriteLog(logFile, "[OK] mode=screen status=" + tag + " -> -powerOn + wake display: " + res.Raw);
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=screen status=" + tag + " -> -powerOn failed: " + res.Raw);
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
                                WriteLog(logFile, "[OK] mode=power status=" + tag + " -> -powerOff: " + res.Raw);
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=power status=" + tag + " -> -powerOff failed: " + res.Raw);
                            return 1;
                        }
                        else
                        {
                            ActionResult res = InvokeTvAction(lgtvCli, device, "-powerOn", 0);
                            if (res.Ok)
                            {
                                WakeWindowsDisplay();
                                WriteLog(logFile, "[OK] mode=power status=" + tag + " -> -powerOn + wake display: " + res.Raw);
                                return 0;
                            }
                            WriteLog(logFile, "[ERROR] mode=power status=" + tag + " -> -powerOn failed: " + res.Raw);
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
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    return "timeout";
                }
                string combined = (stdout + " " + stderr).Replace("\r", " ").Replace("\n", " ").Trim();
                return combined;
            }
        }

        private static TvStatus GetTvPowerState(string lgtvCli, string device)
        {
            string raw = RunLgtvCli(lgtvCli, "-request com.webos.service.tvpower/power/getPowerState " + device, 6000);
            TvStatus st = new TvStatus();
            st.Power = "off";
            st.State = string.Empty;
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
            int timeoutMs = actionArg == "-powerOn" ? 45000 : 8000;
            for (int attempt = 0; attempt <= retries; attempt++)
            {
                lastRaw = RunLgtvCli(lgtvCli, actionArg + " " + device, timeoutMs);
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
