using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace FishPaper.Pages
{
    public sealed partial class TodayPage : Page
    {
        // 缓存本次会话拉取到的今日壁纸 urlbase，切换分辨率时无需重复请求 API
        private string? _cachedUrlBase;
        private string? _cachedTitle;
        // 分辨率指示器重试计数，避免布局长期不就绪时无限重试
        private int _indicatorRetries;

        public TodayPage()
        {
            this.InitializeComponent();
            Loaded += TodayPage_Loaded;
            // 窗口/页面尺寸变化时，分辨率指示器位置需要动态重算
            SizeChanged += (_, __) => { _indicatorRetries = 0; RecalcSelIndicator(); };
            SegGrid.SizeChanged += (_, __) => { _indicatorRetries = 0; RecalcSelIndicator(); };
        }

        /// <summary>图片解码完成后淡入显示，避免渐进加载的"上缩"观感。</summary>
        private void MainImage_ImageOpened(object sender, RoutedEventArgs e)
        {
            try
            {
                PlaceholderText.Visibility = Visibility.Collapsed;
                MainImage.Opacity = 1;
            }
            catch { }
        }

        /// <summary>当前默认预览分辨率后缀（配置 preview_resolution，默认 720P）。</summary>
        private string DefaultSuffix()
        {
            var res = AppData.Config.TryGetValue("preview_resolution", out var dr) ? dr : "720";
            return res switch
            {
                "1080" => "_1920x1080.jpg",
                "UHD" => "_UHD.jpg",
                _ => "_1280x720.jpg"
            };
        }

        private Microsoft.UI.Xaml.Controls.Button DefaultButton()
        {
            var res = AppData.Config.TryGetValue("preview_resolution", out var dr) ? dr : "720";
            return res switch
            {
                "1080" => Btn1080,
                "UHD" => BtnUHD,
                _ => Btn720
            };
        }

        private void TodayPage_Loaded(object sender, RoutedEventArgs e)
        {
            _ = InitializeAsync();
        }

        public async Task InitializeAsync()
        {
            try
            {
                var url = "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=1&mkt=en-US";
                var s = await BingApi.Http.GetStringAsync(url);
                using var doc = JsonDocument.Parse(s);
                var images = doc.RootElement.GetProperty("images");
                if (images.GetArrayLength() > 0)
                {
                    var first = images[0];
                    var urlBase = first.GetProperty("urlbase").GetString();
                    string? title = null;
                    if (first.TryGetProperty("copyright", out var cp)) title = cp.GetString();
                    else if (first.TryGetProperty("title", out var t)) title = t.GetString();
                    _cachedUrlBase = urlBase;
                    _cachedTitle = title;

                    if (!string.IsNullOrEmpty(urlBase))
                    {
                        // 默认预览清晰度由设置决定（默认 720P，可改）
                        var suffix = DefaultSuffix();
                        var full = BingApi.BuildImageUrl(urlBase, suffix);

                        DispatcherQueue.TryEnqueue(() =>
                        {
                            try
                            {
                                MainImage.Opacity = 0;
                                MainImage.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(full));
                                ImageTitle.Text = title ?? string.Empty;
                            }
                            catch { }
                        });
                    }
                }

                // 初始化分段选择器位置（按配置的默认分辨率选中对应项）
                DispatcherQueue.TryEnqueue(() =>
                {
                    var target = DefaultButton();
                    if (target != null) MoveSelToButton(target);
                    RecalcSelIndicator();
                });
            }
            catch { }
        }

        private async void Seg_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var btn = sender as Button;
                if (btn != null)
                {
                    MoveSelToButton(btn);
                    // 记忆预览分辨率选择
                    var res = btn.Name == "Btn720" ? "720" : btn.Name == "Btn1080" ? "1080" : "UHD";
                    AppData.Config["preview_resolution"] = res;
                    MainWindow.Instance?.SaveConfig();
                }

                string suffix = "_UHD.jpg";
                if (btn?.Name == "Btn720") suffix = "_1280x720.jpg";
                else if (btn?.Name == "Btn1080") suffix = "_1920x1080.jpg";

                var urlBase = _cachedUrlBase;
                string? title = _cachedTitle;

                // 缓存未命中时才重新请求 API
                if (string.IsNullOrEmpty(urlBase))
                {
                    var url = "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=1&mkt=en-US";
                    var s = await BingApi.Http.GetStringAsync(url);
                    using var doc = JsonDocument.Parse(s);
                    var images = doc.RootElement.GetProperty("images");
                    if (images.GetArrayLength() > 0)
                    {
                        var first = images[0];
                        urlBase = first.GetProperty("urlbase").GetString();
                        if (first.TryGetProperty("copyright", out var cp)) title = cp.GetString();
                        _cachedUrlBase = urlBase;
                        _cachedTitle = title;
                    }
                }

                if (!string.IsNullOrEmpty(urlBase))
                {
                    var full = BingApi.BuildImageUrl(urlBase, suffix);
                    MainImage.Opacity = 0;
                                MainImage.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(full));
                    if (!string.IsNullOrEmpty(title))
                        ImageTitle.Text = title;
                }
            }
            catch { }
        }

        private void MoveSelToButton(Button btn)
        {
            try
            {
                double segGridWidth = Math.Max(0, SegGrid.ActualWidth);
                double columnWidth = segGridWidth / 3.0;
                double targetWidth = Math.Max(0, columnWidth - 12);

                int colIndex = 2;
                if (btn == Btn720) colIndex = 0;
                else if (btn == Btn1080) colIndex = 1;

                double targetX = columnWidth * colIndex + (columnWidth - targetWidth) / 2.0;

                if (AppData.AnimationEnabled && AppData.AnimationMs > 0)
                {
                    AnimateSelIndicator(SelIndicator, SelTransform, SelIndicator.Width, targetWidth, SelTransform.X, targetX, (int)AppData.AnimationMs);
                }
                else
                {
                    SelIndicator.Width = targetWidth;
                    SelTransform.X = targetX;
                    SelIndicator.Opacity = 1.0;
                }

                var fgHigh = (Brush)Application.Current.Resources["SystemControlForegroundBaseHighBrush"];
                var whiteBrush = new SolidColorBrush(Microsoft.UI.Colors.White);
                foreach (var b in new[] { Btn720, Btn1080, BtnUHD })
                {
                    if (b != null) b.Foreground = fgHigh;
                }
                if (colIndex == 0 && Btn720 != null) Btn720.Foreground = whiteBrush;
                if (colIndex == 1 && Btn1080 != null) Btn1080.Foreground = whiteBrush;
                if (colIndex == 2 && BtnUHD != null) BtnUHD.Foreground = whiteBrush;
            }
            catch { }
        }

        public void RecalcSelIndicator()
        {
            try
            {
                FrameworkElement? target = BtnUHD ?? Btn1080 ?? (FrameworkElement?)Btn720;
                if (target == null) return;
                if (target.ActualWidth <= 0 || SegGrid.ActualWidth <= 0)
                {
                    // 控件尚未完成测量，延迟重试；设置重试上限，避免布局长期不就绪时无限循环
                    if (++_indicatorRetries <= 100)
                        DispatcherQueue.TryEnqueue(() => RecalcSelIndicator());
                    return;
                }
                _indicatorRetries = 0;
                var t = target.TransformToVisual(SegGrid).TransformPoint(new Windows.Foundation.Point(0, 0));
                double innerWidth = target.ActualWidth;
                SelIndicator.Width = Math.Max(0, innerWidth - 4);
                SelTransform.X = t.X + (target.ActualWidth - SelIndicator.Width) / 2.0 - 4;
                SelIndicator.Opacity = 1.0;
            }
            catch { }
        }

        private void AnimateSelIndicator(Border sel, TranslateTransform selTrans, double fromWidth, double toWidth, double fromX, double toX, int durationMs)
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var dq = DispatcherQueue;
                System.Threading.Timer? timer = null;
                timer = new System.Threading.Timer(_ =>
                {
                    var t = Math.Min(1.0, sw.Elapsed.TotalMilliseconds / Math.Max(1, durationMs));
                    var curW = fromWidth + (toWidth - fromWidth) * t;
                    var curX = fromX + (toX - fromX) * t;
                    try
                    {
                        dq.TryEnqueue(() =>
                        {
                            sel.Width = curW;
                            selTrans.X = curX;
                            sel.Opacity = 1.0;
                        });
                    }
                    catch { }
                    if (t >= 1.0) try { timer?.Dispose(); } catch { }
                }, null, 0, 16);
            }
            catch { }
        }
    }
}