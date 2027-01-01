// PNG -> 多尺寸 ICO 转换工具（PNG 压缩条目，Vista+ 标准）
// 用法: dotnet run --project tools/IcoBuilder -- <input.png> <output.ico>
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: IcoBuilder <input.png> <output.ico>");
    return 1;
}
var pngPath = Path.GetFullPath(args[0]);
var icoPath = Path.GetFullPath(args[1]);

int[] sizes = [256, 48, 32, 24, 16];
using var src = new Bitmap(pngPath);

var entries = new List<byte[]>();
foreach (var size in sizes)
{
    using var bmp = new Bitmap(size, size);
    using (var g = Graphics.FromImage(bmp))
    {
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.Clear(Color.Transparent);
        g.DrawImage(src, 0, 0, size, size);
    }
    using var ms = new MemoryStream();
    bmp.Save(ms, ImageFormat.Png);
    entries.Add(ms.ToArray());
}

using var fs = File.Create(icoPath);
using var bw = new BinaryWriter(fs);
// ICONDIR
bw.Write((ushort)0);            // reserved
bw.Write((ushort)1);            // type: icon
bw.Write((ushort)entries.Count);
// ICONDIRENTRY
uint offset = 6 + (uint)(16 * entries.Count);
for (int i = 0; i < sizes.Length; i++)
{
    var s = sizes[i];
    bw.Write((byte)(s == 256 ? 0 : s)); // width (0 = 256)
    bw.Write((byte)(s == 256 ? 0 : s)); // height
    bw.Write((byte)0);                  // palette
    bw.Write((byte)0);                  // reserved
    bw.Write((ushort)1);                // planes
    bw.Write((ushort)32);               // bpp
    bw.Write((uint)entries[i].Length);
    bw.Write(offset);
    offset += (uint)entries[i].Length;
}
// data
foreach (var data in entries) bw.Write(data);

Console.WriteLine($"ICO written: {icoPath} ({new FileInfo(icoPath).Length} bytes, {sizes.Length} sizes)");
return 0;
