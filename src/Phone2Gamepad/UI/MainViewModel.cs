using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using Phone2Gamepad.Gamepad;
using Phone2Gamepad.Server;

namespace Phone2Gamepad.UI;

public sealed class SlotCardViewModel : INotifyPropertyChanged
{
    private readonly LocalizationService _loc = LocalizationService.Instance;
    private SlotSnapshot _lastSnapshot;
    private bool _isConnected;
    private string _deviceName = string.Empty;
    private string _pingText = "--";
    private string _statusText = string.Empty;
    private string _statusColor = "#64748B";

    public int SlotIndex { get; }
    public string SlotLabel => $"P{SlotIndex + 1}";

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (_isConnected != value)
            {
                _isConnected = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanMoveUp));
                OnPropertyChanged(nameof(CanMoveDown));
            }
        }
    }

    public bool CanMoveUp => _isConnected && SlotIndex > 0;
    public bool CanMoveDown => _isConnected && SlotIndex < SlotManager.MaxSlots - 1;

    public string DeviceName
    {
        get => _deviceName;
        private set { if (_deviceName != value) { _deviceName = value; OnPropertyChanged(); } }
    }

    public string PingText
    {
        get => _pingText;
        private set { if (_pingText != value) { _pingText = value; OnPropertyChanged(); } }
    }

    public string StatusText
    {
        get => _statusText;
        private set { if (_statusText != value) { _statusText = value; OnPropertyChanged(); } }
    }

    public string StatusColor
    {
        get => _statusColor;
        private set { if (_statusColor != value) { _statusColor = value; OnPropertyChanged(); } }
    }

    public SlotCardViewModel(int slotIndex)
    {
        SlotIndex = slotIndex;
        _lastSnapshot = new SlotSnapshot(slotIndex, false, null, string.Empty, 0, false);
        Apply(_lastSnapshot);
    }

    public void RefreshLocalization() => Apply(_lastSnapshot);

    public void Apply(SlotSnapshot snapshot)
    {
        _lastSnapshot = snapshot;
        IsConnected = snapshot.IsConnected;
        if (!snapshot.IsConnected)
        {
            DeviceName = _loc.WaitingForPhone;
            PingText = "--";
            StatusText = _loc.SlotIdle;
            StatusColor = "#64748B";
        }
        else if (snapshot.IsWatchdogIdle)
        {
            DeviceName = snapshot.DeviceName;
            PingText = $"{snapshot.PingMs} ms · {snapshot.TransportMode}";
            StatusText = _loc.SlotWatchdogIdle;
            StatusColor = "#F59E0B";
        }
        else
        {
            DeviceName = snapshot.DeviceName;
            PingText = $"{snapshot.PingMs} ms · {snapshot.TransportMode}";
            StatusText = _loc.SlotConnected;
            StatusColor = "#22C55E";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly SlotManager _slotManager;
    private readonly IVirtualGamepadFactory _gamepadFactory;
    private int _port;

    private NetworkAdapterCandidate? _selectedAdapter;
    private string? _lastAdapterSignature;
    private string _connectionUrl;
    private BitmapImage? _qrCodeImage;
    private bool _isViGEmOk;
    private bool _isInstallingViGEm;
    private string _viGEmButtonText = string.Empty;
    private string _viGEmStatusText = string.Empty;
    private bool _isFirewallOk;
    private bool _hasAnyFirewallRule;
    private string _firewallStatusText = string.Empty;
    private string _statusMessage;

    public LocalizationService L { get; } = LocalizationService.Instance;
    public ObservableCollection<NetworkAdapterCandidate> Adapters { get; } = [];
    public ObservableCollection<SlotCardViewModel> Slots { get; } = [];

    public NetworkAdapterCandidate? SelectedAdapter
    {
        get => _selectedAdapter;
        set
        {
            if (_selectedAdapter != value)
            {
                _selectedAdapter = value;
                OnPropertyChanged();
                UpdateConnectionUrlAndQr();
            }
        }
    }

    public string ConnectionUrl
    {
        get => _connectionUrl;
        private set { if (_connectionUrl != value) { _connectionUrl = value; OnPropertyChanged(); } }
    }

    public BitmapImage? QrCodeImage
    {
        get => _qrCodeImage;
        private set { if (_qrCodeImage != value) { _qrCodeImage = value; OnPropertyChanged(); } }
    }

    public bool IsViGEmOk
    {
        get => _isViGEmOk;
        private set { if (_isViGEmOk != value) { _isViGEmOk = value; OnPropertyChanged(); } }
    }

    public bool IsInstallingViGEm
    {
        get => _isInstallingViGEm;
        private set
        {
            if (_isInstallingViGEm != value)
            {
                _isInstallingViGEm = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanInstallViGEm));
            }
        }
    }

    public bool CanInstallViGEm => !_isInstallingViGEm;

    public string ViGEmButtonText
    {
        get => _viGEmButtonText;
        private set { if (_viGEmButtonText != value) { _viGEmButtonText = value; OnPropertyChanged(); } }
    }

    public string ViGEmStatusText
    {
        get => _viGEmStatusText;
        private set { if (_viGEmStatusText != value) { _viGEmStatusText = value; OnPropertyChanged(); } }
    }

    public bool IsFirewallOk
    {
        get => _isFirewallOk;
        private set { if (_isFirewallOk != value) { _isFirewallOk = value; OnPropertyChanged(); } }
    }

    public bool HasAnyFirewallRule
    {
        get => _hasAnyFirewallRule;
        private set { if (_hasAnyFirewallRule != value) { _hasAnyFirewallRule = value; OnPropertyChanged(); } }
    }

    public string FirewallStatusText
    {
        get => _firewallStatusText;
        private set { if (_firewallStatusText != value) { _firewallStatusText = value; OnPropertyChanged(); } }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set { if (_statusMessage != value) { _statusMessage = value; OnPropertyChanged(); } }
    }

    public MainViewModel(SlotManager slotManager, IVirtualGamepadFactory gamepadFactory)
    {
        _slotManager = slotManager;
        _gamepadFactory = gamepadFactory;
        _connectionUrl = L.StartingServer;
        _statusMessage = L.DefaultStatusMessage;
        _viGEmButtonText = L.DownloadViGEmText;
        _isViGEmOk = _gamepadFactory.IsDriverAvailable;
        _viGEmStatusText = _isViGEmOk ? L.ViGEmOk : L.ViGEmMissing;

        for (int i = 0; i < SlotManager.MaxSlots; i++)
            Slots.Add(new SlotCardViewModel(i));

        L.LanguageChanged += OnLanguageChanged;
        RefreshSlots();
    }

    private void OnLanguageChanged()
    {
        foreach (var slot in Slots)
            slot.RefreshLocalization();
        if (!IsInstallingViGEm)
            ViGEmButtonText = L.DownloadViGEmText;
        RefreshEnvironmentChecks();
        StatusMessage = L.DefaultStatusMessage;
    }

    public void Initialize(int port)
    {
        _port = port;
        RefreshAdapters();
        RefreshEnvironmentChecks();
    }

    public void RefreshAdapters(bool isAutoRefresh = false)
    {
        var list = NetworkHelper.GetAvailableAdapters();
        string signature = string.Join("|", list.Select(a => $"{a.IpAddress}:{a.Name}:{a.Priority}"));
        if (isAutoRefresh && signature == _lastAdapterSignature)
            return;

        _lastAdapterSignature = signature;

        string? previousIp = _selectedAdapter?.IpAddress;
        int previousPriority = _selectedAdapter?.Priority ?? int.MinValue;
        var previousStillExists = list.FirstOrDefault(a => a.IpAddress == previousIp);
        var best = list.FirstOrDefault(a => !a.IsVirtual) ?? list.FirstOrDefault();

        Adapters.Clear();
        foreach (var item in list)
            Adapters.Add(item);

        NetworkAdapterCandidate? nextSelection;
        if (previousStillExists is null)
        {
            nextSelection = best;
        }
        else if (isAutoRefresh && best is not null && best.Priority > previousPriority && (best.IsUsbTethering || best.IsHotspot))
        {
            nextSelection = best;
        }
        else
        {
            nextSelection = previousStillExists;
        }

        SelectedAdapter = nextSelection;
        UpdateConnectionUrlAndQr();

        if (isAutoRefresh && nextSelection is not null && nextSelection.IpAddress != previousIp)
        {
            StatusMessage = L.AutoSwitchedAdapter(nextSelection.DisplayLabel);
        }
    }

    public void RefreshEnvironmentChecks()
    {
        if (!_gamepadFactory.IsDriverAvailable)
            _gamepadFactory.TryInitializeDriver();

        IsViGEmOk = _gamepadFactory.IsDriverAvailable;
        ViGEmStatusText = IsViGEmOk ? L.ViGEmOk : L.ViGEmMissing;

        var fwStatus = _port > 0
            ? EnvironmentChecker.GetFirewallStatus(_port)
            : new FirewallStatus(false, false);

        IsFirewallOk = fwStatus.IsHardenedConfigured;
        HasAnyFirewallRule = fwStatus.HasAnyRule;
        FirewallStatusText = IsFirewallOk ? L.FirewallOk(_port) : L.FirewallMissing(_port);
    }

    public bool TryDetectViGEmDriver()
    {
        if (IsViGEmOk) return true;
        if (_gamepadFactory.TryInitializeDriver())
        {
            IsViGEmOk = true;
            ViGEmStatusText = L.ViGEmOk;
            StatusMessage = L.ViGEmInstalledAutoDetected;
            return true;
        }
        return false;
    }

    public async Task InstallViGEmAsync()
    {
        if (IsInstallingViGEm || IsViGEmOk) return;
        IsInstallingViGEm = true;
        ViGEmButtonText = L.InstallingViGEmDownloading(0);

        try
        {
            var progress = new Progress<int>(pct => ViGEmButtonText = L.InstallingViGEmDownloading(pct));
            var (launched, error) = await EnvironmentChecker.DownloadAndRunViGEmInstallerAsync(
                progress,
                onInstallerStarted: () => ViGEmButtonText = L.InstallingViGEmWaiting);

            if (!launched)
            {
                StatusMessage = L.ViGEmDownloadFallback(error);
                EnvironmentChecker.OpenUrl(EnvironmentChecker.ViGEmDownloadUrl);
            }
            else
            {
                // Poll briefly in case the kernel service takes a second to register
                for (int i = 0; i < 6; i++)
                {
                    if (TryDetectViGEmDriver()) break;
                    await Task.Delay(500);
                }
            }
        }
        finally
        {
            IsInstallingViGEm = false;
            ViGEmButtonText = L.DownloadViGEmText;
        }
    }

    public void RefreshSlots()
    {
        var snapshots = _slotManager.GetSnapshots();
        for (int i = 0; i < snapshots.Length && i < Slots.Count; i++)
        {
            Slots[i].Apply(snapshots[i]);
        }
    }

    public void MoveSlotUp(int slotIndex)
    {
        if (slotIndex <= 0 || slotIndex >= SlotManager.MaxSlots) return;
        if (_slotManager.SwapSlots(slotIndex - 1, slotIndex))
            StatusMessage = L.SwappedSlots(slotIndex, slotIndex + 1);
    }

    public void MoveSlotDown(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= SlotManager.MaxSlots - 1) return;
        if (_slotManager.SwapSlots(slotIndex, slotIndex + 1))
            StatusMessage = L.SwappedSlots(slotIndex + 1, slotIndex + 2);
    }

    public Task KickSlotAsync(int slotIndex)
    {
        StatusMessage = L.KickedSlot(slotIndex + 1);
        return _slotManager.KickSlotAsync(slotIndex);
    }

    public void FixFirewall()
    {
        if (_port <= 0) return;
        var result = EnvironmentChecker.TryAddFirewallRuleElevated(_port, out string? error);
        StatusMessage = result switch
        {
            FirewallOperationResult.Success => L.FirewallAllowed(_port),
            FirewallOperationResult.Cancelled => L.FirewallCancelled,
            _ => L.FirewallFailed(error)
        };
        RefreshEnvironmentChecks();
    }

    public void RemoveFirewallRules()
    {
        if (_port <= 0) return;
        var result = EnvironmentChecker.TryRemoveFirewallRulesElevated(_port, out string? error);
        RefreshEnvironmentChecks();
        StatusMessage = result switch
        {
            FirewallOperationResult.Success when !HasAnyFirewallRule => L.FirewallRemoved,
            FirewallOperationResult.Success => L.FirewallRemoveFailed("rules still present"),
            FirewallOperationResult.Cancelled => L.FirewallCancelled,
            _ => L.FirewallRemoveFailed(error)
        };
    }

    private void UpdateConnectionUrlAndQr()
    {
        if (_port <= 0)
            return;

        if (_selectedAdapter is null)
        {
            ConnectionUrl = $"http://127.0.0.1:{_port}";
            QrCodeImage = null;
            StatusMessage = L.NoAdapterFound;
            return;
        }

        ConnectionUrl = $"http://{_selectedAdapter.IpAddress}:{_port}";
        QrCodeImage = QrCodeService.GenerateQrCode(ConnectionUrl);
    }

    public void Dispose()
    {
        L.LanguageChanged -= OnLanguageChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
