using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Phone2Gamepad.UI;

/// <summary>
/// Lightweight Win32 Shell_NotifyIconW system tray icon (zero WinForms / System.Drawing dependency).
/// </summary>
public sealed class NativeTrayIcon : IDisposable
{
    private const int WM_APP = 0x8000;
    private const int WM_TRAYICON = WM_APP + 1;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;

    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;
    private const uint NIF_INFO = 0x00000010;
    private const uint NIIF_INFO = 0x00000001;

    private const uint MF_STRING = 0x00000000;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint TPM_RIGHTBUTTON = 0x0002;

    private const uint CMD_SHOW = 1001;
    private const uint CMD_EXIT = 1002;

    private readonly Window _window;
    private readonly Action _onShow;
    private readonly Action _onExit;

    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private IntPtr _hIcon;
    private bool _added;
    private bool _disposed;

    private string _tooltip;
    private string _showText;
    private string _exitText;

    public NativeTrayIcon(Window window, string tooltip, string showText, string exitText, Action onShow, Action onExit)
    {
        _window = window;
        _tooltip = tooltip;
        _showText = showText;
        _exitText = exitText;
        _onShow = onShow;
        _onExit = onExit;

        _window.SourceInitialized += OnWindowSourceInitialized;
        if (PresentationSource.FromVisual(_window) is HwndSource)
        {
            InitializeTray();
        }
    }

    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        InitializeTray();
    }

    private void InitializeTray()
    {
        if (_added || _disposed) return;

        _hwnd = new WindowInteropHelper(_window).Handle;
        if (_hwnd == IntPtr.Zero) return;

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        _hIcon = LoadExecutableSmallIcon();

        var nid = CreateBaseData();
        nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
        nid.uCallbackMessage = WM_TRAYICON;
        nid.hIcon = _hIcon;
        nid.szTip = Truncate(_tooltip, 127);

        _added = Shell_NotifyIconW(NIM_ADD, ref nid);
    }

    public void UpdateText(string tooltip, string showText, string exitText)
    {
        _tooltip = tooltip;
        _showText = showText;
        _exitText = exitText;

        if (!_added || _disposed) return;

        var nid = CreateBaseData();
        nid.uFlags = NIF_TIP;
        nid.szTip = Truncate(_tooltip, 127);
        Shell_NotifyIconW(NIM_MODIFY, ref nid);
    }

    public void ShowBalloonTip(string title, string body)
    {
        if (!_added || _disposed) return;

        var nid = CreateBaseData();
        nid.uFlags = NIF_INFO;
        nid.szInfoTitle = Truncate(title, 63);
        nid.szInfo = Truncate(body, 255);
        nid.dwInfoFlags = NIIF_INFO;
        Shell_NotifyIconW(NIM_MODIFY, ref nid);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_TRAYICON)
        {
            int mouseMsg = lParam.ToInt32() & 0xFFFF;
            if (mouseMsg == WM_LBUTTONDBLCLK)
            {
                _onShow();
                handled = true;
            }
            else if (mouseMsg == WM_RBUTTONUP)
            {
                ShowContextMenu();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void ShowContextMenu()
    {
        IntPtr menu = CreatePopupMenu();
        if (menu == IntPtr.Zero) return;

        try
        {
            AppendMenuW(menu, MF_STRING, CMD_SHOW, _showText);
            AppendMenuW(menu, MF_STRING, CMD_EXIT, _exitText);

            GetCursorPos(out POINT pt);
            SetForegroundWindow(_hwnd);
            uint cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.X, pt.Y, _hwnd, IntPtr.Zero);

            if (cmd == CMD_SHOW) _onShow();
            else if (cmd == CMD_EXIT) _onExit();
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private NOTIFYICONDATA CreateBaseData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = _hwnd,
        uID = 1,
        szTip = string.Empty,
        szInfo = string.Empty,
        szInfoTitle = string.Empty,
    };

    private static IntPtr LoadExecutableSmallIcon()
    {
        string? exePath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(exePath))
        {
            var small = new IntPtr[1];
            uint count = ExtractIconExW(exePath, 0, null, small, 1);
            if (count > 0 && small[0] != IntPtr.Zero)
                return small[0];
        }
        return LoadIconW(IntPtr.Zero, (IntPtr)32512); // IDI_APPLICATION fallback
    }

    private static string Truncate(string s, int maxLen) =>
        s.Length <= maxLen ? s : s[..maxLen];

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _window.SourceInitialized -= OnWindowSourceInitialized;
        _hwndSource?.RemoveHook(WndProc);

        if (_added && _hwnd != IntPtr.Zero)
        {
            var nid = CreateBaseData();
            Shell_NotifyIconW(NIM_DELETE, ref nid);
            _added = false;
        }

        if (_hIcon != IntPtr.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string lpszFile, int nIconIndex, IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, uint nIcons);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, uint uIDNewItem, string lpNewItem);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);
}
