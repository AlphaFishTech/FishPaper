using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;

namespace FishPaper
{
    /// <summary>
    /// 管理系统托盘图标、右键菜单（Win32 TrackPopupMenu）与窗口显示/隐藏行为。
    /// 左键单击：显示主窗口；右键：弹出深色 Fluent 托盘菜单（显示软件 / 关闭软件）。
    /// </summary>
    public sealed class TrayManager : IDisposable
    {
        private readonly Window _window;
        private IntPtr _windowHandle = IntPtr.Zero;
        private bool _iconAdded;
        private bool _disposed;
        private uint _callbackMessage;
        private IntPtr _hIcon = IntPtr.Zero;
        private IntPtr _menuHandle = IntPtr.Zero;

        private SUBCLASSPROC? _subclassProc;
        private const uint SUBCLASS_ID = 1001;

        // 菜单项 ID
        private const uint MenuShowId = 2001;
        private const uint MenuExitId = 2002;

        public event EventHandler? ShowRequested;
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
        /// 右键托盘弹出 Win32 菜单（显示软件 / 关闭软件）。
        /// 使用 TrackPopupMenu(TPM_RETURNCMD) —— 托盘菜单的标准实现；
        /// 配合 SetPreferredAppMode(ForceDark) 在 Win11 上呈现深色圆角 Fluent 视觉。
        /// </summary>
        private void ShowContextMenu()
        {
            try
            {
                GetCursorPos(out var pt);

                // 托盘菜单黄金规则：先 SetForegroundWindow，否则点击菜单外区域菜单不会消失
                SetForegroundWindow(_windowHandle);

                if (_menuHandle == IntPtr.Zero)
                {
                    _menuHandle = CreatePopupMenu();
                    AppendMenu(_menuHandle, MF_STRING, MenuShowId, "显示软件");
                    AppendMenu(_menuHandle, MF_STRING, MenuExitId, "关闭软件");
                }

                var chosen = TrackPopupMenu(_menuHandle,
                    TPM_RIGHTBUTTON | TPM_RETURNCMD, pt.X, pt.Y, 0, _windowHandle, IntPtr.Zero);

                if (chosen == (int)MenuShowId)
                    ShowRequested?.Invoke(this, EventArgs.Empty);
                else if (chosen == (int)MenuExitId)
                    ExitRequested?.Invoke(this, EventArgs.Empty);
            }
            catch { }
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

            if (_menuHandle != IntPtr.Zero)
            {
                try { DestroyMenu(_menuHandle); } catch { }
                _menuHandle = IntPtr.Zero;
            }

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

        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_DESTROY = 0x0002;

        private const uint MF_STRING = 0x00000000;
        private const uint TPM_RIGHTBUTTON = 0x0002;
        private const uint TPM_RETURNCMD = 0x0100;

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
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string? lpNewItem);

        [DllImport("user32.dll")]
        private static extern bool DestroyMenu(IntPtr hMenu);

        [DllImport("user32.dll")]
        private static extern int TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);

        #endregion
    }
}
