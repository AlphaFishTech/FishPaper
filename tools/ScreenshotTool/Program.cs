// 操控 + 截屏 v4：无焦点模式。
//   nav:name     -> UIA Invoke/Selection（不移动鼠标、不抢焦点）
//   shot:name    -> PrintWindow 离屏截图（窗口被遮挡也能截）
//   click:x,y    -> 窗口内坐标鼠标点击（备用，会移动鼠标）
//   tray:left|right -> 投递托盘回调消息并全屏截图
// 用法: dotnet run --project tools/ScreenshotTool -- <outDir> <processName> <actionSeq> [waitMs]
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
Console.WriteLine($"Attached to PID {procs[0].Id} (no-focus mode)");

var screen = Screen.PrimaryScreen!.Bounds;

// --- tray:left|right 模式：向窗口投递托盘回调消息（模拟点击托盘图标），全屏截图验证 ---
if (actions.Length > 0 && actions[0].StartsWith("tray:"))
{
    var button = actions[0][5..];
    var trayHwnd = hwnd; // 主窗口句柄（托盘回调挂在其 WndProc 上）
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

/// <summary>PrintWindow 离屏截取窗口（PW_RENDERFULLCONTENT 支持 DirectX 合成），不抢焦点。</summary>
Image CaptureWindow()
{
    // 最小化的窗口截出来是 160x28 黑图：先无激活恢复
    if (Win32.IsIconic(hwnd))
        Win32.ShowWindow(hwnd, 4); // SW_SHOWNOACTIVATE
    Thread.Sleep(400);
    Win32.GetWindowRect(hwnd, out var rect);
    int w = rect.Right - rect.Left;
    int h = rect.Bottom - rect.Top;
    if (w <= 0) w = 960;
    if (h <= 0) h = 648;
    var bmp = new Bitmap(w, h);
    using (var g = Graphics.FromImage(bmp))
    {
        var hdc = g.GetHdc();
        Win32.PrintWindow(hwnd, hdc, Win32.PW_RENDERFULLCONTENT);
        g.ReleaseHdc(hdc);
    }
    return bmp;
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

/// <summary>UIA 定位元素并点击：优先 Invoke/Selection 模式（无焦点、不移动鼠标），失败回退鼠标。</summary>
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
    try { if (el.Patterns.Invoke.IsSupported) { el.Patterns.Invoke.Pattern.Invoke(); return; } } catch { }
    try { if (el.Patterns.SelectionItem.IsSupported) { el.Patterns.SelectionItem.Pattern.Select(); return; } } catch { }
    // 回退：模拟鼠标点击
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
    else if (action.StartsWith("toggle:"))
    {
        // 在指定名称的容器内找支持 Toggle 模式的后代元素并切换（开关无文本时的可靠切换方式）
        var host = window.FindFirstDescendant(cf => cf.ByText(action[7..]));
        if (host == null) { Console.WriteLine($"  UIA host '{action[7..]}' not found"); continue; }
        var toggleEl = host.FindAllDescendants()
            .FirstOrDefault(e => { try { return e.Patterns.Toggle.IsSupported; } catch { return false; } });
        if (toggleEl == null) { Console.WriteLine("  no toggleable descendant"); continue; }
        try
        {
            toggleEl.Patterns.Toggle.Pattern.Toggle();
            Console.WriteLine($"  toggled '{toggleEl.Name}'");
        }
        catch (Exception ex) { Console.WriteLine($"  toggle failed: {ex.Message}"); }
        Thread.Sleep(waitMs);
    }
    else if (action.StartsWith("press:"))
    {
        // 按名称找真正的 Button 控件并 Invoke（避免命中同名的卡片头）
        var name = action[6..];
        var els = window.FindAllDescendants(cf => cf.ByName(name));
        var btn = els.FirstOrDefault(e => { try { return e.ControlType == ControlType.Button && e.Patterns.Invoke.IsSupported; } catch { return false; } });
        if (btn != null)
        {
            btn.Patterns.Invoke.Pattern.Invoke();
            Console.WriteLine($"  pressed button '{name}'");
        }
        else Console.WriteLine($"  no button named '{name}'");
        Thread.Sleep(waitMs);
    }
    else if (action.StartsWith("crop:"))
    {
        // crop:x,y,w,h:file[:srcfile] —— 裁剪放大（默认源为最新 tray-*.png，可指定任意 PNG）
        var parts = action[5..].Split(new[] { ':' }, 3);
        var c = parts[0].Split(',');
        string src;
        if (parts.Length > 2 && File.Exists(parts[2])) src = parts[2];
        else src = Directory.GetFiles(outDir, "tray-*.png").OrderBy(File.GetLastWriteTime).LastOrDefault();
        if (src == null || !File.Exists(src)) { Console.WriteLine("no source png to crop"); continue; }
        Console.WriteLine($"  crop source: {Path.GetFileName(src)}");
        using var full = new Bitmap(src);
        var r = new Rectangle(int.Parse(c[0]), int.Parse(c[1]), int.Parse(c[2]), int.Parse(c[3]));
        using var cropped = full.Clone(r, full.PixelFormat);
        var zoomed = new Bitmap(cropped, new Size(cropped.Width * 2, cropped.Height * 2));
        zoomed.Save(Path.Combine(outDir, parts[1] + ".png"), ImageFormat.Png);
        zoomed.Dispose();
        Console.WriteLine($"  crop -> {parts[1]}.png");
    }
    else if (action == "center")
    {
        // 最小化所有其他可见顶层窗口 + FishPaper 移到屏幕正中央（无激活）
        Win32.EnumWindows((h, l) =>
        {
            if (h == hwnd || !Win32.IsWindowVisible(h) || Win32.IsIconic(h)) return true;
            var cls = Win32.GetClassName(h);
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return true;
            if (Win32.GetWindowTextLength(h) == 0) return true;
            Win32.ShowWindow(h, 6); // SW_MINIMIZE
            return true;
        }, IntPtr.Zero);
        Win32.GetWindowRect(hwnd, out var rc);
        int w = rc.Right - rc.Left, hh = rc.Bottom - rc.Top;
        int cx = Math.Max(0, (screen.Width - w) / 2);
        int cy = Math.Max(0, (screen.Height - hh) / 2 - 30);
        Win32.SetWindowPos(hwnd, IntPtr.Zero, cx, cy, 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE|NOZORDER|NOACTIVATE
        Thread.Sleep(700);
        Console.WriteLine("  other windows minimized, FishPaper centered");
    }
    else if (action.StartsWith("setvalue:"))
    {
        // setvalue:<AutomationId>:<text> —— UIA 聚焦该输入框并设置文本（用于实测失焦提交逻辑）
        var parts = action[9..].Split(new[] { ':' }, 2);
        try
        {
            var tb = window.FindFirstDescendant(cf => cf.ByAutomationId(parts[0]));
            if (tb == null) { Console.WriteLine($"  setvalue: element '{parts[0]}' not found"); }
            else
            {
                tb.Focus();
                Thread.Sleep(200);
                tb.Patterns.Value.Pattern.SetValue(parts[1]);
                Console.WriteLine($"  setvalue '{parts[0]}' = '{parts[1]}'");
            }
        }
        catch (Exception ex) { Console.WriteLine($"  setvalue skipped: {ex.Message}"); }
        Thread.Sleep(300);
    }
    else if (action.StartsWith("sanitize"))
    {
        // 下载目录输入框统一显示品牌默认路径（不含个人信息，顺带体现开发者与产品名）
        try
        {
            var tb = window.FindFirstDescendant(cf => cf.ByAutomationId("DownloadFolderText"));
            if (tb == null) { Console.WriteLine("  sanitize: element not found"); }
            else
            {
                tb.Patterns.Value.Pattern.SetValue("C:\\WorldNo1Steve\\FishPaper");
                Console.WriteLine("  sanitized via ValuePattern");
            }
        }
        catch (Exception ex) { Console.WriteLine($"  sanitize skipped: {ex.Message}"); }
        Thread.Sleep(400);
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
    public const uint PW_RENDERFULLCONTENT = 0x00000002;

    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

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

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    public static string GetClassName(IntPtr hWnd)
    {
        var sb = new System.Text.StringBuilder(256);
        GetClassName(hWnd, sb, 256);
        return sb.ToString();
    }
}
