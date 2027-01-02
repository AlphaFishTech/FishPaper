using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Windowing;
using Microsoft.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Globalization;
using Windows.Foundation;
using Windows.UI;

namespace FishPaper
{
    public sealed partial class MainWindow : Window
    {
        public static MainWindow? Instance { get; private set; }

        private string _appFolderPath = null!;
        private string _wallpaperFolderPath = null!;
        private string _configFilePath = null!;
        private const string AppVersion = "2.0";
        private bool _initialSizeApplied = false;

        private TrayManager? _trayManager;
        private bool _isExiting = false;

        public MainWindow()
        {
            Instance = this;
            this.InitializeComponent();

            // 标题栏文本：与设计稿保持一致 "FishPaper-[版本号] 作者:世一史蒂夫"
            try { if (AppTitleText != null) AppTitleText.Text = $"FishPaper v{AppVersion}"; } catch { }

            // WinUI3 标准标题栏：将内容延伸到标题栏区域
            this.ExtendsContentIntoTitleBar = true;

            // 配置 OverlappedPresenter
            try
            {
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
                var appWindow = AppWindow.GetFromWindowId(windowId);
                try { appWindow.Title = $"FishPaper v{AppVersion}"; } catch { }
                if (appWindow.Presenter is OverlappedPresenter presenter)
                {
                    presenter.IsMinimizable = true;
                    presenter.IsMaximizable = true;
                    presenter.IsResizable = true;
                    presenter.IsAlwaysOnTop = false;
                }
                try
                {
                    var cornerPreference = NativeMethods.DWMWCP_ROUND;
                    NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPreference, sizeof(int));
                }
                catch { }
            }
            catch { }

            // 设置标题栏拖拽区域
            try
            {
                this.SetTitleBar(this.DragRegion);
                UpdateTitleBarColors();
            }
            catch { }

            // 窗口激活事件
            this.Activated += (_, __) =>
            {
                try
                {
                    UpdateTitleBarColors();
                    if (!_initialSizeApplied)
                    {
                        ApplyInitialWindowSize();
                        _initialSizeApplied = true;
                    }
                    SetWindowIcon();
                }
                catch { }
            };

            // 注册异常处理
            Application.Current.UnhandledException += (s, e) => { try { LogException(e.Exception); e.Handled = true; } catch { } };
            TaskScheduler.UnobservedTaskException += (s, e) => { try { LogException(e.Exception); e.SetObserved(); } catch { } };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { try { LogException(e.ExceptionObject as Exception); } catch { } };

            // NavigationView 初始化
            // 注意：不要在 IsPaneOpen 变化/窗口尺寸变化时改写 OpenPaneLength，
            // 否则折叠动画期间宽度突变，看起来像没有过渡效果。
            try
            {
                var root = this.Content as FrameworkElement;
                var nav = root?.FindName("NavView") as NavigationView;
                if (nav != null && root != null)
                {
                    root.Loaded += (_, __) => { try { nav.IsPaneOpen = true; } catch { } };
                }
            }
            catch { }

            // 初始化配置和目录
            InitializeConfig();

            // 初始化托盘管理器
            InitializeTrayManager();

            // 注册 Loaded 事件
            try { var rootEl = this.Content as FrameworkElement; if (rootEl != null) rootEl.Loaded += MainWindow_Loaded; } catch { }
        }

        private void InitializeConfig()
        {
            try
            {
                // 使用 AppConfig 路径
                AppConfig.EnsureDirectories();
                _appFolderPath = AppConfig.AppFolder;
                _wallpaperFolderPath = AppConfig.WallpaperFolder;
                _configFilePath = AppConfig.ConfigFilePath;

                // 加载配置文件
                var cfg = AppConfig.Load();
                _wallpaperFolderPath = string.IsNullOrEmpty(cfg.WallpaperPath) ? _wallpaperFolderPath : cfg.WallpaperPath;

                // 同步到 AppData（供各页面使用）
                AppData.AppFolderPath = _appFolderPath;
                AppData.WallpaperFolderPath = _wallpaperFolderPath;
                AppData.ConfigFilePath = _configFilePath;

                // 加载配置到 AppData.Config
                if (File.Exists(_configFilePath))
                {
                    var lines = File.ReadAllLines(_configFilePath);
                    foreach (var line in lines)
                    {
                        var trimmed = line.Trim();
                        if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";") || trimmed.StartsWith("#") || trimmed.StartsWith("["))
                            continue;
                        var idx = trimmed.IndexOf('=');
                        if (idx > 0)
                        {
                            var k = trimmed.Substring(0, idx).Trim();
                            var v = trimmed.Substring(idx + 1).Trim();
                            AppData.Config[k] = v;
                        }
                    }
                }

                // 自定义壁纸目录持久化：SaveConfig 写小写 wallpaper_path/download_folder，
                // 而 AppConfig.Load 的 switch 只认 PascalCase（WallpaperPath），这里从 AppData.Config 补读
                if (AppData.Config.TryGetValue("wallpaper_path", out var wpPath) && !string.IsNullOrWhiteSpace(wpPath))
                    _wallpaperFolderPath = wpPath;
                else if (AppData.Config.TryGetValue("download_folder", out var dlFolder) && !string.IsNullOrWhiteSpace(dlFolder))
                    _wallpaperFolderPath = dlFolder;
                AppData.WallpaperFolderPath = _wallpaperFolderPath;

                // 动画设置
                if (AppData.Config.TryGetValue("animation_ms", out var ams) && int.TryParse(ams, out var ms))
                    AppData.AnimationMs = ms;
                if (AppData.Config.TryGetValue("animation_enabled", out var aen))
                    AppData.AnimationEnabled = aen.Equals("1", StringComparison.OrdinalIgnoreCase) || aen.Equals("true", StringComparison.OrdinalIgnoreCase);

                // 应用语言
                try
                {
                    var savedLang = AppData.Config.TryGetValue("language", out var sl) ? sl : "zh-CN";
                    if (string.IsNullOrEmpty(savedLang) || savedLang == "auto")
                        savedLang = AppConfig.DetectSystemLanguage();
                    try { Strings.Culture = new CultureInfo(savedLang); } catch { }
                }
                catch { }

                // 应用主题
                try
                {
                    var tm = AppData.Config.TryGetValue("theme_mode", out var tmv) ? tmv : "System";
                    ApplyThemeMode(tm);
                }
                catch { }

                // 应用背景材质
                try
                {
                    var backdropType = AppData.Config.TryGetValue("backdrop_type", out var btv) ? btv : "Mica";
                    var transparent = AppData.Config.TryGetValue("transparent_background", out var tgv)
                        ? (tgv == "1" || tgv.Equals("true", StringComparison.OrdinalIgnoreCase)) : true;
                    ApplyBackdrop(backdropType, transparent);
                }
                catch { }

                // 应用强调色主题
                try
                {
                    var colorTheme = AppData.Config.TryGetValue("color_theme", out var ctv) ? ctv : "System";
                    ApplyAccentColor(colorTheme);
                }
                catch { }
            }
            catch { }
        }

        private void InitializeTrayManager()
        {
            try
            {
                _trayManager = new TrayManager(this);
                _trayManager.ShowRequested += (s, e) =>
                {
                    try { _trayManager?.ShowFromTray(); } catch { }
                };
                _trayManager.ExitRequested += (s, e) =>
                {
                    try
                    {
                        _isExiting = true;
                        _trayManager?.Dispose();
                        this.Close();
                        Application.Current.Exit();
                    }
                    catch { }
                };
                _trayManager.SettingsRequested += (s, e) =>
                {
                    try { ShowSettings(); } catch { }
                };

                try
                {
                    var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                    var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
                    var appWindow = AppWindow.GetFromWindowId(windowId);
                    appWindow.Closing += (s, e) =>
                    {
                        if (_isExiting)
                        {
                            try { SaveConfig(); } catch { }
                            return;
                        }

                        // 关闭行为由设置页控制：Exit 直接退出，Tray 最小化到托盘
                        var behavior = AppData.Config.TryGetValue("close_behavior", out var cbv) ? cbv : "Tray";
                        if (behavior.Equals("Exit", StringComparison.OrdinalIgnoreCase))
                        {
                            _isExiting = true;
                            try { _trayManager?.Dispose(); } catch { }
                            try { SaveConfig(); } catch { }
                        }
                        else
                        {
                            e.Cancel = true;
                            try { _trayManager?.HideToTray(); } catch { }
                        }
                    };
                    this.Closed += (s, e) =>
                    {
                        try { _trayManager?.Dispose(); } catch { }
                    };
                }
                catch { }
            }
            catch { }
        }

        private void ApplyInitialWindowSize()
        {
            try
            {
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                int wx = 0, wy = 0, ww = 0, wh = 0;
                bool hasSavedRect = false;
                if (AppData.Config.TryGetValue("win_x", out var sx) && AppData.Config.TryGetValue("win_y", out var sy)
                    && AppData.Config.TryGetValue("win_w", out var sw) && AppData.Config.TryGetValue("win_h", out var sh))
                {
                    hasSavedRect = int.TryParse(sx, out wx) && int.TryParse(sy, out wy)
                        && int.TryParse(sw, out ww) && int.TryParse(sh, out wh);
                }
                if (hasSavedRect)
                {
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, wx, wy, ww, wh, NativeMethods.SWP_NOZORDER);
                }
                else
                {
                    int screenWidth = NativeMethods.GetSystemMetrics(0);
                    int screenHeight = NativeMethods.GetSystemMetrics(1);
                    int longSide = Math.Max(screenWidth, screenHeight);
                    int shortSide = Math.Min(screenWidth, screenHeight);
                    int targetWidth = (int)Math.Round(longSide * 0.5);
                    int targetHeight = (int)Math.Round(shortSide * 0.6);
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, targetWidth, targetHeight,
                        NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOMOVE);
                }
            }
            catch { }
        }

        private void SetWindowIcon()
        {
            try
            {
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                var exeDir = AppContext.BaseDirectory;
                string[] icoPaths = [
                    Path.Combine(exeDir, "Assets", "appicon.ico"),
                    Path.Combine(exeDir, "appicon.ico"),
                    Path.Combine(Environment.CurrentDirectory, "Assets", "appicon.ico"),
                    Path.Combine(Environment.CurrentDirectory, "appicon.ico"),
                ];

                string? foundIco = null;
                foreach (var p in icoPaths) { if (File.Exists(p)) { foundIco = p; break; } }

                if (foundIco != null)
                {
                    var hIcon = NativeMethods.LoadImage(IntPtr.Zero, foundIco, NativeMethods.IMAGE_ICON, 0, 0,
                        NativeMethods.LR_LOADFROMFILE | NativeMethods.LR_DEFAULTSIZE);
                    if (hIcon != IntPtr.Zero)
                    {
                        NativeMethods.SendMessage(hwnd, 0x0080, (IntPtr)1, hIcon); // ICON_BIG
                        NativeMethods.SendMessage(hwnd, 0x0080, (IntPtr)0, hIcon); // ICON_SMALL
                    }
                }
            }
            catch { }
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // 确保托盘图标已初始化（窗口句柄就绪后重试）
                try { _trayManager?.EnsureInitialized(); } catch { }

                // 窗口完全加载后再次更新标题栏颜色，确保 caption 按钮为 WinUI3 样式
                try { UpdateTitleBarColors(); } catch { }

                // 导航到首页（今日壁纸）
                NavView.SelectedItem = NavView.MenuItems[0] as NavigationViewItem;
                // 自动更新列表
                TryAutoUpdateList();

                // 首次启动：询问壁纸存放目录
                if (!AppData.Config.ContainsKey("first_run_done"))
                    _ = ShowFirstRunDialogAsync();

                // 每日壁纸：启动即检查一次，并启动跨天定时检查
                _ = CheckDailyWallpaperAsync();
                StartDailyWallpaperTimer();
            }
            catch { }
        }

        #region Daily Wallpaper

        private DispatcherTimer? _dailyTimer;

        /// <summary>每 30 分钟检查一次是否跨天（长时间挂机/托盘常驻时仍能按时换壁纸）。</summary>
        private void StartDailyWallpaperTimer()
        {
            try
            {
                if (_dailyTimer != null) return;
                _dailyTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
                _dailyTimer.Tick += (_, __) => _ = CheckDailyWallpaperAsync();
                _dailyTimer.Start();
            }
            catch { }
        }

        /// <summary>
        /// 每日壁纸：开启后每天自动将当日必应壁纸设为桌面背景。
        /// 通过 daily_last_date 保证每天只设置一次；下载到壁纸目录 Daily/ 下按日期命名。
        /// </summary>
        public async Task CheckDailyWallpaperAsync()
        {
            try
            {
                var enabled = AppData.Config.TryGetValue("daily_wallpaper", out var dv)
                    && (dv.Equals("true", StringComparison.OrdinalIgnoreCase) || dv == "1");
                if (!enabled) return;

                var today = DateTime.Now.ToString("yyyy-MM-dd");
                if (AppData.Config.TryGetValue("daily_last_date", out var last) && last == today)
                    return;

                // 今日壁纸 urlbase（失败静默跳过，下个周期重试）
                var s = await BingApi.Http.GetStringAsync("https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=1&mkt=en-US");
                using var doc = System.Text.Json.JsonDocument.Parse(s);
                var images = doc.RootElement.GetProperty("images");
                if (images.GetArrayLength() == 0) return;
                var urlBase = images[0].GetProperty("urlbase").GetString();
                if (string.IsNullOrEmpty(urlBase)) return;

                var folder = Path.Combine(AppData.WallpaperFolderPath, "Daily");
                Directory.CreateDirectory(folder);

                // 优先 UHD，失败回退 1080P
                var localPath = Path.Combine(folder, $"{today}_UHD.jpg");
                bool ok = false;
                try
                {
                    var bytes = await BingApi.Http.GetByteArrayAsync(BingApi.BuildImageUrl(urlBase, "_UHD.jpg"));
                    await File.WriteAllBytesAsync(localPath, bytes);
                    ok = true;
                }
                catch
                {
                    try
                    {
                        localPath = Path.Combine(folder, $"{today}_1920x1080.jpg");
                        var bytes = await BingApi.Http.GetByteArrayAsync(BingApi.BuildImageUrl(urlBase, "_1920x1080.jpg"));
                        await File.WriteAllBytesAsync(localPath, bytes);
                        ok = true;
                    }
                    catch { }
                }
                if (!ok) return;

                await App.SetDesktopWallpaperAsync(localPath);
                AppData.Config["daily_last_date"] = today;
                SaveConfig();
                LogMessage($"Daily wallpaper applied: {localPath}");
            }
            catch { }
        }

        #endregion

        /// <summary>首次启动向导：询问壁纸存放目录并写入配置文件。</summary>
        private async Task ShowFirstRunDialogAsync()
        {
            try
            {
                string S(string k) => Strings.GetString(k);

                var tb = new TextBox { Text = AppData.WallpaperFolderPath, Width = 380 };
                var panel = new StackPanel { Spacing = 12 };
                panel.Children.Add(new TextBlock
                {
                    Text = S("FirstRunBody"),
                    TextWrapping = TextWrapping.Wrap
                });
                panel.Children.Add(tb);

                var dialog = new ContentDialog
                {
                    XamlRoot = this.Content.XamlRoot,
                    Title = S("FirstRunTitle"),
                    Content = panel,
                    PrimaryButtonText = S("FirstRunPrimary"),
                    CloseButtonText = S("FirstRunSkip"),
                    DefaultButton = ContentDialogButton.Primary
                };
                var result = await dialog.ShowAsync();
                if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(tb.Text))
                {
                    var dir = tb.Text.Trim();
                    try { Directory.CreateDirectory(dir); } catch { }
                    AppData.Config["wallpaper_path"] = dir;
                    AppData.WallpaperFolderPath = dir;
                }
                AppData.Config["first_run_done"] = "1";
                SaveConfig();
            }
            catch { }
        }

        #region Navigation

        private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            try
            {
                int idx = 0;
                try { if (args?.SelectedItem is NavigationViewItem it && it.Tag != null) idx = int.Parse(it.Tag.ToString() ?? "0"); }
                catch { idx = 0; }

                Type? pageType = idx switch
                {
                    0 => typeof(Pages.TodayPage),
                    1 => typeof(Pages.DownloadPage),
                    2 => typeof(Pages.SetWallpaperPage),
                    3 => typeof(Pages.AppSettingsPage),
                    4 => typeof(Pages.AboutPage),
                    5 => typeof(Pages.PreviewPage),
                    _ => typeof(Pages.TodayPage),
                };

                contentFrame.Navigate(pageType);
            }
            catch { }
        }

        public void ShowOrActivate()
        {
            try { this.Activate(); } catch { }
        }

        public void ShowSettings()
        {
            try
            {
                foreach (NavigationViewItem it in NavView.FooterMenuItems)
                {
                    if (it.Tag != null && it.Tag.ToString() == "3") { NavView.SelectedItem = it; break; }
                }
            }
            catch { }
        }

        public void TriggerCheckDownloads()
        {
            try
            {
                foreach (var item in NavView.MenuItems)
                {
                    if (item is NavigationViewItem nvi && nvi.Tag != null && nvi.Tag.ToString() == "1")
                    { NavView.SelectedItem = nvi; break; }
                }
            }
            catch { }
        }

        private void CollapseNavButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var root = this.Content as FrameworkElement;
                var nav = root?.FindName("NavView") as NavigationView;
                if (nav != null) nav.IsPaneOpen = !nav.IsPaneOpen;
            }
            catch { }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (contentFrame != null && contentFrame.CanGoBack)
                    contentFrame.GoBack();
            }
            catch { }
        }

        #endregion

        #region Theme & Backdrop

        public void ApplyBackdropFromConfig()
        {
            var backdropType = AppData.Config.TryGetValue("backdrop_type", out var btv) ? btv : "Mica";
            var transparent = AppData.Config.TryGetValue("transparent_background", out var tgv)
                ? (tgv == "1" || tgv.Equals("true", StringComparison.OrdinalIgnoreCase)) : true;
            ApplyBackdrop(backdropType, transparent);
        }

        private void ApplyBackdrop(string backdropType, bool transparentBackground)
        {
            try
            {
                var rootGrid = this.Content as Grid;
                if (rootGrid == null) return;

                // 1. 设置 SystemBackdrop
                if (string.Equals(backdropType, "Mica", StringComparison.OrdinalIgnoreCase))
                {
                    this.SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();
                }
                else if (string.Equals(backdropType, "Acrylic", StringComparison.OrdinalIgnoreCase))
                {
                    this.SystemBackdrop = new Microsoft.UI.Xaml.Media.DesktopAcrylicBackdrop();
                }
                else
                {
                    this.SystemBackdrop = null;
                }

                // 3. 背景透明（让背景材质透出）
                if (transparentBackground && this.SystemBackdrop != null)
                    rootGrid.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                else
                    rootGrid.Background = (Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"];
            }
            catch { }
        }

        private void ApplyThemeMode(string mode)
        {
            try
            {
                var root = this.Content as FrameworkElement;
                if (root == null) return;
                switch (mode)
                {
                    case "Light": root.RequestedTheme = ElementTheme.Light; break;
                    case "Dark": root.RequestedTheme = ElementTheme.Dark; break;
                    default: root.RequestedTheme = ElementTheme.Default; break;
                }
                // caption 按钮前景/悬停色随主题联动
                UpdateTitleBarColors();
            }
            catch { }
        }

        /// <summary>应用强调色主题（System=跟随系统；Blue/Green/Orange/Purple/Pink）。</summary>
        public void ApplyAccentColor(string colorName)
        {
            try
            {
                var res = Application.Current.Resources;
                if (_accentDict != null)
                {
                    res.MergedDictionaries.Remove(_accentDict);
                    _accentDict = null;
                }
                if (string.IsNullOrEmpty(colorName) || colorName.Equals("System", StringComparison.OrdinalIgnoreCase))
                {
                    UpdateTitleBarColors();
                    return; // 跟随系统强调色
                }

                if (!AccentPalette.TryGetValue(colorName, out var baseColor))
                    baseColor = Windows.UI.Color.FromArgb(255, 0, 120, 212);

                var light1 = Lighten(baseColor, 0.22);
                var light2 = Lighten(baseColor, 0.42);
                var light3 = Lighten(baseColor, 0.62);
                var dark1 = Darken(baseColor, 0.22);
                var dark2 = Darken(baseColor, 0.42);

                ResourceDictionary MakeDict() => new()
                {
                    ["SystemAccentColor"] = baseColor,
                    ["SystemAccentColorLight1"] = light1,
                    ["SystemAccentColorLight2"] = light2,
                    ["SystemAccentColorLight3"] = light3,
                    ["SystemAccentColorDark1"] = dark1,
                    ["SystemAccentColorDark2"] = dark2,
                };
                _accentDict = new ResourceDictionary();
                _accentDict.ThemeDictionaries["Light"] = MakeDict();
                _accentDict.ThemeDictionaries["Dark"] = MakeDict();
                res.MergedDictionaries.Insert(0, _accentDict);
                UpdateTitleBarColors();
            }
            catch { }
        }

        private ResourceDictionary? _accentDict;

        private static readonly Dictionary<string, Windows.UI.Color> AccentPalette = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Blue"] = FromHex("#0078D4"),
            ["Green"] = FromHex("#107C10"),
            ["Orange"] = FromHex("#CA5010"),
            ["Purple"] = FromHex("#6B69D5"),
            ["Pink"] = FromHex("#EA005E"),
        };

        private static Windows.UI.Color FromHex(string hex)
        {
            hex = hex.TrimStart('#');
            return Windows.UI.Color.FromArgb(
                255,
                Convert.ToByte(hex.Substring(0, 2), 16),
                Convert.ToByte(hex.Substring(2, 2), 16),
                Convert.ToByte(hex.Substring(4, 2), 16));
        }

        private static Windows.UI.Color Lighten(Windows.UI.Color c, double amount)
        {
            byte Mix(byte v) => (byte)Math.Clamp(v + (255 - v) * amount, 0, 255);
            return Windows.UI.Color.FromArgb(255, Mix(c.R), Mix(c.G), Mix(c.B));
        }

        private static Windows.UI.Color Darken(Windows.UI.Color c, double amount)
        {
            byte Mix(byte v) => (byte)(v * (1 - amount));
            return Windows.UI.Color.FromArgb(255, Mix(c.R), Mix(c.G), Mix(c.B));
        }

        private void UpdateTitleBarColors()
        {
            try
            {
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                var isDarkNow = (this.Content as FrameworkElement)?.ActualTheme == ElementTheme.Dark;
                var dark = isDarkNow ? 1 : 0;
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

                // GodWar 启动器同款：Tall 高标题栏 + 按钮背景透明 + 半透明 hover/pressed，
                // Win11 系统绘制大按钮圆角悬停效果；前景色随主题联动
                var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
                var appWindow = AppWindow.GetFromWindowId(windowId);
                if (appWindow == null) return;
                var titleBar = appWindow.TitleBar;
                // 按钮本体效果（GodWar 启动器同款）：Tall 大按钮 + 背景透明 + 半透明 hover
                try { titleBar.PreferredHeightOption = TitleBarHeightOption.Tall; } catch { }
                try { titleBar.ButtonBackgroundColor = Colors.Transparent; } catch { }
                try { titleBar.ButtonInactiveBackgroundColor = Colors.Transparent; } catch { }

                var isLight = !isDarkNow;
                var fg = isLight ? Windows.UI.Color.FromArgb(255, 24, 28, 30) : Windows.UI.Color.FromArgb(255, 243, 240, 230);
                var inactive = isLight ? Windows.UI.Color.FromArgb(255, 102, 109, 106) : Windows.UI.Color.FromArgb(255, 140, 148, 141);
                try { titleBar.ButtonForegroundColor = fg; } catch { }
                try { titleBar.ButtonInactiveForegroundColor = inactive; } catch { }
                try { titleBar.ButtonHoverForegroundColor = fg; } catch { }
                try { titleBar.ButtonPressedForegroundColor = fg; } catch { }
                try
                {
                    titleBar.ButtonHoverBackgroundColor = isLight
                        ? Windows.UI.Color.FromArgb(24, 0, 0, 0)
                        : Windows.UI.Color.FromArgb(30, 255, 255, 255);
                    titleBar.ButtonPressedBackgroundColor = isLight
                        ? Windows.UI.Color.FromArgb(40, 0, 0, 0)
                        : Windows.UI.Color.FromArgb(18, 255, 255, 255);
                }
                catch { }
            }
            catch { }
        }

        #endregion

        #region Config & AutoUpdate

        public async Task AutoUpdateListAsync()
        {
            try
            {
                // 下载源顺序：按设置选择，主源失败自动回退备用源
                var useOfficial = AppData.Config.TryGetValue("api_source", out var src) &&
                                  src.Equals("official", StringComparison.OrdinalIgnoreCase);
                var primary = useOfficial ? BingApi.FallbackListUrl : BingApi.RemoteListUrl;
                var fallback = useOfficial ? BingApi.RemoteListUrl : BingApi.FallbackListUrl;

                byte[]? listBytes = null;
                foreach (var baseUrl in new[] { primary, fallback })
                {
                    try
                    {
                        listBytes = await DownloadListBundleAsync(baseUrl);
                        if (listBytes != null) break;
                    }
                    catch { }
                }
                if (listBytes == null)
                {
                    LogMessage($"List auto-update failed: both sources unavailable (primary={primary}, fallback={fallback}).");
                    return; // 两个源都不可用
                }

                var outPath = Path.Combine(AppContext.BaseDirectory, "Assets", "list.xml");
                try
                {
                    WriteList(outPath, listBytes);
                }
                catch
                {
                    // 程序目录无写权限（如 Program Files）时，回退写入用户目录
                    outPath = Path.Combine(AppConfig.AppFolder, "Assets", "list.xml");
                    WriteList(outPath, listBytes);
                }
                AppData.Config["auto_update_last_run"] = DateTime.Now.ToString("yyyy-MM-dd");
                SaveConfig();
                LogMessage($"List auto-updated from remote -> {outPath} ({listBytes.Length} bytes).");
            }
            catch { }
        }

        /// <summary>
        /// 从指定源下载 list.xml 并校验签名与 SHA256。
        /// 先走常规 HttpClient（跟随系统代理），失败后用直连（不走代理）重试——
        /// 部分代理软件的拦截规则会把请求打回 404，直连往往可达。
        /// 校验不通过（可能被篡改或植入恶意内容）时返回 null，不写入本地。
        /// </summary>
        private async Task<byte[]?> DownloadListBundleAsync(string baseUrl)
        {
            foreach (var client in new[] { BingApi.Http, BingApi.HttpNoProxy })
            {
                var via = ReferenceEquals(client, BingApi.Http) ? "proxy" : "direct";
                try
                {
                    var url = baseUrl.TrimEnd('/');
                    var listBytes = await client.GetByteArrayAsync(url + "/list.xml");
                    if (listBytes.Length == 0) { LogMessage($"List download empty ({via}): {baseUrl}"); continue; }

                    string sig = "", sha = "";
                    try
                    {
                        sig = (await client.GetStringAsync(url + "/list.xml.sig")).Trim();
                    }
                    catch { }
                    try
                    {
                        sha = (await client.GetStringAsync(url + "/list.xml.sha256")).Trim();
                    }
                    catch { }

                    if (!ListVerifier.Verify(listBytes, sig, sha))
                    {
                        LogMessage($"List signature verification failed ({via}) for {baseUrl}, rejected.");
                        continue; // 换直连再试一次
                    }
                    return listBytes;
                }
                catch (Exception ex)
                {
                    LogMessage($"List download failed ({via}): {baseUrl} ({ex.Message})");
                }
            }
            return null;
        }

        private static void WriteList(string path, byte[] content)
        {
            var dir = Path.GetDirectoryName(path);
            if (dir != null && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(path, content);
        }

        private void LogMessage(string message)
        {
            try
            {
                var p = Path.Combine(AppContext.BaseDirectory, "error.log");
                File.AppendAllText(p, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} - {message}{Environment.NewLine}");
            }
            catch { }
        }

        private void TryAutoUpdateList()
        {
            try
            {
                var autoUpdateOn = AppData.Config.TryGetValue("auto_update_list", out var auv)
                    ? auv.Equals("true", StringComparison.OrdinalIgnoreCase) || auv == "1"
                    : true;
                var lastRun = AppData.Config.TryGetValue("auto_update_last_run", out var lr) ? lr : "";
                var today = DateTime.Now.ToString("yyyy-MM-dd");
                if (autoUpdateOn && lastRun != today)
                {
                    _ = Task.Run(async () =>
                    {
                        try { await AutoUpdateListAsync(); }
                        catch { }
                    });
                }
            }
            catch { }
        }

        public void SaveConfig()
        {
            try
            {
                var lines = new List<string> { "version=" + AppVersion };
                foreach (var kv in AppData.Config)
                {
                    if (kv.Key == "animation_ms" || kv.Key == "animation_enabled")
                        continue;
                    lines.Add(kv.Key + "=" + kv.Value);
                }
                lines.Add("animation_enabled=" + (AppData.AnimationEnabled ? "1" : "0"));
                lines.Add("animation_ms=" + AppData.AnimationMs.ToString());

                try
                {
                    var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                    if (NativeMethods.GetWindowRect(hwnd, out var rc))
                    {
                        lines.Add("win_x=" + rc.left);
                        lines.Add("win_y=" + rc.top);
                        lines.Add("win_w=" + (rc.right - rc.left));
                        lines.Add("win_h=" + (rc.bottom - rc.top));
                    }
                }
                catch { }

                File.WriteAllLines(_configFilePath, lines);
            }
            catch { }
        }

        #endregion

        #region Helpers

        private void LogException(Exception? ex)
        {
            try
            {
                if (ex == null) return;
                var text = $"----- EXCEPTION {DateTime.Now:o} -----\nType: {ex.GetType().FullName}\nMessage: {ex.Message}\nStackTrace:\n{ex.StackTrace}\n";
                try
                {
                    var appPath = AppContext.BaseDirectory ?? Environment.CurrentDirectory;
                    var p = Path.Combine(appPath, "error.log");
                    File.AppendAllText(p, text + Environment.NewLine);
                }
                catch
                {
                    try
                    {
                        var tmp = Path.Combine(Path.GetTempPath(), "FishPaper_error.log");
                        File.AppendAllText(tmp, text + Environment.NewLine);
                    }
                    catch { }
                }
            }
            catch { }
        }

        #endregion
    }
}