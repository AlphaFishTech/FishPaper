using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Xml.Linq;
using FishPaper.Pages;

namespace FishPaper
{
    /// <summary>
    /// Bing 壁纸 API 与壁纸列表的共享工具类。
    /// 统一 HttpClient、URL 拼接、下载文件名生成与列表解析（兼容 XML 与纯文本两种格式）。
    /// </summary>
    public static class BingApi
    {
        /// <summary>全局共享 HttpClient（避免每次请求都新建连接导致端口耗尽）。</summary>
        public static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

        /// <summary>
        /// 不走系统代理的 HttpClient。部分代理软件的拦截规则会对目标域名返回 404，
        /// 列表等关键资源在常规请求（跟随系统代理）失败时改用直连重试。
        /// </summary>
        public static readonly HttpClient HttpNoProxy =
            new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(30) };

        private const string BingHost = "https://www.bing.com";

        /// <summary>远程壁纸列表目录（GitHub Pages 源，推荐）。下载时拼接 list.xml / .sig / .sha256。</summary>
        public const string RemoteListUrl = "https://alphafishtech.github.io/res";

        /// <summary>远程壁纸列表备用目录（官网直连 IP；不推荐，仅在 GitHub 源不可用时建议连接）。</summary>
        public const string FallbackListUrl = "http://8.163.103.106/res";

        /// <summary>
        /// 由 urlbase 与分辨率后缀拼出完整图片地址。
        /// urlbase 可能是相对路径（/th?id=...）或完整 URL，均能正确处理。
        /// </summary>
        public static string BuildImageUrl(string urlBase, string suffix)
        {
            if (string.IsNullOrEmpty(urlBase)) return string.Empty;
            var full = urlBase.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? urlBase
                : BingHost + (urlBase.StartsWith("/") ? "" : "/") + urlBase;
            return full + suffix;
        }

        /// <summary>
        /// 把壁纸直链 URL 中的分辨率段替换为指定后缀。
        /// 列表存储的是直接 URL（如 ..._UHD.jpg），换分辨率仅替换 "_UHD" / "_1920x1080" 等尾段，
        /// 因此列表中的任何壁纸都能以任意支持的分辨率下载。
        /// </summary>
        public static string SwapResolution(string url, string suffix)
        {
            if (string.IsNullOrEmpty(url)) return url ?? string.Empty;
            if (string.IsNullOrEmpty(suffix)) return url;
            var rx = new System.Text.RegularExpressions.Regex(@"_(?:UHD|\d+x\d+)\.jpg$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return rx.Replace(url, suffix);
        }

        /// <summary>
        /// 从直链 URL 生成"保持原文件名"规则的基础文件名（剥离分辨率段）。
        /// 例：https://cn.bing.com/th?id=OHR.X_EN-US123_UHD.jpg -> OHR.X_EN-US123 + suffix
        /// </summary>
        public static string FileNameFromUrl(string url, string suffix)
        {
            string name;
            if (string.IsNullOrEmpty(url))
            {
                name = "wallpaper";
            }
            else
            {
                var idIdx = url.IndexOf("id=", StringComparison.Ordinal);
                name = idIdx >= 0 ? url[(idIdx + 3)..] : url.Split('/').Last();
            }
            name = System.Text.RegularExpressions.Regex.Replace(name, @"_(?:UHD|\d+x\d+)\.jpg$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            name = System.Text.RegularExpressions.Regex.Replace(name, @"\.(jpg|png|webp)$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            if (string.IsNullOrWhiteSpace(name)) name = "wallpaper";
            return name + suffix;
        }

        /// <summary>
        /// 从 urlbase 生成安全的下载文件名（去除 query 字符与 Windows 非法字符）。
        /// urlbase 形如 /th?id=OHR.TreeLions_ZH-CN7162636551，取 id= 之后的部分。
        /// </summary>
        public static string FileNameFromUrlBase(string urlBase, string suffix)
        {
            string name;
            if (string.IsNullOrEmpty(urlBase))
            {
                name = "wallpaper";
            }
            else
            {
                var idIdx = urlBase.IndexOf("id=", StringComparison.Ordinal);
                name = idIdx >= 0 ? urlBase[(idIdx + 3)..] : urlBase.Split('/').Last();
            }
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            if (string.IsNullOrWhiteSpace(name)) name = "wallpaper";
            return name + suffix;
        }

        /// <summary>
        /// 收集可用的壁纸列表文件：程序目录 Assets 与用户目录 Assets 下所有 list*.xml。
        /// 用户目录作为程序目录无写权限时的回退位置。
        /// </summary>
        public static IEnumerable<string> GetListFiles()
        {
            var dirs = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "Assets"),
                Path.Combine(AppConfig.AppFolder, "Assets"),
            };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir, "list*.xml"))
                    if (seen.Add(f)) yield return f;
            }
        }

        /// <summary>
        /// 加载所有列表文件中的壁纸项（按 URL 去重）。
        /// 兼容两种格式：
        /// 1) XML：&lt;wallpaper&gt;&lt;url/&gt;&lt;tags/label/&gt;
        /// 2) 纯文本：每行 "URL 标签1,标签2"（上游 GitHub Actions 产出）。
        /// </summary>
        public static List<WallpaperItem> LoadWallpaperItems()
        {
            var result = new List<WallpaperItem>();
            var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in GetListFiles())
            {
                foreach (var item in ParseListFile(file))
                {
                    if (!string.IsNullOrEmpty(item.Url) && seenUrls.Add(item.Url))
                        result.Add(item);
                }
            }
            return result;
        }

        private static IEnumerable<WallpaperItem> ParseListFile(string file)
        {
            string content;
            try { content = File.ReadAllText(file); }
            catch { yield break; }
            if (string.IsNullOrWhiteSpace(content)) yield break;

            var trimmed = content.TrimStart();
            if (trimmed.StartsWith("<"))
            {
                // 先按 XML 格式解析
                XDocument? doc = null;
                try { doc = XDocument.Parse(content); }
                catch { doc = null; }
                if (doc?.Root != null)
                {
                    foreach (var wp in doc.Descendants("wallpaper"))
                    {
                        var url = wp.Element("url")?.Value?.Trim();
                        if (string.IsNullOrEmpty(url)) continue;
                        var tagsText = wp.Element("tags")?.Value ?? wp.Element("label")?.Value ?? "";
                        yield return new WallpaperItem
                        {
                            Url = url,
                            Date = wp.Attribute("date")?.Value?.Trim() ?? "",
                            Title = wp.Element("title")?.Value?.Trim() ?? "",
                            Tags = SplitTags(tagsText)
                        };
                    }
                    yield break;
                }
            }

            // 回退：纯文本格式，每行 "URL 标签1,标签2"
            foreach (var rawLine in content.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("<")) continue;
                var spaceIdx = line.IndexOf(' ');
                string url, tagsText;
                if (spaceIdx > 0)
                {
                    url = line[..spaceIdx].Trim();
                    tagsText = line[(spaceIdx + 1)..].Trim();
                }
                else
                {
                    url = line;
                    tagsText = "";
                }
                if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                yield return new WallpaperItem { Url = url, Tags = SplitTags(tagsText) };
            }
        }

        private static List<string> SplitTags(string text)
        {
            var tags = (text ?? "")
                .Split(new[] { ',', '，', ';', '；' })
                .Select(t => t.Trim())
                .Where(t => !string.IsNullOrEmpty(t))
                .Distinct()
                .ToList();
            if (tags.Count == 0) tags.Add("未分类");
            return tags;
        }

        /// <summary>内置比例/分辨率表（远程列表未提供 resolution 元数据时使用）。</summary>
        public static readonly Dictionary<string, List<string>> DefaultResolutions = new()
        {
            ["16:9"] = new() { "3840x2160", "2560x1440", "1920x1080", "1366x768", "1280x720" },
            ["16:10"] = new() { "2560x1600", "1920x1200", "1280x800" },
            ["4:3"] = new() { "1600x1200", "1024x768" },
            ["21:9"] = new() { "3440x1440", "2560x1080" },
            ["32:9"] = new() { "5120x1440" },
            ["9:16"] = new() { "1080x1920", "720x1280" },
            ["3:4"] = new() { "768x1024" },
        };
    }
}
