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

        // ===== 历史日期：由壁纸列表锁定可选范围（未来/缺失日期不可选） =====
        private Dictionary<string, HashSet<string>> _listDates = new(); // yyyy -> { MM -> { dd } }
        private bool _loadingDates = false;

        private void BuildDateIndex()
        {
            _listDates = new Dictionary<string, HashSet<string>>();
            try
            {
                foreach (var item in BingApi.LoadWallpaperItems())
                {
                    if (string.IsNullOrEmpty(item.Date) || item.Date.Length != 8 && item.Date.Length != 10) continue;
                    var d = item.Date.Replace("-", "");
                    if (d.Length != 8) continue;
                    var y = d[..4]; var m = d.Substring(4, 2); var day = d.Substring(6, 2);
                    if (!_listDates.TryGetValue(y, out var months))
                        _listDates[y] = months = new HashSet<string>();
                    var key = $"{m}|{day}";
                    if (!months.TryGetValue(key, out _))
                        months.Add(key);
                }
            }
            catch { }
        }

        private void InitDateCombos()
        {
            _loadingDates = true;
            try
            {
                BuildDateIndex();
                YearCombo.Items.Clear();
                MonthCombo.Items.Clear();
                DayCombo.Items.Clear();

                foreach (var y in _listDates.Keys.OrderByDescending(x => x))
                    YearCombo.Items.Add(new ComboBoxItem { Content = y });
                if (YearCombo.Items.Count > 0) YearCombo.SelectedIndex = 0;
                RebuildMonthOptions(selectLatest: true);
            }
            finally { _loadingDates = false; }
        }

        private void RebuildMonthOptions(bool selectLatest = false)
        {
            _loadingDates = true;
            try
            {
                var y = (YearCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
                MonthCombo.Items.Clear();
                if (_listDates.TryGetValue(y, out var mdKeys))
                {
                    foreach (var m in mdKeys.Select(k => k.Split('|')[0]).Distinct().OrderBy(x => x))
                        MonthCombo.Items.Add(new ComboBoxItem { Content = m });
                }
                if (MonthCombo.Items.Count > 0)
                    MonthCombo.SelectedIndex = selectLatest ? MonthCombo.Items.Count - 1 : 0;
                RebuildDayOptions(selectLatest: selectLatest);
            }
            finally { _loadingDates = false; }
        }

        private void RebuildDayOptions(bool selectLatest = false)
        {
            _loadingDates = true;
            try
            {
                var y = (YearCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
                var m = (MonthCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
                DayCombo.Items.Clear();
                if (_listDates.TryGetValue(y, out var mdKeys))
                {
                    foreach (var d in mdKeys.Where(k => k.StartsWith(m + "|")).Select(k => k.Split('|')[1]).Distinct().OrderBy(x => x))
                        DayCombo.Items.Add(new ComboBoxItem { Content = d });
                }
                if (DayCombo.Items.Count > 0)
                    DayCombo.SelectedIndex = selectLatest ? DayCombo.Items.Count - 1 : 0;
            }
            finally { _loadingDates = false; }
        }

        private void Year_SelectionChanged(object sender, SelectionChangedEventArgs e)
        { if (!_loadingDates) RebuildMonthOptions(); }

        private void Month_SelectionChanged(object sender, SelectionChangedEventArgs e)
        { if (!_loadingDates) RebuildDayOptions(); }

        private void Day_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

        /// <summary>当前选中的历史日期（yyyy-MM-dd）；列表中不存在时返回 null。</summary>
        private string? SelectedListDate()
        {
            var y = (YearCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
            var m = (MonthCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
            var d = (DayCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
            if (y.Length != 4 || m.Length != 2 || d.Length != 2) return null;
            if (!_listDates.TryGetValue(y, out var keys) || !keys.Contains($"{m}|{d}")) return null;
            return $"{y}-{m}-{d}";
        }

        private void DownloadHistoryCheck_Toggled(object sender, RoutedEventArgs e)
        {
            bool enabled = DownloadHistoryCheck.IsOn;
            YearCombo.IsEnabled = enabled;
            MonthCombo.IsEnabled = enabled;
            DayCombo.IsEnabled = enabled;
        }

        // ===== 命名规则 =====
        private string MakeFileName(string directUrl, string itemDate, string suffix, string rule, string folder)
        {
            switch (rule)
            {
                case "date":
                    // 图片日期：2026-12-31_UHD.jpg
                    var day = string.IsNullOrEmpty(itemDate) ? DateTime.Today.ToString("yyyy-MM-dd")
                        : (itemDate.Length == 8 ? ParseEndDate(itemDate) : itemDate);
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
                    // 保持原文件名（OHR.XXX_MARKET123_UHD.jpg），直链 URL 自动剥离分辨率段
                    return BingApi.FileNameFromUrl(directUrl, suffix);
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
                    DownloadStatusText.Text = string.Format(Strings.GetString("DlFolderMissing"), folder);
                    return;
                }

                var resItem = ResolutionCombo.SelectedItem as ComboBoxItem;
                var suffix = resItem?.Tag as string ?? "_UHD.jpg";
                // 竖屏模式：Bing 提供的竖版图片使用独立后缀
                if (OrientationCombo?.SelectedIndex == 1)
                    suffix = "_1080x1920.jpg";

                var naming = (NamingCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "original";

                // 构建下载清单：(直链URL, 文件名)
                var downloadItems = new List<(string Url, string FileName)>();

                if (DownloadHistoryCheck.IsOn)
                {
                    // 历史模式：从壁纸列表按日期定位（列表锁定范围，未来/缺失日期不可选）
                    var selectedDate = SelectedListDate();
                    if (selectedDate == null)
                    {
                        DownloadStatusText.Text = Strings.GetString("DlNotExist");
                        return;
                    }
                    var hit = BingApi.LoadWallpaperItems().FirstOrDefault(w => w.Date == selectedDate);
                    if (hit == null || string.IsNullOrEmpty(hit.Url))
                    {
                        DownloadStatusText.Text = string.Format(Strings.GetString("DlNotFoundInList"), selectedDate);
                        return;
                    }
                    var url2 = BingApi.SwapResolution(hit.Url, suffix);
                    downloadItems.Add((url2, MakeFileName(hit.Url, selectedDate, suffix, naming, folder)));
                }
                else
                {
                    // 今日/最近模式：走 Bing API
                    DownloadStatusText.Text = Strings.GetString("DlFetching");
                    var apiUrl = "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=1&mkt=en-US";
                    var json = await BingApi.Http.GetStringAsync(apiUrl);
                    using var doc = System.Text.Json.JsonDocument.Parse(json);
                    var images = doc.RootElement.GetProperty("images");
                    if (images.GetArrayLength() == 0)
                    {
                        DownloadStatusText.Text = Strings.GetString("DlFailFetch");
                        return;
                    }
                    var urlBase = images[0].GetProperty("urlbase").GetString() ?? "";
                    var end = images[0].TryGetProperty("enddate", out var ed) ? ed.GetString() ?? "" : "";
                    downloadItems.Add((BingApi.BuildImageUrl(urlBase, suffix), MakeFileName(urlBase, end, suffix, naming, folder)));
                }

                // 并发下载数由设置页的线程数控制
                AppData.Config.TryGetValue("download_threads", out var dtRaw);
                int threads = int.TryParse(dtRaw, out var dt) ? Math.Max(1, Math.Min(32, dt)) : 4;

                DownloadStatusText.Text = "";
                int total = 0, count = 0;
                var tasks = new List<Task>();
                using var semaphore = new SemaphoreSlim(threads);

                foreach (var (fullUrl, fileName) in downloadItems)
                {
                    var outPath = Path.Combine(folder, fileName);
                    total++;

                    if (File.Exists(outPath))
                    {
                        AppendStatus(string.Format(Strings.GetString("DlExists"), fileName));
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
                            AppendStatus(string.Format(Strings.GetString("DlSaved"), fileName));
                        }
                        catch (Exception ex)
                        {
                            AppendStatus(string.Format(Strings.GetString("DlFailed"), fileName, ex.Message));
                        }
                        finally
                        {
                            semaphore.Release();
                        }
                    }));
                }

                await Task.WhenAll(tasks);
                AppendStatus(string.Format(Strings.GetString("DlDone"), count, total));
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
            if (e.Key == Windows.System.VirtualKey.Enter) CommitDownloadFolder();
        }

        // 失焦即提交：点击其他区域自动退出编辑状态并保存（空输入视为取消，还原当前目录）
        private void DownloadFolderText_LostFocus(object sender, RoutedEventArgs e)
            => CommitDownloadFolder();

        private void CommitDownloadFolder()
        {
            try
            {
                var newPath = DownloadFolderText.Text?.Trim();
                if (string.IsNullOrEmpty(newPath))
                {
                    // 空输入：取消编辑，还原为当前目录
                    DownloadFolderText.Text = AppData.WallpaperFolderPath;
                    return;
                }
                if (string.Equals(newPath, AppData.WallpaperFolderPath, StringComparison.OrdinalIgnoreCase))
                    return; // 未变化，无需提交
                // GetFullPath 统一正斜杠为标准反斜杠形式（纯字符串处理，不触碰文件系统）
                newPath = Path.GetFullPath(newPath);
                try
                {
                    if (!Directory.Exists(newPath)) Directory.CreateDirectory(newPath);
                    AppData.WallpaperFolderPath = newPath;
                    AppData.Config["download_folder"] = newPath;
                    AppData.Config["wallpaper_path"] = newPath;
                    DownloadStatusText.Text = string.Format(Strings.GetString("DlFolderUpdated"), newPath);
                    MainWindow.Instance?.SaveConfig();
                }
                catch (Exception ex)
                {
                    DownloadStatusText.Text = string.Format(Strings.GetString("DlFolderInvalid"), ex.Message);
                }
            }
            catch { }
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
