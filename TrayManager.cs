using System;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Windowing;

namespace FishPaper
{
    /// <summary>
    /// 管理系统托盘图标、右键菜单与窗口显示/隐藏行为。
    /// 右键菜单为自绘 Fluent 风格（仿 SteamCommunity302）：无边框 WinUI 辅助窗口 +
    /// DesktopAcrylic 背景 + DWM 圆角，菜单项带图标与悬停高亮，点击外部自动收起。
    /// 左键单击：显示主窗口。
    /// </summary>
    public sealed class TrayManager : IDisposable
    {
        private readonly Window _window;
        private IntPtr _windowHandle = IntPtr.Zero;
        private bool _iconAdded;
        private bool _disposed;
        private uint _callbackMessage;
        private IntPtr _hIcon = IntPtr.Zero;

        // —— Fluent 托盘菜单窗口 ——
        private Window? _menuWindow;
        private Grid? _menuRoot;
        private IntPtr _menuHwnd = IntPtr.Zero;
        private bool _menuShownOnce;
        private DispatcherTimer? _menuDismissTimer;
        private const double MenuWidthDip = 208;
        private const double MenuHeightDip = 134;

        private SUBCLASSPROC? _subclassProc;
        private const uint SUBCLASS_ID = 1001;
        private SUBCLASSPROC? _menuSubclassProc;
        private const uint SUBCLASS_ID_MENU = 1002;

        public event EventHandler? ShowRequested;
        public event EventHandler? SettingsRequested;
        public event EventHandler? ExitRequested;

        public TrayManager(Window window)
        {
            _window = window ?? throw new ArgumentNullException(nameof(window));
            Initialize();
        }

        private void Initialize()
        {
            try
            {
                // uxtheme 未公开 API：让 Win32 菜单强制深色（Win11 下自动获得圆角 Fluent 视觉）
                SetPreferredAppMode(PreferredAppMode.ForceDark);
                FlushMenuThemes();
            }
            catch { }

            try
            {
                _windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(_window);
            }
            catch { }

            if (_windowHandle == IntPtr.Zero)
                return;

            // 固定字符串注册：同一 session 内消息 ID 稳定，便于外部诊断工具投递消息
            _callbackMessage = RegisterWindowMessage("FishPaperTrayCallback");

            // 用户点回主窗口时自动收起托盘菜单，避免置顶菜单残留挡住应用内容
            try
            {
                _window.Activated += (_, __) => HideMenu();
            }
            catch { }

            LoadAppIcon();

            _subclassProc = WndProc;
            SetWindowSubclass(_windowHandle, _subclassProc, SUBCLASS_ID, 0);

            AddIcon();
        }

        private void LoadAppIcon()
        {
            string[] searchPaths = [
                System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "appicon.ico"),
                System.IO.Path.Combine(AppContext.BaseDirectory, "appicon.ico"),
                System.IO.Path.Combine(Environment.CurrentDirectory, "Assets", "appicon.ico"),
                System.IO.Path.Combine(Environment.CurrentDirectory, "appicon.ico"),
            ];

            foreach (var p in searchPaths)
            {
                if (System.IO.File.Exists(p))
                {
                    _hIcon = LoadImage(IntPtr.Zero, p, IMAGE_ICON, 0, 0, LR_LOADFROMFILE | LR_DEFAULTSIZE);
                    if (_hIcon != IntPtr.Zero) break;
                }
            }

            if (_hIcon == IntPtr.Zero)
            {
                _hIcon = LoadIcon(IntPtr.Zero, (IntPtr)32512); // IDI_APPLICATION
            }
        }

        private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint uIdSubclass, uint dwRefData)
        {
            if (msg == _callbackMessage)
            {
                switch ((int)lParam)
                {
                    case WM_LBUTTONUP:
                        ShowRequested?.Invoke(this, EventArgs.Empty);
                        return IntPtr.Zero;
                    case WM_RBUTTONUP:
                        ShowContextMenu();
                        return IntPtr.Zero;
                }
            }
            else if (msg == WM_DESTROY)
            {
                RemoveIcon();
            }
            return DefSubclassProc(hWnd, msg, wParam, lParam);
        }

        private void AddIcon()
        {
            if (_iconAdded || _windowHandle == IntPtr.Zero)
                return;

            if (_hIcon == IntPtr.Zero)
            {
                _hIcon = LoadIcon(IntPtr.Zero, (IntPtr)32512);
            }

            if (_hIcon == IntPtr.Zero)
                return;

            var tip = "FishPaper";
            if (tip.Length > 127) tip = tip[..127];

            var nid = new NOTIFYICONDATAW
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATAW>(),
                hWnd = _windowHandle,
                uID = 0,
                uFlags = (int)(NIF_ICON | NIF_TIP | NIF_MESSAGE),
                uCallbackMessage = (int)_callbackMessage,
                hIcon = _hIcon,
                dwState = 0,
                dwStateMask = 0,
                szTip = tip ?? "",
                szInfo = "",
                uVersion = 0,
                szInfoTitle = "",
                dwInfoFlags = 0,
                guidItem = Guid.Empty,
                hBalloonIcon = IntPtr.Zero
            };

            _iconAdded = Shell_NotifyIcon(NIM_ADD, ref nid);
        }

        private void RemoveIcon()
        {
            if (!_iconAdded || _windowHandle == IntPtr.Zero)
                return;

            var nid = new NOTIFYICONDATAW
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATAW>(),
                hWnd = _windowHandle,
                uID = 0
            };

            Shell_NotifyIcon(NIM_DELETE, ref nid);
            _iconAdded = false;
        }

        /// <summary>
        /// 确保托盘图标已初始化。在窗口 Loaded 后调用，以防构造时窗口句柄尚未就绪。
        /// </summary>
        public void EnsureInitialized()
        {
            if (_windowHandle != IntPtr.Zero && _iconAdded)
                return;

            try
            {
                if (_windowHandle == IntPtr.Zero)
                    _windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(_window);
            }
            catch { }

            if (_windowHandle == IntPtr.Zero)
                return;

            if (_callbackMessage == 0)
                _callbackMessage = RegisterWindowMessage("FishPaperTrayCallback");

            if (_hIcon == IntPtr.Zero)
                LoadAppIcon();

            if (_subclassProc == null)
            {
                _subclassProc = WndProc;
                SetWindowSubclass(_windowHandle, _subclassProc, SUBCLASS_ID, 0);
            }

            AddIcon();
        }

        /// <summary>
        /// 右键托盘弹出自绘 Fluent 菜单（仿 SteamCommunity302 风格）。
        /// </summary>
        private void ShowContextMenu()
        {
            try
            {
                GetCursorPos(out var pt);
                EnsureMenuWindow();
                if (_menuWindow == null || _menuHwnd == IntPtr.Zero) return;

                double scale = 1.0;
                try { scale = GetDpiForWindow(_windowHandle) / 96.0; } catch { }
                if (scale <= 0) scale = 1.0;

                int wPhys = (int)Math.Round(MenuWidthDip * scale);
                int hPhys = (int)Math.Round(MenuHeightDip * scale);

                int sw = NativeMethods.GetSystemMetrics(0), sh = NativeMethods.GetSystemMetrics(1);
                // 菜单出现在光标左上方（托盘位于屏幕底部），并限制在屏幕范围内
                int x = Math.Min(Math.Max(pt.X - wPhys + (int)(12 * scale), 0), Math.Max(0, sw - wPhys));
                int y = Math.Min(Math.Max(pt.Y - hPhys - (int)(4 * scale), 0), Math.Max(0, sh - hPhys));

                var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_menuHwnd);
                var appWindow = AppWindow.GetFromWindowId(windowId);
                try
                {
                    appWindow.Move(new Windows.Graphics.PointInt32(x, y));
                    appWindow.Resize(new Windows.Graphics.SizeInt32(wPhys, hPhys));
                    Log($"menu pos=({x},{y}) size={wPhys}x{hPhys} scale={scale:0.00}");
                }
                catch (Exception ex)
                {
                    Log($"menu move/resize FAILED: {ex.Message}");
                }

                // 圆角兜底：显示后再补一次 DWM 圆角属性（部分属性仅在可见窗口上生效）
                try
                {
                    var pref2 = NativeMethods.DWMWCP_ROUND;
                    var hr2 = NativeMethods.DwmSetWindowAttribute(_menuHwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref2, sizeof(int));
                    Log($"corner pref after show hr={hr2}");
                }
                catch { }

                // 菜单主题跟随主窗口
                if (_menuRoot != null)
                {
                    var mainRoot = _window.Content as FrameworkElement;
                    if (mainRoot != null) _menuRoot.RequestedTheme = mainRoot.ActualTheme;
                }

                if (!_menuShownOnce)
                {
                    _menuShownOnce = true;
                    _menuWindow.Activate(); // 首次显示走一次激活式显示以完成内容加载
                }
                else
                {
                    ShowWindow(_menuHwnd, SW_SHOWNOACTIVATE);
                }

                Log("menu shown");
                StartMenuDismissPoller();
            }
            catch (Exception ex)
            {
                Log($"ShowContextMenu FAILED: {ex.Message}");
            }
        }

        private static void Log(string message)
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(AppContext.BaseDirectory, "error.log"),
                    $"{DateTime.Now:HH:mm:ss.fff} [Tray] {message}{Environment.NewLine}");
            }
            catch { }
        }

        /// <summary>创建 Fluent 菜单窗口（懒加载）：材质与主窗口设置一致，Win11 圆角。</summary>
        private void EnsureMenuWindow()
        {
            if (_menuWindow != null) return;
            try
            {
                _menuWindow = new Window();

                // 材质跟随主窗口的背景材质设置（默认 Mica，与应用本体一致）
                var backdropType = AppData.Config.TryGetValue("backdrop_type", out var btv) ? btv : "Mica";
                if (backdropType.Equals("Acrylic", StringComparison.OrdinalIgnoreCase))
                    _menuWindow.SystemBackdrop = new DesktopAcrylicBackdrop();
                else
                    _menuWindow.SystemBackdrop = new MicaBackdrop();

                // 菜单内容：圆角描边卡（Win11 弹出层样式），项与边距内收
                var border = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(4, 4, 4, 4),
                };
                try
                {
                    if (Application.Current.Resources.TryGetValue("SurfaceStrokeColorFlyoutBrush", out var v) && v is Brush b)
                        border.BorderBrush = b;
                    else
                        border.BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x2B, 0x80, 0x80, 0x80));
                }
                catch
                {
                    border.BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x2B, 0x80, 0x80, 0x80));
                }

                var panel = new StackPanel { Margin = new Thickness(0) };
                string S(string k)
                {
                    var v = Strings.GetString(k);
                    return string.IsNullOrEmpty(v) ? k : v;
                }
                panel.Children.Add(BuildMenuItem("\uE8A9", S("TrayShow"), () =>
                {
                    HideMenu();
                    ShowRequested?.Invoke(this, EventArgs.Empty);
                }));
                panel.Children.Add(BuildMenuItem("\uE713", S("TraySettings"), () =>
                {
                    HideMenu();
                    SettingsRequested?.Invoke(this, EventArgs.Empty);
                }));
                panel.Children.Add(BuildMenuItem("\uE711", S("TrayExit"), () =>
                {
                    HideMenu();
                    ExitRequested?.Invoke(this, EventArgs.Empty);
                }));
                border.Child = panel;

                _menuRoot = new Grid();
                _menuRoot.Children.Add(border);
                _menuWindow.Content = _menuRoot;

                _menuHwnd = WinRT.Interop.WindowNative.GetWindowHandle(_menuWindow);

                var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_menuHwnd);
                var appWindow = AppWindow.GetFromWindowId(windowId);
                appWindow.IsShownInSwitchers = false;
                // 注意：不要调用 SetBorderAndTitleBar(false,false) —— 重构后的窗口会被 DWM
                // 当作弹出窗口排除在圆角/阴影之外。保留原生 WS_OVERLAPPEDWINDOW，
                // 由 WM_NCCALCSIZE 子类隐藏边框视觉（Windows Terminal 做法）。
                if (appWindow.Presenter is OverlappedPresenter p)
                {
                    try { p.IsAlwaysOnTop = true; } catch { }
                    try { p.IsMinimizable = false; } catch { }
                    try { p.IsMaximizable = false; } catch { }
                    try { p.IsResizable = false; } catch { }
                }

                // WM_NCCALCSIZE 子类：客户区吃掉边框视觉，窗口保持"普通窗口"身份
                try
                {
                    _menuSubclassProc = MenuWndProc;
                    SetWindowSubclass(_menuHwnd, _menuSubclassProc, SUBCLASS_ID_MENU, 0);
                }
                catch { }

                try
                {
                    var pref = NativeMethods.DWMWCP_ROUND;
                    var hr = NativeMethods.DwmSetWindowAttribute(_menuHwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
                    Log($"DWM corner pref hr={hr}");
                }
                catch (Exception ex)
                {
                    Log($"corner pref FAILED: {ex.Message}");
                }
            }
            catch (Exception ex)
            {
                Log($"EnsureMenuWindow FAILED: {ex.Message}");
                _menuWindow = null;
                _menuHwnd = IntPtr.Zero;
            }
        }

        /// <summary>构建单个菜单项：图标 + 文本，悬停高亮，按下抬起触发动作。</summary>
        private Grid BuildMenuItem(string glyph, string text, Action action)
        {
            var isDark = (_window.Content as FrameworkElement)?.ActualTheme != ElementTheme.Light;
            var fg = new SolidColorBrush(isDark
                ? Windows.UI.Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)
                : Windows.UI.Color.FromArgb(0xFF, 0x1B, 0x1B, 0x1B));
            var hoverBg = new SolidColorBrush(isDark
                ? Windows.UI.Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)
                : Windows.UI.Color.FromArgb(0x20, 0x00, 0x00, 0x00));
            var normalBg = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));

            var grid = new Grid { Height = 42, Background = normalBg };
            var sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                Margin = new Thickness(16, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(new FontIcon { Glyph = glyph, FontSize = 15, Foreground = fg });
            sp.Children.Add(new TextBlock { Text = text, FontSize = 14, Foreground = fg, VerticalAlignment = VerticalAlignment.Center });
            grid.Children.Add(sp);

            grid.PointerEntered += (_, __) => grid.Background = hoverBg;
            grid.PointerExited += (_, __) => grid.Background = normalBg;
            grid.PointerPressed += (s, e) => { try { grid.CapturePointer(e.Pointer); } catch { } };
            grid.PointerReleased += (s, e) =>
            {
                try { grid.ReleasePointerCapture(e.Pointer); } catch { }
                action();
            };
            return grid;
        }

        /// <summary>轮询点击：光标点击菜单外部时自动收起菜单。</summary>
        private void StartMenuDismissPoller()
        {
            try
            {
                if (_menuDismissTimer == null)
                {
                    _menuDismissTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
                    _menuDismissTimer.Tick += (_, __) =>
                    {
                        try
                        {
                            if (_menuWindow == null || _menuHwnd == IntPtr.Zero) { _menuDismissTimer?.Stop(); return; }
                            GetCursorPos(out var pt);
                            GetWindowRect(_menuHwnd, out var r);
                            bool inside = pt.X >= r.left && pt.X < r.right && pt.Y >= r.top && pt.Y < r.bottom;
                            bool anyDown = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
                            if (!inside && anyDown) HideMenu();
                        }
                        catch { }
                    };
                }
                _menuDismissTimer.Start();
            }
            catch { }
        }

        private void HideMenu()
        {
            try { _menuDismissTimer?.Stop(); } catch { }
            try { if (_menuHwnd != IntPtr.Zero) ShowWindow(_menuHwnd, SW_HIDE); } catch { }
        }

        /// <summary>菜单窗口子类化：吃掉 WS_THICKFRAME 的边框视觉（保留 DWM 圆角与阴影）。</summary>
        private IntPtr MenuWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint uIdSubclass, uint dwRefData)
        {
            const uint WM_NCCALCSIZE = 0x0083;
            const uint WM_NCHITTEST = 0x0084;
            const IntPtr HTCLIENT = (IntPtr)1;

            // 边框视觉吃掉
            if (msg == WM_NCCALCSIZE && wParam != IntPtr.Zero)
                return IntPtr.Zero; // 客户区占满整个窗口 = 无边框视觉

            // 关键：WS_THICKFRAME 会让 DefWindowProc 在边缘 8px 返回可拉伸命中区（HTLEFT 等），
            // 置顶菜单会因此到处出现"调窗口大小"光标 —— 菜单不可调大小，全部按客户区处理。
            if (msg == WM_NCHITTEST)
                return HTCLIENT;

            return DefSubclassProc(hWnd, msg, wParam, lParam);
        }

        public void HideToTray()
        {
            if (_windowHandle != IntPtr.Zero)
                ShowWindow(_windowHandle, SW_HIDE);
        }

        public void ShowFromTray()
        {
            if (_windowHandle != IntPtr.Zero)
            {
                ShowWindow(_windowHandle, SW_SHOW);
                ShowWindow(_windowHandle, SW_RESTORE);
                SetForegroundWindow(_windowHandle);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            RemoveIcon();
            HideMenu();

            if (_menuSubclassProc != null && _menuHwnd != IntPtr.Zero)
            {
                try { RemoveWindowSubclass(_menuHwnd, _menuSubclassProc, SUBCLASS_ID_MENU); } catch { }
                _menuSubclassProc = null;
            }

            try { _menuWindow?.Close(); } catch { }
            _menuWindow = null;
            _menuHwnd = IntPtr.Zero;

            if (_hIcon != IntPtr.Zero)
            {
                DestroyIcon(_hIcon);
                _hIcon = IntPtr.Zero;
            }

            if (_windowHandle != IntPtr.Zero && _subclassProc != null)
            {
                try { RemoveWindowSubclass(_windowHandle, _subclassProc, SUBCLASS_ID); }
                catch { }
            }
        }

        #region Win32 Structs & P/Invoke

        // NOTIFYICONDATAW 布局使用默认对齐（x64: 8字节），与 Win32 API 一致
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NOTIFYICONDATAW
        {
            public int cbSize;
            public IntPtr hWnd;
            public int uID;
            public int uFlags;
            public int uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szTip;
            public int dwState;
            public int dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szInfo;
            public int uVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string szInfoTitle;
            public int dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private const int IMAGE_ICON = 1;
        private const uint LR_LOADFROMFILE = 0x00000010;
        private const uint LR_DEFAULTSIZE = 0x00000040;

        private const uint NIF_ICON = 0x00000002;
        private const uint NIF_TIP = 0x00000004;
        private const uint NIF_MESSAGE = 0x00000001;

        private const uint NIM_ADD = 0x00000000;
        private const uint NIM_DELETE = 0x00000002;

        private const int SW_HIDE = 0;
        private const int SW_SHOW = 5;
        private const int SW_RESTORE = 9;
        private const int SW_SHOWNOACTIVATE = 4;

        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_DESTROY = 0x0002;

        private delegate IntPtr SUBCLASSPROC(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, uint uIdSubclass, uint dwRefData);

        // uxtheme 未公开 API：让 Win32 菜单跟随/强制深浅色（Win11 下自动获得圆角 Fluent 视觉）
        private enum PreferredAppMode { Default = 0, AllowDark = 1, ForceDark = 2, ForceLight = 3 }

        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        private static extern int SetPreferredAppMode(PreferredAppMode mode);

        [DllImport("uxtheme.dll", EntryPoint = "#133")]
        private static extern int FlushMenuThemes();

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATAW lpData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadImage(IntPtr hInst, string name, int type, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetCursorPos(out POINT pt);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint RegisterWindowMessage(string lpString);

        [DllImport("comctl32.dll")]
        private static extern bool SetWindowSubclass(IntPtr hWnd, SUBCLASSPROC pfnSubclass, uint uIdSubclass, uint dwRefData);

        [DllImport("comctl32.dll")]
        private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

        [DllImport("comctl32.dll")]
        private static extern bool RemoveWindowSubclass(IntPtr hWnd, SUBCLASSPROC pfnSubclass, uint uIdSubclass);

        [DllImport("user32.dll")]
        private static extern int GetDpiForWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int left, top, right, bottom; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int cx, int cy);

        [DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int GWL_STYLE = -16;
        private const int WS_THICKFRAME = 0x00040000;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        #endregion
    }
}
