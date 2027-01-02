using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Globalization;
using Microsoft.Win32;

namespace FishPaper.Pages
{
    public sealed partial class AppSettingsPage : Page
    {
        private bool _isLoading = false;

        public AppSettingsPage()
        {
            _isLoading = true;
            this.InitializeComponent();
            Loaded += AppSettingsPage_Loaded;
        }

        private void AppSettingsPage_Loaded(object sender, RoutedEventArgs e)
        {
            _isLoading = true;
            try
            {
                // AutoStart
                if (AppData.Config.TryGetValue("autostart", out var av))
                    AutoStartCheck.IsOn = av.Equals("true", StringComparison.OrdinalIgnoreCase);

                // 每日壁纸
                var dw = AppData.Config.TryGetValue("daily_wallpaper", out var dwv)
                    ? dwv.Equals("true", StringComparison.OrdinalIgnoreCase) || dwv == "1" : false;
                DailyWallpaperCheck.IsOn = dw;

                // CloseBehavior
                var cb = AppData.Config.TryGetValue("close_behavior", out var cbv) ? cbv : "Tray";
                for (int i = 0; i < CloseBehaviorCombo.Items.Count; i++)
                {
                    if (CloseBehaviorCombo.Items[i] is ComboBoxItem ci && (ci.Tag as string) == cb)
                    { CloseBehaviorCombo.SelectedIndex = i; break; }
                }

                // ThemeMode
                var tm = AppData.Config.TryGetValue("theme_mode", out var tmv) ? tmv : "System";
                for (int i = 0; i < ThemeModeCombo.Items.Count; i++)
                {
                    if (ThemeModeCombo.Items[i] is ComboBoxItem ci && (ci.Tag as string) == tm)
                    { ThemeModeCombo.SelectedIndex = i; break; }
                }

                // ColorTheme
                var ct = AppData.Config.TryGetValue("color_theme", out var ctv) ? ctv : "System";
                for (int i = 0; i < ColorThemeCombo.Items.Count; i++)
                {
                    if (ColorThemeCombo.Items[i] is ComboBoxItem ci && (ci.Tag as string) == ct)
                    { ColorThemeCombo.SelectedIndex = i; break; }
                }

                // DownloadThreads
                if (AppData.Config.TryGetValue("download_threads", out var dtv) && int.TryParse(dtv, out var dti))
                    DownloadThreadsBox.Value = Math.Max(1, Math.Min(32, dti));

                // Language
                var lang = AppData.Config.TryGetValue("language", out var lv) ? lv : "zh-CN";
                if (lang == "auto") lang = AppConfig.DetectSystemLanguage();
                for (int i = 0; i < LanguageCombo.Items.Count; i++)
                {
                    if (LanguageCombo.Items[i] is ComboBoxItem ci && (ci.Tag as string) == lang)
                    { LanguageCombo.SelectedIndex = i; break; }
                }

                // BackdropType
                var backdropType = AppData.Config.TryGetValue("backdrop_type", out var btv) ? btv : "Mica";
                for (int i = 0; i < BackdropTypeCombo.Items.Count; i++)
                {
                    if (BackdropTypeCombo.Items[i] is ComboBoxItem ci && (ci.Tag as string) == backdropType)
                    { BackdropTypeCombo.SelectedIndex = i; break; }
                }
                if (BackdropTypeCombo.SelectedIndex < 0) BackdropTypeCombo.SelectedIndex = 0;

                // 预览分辨率
                var pr = AppData.Config.TryGetValue("preview_resolution", out var prv) ? prv : "720";
                for (int i = 0; i < PreviewResolutionCombo.Items.Count; i++)
                {
                    if (PreviewResolutionCombo.Items[i] is ComboBoxItem ci && (ci.Tag as string) == pr)
                    { PreviewResolutionCombo.SelectedIndex = i; break; }
                }

                // AutoUpdateList
                var au = AppData.Config.TryGetValue("auto_update_list", out var auv)
                    ? auv.Equals("true", StringComparison.OrdinalIgnoreCase) : true;
                AutoUpdateListCheck.IsOn = au;

                // DefaultList
                var defList = AppData.Config.TryGetValue("default_list", out var dl) ? dl : "local";
                foreach (ComboBoxItem it in DefaultListCombo.Items)
                {
                    if ((it.Tag as string ?? it.Content as string) == defList) { DefaultListCombo.SelectedItem = it; break; }
                }

                // ApiSource（github=GitHub Pages 源（推荐）；official=官网 IP 源，仅 GitHub 不可用时使用）
                var api = AppData.Config.TryGetValue("api_source", out var ap) ? ap : "github";
                if (api.Equals("official", StringComparison.OrdinalIgnoreCase)) ApiSourceCombo.SelectedIndex = 1;
                else ApiSourceCombo.SelectedIndex = 0;
            }
            catch { }
            _isLoading = false;
        }

        private void AutoSave() => MainWindow.Instance?.SaveConfig();

        // ===== Expander 单开：展开一个收起其他 =====
        private void Expander_Expanded(object sender, EventArgs e)
        {
            try
            {
                if (ExpGeneral != null && !ReferenceEquals(sender, ExpGeneral)) ExpGeneral.IsExpanded = false;
                if (ExpAppearance != null && !ReferenceEquals(sender, ExpAppearance)) ExpAppearance.IsExpanded = false;
                if (ExpDownload != null && !ReferenceEquals(sender, ExpDownload)) ExpDownload.IsExpanded = false;
                if (ExpUpdate != null && !ReferenceEquals(sender, ExpUpdate)) ExpUpdate.IsExpanded = false;
            }
            catch { }
        }

        private void AutoStartCheck_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isLoading) return;
            try
            {
                SetAutoStart(AutoStartCheck.IsOn);
                AppData.Config["autostart"] = AutoStartCheck.IsOn ? "true" : "false";
                AutoSave();
            }
            catch { }
        }

        private void DailyWallpaperCheck_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isLoading) return;
            try
            {
                AppData.Config["daily_wallpaper"] = DailyWallpaperCheck.IsOn ? "true" : "false";
                AutoSave();
                if (DailyWallpaperCheck.IsOn)
                    MainWindow.Instance?.CheckDailyWallpaperAsync();
            }
            catch { }
        }

        private void CloseBehaviorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;
            if (CloseBehaviorCombo.SelectedItem is ComboBoxItem ci)
            {
                AppData.Config["close_behavior"] = ci.Tag as string ?? "Tray";
                AutoSave();
            }
        }

        private void ThemeMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;
            if (ThemeModeCombo.SelectedItem is ComboBoxItem ci)
            {
                var tag = ci.Tag as string ?? "System";
                AppData.Config["theme_mode"] = tag;
                ApplyThemeMode(tag);
                AutoSave();
            }
        }

        private void ColorTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;
            if (ColorThemeCombo.SelectedItem is ComboBoxItem ci)
            {
                var tag = ci.Tag as string ?? "System";
                AppData.Config["color_theme"] = tag;
                // 强调色即时生效
                MainWindow.Instance?.ApplyAccentColor(tag);
                AutoSave();
            }
        }

        private async void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;
            if (LanguageCombo.SelectedItem is ComboBoxItem ci)
            {
                var tag = ci.Tag as string ?? "zh-CN";
                AppData.Config["language"] = tag;
                try { Strings.Culture = new CultureInfo(tag); } catch { }
                // MRT 资源（x:Uid）切换：写入 WindowsAppSDK 的 override（unpackaged 支持），重启后由 App 再次应用
                try { Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = tag; } catch { }
                AutoSave();

                // 询问是否立即重启以完整应用语言
                try
                {
                    string S(string k) => Strings.GetString(k);
                    var dialog = new ContentDialog
                    {
                        XamlRoot = this.XamlRoot,
                        Title = S("LanguageDialogTitle"),
                        Content = S("LanguageDialogBody"),
                        PrimaryButtonText = S("LanguageRestartNow"),
                        CloseButtonText = S("LanguageRestartLater"),
                        DefaultButton = ContentDialogButton.Primary
                    };
                    var result = await dialog.ShowAsync();
                    if (result == ContentDialogResult.Primary)
                    {
                        // 重启：启动新进程并退出当前实例
                        var exePath = Environment.ProcessPath;
                        if (!string.IsNullOrEmpty(exePath))
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = exePath,
                                UseShellExecute = true
                            });
                            App.MainWindowInstance?.Close();
                        }
                    }
                }
                catch { }
            }
        }

        private void BackdropType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;
            if (BackdropTypeCombo.SelectedItem is ComboBoxItem ci)
            {
                var type = ci.Tag as string ?? "Mica";
                AppData.Config["backdrop_type"] = type;
                MainWindow.Instance?.ApplyBackdropFromConfig();
                AutoSave();
            }
        }

        private void PreviewResolution_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;
            if (PreviewResolutionCombo.SelectedItem is ComboBoxItem ci)
            {
                AppData.Config["preview_resolution"] = ci.Tag as string ?? "720";
                AutoSave();
            }
        }

        private void DownloadThreadsBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (_isLoading) return;
            try
            {
                AppData.Config["download_threads"] = ((int)sender.Value).ToString();
                AutoSave();
            }
            catch { }
        }

        private void AutoUpdateListCheck_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isLoading) return;
            AppData.Config["auto_update_list"] = AutoUpdateListCheck.IsOn ? "true" : "false";
            AutoSave();
        }

        private void DefaultListCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;
            if (DefaultListCombo.SelectedItem is ComboBoxItem dlItem)
            {
                AppData.Config["default_list"] = dlItem.Tag as string ?? dlItem.Content as string ?? "local";
                AutoSave();
            }
        }

        private async void CheckUpdateNow_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CheckUpdateNowBtn.IsEnabled = false;
                if (MainWindow.Instance != null)
                    await MainWindow.Instance.AutoUpdateListAsync();
                CheckUpdateNowBtn.IsEnabled = true;
            }
            catch
            {
                CheckUpdateNowBtn.IsEnabled = true;
            }
        }

        private static void SetAutoStart(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true);
                if (key == null) return;
                var exePath = Environment.ProcessPath ?? "";
                if (enable) key.SetValue("FishPaper", exePath);
                else key.DeleteValue("FishPaper", false);
            }
            catch { }
        }

        private static void ApplyThemeMode(string mode)
        {
            try
            {
                var root = App.MainWindowInstance?.Content as FrameworkElement;
                if (root == null) return;
                switch (mode)
                {
                    case "Light": root.RequestedTheme = ElementTheme.Light; break;
                    case "Dark": root.RequestedTheme = ElementTheme.Dark; break;
                    default: root.RequestedTheme = ElementTheme.Default; break;
                }
            }
            catch { }
        }
    }
}
