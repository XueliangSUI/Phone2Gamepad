using System.Diagnostics;
using Microsoft.Win32;

namespace Phone2Gamepad.Server;

public static class EnvironmentChecker
{
    public const string ViGEmDownloadUrl = "https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0";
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

    public static bool IsFirewallRulePresent(int port)
    {
        return RuleExists(GetFirewallRuleName(port)) && RuleExists(UdpFirewallRuleName);
    }

    private static bool RuleExists(string ruleName)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = $"advfirewall firewall show rule name=\"{ruleName}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return false;
            proc.WaitForExit(3000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryAddFirewallRuleElevated(int port, out string? error)
    {
        try
        {
            string ruleName = GetFirewallRuleName(port);
            string udpRuleName = "Phone2Gamepad (WebRTC UDP)";
            string exePath = Environment.ProcessPath ?? string.Empty;
            string udpCmd = !string.IsNullOrEmpty(exePath)
                ? $" & netsh advfirewall firewall delete rule name=\"{udpRuleName}\" >nul 2>&1 & netsh advfirewall firewall add rule name=\"{udpRuleName}\" dir=in action=allow protocol=UDP program=\"{exePath}\" profile=any"
                : string.Empty;

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c netsh advfirewall firewall delete rule name=\"{ruleName}\" >nul 2>&1 & netsh advfirewall firewall add rule name=\"{ruleName}\" dir=in action=allow protocol=TCP localport={port} profile=any{udpCmd}",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var proc = Process.Start(psi);
            if (proc is null)
            {
                error = "无法启动防火墙配置进程。";
                return false;
            }

            proc.WaitForExit(10000);
            if (proc.ExitCode == 0)
            {
                error = null;
                return true;
            }

            error = $"防火墙配置返回错误码 {proc.ExitCode}。";
            return false;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            error = "用户取消了管理员权限授权。";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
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
}
