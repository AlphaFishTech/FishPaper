using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.IO;

namespace FishPaper.Pages
{
    public sealed partial class SetWallpaperPage : Page
    {
        public SetWallpaperPage()
        {
            this.InitializeComponent();
            Loaded += SetWallpaperPage_Loaded;
            // 帧尺寸变化（VisualState 切换、窗口缩放）时重算屏幕比例
            MonitorFrame.SizeChanged += (_, __) => ApplyMonitorRatio();
        }

        private void SetWallpaperPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                SlideshowFolderText.Text = AppData.WallpaperFolderPath;
                UpdateIntervalEnabledState();

                // 显示器屏幕区比例跟随用户主显示器实际比例
                ApplyMonitorRatio();
                // 切换时间与 Windows 系统设置同步：优先读取系统当前幻灯片间隔
                int? systemSecs = null;
                if (App.GetDesktopSlideshowOptions() is var opts && opts.HasValue)
                {
                    var ms = opts.Value.IntervalMs;
                    if (ms > 0)
                    {
                        var s = (int)Math.Max(1, Math.Round(ms / 1000.0));
                        systemSecs = s;
                    }
                    ShuffleCheck.IsOn = opts.Value.Shuffle;
                }

                if (systemSecs.HasValue)
                {
                    var matched = false;
                    for (int i = 0; i < SlideshowIntervalCombo.Items.Count; i++)
                    {
                        if (SlideshowIntervalCombo.Items[i] is ComboBoxItem ci && (ci.Tag as string) == systemSecs.Value.ToString())
                        { SlideshowIntervalCombo.SelectedIndex = i; matched = true; break; }
                    }
                    // 系统值不在预设列表时，临时插入显示当前系统值
                    if (!matched)
                    {
                        var mins = systemSecs.Value % 60 == 0 ? $"{systemSecs.Value / 60} 分钟" : $"{systemSecs.Value} 秒";
                        var item = new ComboBoxItem { Content = $"{mins}（当前系统值）", Tag = systemSecs.Value.ToString() };
                        SlideshowIntervalCombo.Items.Add(item);
                        SlideshowIntervalCombo.SelectedItem = item;
                    }
                }
                else if (AppData.Config.TryGetValue("slideshow_interval", out var iv) && int.TryParse(iv, out var x))
                {
                    // 兼容旧版本把毫秒值存入 slideshow_interval 的问题（统一按秒保存）
                    if (x > 86400) x /= 1000;
                    for (int i = 0; i < SlideshowIntervalCombo.Items.Count; i++)
                    {
                        if (SlideshowIntervalCombo.Items[i] is ComboBoxItem ci && (ci.Tag as string) == x.ToString())
                        { SlideshowIntervalCombo.SelectedIndex = i; break; }
                    }
                }
                // 系统读取失败时才回退到应用内保存的乱序配置（系统是权威源）
                if (!systemSecs.HasValue && AppData.Config.TryGetValue("slideshow_shuffle", out var sh))
                    ShuffleCheck.IsOn = sh.Equals("true", StringComparison.OrdinalIgnoreCase);
                if (AppData.Config.TryGetValue("slideshow_fill", out var f))
                {
                    foreach (ComboBoxItem it in FillModeCombo.Items)
                    { if (it.Tag?.ToString() == f) { FillModeCombo.SelectedItem = it; break; } }
                }

                _ = LoadPreviewAsync();
            }
            catch { }
        }

        /// <summary>
        /// 显示器屏幕区比例跟随用户主显示器实际宽高比：
        /// 屏区宽度固定（352 - 边框/内边距），高度 = 屏区宽 ÷ (屏幕宽/屏幕高)。
        /// 在帧尺寸变化时重算，避免列宽变化导致比例失真。
        /// </summary>
        private void ApplyMonitorRatio()
        {
            try
            {
                var b = Microsoft.UI.Windowing.DisplayArea.Primary.OuterBounds;
                if (b.Width <= 0 || b.Height <= 0 || MonitorScreen == null) return;
                double ratio = (double)b.Width / b.Height; // 例如 1.778 (16:9)、1.6 (16:10)、2.37 (21:9)
                double screenW = Math.Max(120, (MonitorFrame.ActualWidth > 0 ? MonitorFrame.ActualWidth : 352) - 24);
                double screenH = Math.Max(80, Math.Round(screenW / ratio));
                MonitorScreen.Height = screenH;
            }
            catch { }
        }

        /// <summary>预览图解码完成后淡入。</summary>
        private void PreviewImage_ImageOpened(object sender, RoutedEventArgs e)
        {
            try
            {
                PreviewPlaceholder.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                PreviewImage.Opacity = 1;
            }
            catch { }
        }

        private static int Gcd(int a, int b)
        {
            a = Math.Abs(a); b = Math.Abs(b);
            while (b != 0) { var t = a % b; a = b; b = t; }
            return a == 0 ? 1 : a;
        }

        /// <summary>加载今日必应壁纸作为预览图。</summary>
        private async System.Threading.Tasks.Task LoadPreviewAsync()
        {
            try
            {
                var url = "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=1&mkt=en-US";
                var s = await BingApi.Http.GetStringAsync(url);
                using var doc = System.Text.Json.JsonDocument.Parse(s);
                var images = doc.RootElement.GetProperty("images");
                if (images.GetArrayLength() > 0)
                {
                    var urlBase = images[0].GetProperty("urlbase").GetString();
                    if (!string.IsNullOrEmpty(urlBase))
                    {
                        var full = BingApi.BuildImageUrl(urlBase, "_1920x1080.jpg");
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            try
                            {
                                PreviewImage.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(full));
                                if (PreviewPlaceholder != null) PreviewPlaceholder.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                            }
                            catch { }
                        });
                    }
                }
            }
            catch { }
        }

        private void OpenWindowsPersonalization_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "ms-settings:personalization",
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private void PlaybackMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateIntervalEnabledState();
        }

        private void UpdateIntervalEnabledState()
        {
            try
            {
                // 切换时间仅在幻灯片放映模式下可用
                bool isSlideshow = PlaybackModeCombo != null && PlaybackModeCombo.SelectedIndex == 1;
                if (SlideshowIntervalCombo != null) SlideshowIntervalCombo.IsEnabled = isSlideshow;
            }
            catch { }
        }

        private async void ApplySlideshowButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var folder = AppData.WallpaperFolderPath;
                var sText = SlideshowFolderText.Text?.Trim();
                if (!string.IsNullOrEmpty(sText)) folder = sText;

                bool shuffle = ShuffleCheck.IsOn;
                string fillMode = "Fill";
                if (FillModeCombo.SelectedItem is ComboBoxItem fci) fillMode = fci.Tag?.ToString() ?? "Fill";
                bool lockScreen = LockScreenCheck?.IsOn == true;

                bool isSlideshow = PlaybackModeCombo != null && PlaybackModeCombo.SelectedIndex == 1;

                if (!isSlideshow)
                {
                    // 今日壁纸模式：下载当日壁纸并设为桌面背景（可选同时设为锁屏）
                    if (lockScreen && !Directory.Exists(folder))
                    {
                        try { Directory.CreateDirectory(folder); } catch { }
                    }

                    SettingsStatusText.Text = "正在获取今日壁纸...";
                    var urlBase = await GetTodayUrlBaseAsync();
                    if (string.IsNullOrEmpty(urlBase))
                    {
                        SettingsStatusText.Text = "获取今日壁纸失败，请检查网络。";
                        return;
                    }

                    var fullUrl = BingApi.BuildImageUrl(urlBase, "_UHD.jpg");
                    var localPath = Path.Combine(folder, "today_UHD.jpg");
                    var bytes = await BingApi.Http.GetByteArrayAsync(fullUrl);
                    await File.WriteAllBytesAsync(localPath, bytes);

                    var ok = await App.SetDesktopWallpaperAsync(localPath);
                    SettingsStatusText.Text = ok
                        ? "已将今日壁纸设置为桌面背景。"
                        : "设置桌面壁纸失败，请查看日志。";

                    if (lockScreen)
                        {
                            try
                            {
                                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(localPath);
                                await Windows.System.UserProfile.LockScreen.SetImageFileAsync(file);
                                SettingsStatusText.Text += "\n锁屏壁纸已同时设置。";
                            }
                        catch (Exception ex)
                        {
                            SettingsStatusText.Text += $"\n锁屏壁纸设置失败: {ex.Message}";
                        }
                    }

                    AppData.Config["slideshow_interval"] = "0";
                    AppData.Config["slideshow_shuffle"] = shuffle ? "true" : "false";
                    AppData.Config["slideshow_fill"] = fillMode;
                    return;
                }

                if (!Directory.Exists(folder))
                {
                    SettingsStatusText.Text = "幻灯片目录不存在: " + folder;
                    return;
                }

                // 切换时间按秒保存（与恢复逻辑一致）
                int intervalSecs = 600;
                if (SlideshowIntervalCombo.SelectedItem is ComboBoxItem ivci && int.TryParse(ivci.Tag as string, out var secs))
                    intervalSecs = secs;

                uint intervalMs = (uint)intervalSecs * 1000;
                bool ok2 = App.SetDesktopSlideshow(folder, intervalMs, shuffle, fillMode);
                SettingsStatusText.Text = ok2
                    ? "幻灯片已设置成功。"
                    : "设置幻灯片失败，请查看日志。";

                AppData.Config["slideshow_interval"] = intervalSecs.ToString();
                AppData.Config["slideshow_shuffle"] = shuffle ? "true" : "false";
                AppData.Config["slideshow_fill"] = fillMode;
            }
            catch (Exception ex)
            {
                SettingsStatusText.Text = "发生错误: " + ex.Message;
            }
        }

        /// <summary>获取今日壁纸的 urlbase。</summary>
        private async System.Threading.Tasks.Task<string?> GetTodayUrlBaseAsync()
        {
            try
            {
                var s = await BingApi.Http.GetStringAsync("https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=1&mkt=en-US");
                using var doc = System.Text.Json.JsonDocument.Parse(s);
                var images = doc.RootElement.GetProperty("images");
                if (images.GetArrayLength() > 0)
                    return images[0].GetProperty("urlbase").GetString();
            }
            catch { }
            return null;
        }

        private async void OpenFolderPicker_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance);
                var picker = new Windows.Storage.Pickers.FolderPicker();
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Desktop;
                picker.FileTypeFilter.Add("*");
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                var folder = await picker.PickSingleFolderAsync();
                if (folder != null)
                {
                    SlideshowFolderText.Text = folder.Path;
                }
            }
            catch { }
        }
    }
}