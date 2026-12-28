using System.ComponentModel;
using System.Globalization;
using System.IO;

namespace Phone2Gamepad.UI;

public sealed class LocalizationService : INotifyPropertyChanged
{
    public static LocalizationService Instance { get; } = new();

    private static readonly string PrefFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Phone2Gamepad",
        "lang.txt");

    private string _language;

    public bool IsChinese => _language == "zh";
    public string Language => _language;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? LanguageChanged;

    private LocalizationService()
    {
        _language = LoadSavedLanguage()
            ?? (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
                ? "zh"
                : "en");
    }

    public void ToggleLanguage()
    {
        SetLanguage(IsChinese ? "en" : "zh");
    }

    public void SetLanguage(string lang)
    {
        string normalized = lang.Equals("en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
        if (_language == normalized) return;
        _language = normalized;
        SaveLanguage(_language);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        LanguageChanged?.Invoke();
    }

    private string T(string zh, string en) => IsChinese ? zh : en;

    // Static UI labels bound in XAML
    public string WindowTitle => T("Phone2Gamepad — 手机扫码变 Xbox 手柄", "Phone2Gamepad — Phone to Xbox Gamepad");
    public string Subtitle => T("  扫码即连虚拟 Xbox 360 手柄", "  Turn your phone into an Xbox 360 gamepad");
    public string LangToggleText => IsChinese ? "🌐 EN" : "🌐 中文";
    public string LangToggleTooltip => T("切换为英文 (Switch to English)", "Switch to Chinese (切换为中文)");
    public string MinimizeToTrayText => T("最小化到托盘", "Minimize to Tray");
    public string ScanQrTitle => T("手机扫码即连", "Scan QR to Connect");
    public string NetworkPreconditionHint => T(
        "📶 连接方式（任选一种即可）：\n• 手机与电脑连同一 Wi-Fi（推荐 5GHz）\n• 手机开热点给电脑连，或电脑开热点给手机连（推荐 5GHz）\n• 数据线直连并开启 USB 网络共享",
        "📶 Connection (choose any one):\n• Same Wi-Fi (5GHz recommended)\n• Phone hotspot → PC, or PC hotspot → Phone (5GHz recommended)\n• USB Cable + USB Tethering");
    public string ScanOpenBrowserHint => T("📱 扫码后在浏览器中打开即连", "📱 Scan QR & open in browser to connect");
    public string AdvancedNetworkHeader => T("高级网络设置（手动查看 IP / 切换网卡）", "Advanced Network (IP & Adapter)");
    public string CopyText => T("复制", "Copy");
    public string AdapterLabel => T("监听网卡（自动检测）", "Network Adapter (Auto)");
    public string RefreshAdaptersText => T("刷新网卡", "Refresh");
    public string DownloadViGEmText => T("一键安装驱动", "Install Driver");
    public string InstallingViGEmDownloading(int pct) => T($"正在下载 {pct}%...", $"Downloading {pct}%...");
    public string InstallingViGEmWaiting => T("等待安装完成...", "Waiting for installer...");
    public string FirewallAlertTitle => T("🛡 首次连接：允许本地网络防火墙放行", "🛡 First-time setup: Allow local network access");
    public string FirewallAlertDesc => T("仅为本程序放行本地网段（Wi-Fi / 热点 / USB），不向公网开放；可在高级设置中随时移除", "Allows only this app on your local subnet (Wi-Fi / Hotspot / USB). Removable anytime in Advanced Network.");
    public string AllowFirewallText => T("允许防火墙放行", "Allow Firewall");
    public string RemoveFirewallText => T("移除防火墙规则", "Remove Firewall Rules");
    public string ViGEmAlertTitle => T("🎮 首次使用：安装虚拟手柄驱动（ViGEmBus）", "🎮 First-time setup: Install virtual gamepad driver (ViGEmBus)");
    public string ViGEmAlertDesc => T("Windows 需要该开源微软签名驱动才能将手机识别为 Xbox 手柄，仅需安装一次（约 5 秒），装完会自动识别", "Windows needs this open-source signed driver to emulate an Xbox controller. One-time install (~5s), auto-detected when done.");
    public string ViGEmInstalledAutoDetected => T("✅ 已检测到 ViGEmBus 驱动就绪，现在可以扫码连接了", "✅ ViGEmBus driver is ready! You can scan and connect now.");
    public string ViGEmDownloadFallback(string? err) => T($"自动下载未成功（{err}），已为您打开官方下载页，安装完成后软件会自动识别", $"Auto-download failed ({err}). Opened official page; the app will auto-detect once installed.");
    public string SlotsTitle => T("虚拟手柄槽位（P1 ~ P4）", "Virtual Gamepad Slots (P1 ~ P4)");
    public string SwapUpTooltip => T("上移槽位", "Move slot up");
    public string SwapDownTooltip => T("下移槽位", "Move slot down");
    public string KickText => T("踢出", "Kick");
    public string FooterHint => T("提示：验证手柄可按 Win+R 运行 joy.cpl", "Tip: Press Win+R and run joy.cpl to test gamepad");

    // Dynamic strings
    public string StartingServer => T("正在启动服务...", "Starting server...");
    public string DefaultStatusMessage => T("使用手机浏览器扫描左侧二维码即可连接", "Scan the QR code with your phone browser to connect");
    public string WaitingForPhone => T("等待手机扫码连接...", "Waiting for phone to scan...");
    public string SlotIdle => T("空闲", "Idle");
    public string SlotConnected => T("已连接 · Xbox 360", "Connected · Xbox 360");
    public string SlotWatchdogIdle => T("信号静默 · 已自动归零", "Signal Idle · Auto-Zeroed");
    public string ViGEmOk => T("ViGEmBus 驱动正常", "ViGEmBus Driver Ready");
    public string ViGEmMissing => T("未检测到 ViGEmBus 驱动", "ViGEmBus Driver Not Found");
    public string FirewallOk(int port) => T($"防火墙已安全放行（本程序 · 仅本地网段）", $"Firewall ready (this app · local subnet)");
    public string FirewallMissing(int port) => T($"防火墙规则待配置（点击上方卡片放行）", $"Firewall rule pending (click banner above)");
    public string CopiedUrl(string url) => T($"已复制地址：{url}", $"Copied URL: {url}");
    public string CopyFailed(string err) => T($"复制失败：{err}", $"Copy failed: {err}");
    public string RefreshedAdapters => T("已刷新本机网络接口列表", "Network adapters refreshed");
    public string AutoSwitchedAdapter(string label) => T($"检测到网络变化，已自动切换至 {label}", $"Network changed, auto-switched to {label}");
    public string NoAdapterFound => T("未检测到可用局域网网卡，请检查 Wi-Fi、热点或 USB 网络共享", "No usable LAN adapter found. Check Wi-Fi, Hotspot, or USB Tethering.");
    public string SwappedSlots(int a, int b) => T($"已交换 P{a} 与 P{b} 槽位", $"Swapped P{a} and P{b} slots");
    public string KickedSlot(int num) => T($"已断开 P{num} 设备", $"Disconnected P{num}");
    public string FirewallAllowed(int port) => T($"已安全放行本程序（TCP {port} + UDP，仅限本地网段）", $"Allowed this app on local subnet (TCP {port} + UDP)");
    public string FirewallCancelled => T("已取消管理员授权，未修改防火墙规则", "Admin prompt cancelled; firewall rules unchanged");
    public string FirewallFailed(string? err) => T($"防火墙配置失败：{err}", $"Failed to configure firewall: {err}");
    public string FirewallRemoved => T("已移除 Phone2Gamepad 的防火墙规则", "Removed Phone2Gamepad firewall rules");
    public string FirewallRemoveFailed(string? err) => T($"移除防火墙规则失败：{err}", $"Failed to remove firewall rules: {err}");
    public string TrayText => T("Phone2Gamepad — 虚拟 Xbox 手柄", "Phone2Gamepad — Virtual Xbox Gamepad");
    public string TrayShow => T("显示主界面", "Show Window");
    public string TrayExit => T("退出 Phone2Gamepad", "Exit Phone2Gamepad");
    public string TrayBalloonTitle => T("Phone2Gamepad 已在后台运行", "Phone2Gamepad is running in background");
    public string TrayBalloonBody => T("双击托盘图标可恢复主界面", "Double-click the tray icon to restore");

    private static string? LoadSavedLanguage()
    {
        try
        {
            if (File.Exists(PrefFilePath))
            {
                string text = File.ReadAllText(PrefFilePath).Trim();
                if (text is "zh" or "en") return text;
            }
        }
        catch { /* ignore */ }
        return null;
    }

    private static void SaveLanguage(string lang)
    {
        try
        {
            string? dir = Path.GetDirectoryName(PrefFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(PrefFilePath, lang);
        }
        catch { /* ignore */ }
    }
}
