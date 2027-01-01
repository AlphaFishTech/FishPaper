using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace FishPaper.Pages
{
    public sealed partial class DownloadPage : Page
    {
        // 分辨率联动表：方向 -> 比例 -> [(显示名, 后缀)]
        private static readonly Dictionary<string, Dictionary<string, List<(string Label, string Suffix)>>> ResTable =
            new(StringComparer.Ordinal)
            {
                ["landscape"] = new(StringComparer.Ordinal)
                {
                    ["16:9"] = new() { ("3840x2160 (UHD)", "_UHD.jpg"), ("2560x1440", "_2560x1440.jpg"), ("1920x1080", "_1920x1080.jpg"), ("1366x768", "_1366x768.jpg"), ("1280x720", "_1280x720.jpg") },
                    ["16:10"] = new() { ("2560x1600", "_2560x1600.jpg"), ("1920x1200", "_1920x1200.jpg"), ("1280x800", "_1280x800.jpg") },
                    ["4:3"] = new() { ("1600x1200", "_1600x1200.jpg"), ("1024x768", "_1024x768.jpg") },
                    ["21:9"] = new() { ("3440x1440", "_3440x1440.jpg"), ("2560x1080", "_2560x1080.jpg") },
                    ["32:9"] = new() { ("5120x1440", "_5120x1440.jpg") },
                },
                ["portrait"] = new(StringComparer.Ordinal)
                {
                    ["9:16"] = new() { ("1080x1920", "_1080x1920.jpg"), ("768x1280", "_768x1280.jpg") },
                },
            };

        public DownloadPage()
        {
            this.InitializeComponent();
            Loaded += DownloadPage_Loaded;
        }

        private void DownloadPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                DownloadFolderText.Text = AppData.WallpaperFolderPath;
                InitDateCombos();
                // 命名规则恢复
                var naming = AppData.Config.TryGetValue("download_naming", out var nm) ? nm : "original";
                for (int i = 0; i < NamingCombo.Items.Count; i++)
                    if ((NamingCombo.Items[i] as ComboBoxItem)?.Tag as string == naming)
                    { NamingCombo.SelectedIndex = i; break; }
                // 方向/比例/分辨率联动
                RebuildAspectOptions();
            }
            catch { }
        }

        // ===== Expander 单开：展开一个收起其他 =====
        private void Expander_Expanded(object sender, EventArgs e)
        {
            try
            {
                if (ExpAdapter != null && !ReferenceEquals(sender, ExpAdapter)) ExpAdapter.IsExpanded = false;
                if (ExpHistory != null && !ReferenceEquals(sender, ExpHistory)) ExpHistory.IsExpanded = false;
            }
            catch { }
        }

        private void NamingCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (NamingCombo.SelectedItem is ComboBoxItem ci)
                {
                    AppData.Config["download_naming"] = ci.Tag as string ?? "original";
                    MainWindow.Instance?.SaveConfig();
                }
            }
            catch { }
        }

        // ===== 方向 -> 比例 -> 分辨率 联动 =====
        private void OrientationCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try { RebuildAspectOptions(); } catch { }
        }

        private void RebuildAspectOptions()
        {
            var orientation = (OrientationCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "landscape";
            AspectRatioCombo.Items.Clear();
            foreach (var ratio in ResTable[orientation].Keys.OrderBy(x => x))
                AspectRatioCombo.Items.Add(new ComboBoxItem { Content = ratio });

            // 默认选 16:9（横屏）/ 9:16（竖屏）
            var defRatio = orientation == "portrait" ? "9:16" : "16:9";
            for (int i = 0; i < AspectRatioCombo.Items.Count; i++)
                if ((AspectRatioCombo.Items[i] as ComboBoxItem)?.Content as string == defRatio)
                { AspectRatioCombo.SelectedIndex = i; break; }
            if (AspectRatioCombo.SelectedIndex < 0 && AspectRatioCombo.Items.Count > 0)
                AspectRatioCombo.SelectedIndex = 0;
        }

        private void AspectRatioCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try { RebuildResolutionOptions(); } catch { }
        }

        private void RebuildResolutionOptions()
        {
            ResolutionCombo.Items.Clear();
            var orientation = (OrientationCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "landscape";
            var ratio = (AspectRatioCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "16:9";
            if (ResTable.TryGetValue(orientation, out var byRatio) && byRatio.TryGetValue(ratio, out var list))
            {
                foreach (var (label, suffix) in list)
                    ResolutionCombo.Items.Add(new ComboBoxItem { Content = label, Tag = suffix });
                ResolutionCombo.SelectedIndex = 0; // 默认最高分辨率（UHD 优先）
            }
            if (ResolutionCombo.Items.Count == 0)
                ResolutionCombo.Items.Add(new ComboBoxItem { Content = "1920x1080", Tag = "_1920x1080.jpg" });
        }

        private void InitDateCombos()
        {
            YearCombo.Items.Clear(); MonthCombo.Items.Clear(); DayCombo.Items.Clear();
            int startYear = 2021;
            int currentYear = DateTime.Now.Year;
            for (int y = startYear; y <= currentYear; y++) YearCombo.Items.Add(new ComboBoxItem { Content = y.ToString() });
            for (int m = 1; m <= 12; m++) MonthCombo.Items.Add(new ComboBoxItem { Content = m.ToString("D2") });
            for (int d = 1; d <= 31; d++) DayCombo.Items.Add(new ComboBoxItem { Content = d.ToString("D2") });
            var defDate = DateTime.Now.Date.AddDays(-7);
            SelectComboByContent(YearCombo, defDate.Year.ToString());
            SelectComboByContent(MonthCombo, defDate.Month.ToString("D2"));
            SelectComboByContent(DayCombo, defDate.Day.ToString("D2"));
        }

        private void DownloadHistoryCheck_Toggled(object sender, RoutedEventArgs e)
        {
            bool enabled = DownloadHistoryCheck.IsOn;
            YearCombo.IsEnabled = enabled;
            MonthCombo.IsEnabled = enabled;
            DayCombo.IsEnabled = enabled;
        }

        private void DatePart_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

        // ===== 命名规则 =====
        private string MakeFileName(string urlBase, string endDate, string suffix, string rule, string folder)
        {
            switch (rule)
            {
                case "date":
                    // 图片日期：2026-12-31_UHD.jpg
                    var day = ParseEndDate(endDate);
                    return $"{day}{suffix}";
                case "index":
                    // 数字编号：扫描目录中最大编号 +1（三位数）
                    int next = 1;
                    try
                    {
                        var rx = new Regex(@"^(\d{3})\.jpg$", RegexOptions.IgnoreCase);
                        foreach (var f in Directory.GetFiles(folder, "*.jpg"))
                        {
                            var m = rx.Match(Path.GetFileName(f));
                            if (m.Success && int.TryParse(m.Groups[1].Value, out var v) && v >= next)
                                next = v + 1;
                        }
                    }
                    catch { }
                    return $"{next:D3}{suffix}";
                default:
                    // 保持原文件名（OHR.XXX_MARKET123_UHD.jpg）
                    return BingApi.FileNameFromUrlBase(urlBase, suffix);
            }
        }

        private static string ParseEndDate(string endDate)
        {
            if (!string.IsNullOrEmpty(endDate) && endDate.Length == 8 &&
                DateTime.TryParseExact(endDate, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var d))
                return d.ToString("yyyy-MM-dd");
            return DateTime.Today.ToString("yyyy-MM-dd");
        }

        private async void StartDownloadButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var folder = AppData.WallpaperFolderPath;
                var folderText = DownloadFolderText.Text?.Trim();
                if (!string.IsNullOrEmpty(folderText)) folder = folderText;

                if (!Directory.Exists(folder))
                {
                    DownloadStatusText.Text = "下载目录不存在: " + folder;
                    return;
                }

                var resItem = ResolutionCombo.SelectedItem as ComboBoxItem;
                var suffix = resItem?.Tag as string ?? "_UHD.jpg";
                // 竖屏模式：Bing 提供的竖版图片使用独立后缀
                if (OrientationCombo?.SelectedIndex == 1)
                    suffix = "_1080x1920.jpg";

                var naming = (NamingCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "original";

                // HPImageArchive 没有 date 参数，只能用 idx 回溯天数（0=今天，约 15 天内有效）
                int idx = 0;
                if (DownloadHistoryCheck.IsOn)
                {
                    var y = (YearCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
                    var m = (MonthCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
                    var d = (DayCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
                    if (int.TryParse(y, out var yy) && int.TryParse(m, out var mm) && int.TryParse(d, out var dd))
                    {
                        try
                        {
                            var selected = new DateTime(yy, mm, dd);
                            idx = (DateTime.Today - selected.Date).Days;
                        }
                        catch { idx = -1; }
                    }
                    if (idx < 0)
                    {
                        DownloadStatusText.Text = "日期无效，请重新选择。";
                        return;
                    }
                    if (idx > 14)
                    {
                        DownloadStatusText.Text = $"所选日期超出可回溯范围（仅支持最近 15 天内的历史壁纸，当前回溯 {idx} 天）。";
                        return;
                    }
                }

                DownloadStatusText.Text = "正在获取壁纸列表...";
                var apiUrl = $"https://www.bing.com/HPImageArchive.aspx?format=js&idx={idx}&n=8&mkt=en-US";

                var json = await BingApi.Http.GetStringAsync(apiUrl);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var images = doc.RootElement.GetProperty("images");

                // 并发下载数由设置页的线程数控制
                AppData.Config.TryGetValue("download_threads", out var dtRaw);
                int threads = int.TryParse(dtRaw, out var dt) ? Math.Max(1, Math.Min(32, dt)) : 4;

                DownloadStatusText.Text = "";
                int total = 0, count = 0;
                var tasks = new List<Task>();
                using var semaphore = new SemaphoreSlim(threads);

                foreach (var img in images.EnumerateArray())
                {
                    var urlBase = img.GetProperty("urlbase").GetString();
                    var endDate = img.TryGetProperty("enddate", out var edEl) ? edEl.GetString() ?? "" : "";
                    if (string.IsNullOrEmpty(urlBase)) continue;
                    var fullUrl = BingApi.BuildImageUrl(urlBase, suffix);
                    var fileName = MakeFileName(urlBase, endDate, suffix, naming, folder);
                    var outPath = Path.Combine(folder, fileName);
                    total++;

                    if (File.Exists(outPath))
                    {
                        AppendStatus($"已存在: {fileName}");
                        continue;
                    }

                    tasks.Add(Task.Run(async () =>
                    {
                        await semaphore.WaitAsync();
                        try
                        {
                            var data = await BingApi.Http.GetByteArrayAsync(fullUrl);
                            await File.WriteAllBytesAsync(outPath, data);
                            Interlocked.Increment(ref count);
                            AppendStatus($"已下载: {fileName}");
                        }
                        catch (Exception ex)
                        {
                            AppendStatus($"下载失败: {fileName} - {ex.Message}");
                        }
                        finally
                        {
                            semaphore.Release();
                        }
                    }));
                }

                await Task.WhenAll(tasks);
                AppendStatus($"完成，成功下载 {count} 张 / 共 {total} 张。");
            }
            catch (Exception ex)
            {
                DownloadStatusText.Text = "下载出错: " + ex.Message;
            }
        }

        /// <summary>向下载状态追加一行；后台线程调用时自动调度到 UI 线程。</summary>
        private void AppendStatus(string text)
        {
            void Append()
            {
                try { DownloadStatusText.Text += text + "\n"; } catch { }
            }
            if (DispatcherQueue.HasThreadAccess) Append();
            else DispatcherQueue.TryEnqueue(Append);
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
                    DownloadFolderText.Text = folder.Path;
                    AppData.WallpaperFolderPath = folder.Path;
                    AppData.Config["download_folder"] = folder.Path;
                    MainWindow.Instance?.SaveConfig();
                }
            }
            catch { }
        }

        private void DownloadFolderText_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                var newPath = DownloadFolderText.Text?.Trim();
                if (string.IsNullOrEmpty(newPath)) return;
                if (!Path.IsPathRooted(newPath)) newPath = Path.GetFullPath(newPath);
                try
                {
                    if (!Directory.Exists(newPath)) Directory.CreateDirectory(newPath);
                    AppData.WallpaperFolderPath = newPath;
                    AppData.Config["download_folder"] = newPath;
                    DownloadStatusText.Text = "下载目录已更新：" + newPath;
                    MainWindow.Instance?.SaveConfig();
                }
                catch (Exception ex)
                {
                    DownloadStatusText.Text = "目录不可用：" + ex.Message;
                }
            }
        }

        private static void SelectComboByContent(ComboBox cb, string content)
        {
            for (int i = 0; i < cb.Items.Count; i++)
            {
                if ((cb.Items[i] as ComboBoxItem)?.Content as string == content) { cb.SelectedIndex = i; return; }
            }
        }
    }
}
