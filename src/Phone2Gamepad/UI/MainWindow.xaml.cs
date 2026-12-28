using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Threading;
using Phone2Gamepad.Gamepad;
using Phone2Gamepad.Server;

namespace Phone2Gamepad.UI;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly SlotManager _slotManager;
    private readonly NativeTrayIcon _trayIcon;
    private readonly DispatcherTimer _networkDebounceTimer;
    private readonly DispatcherTimer _driverPollTimer;

    public MainWindow(MainViewModel viewModel, SlotManager slotManager)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _slotManager = slotManager;
        DataContext = _viewModel;

        _networkDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(450)
        };
        _networkDebounceTimer.Tick += (_, _) =>
        {
            _networkDebounceTimer.Stop();
            _viewModel.RefreshAdapters(isAutoRefresh: true);
        };

        _driverPollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _driverPollTimer.Tick += (_, _) =>
        {
            if (_viewModel.TryDetectViGEmDriver())
            {
                _driverPollTimer.Stop();
            }
        };
        if (!_viewModel.IsViGEmOk)
        {
            _driverPollTimer.Start();
        }

        _slotManager.SlotsChanged += OnSlotsChanged;
        _viewModel.L.LanguageChanged += OnLanguageChanged;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;

        _trayIcon = new NativeTrayIcon(
            this,
            _viewModel.L.TrayText,
            _viewModel.L.TrayShow,
            _viewModel.L.TrayExit,
            onShow: () => Dispatcher.Invoke(RestoreFromTray),
            onExit: () => Dispatcher.Invoke(ExitApplication));
    }

    private void OnLanguageChanged()
    {
        _trayIcon.UpdateText(_viewModel.L.TrayText, _viewModel.L.TrayShow, _viewModel.L.TrayExit);
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _networkDebounceTimer.Stop();
            _networkDebounceTimer.Start();
        });
    }

    private void OnSlotsChanged()
    {
        Dispatcher.BeginInvoke(() => _viewModel.RefreshSlots());
    }

    private void OnToggleLanguageClick(object sender, RoutedEventArgs e)
    {
        _viewModel.L.ToggleLanguage();
    }

    private void OnCopyUrlClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_viewModel.ConnectionUrl);
            _viewModel.StatusMessage = _viewModel.L.CopiedUrl(_viewModel.ConnectionUrl);
        }
        catch (Exception ex)
        {
            _viewModel.StatusMessage = _viewModel.L.CopyFailed(ex.Message);
        }
    }

    private void OnRefreshAdaptersClick(object sender, RoutedEventArgs e)
    {
        _viewModel.RefreshAdapters();
        _viewModel.StatusMessage = _viewModel.L.RefreshedAdapters;
    }

    private void OnMoveUpClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: int slotIndex })
        {
            _viewModel.MoveSlotUp(slotIndex);
        }
    }

    private void OnMoveDownClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: int slotIndex })
        {
            _viewModel.MoveSlotDown(slotIndex);
        }
    }

    private async void OnKickSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: int slotIndex })
        {
            await _viewModel.KickSlotAsync(slotIndex);
        }
    }

    private void OnFixFirewallClick(object sender, RoutedEventArgs e)
    {
        _viewModel.FixFirewall();
    }

    private void OnRemoveFirewallClick(object sender, RoutedEventArgs e)
    {
        _viewModel.RemoveFirewallRules();
    }

    private async void OnDownloadViGEmClick(object sender, RoutedEventArgs e)
    {
        await _viewModel.InstallViGEmAsync();
        if (_viewModel.IsViGEmOk)
            _driverPollTimer.Stop();
    }

    private void OnMinimizeToTrayClick(object sender, RoutedEventArgs e)
    {
        Hide();
        _trayIcon.ShowBalloonTip(_viewModel.L.TrayBalloonTitle, _viewModel.L.TrayBalloonBody);
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitApplication()
    {
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
        _viewModel.L.LanguageChanged -= OnLanguageChanged;
        _networkDebounceTimer.Stop();
        _driverPollTimer.Stop();
        _slotManager.SlotsChanged -= OnSlotsChanged;
        _viewModel.Dispose();
        _trayIcon.Dispose();
        base.OnClosed(e);
    }
}
