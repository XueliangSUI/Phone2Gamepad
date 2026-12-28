using System.Net.NetworkInformation;
using Phone2Gamepad.Server;
using Xunit;

namespace Phone2Gamepad.Tests;

public class NetworkHelperTests
{
    [Fact]
    public void ScoreAndSortAdapters_PrioritizesUsbAndLanOverVirtualAdapters()
    {
        var input = new[]
        {
            ("vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter", "172.24.16.1", NetworkInterfaceType.Ethernet),
            ("Clash", "Clash Tunnel", "198.18.0.1", NetworkInterfaceType.Ethernet),
            ("WLAN", "Intel(R) Wi-Fi 6E AX211", "192.168.1.42", NetworkInterfaceType.Wireless80211),
            ("Local Area Connection* 10", "Microsoft Wi-Fi Direct Virtual Adapter #2", "192.168.137.1", NetworkInterfaceType.Wireless80211),
            ("Ethernet 3", "Remote NDIS based Internet Sharing Device", "192.168.42.10", NetworkInterfaceType.Ethernet),
            ("VMware Network Adapter VMnet8", "VMware Virtual Ethernet Adapter", "192.168.118.1", NetworkInterfaceType.Ethernet),
        };

        var sorted = NetworkHelper.ScoreAndSortAdapters(input);

        // USB tethering first, then Windows Mobile Hotspot, then physical Wi-Fi, then virtual adapters
        Assert.Equal("192.168.42.10", sorted[0].IpAddress);
        Assert.True(sorted[0].IsUsbTethering);
        Assert.False(sorted[0].IsVirtual);

        Assert.Equal("192.168.137.1", sorted[1].IpAddress);
        Assert.True(sorted[1].IsHotspot);
        Assert.False(sorted[1].IsVirtual);

        Assert.Equal("192.168.1.42", sorted[2].IpAddress);
        Assert.False(sorted[2].IsVirtual);

        Assert.True(sorted[3].IsVirtual);
        Assert.True(sorted[4].IsVirtual);
        Assert.True(sorted[5].IsVirtual);
    }
}
