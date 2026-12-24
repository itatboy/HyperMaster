using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HyperMaster
{
    /// <summary>
    /// usbipd-win 命令行封装：设备枚举、共享/取消共享、断开连接、安装与按需提权。
    /// </summary>
    internal static class Usbipd
    {
        private static readonly Regex DeviceRegex = new Regex(
            @"^\s*(\d+-\d+)\s+([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\s+(.+?)\s{2,}(.+?)\s*$",
            RegexOptions.Compiled);
        private static readonly Regex DeviceLooseRegex = new Regex(
            @"^\s*(\d+-\d+)\s+([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\s+(.+?)\s*$",
            RegexOptions.Compiled);

        private static bool IsAdmin =>
            new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        internal static Dictionary<string, object> Ok(string output = null) =>
            new Dictionary<string, object> { ["ok"] = true, ["output"] = output ?? "", ["error"] = null };

        internal static Dictionary<string, object> Err(string error) =>
            new Dictionary<string, object> { ["ok"] = false, ["output"] = "", ["error"] = error };

        /// <summary>启动检测：安装状态、版本、管理员权限、持久化设备数。</summary>
        public static Dictionary<string, object> GetStatus()
        {
            string exe = Find();
            string version = "";
            int persisted = 0;
            if (exe != null)
            {
                var v = Run(exe, "--version");
                if (v.ExitCode == 0)
                {
                    var m = Regex.Match(v.Output, @"(\d+\.\d+\.\d+)");
                    version = m.Success ? m.Groups[1].Value : v.Output.Split('\n')[0].Trim();
                }
                var s = Run(exe, "state");
                int idx = s.Output.IndexOf('{');
                if (s.ExitCode == 0 && idx >= 0)
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(s.Output.Substring(idx));
                        if (TryGetProp(doc.RootElement, "Devices", out var arr) && arr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var item in arr.EnumerateArray())
                            {
                                bool hasGuid = TryGetProp(item, "PersistedGuid", out var g) && g.ValueKind == JsonValueKind.String;
                                bool bound = TryGetProp(item, "BusId", out var b) && b.ValueKind != JsonValueKind.Null;
                                if (hasGuid && !bound) persisted++;
                            }
                        }
                    }
                    catch { }
                }
            }
            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["installed"] = exe != null,
                ["version"] = version,
                ["admin"] = IsAdmin,
                ["persisted"] = persisted,
                ["os"] = Environment.OSVersion.VersionString
            };
        }

        /// <summary>解析 usbipd list，并用 usbipd state 补充已连接目标。</summary>
        public static Dictionary<string, object> GetDevices()
        {
            string exe = Find();
            if (exe == null) return Err("usbipd-win 未安装");

            var r = Run(exe, "list");
            if (r.ExitCode != 0) return Err(r.Output);

            var list = new List<Dictionary<string, object>>();
            var seen = new HashSet<string>();
            foreach (string line in r.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (Regex.IsMatch(line, @"^\s*(Connected|Persisted):")) continue;
                if (Regex.IsMatch(line, @"^\s*BUSID\s+VID:PID")) continue;

                string busId, vidpid, name, rawState = "Not shared";
                Match m = DeviceRegex.Match(line);
                if (m.Success)
                {
                    busId = m.Groups[1].Value;
                    vidpid = m.Groups[2].Value.ToUpperInvariant();
                    name = m.Groups[3].Value.Trim();
                    rawState = m.Groups[4].Value.Trim();
                }
                else
                {
                    m = DeviceLooseRegex.Match(line);
                    if (!m.Success) continue;
                    busId = m.Groups[1].Value;
                    vidpid = m.Groups[2].Value.ToUpperInvariant();
                    name = m.Groups[3].Value.Trim();
                }
                if (!seen.Add(busId)) continue;

                string state = "none";
                string target = null;
                if (Regex.IsMatch(rawState, "^Attached"))
                {
                    state = "attached";
                    var wsl = Regex.Match(rawState, @"WSL\s*[:\-]?\s*(.+)$");
                    if (wsl.Success) target = "WSL: " + wsl.Groups[1].Value.Trim();
                    else target = "WSL";
                }
                else if (Regex.IsMatch(rawState, "^Shared")) state = "shared";

                list.Add(new Dictionary<string, object>
                {
                    ["busid"] = busId, ["vidpid"] = vidpid, ["name"] = name,
                    ["state"] = state, ["target"] = target
                });
            }

            var sr = Run(exe, "state");
            int idx = sr.Output.IndexOf('{');
            if (sr.ExitCode == 0 && idx >= 0)
            {
                try
                {
                    using var doc = JsonDocument.Parse(sr.Output.Substring(idx));
                    if (TryGetProp(doc.RootElement, "Devices", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in arr.EnumerateArray())
                        {
                            if (!TryGetProp(item, "BusId", out var busEl) || busEl.ValueKind != JsonValueKind.String) continue;
                            var d = list.Find(x => (string)x["busid"] == busEl.GetString());
                            if (d == null || (string)d["state"] != "attached" || d["target"] != null) continue;
                            if (TryGetProp(item, "ClientIPAddress", out var ip) && ip.ValueKind == JsonValueKind.String)
                                d["target"] = "客户端 " + ip.GetString();
                        }
                    }
                }
                catch { }
            }
            return new Dictionary<string, object> { ["ok"] = true, ["devices"] = list };
        }

        /// <summary>bind / unbind 需要管理员权限，非管理员时按需 UAC 提权。</summary>
        public static Dictionary<string, object> InvokePrivileged(string action, string busId)
        {
            string exe = Find();
            if (exe == null) return Err("usbipd-win 未安装");
            string[] args = action == "bind"
                ? new[] { "bind", "--busid", busId }
                : new[] { "unbind", "--busid", busId };

            if (IsAdmin)
            {
                var r = Run(exe, args);
                return r.ExitCode == 0 ? Ok(r.Output) : Err(r.Output);
            }
            return RunElevatedWorker(new[] { "--worker", action, busId });
        }

        /// <summary>断开已连接的设备（取消共享前由前端自动调用）。</summary>
        public static Dictionary<string, object> Detach(string busId)
        {
            string exe = Find();
            if (exe == null) return Err("usbipd-win 未安装");
            var r = Run(exe, "detach", "--busid", busId);
            return r.ExitCode == 0 ? Ok(r.Output) : Err(r.Output);
        }

        /// <summary>安装 usbipd-win：优先 winget，失败回退官方 MSI；按需 UAC 提权。</summary>
        public static Dictionary<string, object> Install()
        {
            return IsAdmin ? InstallCore() : RunElevatedWorker(new[] { "--install-worker" });
        }

        // ---------- UAC 提权工作进程 ----------

        public static int RunWorker(string[] args)
        {
            string action = args.Length > 1 ? args[1] : "";
            string busId = args.Length > 2 ? args[2] : "";
            var result = InvokePrivileged(action, busId);
            WriteResult(GetArg(args, "--log"), result);
            return result.ContainsKey("error") && result["error"] != null ? 1 : 0;
        }

        public static int RunInstallWorker(string[] args)
        {
            var result = InstallCore();
            WriteResult(GetArg(args, "--log"), result);
            return result.ContainsKey("error") && result["error"] != null ? 1 : 0;
        }

        private static Dictionary<string, object> RunElevatedWorker(string[] workerArgs)
        {
            string log = Path.Combine(Path.GetTempPath(), "hyperv-worker-" + Guid.NewGuid().ToString("N") + ".json");
            string exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule.FileName;
            var sb = new StringBuilder();
            foreach (string a in workerArgs) AppendQuoted(sb, a);
            AppendQuoted(sb, "--log");
            AppendQuoted(sb, log);

            var psi = new ProcessStartInfo(exePath)
            {
                Verb = "runas",
                UseShellExecute = true,
                Arguments = sb.ToString().Trim()
            };
            try
            {
                using var p = Process.Start(psi);
                p.WaitForExit();
            }
            catch (Exception ex) { return Err(ex.Message); }

            string json = File.Exists(log) ? File.ReadAllText(log, Encoding.UTF8) : null;
            try { File.Delete(log); } catch { }
            if (string.IsNullOrEmpty(json)) return Err("已取消管理员授权");
            try
            {
                using var doc = JsonDocument.Parse(json);
                bool ok = TryGetProp(doc.RootElement, "ok", out var okEl) && okEl.ValueKind == JsonValueKind.True;
                string output = GetString(doc.RootElement, "output");
                string error = GetString(doc.RootElement, "error");
                return ok ? Ok(output) : Err(error ?? "操作失败");
            }
            catch (Exception ex) { return Err(ex.Message); }
        }

        private static void WriteResult(string logFile, Dictionary<string, object> result)
        {
            if (string.IsNullOrEmpty(logFile)) return;
            File.WriteAllText(logFile, JsonSerializer.Serialize(result), new UTF8Encoding(false));
        }

        private static string GetArg(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        private static void AppendQuoted(StringBuilder sb, string value)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append('"').Append(value.Replace("\"", "\\\"")).Append('"');
        }

        // ---------- 安装流程 ----------

        private static Dictionary<string, object> InstallCore()
        {
            var log = new List<string>();
            string winget = FindInPath("winget.exe");
            if (winget != null)
            {
                log.Add("winget install --id Dorssel.usbipd-win -e --accept-source-agreements --accept-package-agreements --silent");
                var r = Run(winget, "install", "--id", "Dorssel.usbipd-win", "-e",
                    "--accept-source-agreements", "--accept-package-agreements", "--silent");
                log.Add(r.Output);
                if (r.ExitCode == 0 && Find() != null) return Ok(string.Join("\n", log));
                log.Add("winget 方式未成功，尝试官方 MSI 安装包…");
            }
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("HyperMaster/1.0");
                string json = http.GetStringAsync("https://api.github.com/repos/dorssel/usbipd-win/releases/latest")
                    .GetAwaiter().GetResult();
                string url = null;
                using (var doc = JsonDocument.Parse(json))
                {
                    if (TryGetProp(doc.RootElement, "assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            string name = GetString(asset, "name");
                            if (name != null && name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                            {
                                url = GetString(asset, "browser_download_url");
                                break;
                            }
                        }
                    }
                }
                if (url == null) throw new Exception("未找到官方 MSI 安装包");

                string msi = Path.Combine(Path.GetTempPath(), "usbipd-win-setup.msi");
                log.Add("下载 " + url);
                byte[] bytes = http.GetByteArrayAsync(url).GetAwaiter().GetResult();
                File.WriteAllBytes(msi, bytes);
                log.Add("msiexec /i \"" + msi + "\" /qn /norestart");
                var r = Run("msiexec.exe", "/i", msi, "/qn", "/norestart");
                log.Add(r.Output);
                try { File.Delete(msi); } catch { }

                bool installed = Find() != null;
                string text = string.Join("\n", log);
                return installed ? Ok(text) : Err(text + "\n安装结束但未检测到 usbipd，请重启电脑或手动安装");
            }
            catch (Exception ex)
            {
                return Err(string.Join("\n", log) + "\n安装失败：" + ex.Message);
            }
        }

        // ---------- 进程与 JSON 辅助 ----------

        public static string Find()
        {
            string path = FindInPath("usbipd.exe") ?? FindInPath("usbipd.cmd");
            if (path != null) return path;
            string fixedPath = @"C:\Program Files\usbipd-win\usbipd.exe";
            return File.Exists(fixedPath) ? fixedPath : null;
        }

        private static string FindInPath(string file)
        {
            string env = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in env.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(dir.Trim('"'), file);
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }
            return null;
        }

        private static (int ExitCode, string Output) Run(string exe, params string[] args)
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (string a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit();
            return (p.ExitCode, (stdout + stderr).Trim());
        }

        internal static string GetString(JsonElement obj, string name)
        {
            if (!TryGetProp(obj, name, out var el) || el.ValueKind != JsonValueKind.String) return null;
            return el.GetString();
        }

        private static bool TryGetProp(JsonElement obj, string name, out JsonElement value)
        {
            if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out value))
                return true;
            if (obj.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in obj.EnumerateObject())
                {
                    if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        value = prop.Value;
                        return true;
                    }
                }
            }
            value = default;
            return false;
        }
    }
}
