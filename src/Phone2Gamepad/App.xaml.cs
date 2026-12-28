using System.Windows;
using Phone2Gamepad.Gamepad;
using Phone2Gamepad.Server;
using Phone2Gamepad.UI;

namespace Phone2Gamepad;

public partial class App : System.Windows.Application
{
    private ViGEmGamepadFactory? _gamepadFactory;
    private SlotManager? _slotManager;
    private EmbeddedWebServer? _webServer;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _gamepadFactory = new ViGEmGamepadFactory();
        _slotManager = new SlotManager(_gamepadFactory);
        _webServer = new EmbeddedWebServer(_slotManager);

        var viewModel = new MainViewModel(_slotManager, _gamepadFactory);
        var window = new MainWindow(viewModel, _slotManager);
        MainWindow = window;
        window.Show();

        try
        {
            await _webServer.StartAsync(EmbeddedWebServer.DefaultPort);
            viewModel.Initialize(_webServer.Port);
        }
        catch (Exception ex)
        {
            viewModel.StatusMessage = $"服务启动失败：{ex.Message}";
            System.Windows.MessageBox.Show(
                $"无法启动内置 Web 服务：\n{ex.Message}",
                "Phone2Gamepad 启动错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_webServer is not null)
        {
            await _webServer.DisposeAsync();
        }
        _slotManager?.Dispose();
        _gamepadFactory?.Dispose();
        base.OnExit(e);
    }
}
