// 操控 + 截屏 v3：FlaUI(UIA) 按控件名精确点击导航项 + 截图。
// 用法: dotnet run --project tools/ScreenshotTool -- <outDir> <processName> <uia点击序列> [waitMs]
// 点击序列元素： nav:设置壁纸   -> UIA 定位 NavigationViewItem 并点击中心
//               click:95,212   -> 窗口内坐标点击
//               shot:xxx.png   -> 仅截图
// 例:   dotnet run --project tools/ScreenshotTool -- screenshots FishPaper "nav:下载壁纸;shot:dl.png;nav:壁纸预览;shot:preview.png" 3000
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: ScreenshotTool <outDir> <processName> <actionSeq> [waitMs]");
    return 1;
}
var outDir = Path.GetFullPath(args[0]);
var procName = args[1];
var actions = args.Length > 2 && !string.IsNullOrWhiteSpace(args[2])
    ? args[2].Split(';', StringSplitOptions.RemoveEmptyEntries)
    : Array.Empty<string>();
var waitMs = args.Length > 3 ? int.Parse(args[3]) : 3000;
Directory.CreateDirectory(outDir);

// --- 找主窗口 ---
var procs = Process.GetProcessesByName(procName)
    .Where(p => p.MainWindowHandle != IntPtr.Zero)
    .ToList();
if (procs.Count == 0) { Console.Error.WriteLine($"No process '{procName}'"); return 1; }
var hwnd = procs[0].MainWindowHandle;
Console.WriteLine($"Attached to PID {procs[0].Id}");

// --- 固定窗口位置 ---
Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, 50, 50, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_SHOWWINDOW);
Win32.SetForegroundWindow(hwnd);
Thread.Sleep(900);
Win32.SetWindowPos(hwnd, Win32.HWND_NOTOPMOST, 50, 50, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_SHOWWINDOW);
Thread.Sleep(300);

var screen = Screen.PrimaryScreen!.Bounds;

// --- tray:left|right 模式：向窗口投递托盘回调消息（模拟点击托盘图标），全屏截图验证 ---
if (args.Length > 2 && args[2].StartsWith("tray:"))
{
    var button = args[2][5..];
    var trayHwnd = Win32.FindWindow(null, "FishPaper");
    if (trayHwnd == IntPtr.Zero) { Console.WriteLine("Window 'FishPaper' not found"); return 1; }
    var msgId = Win32.RegisterWindowMessage("FishPaperTrayCallback");
    Console.WriteLine($"Callback message id: {msgId}");

    // 鼠标移到固定位置（菜单将在此弹出）
    Win32.SetCursorPos(700, 450);
    Thread.Sleep(300);

    var upMsg = button == "left" ? Win32.WM_LBUTTONUP : Win32.WM_RBUTTONUP;
    Win32.PostMessage(trayHwnd, msgId, IntPtr.Zero, (IntPtr)upMsg);
    Thread.Sleep(1800);
    using var bmp = new Bitmap(screen.Width, screen.Height);
    using (var g = Graphics.FromImage(bmp))
        g.CopyFromScreen(screen.Location, Point.Empty, screen.Size);
    var outFile = Path.Combine(outDir, $"tray-{button}.png");
    bmp.Save(outFile, ImageFormat.Png);
    Console.WriteLine($"Saved: {outFile}");
    return 0;
}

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

void Shot(string name)
{
    using var shot = CaptureWindow();
    shot.Save(Path.Combine(outDir, name), ImageFormat.Png);
    Console.WriteLine($"  shot -> {name}");
}

using var automation = new UIA3Automation();
var app = FlaUI.Core.Application.Attach(procs[0].Id);
var window = app.GetMainWindow(automation);
var cf = new ConditionFactory(new UIA3PropertyLibrary());

void UiaClick(string name)
{
    var el = window.FindFirstDescendant(cf => cf.ByText(name));
    if (el == null)
    {
        Console.WriteLine($"  UIA element '{name}' not found");
        return;
    }
    var rect = el.BoundingRectangle;
    Console.WriteLine($"  UIA '{name}' rect: {rect.X},{rect.Y} {rect.Width}x{rect.Height}");
    Win32.SetCursorPos((int)(rect.X + rect.Width / 2), (int)(rect.Y + rect.Height / 2));
    Thread.Sleep(150);
    Win32.mouse_event(Win32.MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
    Thread.Sleep(70);
    Win32.mouse_event(Win32.MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
}

int n = 0;
foreach (var action in actions)
{
    if (action.StartsWith("nav:"))
    {
        UiaClick(action[4..]);
        Thread.Sleep(waitMs);
        Shot($"page{n++}.png");
    }
    else if (action.StartsWith("click:"))
    {
        var p = action[6..].Split(',');
        Win32.GetWindowRect(hwnd, out var rect);
        Win32.SetCursorPos(rect.Left + int.Parse(p[0]), rect.Top + int.Parse(p[1]));
        Thread.Sleep(150);
        Win32.mouse_event(Win32.MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(70);
        Win32.mouse_event(Win32.MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(waitMs);
        Shot($"page{n++}.png");
    }
    else if (action.StartsWith("shot:"))
    {
        Shot(action[5..]);
    }
}

app.Dispose();
return 0;

internal static class Win32
{
    public const int SW_RESTORE = 9;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x02;
    public const uint MOUSEEVENTF_LEFTUP = 0x04;
    public const uint MOUSEEVENTF_RIGHTDOWN = 0x08;
    public const uint MOUSEEVENTF_RIGHTUP = 0x10;

    public const int WM_LBUTTONUP = 0x0202;
    public const int WM_RBUTTONUP = 0x0205;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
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
