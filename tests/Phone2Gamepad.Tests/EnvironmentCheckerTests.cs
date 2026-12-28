using Phone2Gamepad.Server;
using Xunit;

namespace Phone2Gamepad.Tests;

public class EnvironmentCheckerTests
{
    private const string SampleExePath = @"D:\My Folder\Phone2Gamepad.exe";

    [Fact]
    public void IsHardenedRuleOutputValid_AcceptsHardenedEnglishRule()
    {
        string output = $"""
            Rule Name:                            Phone2Gamepad (TCP 52690)
            ----------------------------------------------------------------------
            Enabled:                              Yes
            Direction:                            In
            Profiles:                             Domain,Private,Public
            LocalIP:                              Any
            RemoteIP:                             LocalSubnet
            Protocol:                             TCP
            LocalPort:                            52690
            Program:                              {SampleExePath}
            Action:                               Allow
            Ok.
            """;

        Assert.True(EnvironmentChecker.IsHardenedRuleOutputValid(output, SampleExePath));
    }

    [Fact]
    public void IsHardenedRuleOutputValid_AcceptsHardenedChineseRule()
    {
        string output = $"""
            规则名称:                             Phone2Gamepad (TCP 52690)
            ----------------------------------------------------------------------
            已启用:                               是
            方向:                                 入
            配置文件:                             域,专用,公用
            本地 IP:                              任何
            远程 IP:                              本地子网
            协议:                                 TCP
            本地端口:                             52690
            程序:                                 {SampleExePath}
            操作:                                 允许
            确定。
            """;

        Assert.True(EnvironmentChecker.IsHardenedRuleOutputValid(output, SampleExePath));
    }

    [Fact]
    public void IsHardenedRuleOutputValid_RejectsLegacyRuleWithAnyRemoteIpOrNoProgram()
    {
        string legacyOutput = """
            Rule Name:                            Phone2Gamepad (TCP 52690)
            ----------------------------------------------------------------------
            Enabled:                              Yes
            Direction:                            In
            Profiles:                             Domain,Private,Public
            LocalIP:                              Any
            RemoteIP:                             Any
            Protocol:                             TCP
            LocalPort:                            52690
            Action:                               Allow
            Ok.
            """;

        Assert.False(EnvironmentChecker.IsHardenedRuleOutputValid(legacyOutput, SampleExePath));
    }

    [Fact]
    public void IsHardenedRuleOutputValid_RejectsWrongExePathOrDisabledRule()
    {
        string wrongPath = """
            Enabled:                              Yes
            Direction:                            In
            RemoteIP:                             LocalSubnet
            Program:                              D:\Downloads\OldPhone2Gamepad.exe
            Action:                               Allow
            """;

        string disabled = $"""
            Enabled:                              No
            Direction:                            In
            RemoteIP:                             LocalSubnet
            Program:                              {SampleExePath}
            Action:                               Allow
            """;

        Assert.False(EnvironmentChecker.IsHardenedRuleOutputValid(wrongPath, SampleExePath));
        Assert.False(EnvironmentChecker.IsHardenedRuleOutputValid(disabled, SampleExePath));
    }

    [Fact]
    public void BuildAddFirewallCommand_BindsProgramAndLocalSubnetForTcpAndUdp()
    {
        string cmd = EnvironmentChecker.BuildAddFirewallCommand(52690, SampleExePath);

        Assert.Contains("protocol=TCP localport=52690", cmd);
        Assert.Contains("protocol=UDP", cmd);
        Assert.Contains($"program=\"{SampleExePath}\"", cmd);
        Assert.Contains("remoteip=localsubnet", cmd);
    }

    [Fact]
    public void BuildRemoveFirewallCommand_DeletesBothRulesAndReturnsZero()
    {
        string cmd = EnvironmentChecker.BuildRemoveFirewallCommand(52690);

        Assert.Contains(EnvironmentChecker.GetFirewallRuleName(52690), cmd);
        Assert.Contains(EnvironmentChecker.UdpFirewallRuleName, cmd);
        Assert.EndsWith("exit /b 0", cmd);
    }
}
