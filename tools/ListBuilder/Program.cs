// FishPaper 壁纸列表构建工具
//
// 用法（在仓库根目录）：
//   dotnet run --project tools/ListBuilder -- <niumoo.md> <ref-list.xml> <out-dir> [--date 2026-12-31]
//
// 功能：
//   1. 解析 niumoo/bing-wallpaper 的 bing-wallpaper.md 全量索引（日期 | 标题 | UHD URL）
//   2. 以现有分类列表为参照（按 OHR 壁纸名匹配），给壁纸继承分类
//   3. 生成 list.xml（头部带更新日期，每张壁纸带日期与标题）
//   4. 用 RSA(2048, PKCS1v15, SHA256) 对 list.xml 字节签名，输出 list.xml.sig
//   5. 输出 list.xml.sha256（sha256sum 兼容格式）
//
// 密钥：tools/keys/list_signing_key.xml（首次运行自动生成；私钥严禁入库）
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ListBuilder;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length < 3)
            {
                Console.Error.WriteLine("Usage: dotnet run --project tools/ListBuilder -- <niumoo.md> <ref-list.xml> <out-dir> [--date yyyy-MM-dd]");
                return 1;
            }

            var mdPath = Path.GetFullPath(args[0]);
            var refPath = Path.GetFullPath(args[1]);
            var outDir = Path.GetFullPath(args[2]);
            // 默认截止到今天（CI 每日跑时当天新壁纸也能收进来）；可用 --date 覆盖
            var cutoff = DateTime.Today;
            for (int i = 3; i < args.Length - 1; i++)
            {
                if (args[i] == "--date" && DateTime.TryParse(args[i + 1], out var d)) cutoff = d;
            }

            // ===== 1. 密钥（不存在则生成）=====
            var keysDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "keys"));
            Directory.CreateDirectory(keysDir);
            var privKeyPath = Path.Combine(keysDir, "list_signing_key.xml");
            var pubKeyPath = Path.Combine(keysDir, "list_signing_pub.xml");
            RSA rsa;
            if (File.Exists(privKeyPath))
            {
                rsa = RSA.Create();
                rsa.FromXmlString(File.ReadAllText(privKeyPath));
                Console.WriteLine($"Loaded signing key: {privKeyPath}");
                // --pub <path>：由私钥导出公钥（CI 环境只有私钥 secret 时用于本地校验闭环）
                for (int i = 3; i < args.Length - 1; i++)
                {
                    if (args[i] == "--pub" && !string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[i + 1]))!);
                        File.WriteAllText(args[i + 1], rsa.ToXmlString(false));
                        Console.WriteLine($"Exported public key: {args[i + 1]}");
                    }
                }
            }
            else
            {
                rsa = RSA.Create(2048);
                File.WriteAllText(privKeyPath, rsa.ToXmlString(true));
                File.WriteAllText(pubKeyPath, rsa.ToXmlString(false));
                Console.WriteLine($"Generated new RSA-2048 key pair: {keysDir}");
            }

            // ===== 2. 解析 niumoo 全量索引 =====
            var entries = ParseNiumooIndex(mdPath);
            Console.WriteLine($"Parsed index entries: {entries.Count}");

            // 日期去重（保留第一条）+ 截止日期过滤
            var byDate = new Dictionary<string, Entry>();
            foreach (var e in entries)
            {
                if (string.CompareOrdinal(e.Date, cutoff.ToString("yyyy-MM-dd")) > 0) continue;
                byDate.TryAdd(e.Date, e);
            }
            Console.WriteLine($"Unique dates up to {cutoff:yyyy-MM-dd}: {byDate.Count}");

            // ===== 3. 参照分类映射 =====
            var refLabels = LoadRefLabels(refPath);
            Console.WriteLine($"Reference classified wallpapers: {refLabels.Count}");

            // ===== 4. 生成 list.xml =====
            var now = DateTime.Now.ToString("yyyy-MM-dd");
            var root = new XElement("wallpapers",
                new XAttribute("updated", now),
                new XAttribute("count", byDate.Count),
                new XAttribute("source", "https://github.com/niumoo/bing-wallpaper"));
            int classified = 0, unclassified = 0;
            foreach (var e in byDate.Values.OrderByDescending(x => x.Date, StringComparer.Ordinal))
            {
                var ohName = OhNameOf(e.Url);
                var labels = (ohName != null && refLabels.TryGetValue(ohName, out var lb)) ? lb : "未分类";
                if (labels == "未分类") unclassified++; else classified++;
                root.Add(new XElement("wallpaper",
                    new XAttribute("date", e.Date),
                    new XElement("url", e.Url),
                    new XElement("title", e.Title),
                    new XElement("label", labels)));
            }
            var doc = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
            var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) };
            using var ms = new MemoryStream();
            using (var xw = XmlWriter.Create(ms, settings))
            {
                doc.Save(xw);
            }
            var xmlBytes = ms.ToArray();

            Directory.CreateDirectory(outDir);
            var listPath = Path.Combine(outDir, "list.xml");
            File.WriteAllBytes(listPath, xmlBytes);

            // ===== 5. 签名 + SHA256（对最终字节）=====
            var sig = rsa.SignData(xmlBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            File.WriteAllText(Path.Combine(outDir, "list.xml.sig"), Convert.ToBase64String(sig) + Environment.NewLine);
            var sha = Convert.ToHexString(SHA256.HashData(xmlBytes)).ToLowerInvariant();
            File.WriteAllText(Path.Combine(outDir, "list.xml.sha256"), $"{sha}  list.xml{Environment.NewLine}");

            Console.WriteLine($"Output: {listPath}");
            Console.WriteLine($"Classified from reference: {classified}, unclassified: {unclassified}");
            Console.WriteLine($"SHA256: {sha}");
            Console.WriteLine($"Pub key (for embedding): {pubKeyPath}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ERROR: " + ex.Message);
            return 1;
        }
    }

    private sealed record Entry(string Date, string Title, string Url);

    private static readonly Regex LineRx = new(
        @"^(?<date>20\d{2}-\d{2}-\d{2})\s*\|\s*\[(?<title>.+?)\]\(\s*(?<url>https?://[^\s)]+)\s*\)",
        RegexOptions.Compiled);

    private static List<Entry> ParseNiumooIndex(string path)
    {
        var list = new List<Entry>();
        foreach (var raw in File.ReadAllLines(path))
        {
            var m = LineRx.Match(raw.Trim());
            if (!m.Success) continue;
            var url = CleanUrl(m.Groups["url"].Value);
            if (string.IsNullOrEmpty(url)) continue;
            list.Add(new Entry(m.Groups["date"].Value, CleanTitle(m.Groups["title"].Value), url));
        }
        return list;
    }

    /// <summary>截断 URL 到 .jpg（去除 rf/pid 等参数）。</summary>
    private static string CleanUrl(string url)
    {
        var idx = url.IndexOf(".jpg", StringComparison.OrdinalIgnoreCase);
        return idx < 0 ? "" : url[..(idx + 4)];
    }

    /// <summary>去掉标题尾部的版权说明 "(© xxx)"。</summary>
    private static string CleanTitle(string title)
    {
        var i = title.LastIndexOf("(©", StringComparison.Ordinal);
        if (i > 0) title = title[..i];
        return title.Trim();
    }

    /// <summary>提取 OHR 壁纸名（OHR.XxxYyy，去掉 _EN-US123 / _ZH-CN123 等后缀）。</summary>
    private static string? OhNameOf(string url)
    {
        var m = Regex.Match(url, @"OHR\.[A-Za-z0-9]+");
        return m.Success ? m.Value : null;
    }

    /// <summary>读取参照列表，建立 OHR 壁纸名 -> 标签 映射。</summary>
    private static Dictionary<string, string> LoadRefLabels(string path)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path)) return map;
        try
        {
            var doc = XDocument.Load(path);
            foreach (var wp in doc.Descendants("wallpaper"))
            {
                var url = wp.Element("url")?.Value?.Trim();
                var label = wp.Element("label")?.Value?.Trim();
                if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(label)) continue;
                var name = OhNameOf(url);
                if (name != null && !map.ContainsKey(name)) map[name] = label;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"WARN: parse ref list failed: {ex.Message}");
        }
        return map;
    }
}
