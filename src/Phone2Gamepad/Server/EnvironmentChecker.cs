using System.Diagnostics;
using System.IO;
using System.Net.Http;
using Microsoft.Win32;

namespace Phone2Gamepad.Server;

public sealed record FirewallStatus(bool IsHardenedConfigured, bool HasAnyRule);

public enum FirewallOperationResult
{
    Success,
    Cancelled,
    Failed
}

public static class EnvironmentChecker
{
    public const string ViGEmDownloadUrl = "https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0";
    public const string ViGEmInstallerUrl = "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe";
    public const string UdpFirewallRuleName = "Phone2Gamepad (WebRTC UDP)";

    public static string GetFirewallRuleName(int port) => $"Phone2Gamepad (TCP {port})";

    public static bool IsViGEmServiceRegistered()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\ViGEmBus");
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    public static FirewallStatus GetFirewallStatus(int port, string? exePath = null)
    {
        if (port <= 0)
            return new FirewallStatus(false, false);

        exePath ??= Environment.ProcessPath;

        string? tcpOutput = QueryRuleVerbose(GetFirewallRuleName(port));
        string? udpOutput = QueryRuleVerbose(UdpFirewallRuleName);

        bool hasAny = tcpOutput is not null || udpOutput is not null;
        bool tcpOk = tcpOutput is not null && IsHardenedRuleOutputValid(tcpOutput, exePath);
        bool udpOk = string.IsNullOrWhiteSpace(exePath) ||
                     (udpOutput is not null && IsHardenedRuleOutputValid(udpOutput, exePath));

        return new FirewallStatus(tcpOk && udpOk, hasAny);
    }

    public static bool IsFirewallRulePresent(int port) => GetFirewallStatus(port).IsHardenedConfigured;

    /// <summary>
    /// Validates verbose output from `netsh advfirewall firewall show rule name="..." verbose`
    /// to ensure the rule is enabled, inbound, allowed, bound to the current executable path,
    /// and restricted to LocalSubnet. Supports both English and Simplified Chinese Windows labels.
    /// </summary>
    public static bool IsHardenedRuleOutputValid(string output, string? exePath)
    {
        if (string.IsNullOrWhiteSpace(output))
            return false;

        bool enabledOk = false;
        bool directionOk = false;
        bool actionOk = false;
        bool remoteIpOk = false;
        bool programOk = string.IsNullOrWhiteSpace(exePath);

        foreach (string rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            int colonIdx = rawLine.IndexOf(':');
            if (colonIdx <= 0 || colonIdx >= rawLine.Length - 1)
                continue;

            string key = rawLine[..colonIdx].Trim();
            string value = rawLine[(colonIdx + 1)..].Trim();

            if (key.Equals("Enabled", StringComparison.OrdinalIgnoreCase) || key == "已启用")
            {
                enabledOk = value.Equals("Yes", StringComparison.OrdinalIgnoreCase) || value == "是";
            }
            else if (key.Equals("Direction", StringComparison.OrdinalIgnoreCase) || key == "方向")
            {
                directionOk = value.Equals("In", StringComparison.OrdinalIgnoreCase) || value == "入";
            }
            else if (key.Equals("Action", StringComparison.OrdinalIgnoreCase) || key == "操作")
            {
                actionOk = value.Equals("Allow", StringComparison.OrdinalIgnoreCase) || value == "允许";
            }
            else if (key.Equals("RemoteIP", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("远程 IP", StringComparison.OrdinalIgnoreCase) ||
                     key == "远程IP")
            {
                bool containsAny = value.Contains("Any", StringComparison.OrdinalIgnoreCase) || value.Contains("任何");
                bool containsLocalSubnet = value.Contains("LocalSubnet", StringComparison.OrdinalIgnoreCase) ||
                                           value.Contains("本地子网");
                remoteIpOk = !containsAny && containsLocalSubnet;
            }
            else if (!programOk &&
                     (key.Equals("Program", StringComparison.OrdinalIgnoreCase) || key == "程序"))
            {
                programOk = value.Equals(exePath, StringComparison.OrdinalIgnoreCase);
            }
        }

        return enabledOk && directionOk && actionOk && remoteIpOk && programOk;
    }

    public static string BuildAddFirewallCommand(int port, string? exePath)
    {
        string tcpRule = GetFirewallRuleName(port);
        string programPart = !string.IsNullOrWhiteSpace(exePath) ? $" program=\"{exePath}\"" : string.Empty;

        string deleteTcp = $"netsh advfirewall firewall delete rule name=\"{tcpRule}\" >nul 2>&1";
        string addTcp = $"netsh advfirewall firewall add rule name=\"{tcpRule}\" dir=in action=allow protocol=TCP localport={port}{programPart} remoteip=localsubnet profile=any";

        if (string.IsNullOrWhiteSpace(exePath))
            return $"({deleteTcp} & {addTcp})";

        string deleteUdp = $"netsh advfirewall firewall delete rule name=\"{UdpFirewallRuleName}\" >nul 2>&1";
        string addUdp = $"netsh advfirewall firewall add rule name=\"{UdpFirewallRuleName}\" dir=in action=allow protocol=UDP{programPart} remoteip=localsubnet profile=any";

        return $"({deleteTcp} & {addTcp}) && ({deleteUdp} & {addUdp})";
    }

    public static string BuildRemoveFirewallCommand(int port)
    {
        string tcpRule = GetFirewallRuleName(port);
        return $"netsh advfirewall firewall delete rule name=\"{tcpRule}\" >nul 2>&1 & netsh advfirewall firewall delete rule name=\"{UdpFirewallRuleName}\" >nul 2>&1 & exit /b 0";
    }

    private static string? QueryRuleVerbose(string ruleName)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = $"advfirewall firewall show rule name=\"{ruleName}\" verbose",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return null;

            string output = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(3000))
            {
                try { proc.Kill(); } catch { /* ignore */ }
                return null;
            }

            return proc.ExitCode == 0 ? output : null;
        }
        catch
        {
            return null;
        }
    }

    public static FirewallOperationResult TryAddFirewallRuleElevated(int port, out string? error)
    {
        string command = BuildAddFirewallCommand(port, Environment.ProcessPath);
        return RunElevatedCmd(command, out error);
    }

    public static FirewallOperationResult TryRemoveFirewallRulesElevated(int port, out string? error)
    {
        string command = BuildRemoveFirewallCommand(port);
        return RunElevatedCmd(command, out error);
    }

    private static FirewallOperationResult RunElevatedCmd(string command, out string? error)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/d /s /c \"{command}\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var proc = Process.Start(psi);
            if (proc is null)
            {
                error = "Unable to start elevated process.";
                return FirewallOperationResult.Failed;
            }

            if (!proc.WaitForExit(15000))
            {
                error = "Operation timed out.";
                return FirewallOperationResult.Failed;
            }

            if (proc.ExitCode == 0)
            {
                error = null;
                return FirewallOperationResult.Success;
            }

            error = $"exit code {proc.ExitCode}";
            return FirewallOperationResult.Failed;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            error = null;
            return FirewallOperationResult.Cancelled;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return FirewallOperationResult.Failed;
        }
    }

    public static void OpenUrl(string url)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        });
    }

    public static async Task<(bool Launched, string? Error)> DownloadAndRunViGEmInstallerAsync(
        IProgress<int>? downloadPercent = null,
        Action? onInstallerStarted = null,
        CancellationToken ct = default)
    {
        string targetPath = Path.Combine(Path.GetTempPath(), "ViGEmBus_1.22.0_x64_x86_arm64.exe");

        try
        {
            if (!File.Exists(targetPath) || new FileInfo(targetPath).Length < 100_000)
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Phone2Gamepad/1.0");

                using var resp = await http.GetAsync(ViGEmInstallerUrl, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();

                long? totalBytes = resp.Content.Headers.ContentLength;
                await using var netStream = await resp.Content.ReadAsStreamAsync(ct);
                await using var fileStream = File.Create(targetPath);

                var buffer = new byte[65536];
                long readTotal = 0;
                int lastReported = -1;
                int read;
                while ((read = await netStream.ReadAsync(buffer, ct)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    readTotal += read;
                    if (totalBytes is > 0)
                    {
                        int pct = (int)Math.Clamp(readTotal * 100 / totalBytes.Value, 0, 100);
                        if (pct != lastReported)
                        {
                            lastReported = pct;
                            downloadPercent?.Report(pct);
                        }
                    }
                }
            }
            else
            {
                downloadPercent?.Report(100);
            }

            onInstallerStarted?.Invoke();

            var psi = new ProcessStartInfo
            {
                FileName = targetPath,
                UseShellExecute = true
            };
            using var proc = Process.Start(psi);
            if (proc is null)
                return (false, "Unable to start ViGEmBus installer.");

            await proc.WaitForExitAsync(ct);
            return (true, null);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (false, "UAC cancelled");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
