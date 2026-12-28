using System.Drawing;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Threading;
using Phone2Gamepad.Gamepad;
using Phone2Gamepad.Server;
using Forms = System.Windows.Forms;

namespace Phone2Gamepad.UI;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly SlotManager _slotManager;
    private readonly Forms.NotifyIcon _trayIcon;
    private readonly Forms.ToolStripMenuItem _trayShowItem;
    private readonly Forms.ToolStripMenuItem _trayExitItem;
    private readonly DispatcherTimer _networkDebounceTimer;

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

        _trayShowItem = new Forms.ToolStripMenuItem(_viewModel.L.TrayShow, null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
        _trayExitItem = new Forms.ToolStripMenuItem(_viewModel.L.TrayExit, null, (_, _) => Dispatcher.Invoke(ExitApplication));

        _slotManager.SlotsChanged += OnSlotsChanged;
        _viewModel.L.LanguageChanged += OnLanguageChanged;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
        _trayIcon = CreateTrayIcon();
    }

    private void OnLanguageChanged()
    {
        _trayIcon.Text = _viewModel.L.TrayText;
        _trayShowItem.Text = _viewModel.L.TrayShow;
        _trayExitItem.Text = _viewModel.L.TrayExit;
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _networkDebounceTimer.Stop();
            _networkDebounceTimer.Start();
        });
    }

    private Forms.NotifyIcon CreateTrayIcon()
    {
        var icon = LoadEmbeddedAppIcon();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(_trayShowItem);
        menu.Items.Add(_trayExitItem);

        var tray = new Forms.NotifyIcon
        {
            Text = _viewModel.L.TrayText,
            Icon = icon,
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
        return tray;
    }

    private static Icon LoadEmbeddedAppIcon()
    {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("Assets/app.ico");
        if (stream is not null)
            return new Icon(stream);

        return SystemIcons.Application;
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
            System.Windows.Clipboard.SetText(_viewModel.ConnectionUrl);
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

    private void OnDownloadViGEmClick(object sender, RoutedEventArgs e)
    {
        EnvironmentChecker.OpenUrl(EnvironmentChecker.ViGEmDownloadUrl);
    }

    private void OnMinimizeToTrayClick(object sender, RoutedEventArgs e)
    {
        Hide();
        _trayIcon.ShowBalloonTip(1500, _viewModel.L.TrayBalloonTitle, _viewModel.L.TrayBalloonBody, Forms.ToolTipIcon.Info);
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
        _slotManager.SlotsChanged -= OnSlotsChanged;
        _viewModel.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Icon?.Dispose();
        _trayIcon.Dispose();
        base.OnClosed(e);
    }
}
