using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FishPaper.Pages
{
    public sealed partial class PreviewPage : Page
    {
        private static readonly string[] OfficialTags = { "精选", "人文", "风景", "节日", "动物", "植物", "海洋", "建筑", "景点", "其他" };
        private const string UnclassifiedTag = "未分类";

        public PreviewPage()
        {
            this.InitializeComponent();
            Loaded += PreviewPage_Loaded;
        }

        private void PreviewPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                if (AppData.AllWallpapers.Count == 0)
                {
                    LoadWallpapers();
                    PopulateTagFilter();
                }
                if (AppData.AllWallpapers.Count > 0 && AppData.FilteredWallpapers.Count == 0)
                {
                    AppData.FilteredWallpapers = AppData.AllWallpapers.ToList();
                }
                FillPreviewGrid();
            }
            catch { }
        }

        /// <summary>加载壁纸列表。使用共享解析器，同时兼容 XML 与纯文本两种列表格式。</summary>
        private void LoadWallpapers()
        {
            try
            {
                foreach (var item in BingApi.LoadWallpaperItems())
                {
                    if (!AppData.AllWallpapers.Any(w => w.Url == item.Url))
                        AppData.AllWallpapers.Add(item);
                }
            }
            catch { }
        }

        private void PopulateTagFilter()
        {
            TagFilterCombo.Items.Clear();
            TagFilterCombo.Items.Add(new ComboBoxItem { Content = "全部", Tag = "__all__" });
            var allTags = new HashSet<string>();
            foreach (var wp in AppData.AllWallpapers)
                foreach (var t in wp.Tags)
                    allTags.Add(t);
            foreach (var t in OfficialTags)
            {
                if (allTags.Contains(t))
                {
                    TagFilterCombo.Items.Add(new ComboBoxItem { Content = t, Tag = t });
                    allTags.Remove(t);
                }
            }
            foreach (var t in allTags.OrderBy(x => x))
                TagFilterCombo.Items.Add(new ComboBoxItem { Content = t, Tag = t });
            TagFilterCombo.SelectedIndex = 0;
        }

        private void TagFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                var tag = (TagFilterCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "__all__";
                if (tag == "__all__")
                    AppData.FilteredWallpapers = AppData.AllWallpapers.ToList();
                else
                    AppData.FilteredWallpapers = AppData.AllWallpapers.Where(w => w.Tags.Contains(tag)).ToList();
                FillPreviewGrid();
            }
            catch { }
        }

        private void FillPreviewGrid()
        {
            try
            {
                PreviewGridView.ItemsSource = null;
                PreviewGridView.ItemsSource = AppData.FilteredWallpapers;
                var fmt = Strings.GetString("PreviewCountFormat");
                PreviewCountText.Text = string.Format(fmt, AppData.FilteredWallpapers.Count);
                try
                {
                    System.IO.File.AppendAllText(
                        System.IO.Path.Combine(AppContext.BaseDirectory, "error.log"),
                        $"{DateTime.Now:HH:mm:ss.fff} [Loc] PreviewCountFormat='{fmt}' culture={Strings.Culture?.Name ?? "null"}\n");
                }
                catch { }
            }
            catch { }
        }

        /// <summary>单击缩略图：弹出大图预览（分辨率跟随设置的预览清晰度，默认 720P）。</summary>
        private async void PreviewGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            try
            {
                if (e.ClickedItem is not WallpaperItem item) return;
                // 列表存的是 UHD 直链，预览按设置的清晰度换分辨率段
                var res = AppData.Config.TryGetValue("preview_resolution", out var pr) ? pr : "720";
                var previewSuffix = res == "1080" ? "_1920x1080.jpg" : res == "UHD" ? "_UHD.jpg" : "_1280x720.jpg";
                var previewUrl = BingApi.SwapResolution(item.Url, previewSuffix);

                var img = new Microsoft.UI.Xaml.Controls.Image
                {
                    Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(previewUrl)),
                    MaxHeight = 560,
                    MinWidth = 560,
                    Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform
                };
                var dlg = new ContentDialog
                {
                    XamlRoot = this.XamlRoot,
                    Title = string.IsNullOrEmpty(item.Date) ? (string.IsNullOrEmpty(item.Title) ? "壁纸预览" : item.Title) : $"{item.Date}  {item.Title}",
                    Content = img,
                    CloseButtonText = "关闭",
                    DefaultButton = ContentDialogButton.Close
                };
                await dlg.ShowAsync();
            }
            catch { }
        }

        private void PreviewGridView_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            try
            {
                if (args.Item is not WallpaperItem item) return;
                var img = args.ItemContainer.ContentTemplateRoot is Grid grid
                    ? grid.FindName("ItemImg") as Image
                    : null;
                if (img != null && !string.IsNullOrEmpty(item.Url))
                {
                    // 缩略图用 720P 直链（140px 格子无需 4K 原图，加载快、内存省）
                    var thumbUrl = BingApi.SwapResolution(item.Url, "_1280x720.jpg");
                    img.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(thumbUrl));
                }
            }
            catch { }
        }

        private void PreviewItem_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            try
            {
                if (sender is Grid grid)
                {
                    var scale = grid.FindName("ItemScale") as ScaleTransform;
                    if (scale != null)
                    {
                        scale.ScaleX = 1.08;
                        scale.ScaleY = 1.08;
                    }
                }
            }
            catch { }
        }

        private void PreviewItem_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            try
            {
                if (sender is Grid grid)
                {
                    var scale = grid.FindName("ItemScale") as ScaleTransform;
                    if (scale != null)
                    {
                        scale.ScaleX = 1;
                        scale.ScaleY = 1;
                    }
                }
            }
            catch { }
        }
    }
}
