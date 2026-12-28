using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Phone2Gamepad.Server;

public sealed record NetworkAdapterCandidate(
    string Name,
    string Description,
    string IpAddress,
    NetworkInterfaceType InterfaceType,
    bool IsUsbTethering,
    bool IsHotspot,
    bool IsVirtual,
    int Priority)
{
    public string DisplayLabel => IsUsbTethering
        ? $"[USB 共享] {IpAddress} ({Name})"
        : IsHotspot
            ? $"[电脑热点] {IpAddress} ({Name})"
            : IsVirtual
                ? $"[虚拟网卡] {IpAddress} ({Name})"
                : $"{IpAddress} ({Name})";
}

public static class NetworkHelper
{
    private static readonly string[] VirtualKeywords =
    [
        "wsl", "vethernet", "hyper-v", "docker", "virtualbox", "vmware",
        "virtual", "loopback", "vpn", "tap", "tun", "wireguard", "tailscale",
        "zerotier", "clash", "mihomo", "sing-box", "meta", "radmin", "hamachi",
        "wintun", "openvpn", "sangfor", "cisco anyconnect", "fortinet"
    ];

    private static readonly string[] UsbTetheringKeywords =
    [
        "rndis", "remote ndis", "apple mobile device ethernet",
        "usb ethernet", "android", "usb network", "tethering"
    ];

    public static IReadOnlyList<NetworkAdapterCandidate> GetAvailableAdapters()
    {
        var raw = new List<(string Name, string Description, string Ip, NetworkInterfaceType Type)>();

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            IPInterfaceProperties props;
            try
            {
                props = nic.GetIPProperties();
            }
            catch
            {
                continue;
            }

            foreach (var unicast in props.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork)
                    continue;
                if (IPAddress.IsLoopback(unicast.Address))
                    continue;

                string ip = unicast.Address.ToString();
                if (ip.StartsWith("169.254.", StringComparison.Ordinal))
                    continue;

                raw.Add((nic.Name, nic.Description, ip, nic.NetworkInterfaceType));
            }
        }

        return ScoreAndSortAdapters(raw);
    }

    public static IReadOnlyList<NetworkAdapterCandidate> ScoreAndSortAdapters(
        IEnumerable<(string Name, string Description, string Ip, NetworkInterfaceType Type)> adapters)
    {
        var results = new List<NetworkAdapterCandidate>();

        foreach (var (name, description, ip, type) in adapters)
        {
            string combined = $"{name} {description}".ToLowerInvariant();
            bool isUsb = UsbTetheringKeywords.Any(k => combined.Contains(k, StringComparison.Ordinal));
            bool isHotspot = !isUsb && (combined.Contains("wi-fi direct", StringComparison.Ordinal) || ip == "192.168.137.1");
            bool isVirtual = !isUsb && !isHotspot && VirtualKeywords.Any(k => combined.Contains(k, StringComparison.Ordinal));

            int priority = ComputePriority(ip, type, isUsb, isHotspot, isVirtual);
            results.Add(new NetworkAdapterCandidate(name, description, ip, type, isUsb, isHotspot, isVirtual, priority));
        }

        return results
            .OrderByDescending(a => a.Priority)
            .ThenBy(a => a.IpAddress, StringComparer.Ordinal)
            .ToList();
    }

    private static int ComputePriority(string ip, NetworkInterfaceType type, bool isUsb, bool isHotspot, bool isVirtual)
    {
        if (isVirtual)
            return -100;

        int score = 0;

        if (isUsb)
            score += 95; // USB tethering is ultra-low latency
        else if (isHotspot)
            score += 90; // Windows Mobile Hotspot bypasses campus/router AP isolation
        else if (type == NetworkInterfaceType.Ethernet)
            score += 85;
        else if (type == NetworkInterfaceType.Wireless80211)
            score += 80;
        else
            score += 40;

        // Prefer standard private LAN ranges
        if (ip.StartsWith("192.168.", StringComparison.Ordinal))
            score += 20;
        else if (ip.StartsWith("10.", StringComparison.Ordinal))
            score += 15;
        else if (Is172Private(ip))
            score += 10;

        return score;
    }

    private static bool Is172Private(string ip)
    {
        if (!ip.StartsWith("172.", StringComparison.Ordinal))
            return false;

        var parts = ip.Split('.');
        return parts.Length == 4 && int.TryParse(parts[1], out int second) && second is >= 16 and <= 31;
    }
}
