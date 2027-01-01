// 操控 + 截屏 v2：按进程名找主窗口（PID 过滤），固定窗口位置后点击 + 逐页截图。
// 用法: dotnet run --project tools/ScreenshotTool -- <outDir> <processName> <clickSeq> [waitMs]
// 例:   dotnet run --project tools/ScreenshotTool -- screenshots FishPaper "95,106;95,143;95,180;95,216;95,588" 2500
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: ScreenshotTool <outDir> <processName> [clickSeq] [waitMs]");
    return 1;
}
var outDir = Path.GetFullPath(args[0]);
var procName = args[1];
var clicks = args.Length > 2 && !string.IsNullOrWhiteSpace(args[2])
    ? args[2].Split(';', StringSplitOptions.RemoveEmptyEntries)
        .Select(s => s.Split(',')).Select(p => (int.Parse(p[0]), int.Parse(p[1]))).ToList()
    : [];
var waitMs = args.Length > 3 ? int.Parse(args[3]) : 2500;
Directory.CreateDirectory(outDir);

// --- 按进程名枚举窗口，取该进程可见的主窗口 ---
var procs = Process.GetProcessesByName(procName)
    .Where(p => !string.IsNullOrEmpty(p.MainWindowTitle) || p.MainWindowHandle != IntPtr.Zero)
    .Select(p => p.MainWindowHandle)
    .Where(h => h != IntPtr.Zero)
    .ToList();
if (procs.Count == 0) { Console.Error.WriteLine($"No main window for process '{procName}'"); return 1; }
var hwnd = procs[0];
Win32.GetWindowRect(hwnd, out var r0);
Console.WriteLine($"Main window: {r0.Left},{r0.Top} {r0.Right - r0.Left}x{r0.Bottom - r0.Top}");

// --- 固定窗口到屏幕左上角，杜绝漂移 ---
Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, 50, 50, 0, 0,
    Win32.SWP_NOSIZE | Win32.SWP_SHOWWINDOW);
Win32.SetForegroundWindow(hwnd);
Thread.Sleep(900);
// 置顶完成后取消 topmost，避免盖住其他提示
Win32.SetWindowPos(hwnd, Win32.HWND_NOTOPMOST, 50, 50, 0, 0,
    Win32.SWP_NOSIZE | Win32.SWP_SHOWWINDOW);
Thread.Sleep(300);

var screen = Screen.PrimaryScreen!.Bounds;

Image CaptureWindow()
{
    Win32.GetWindowRect(hwnd, out var rect);
    using var bmp = new Bitmap(screen.Width, screen.Height);
    using (var g = Graphics.FromImage(bmp))
        g.CopyFromScreen(screen.Location, Point.Empty, screen.Size);
    var r = new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    r.Intersect(new Rectangle(0, 0, screen.Width, screen.Height));
    return bmp.Clone(r, bmp.PixelFormat);
}

void Click(int inX, int inY)
{
    Win32.GetWindowRect(hwnd, out var rect);
    Win32.SetCursorPos(rect.Left + inX, rect.Top + inY);
    Thread.Sleep(150);
    Win32.mouse_event(Win32.MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
    Thread.Sleep(70);
    Win32.mouse_event(Win32.MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
}

int n = 0;
foreach (var (x, y) in clicks)
{
    Click(x, y);
    Thread.Sleep(waitMs);
    using var shot = CaptureWindow();
    var file = Path.Combine(outDir, $"page{n++}.png");
    shot.Save(file, ImageFormat.Png);
    Console.WriteLine($"Clicked ({x},{y}) -> {file}");
}

return 0;

internal static class Win32
{
    public const int SW_RESTORE = 9;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x02;
    public const uint MOUSEEVENTF_LEFTUP = 0x04;
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int X, int Y);

    [DllImport("user32.dll")]
    public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);
}
