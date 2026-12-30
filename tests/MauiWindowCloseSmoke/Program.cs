using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class Program
{
    private const uint WmClose = 0x0010;

    private static void Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Usage: MauiWindowCloseSmoke <Generated.exe>");
        var foreground = GetForegroundWindow();
        _ = GetWindowThreadProcessId(foreground, out var foregroundProcessId);
        if (foregroundProcessId != 0 && Process.GetProcessById(foregroundProcessId).ProcessName is "LockApp" or "LogonUI")
            throw new InvalidOperationException($"Native MAUI window lifecycle smoke requires an unlocked interactive Windows desktop. The lock screen owns the foreground (hwnd=0x{foreground:X}). No fixture was launched.");
        var executable = Path.GetFullPath(args[0]);
        if (!File.Exists(executable)) throw new FileNotFoundException("Generated MAUI fixture executable was not found.", executable);
        using var process = Process.Start(new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = false
        })
            ?? throw new InvalidOperationException("Could not start generated MAUI fixture.");
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        try
        {
            var windows = WaitForWindows(process, ["XPscript", "Modeless child", "Modal child"]);
            var main = windows.Single(window => window.Title == "XPscript");
            if (!PostMessage(main.Handle, WmClose, 0, 0))
                throw new InvalidOperationException($"Could not post WM_CLOSE to the MAUI main window (Win32 {Marshal.GetLastWin32Error()}).");
            if (!process.WaitForExit(15000))
                throw new TimeoutException("MAUI app stayed alive after its main window received WM_CLOSE; child UIForm/modal windows were not shut down.");
            if (!Task.WaitAll([standardOutput, standardError], 5000))
                throw new TimeoutException("MAUI fixture output streams did not close after main-window shutdown.");
            var output = standardOutput.Result + standardError.Result;
            if (!output.Contains("MAUI_CLOSE_PROBE_MODELLESS_OPEN", StringComparison.Ordinal) ||
                !output.Contains("MAUI_CLOSE_PROBE_MODAL_RESULT=Cancel", StringComparison.Ordinal))
                throw new InvalidOperationException("Closing the main window did not resolve the pending modal as Cancel after opening its modeless sibling. Output: " + output);
            var remaining = FindWindows(process.Id);
            if (remaining.Count != 0)
                throw new InvalidOperationException("MAUI child windows remained after main-window close: " + string.Join(", ", remaining.Select(window => window.Title)));
            Console.WriteLine("AST_MAUI_NATIVE_MAIN_CLOSE_SHUTS_CHILD_WINDOWS_OK");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                process.WaitForExit(5000);
            }
        }
    }

    private static IReadOnlyList<NativeWindow> WaitForWindows(Process process, string[] titles)
    {
        var deadline = DateTime.UtcNow.AddSeconds(25);
        IReadOnlyList<NativeWindow> windows = [];
        do
        {
            if (process.HasExited) throw new InvalidOperationException($"MAUI test fixture exited before opening its windows (exit {process.ExitCode}).");
            windows = FindWindows(process.Id);
            if (titles.All(title => windows.Any(window => window.Title.Equals(title, StringComparison.Ordinal)))) return windows;
            Thread.Sleep(100);
        } while (DateTime.UtcNow < deadline);
        throw new TimeoutException("MAUI fixture did not expose all expected native windows. Found: " + string.Join(", ", windows.Select(window => window.Title)));
    }

    private static IReadOnlyList<NativeWindow> FindWindows(int processId)
    {
        var windows = new List<NativeWindow>();
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out var ownerProcessId);
            if (ownerProcessId == processId && IsWindowVisible(handle))
            {
                var title = new StringBuilder(512);
                _ = GetWindowText(handle, title, title.Capacity);
                if (title.Length > 0) windows.Add(new NativeWindow(handle, title.ToString()));
            }
            return true;
        }, 0);
        return windows;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsCallback callback, nint state);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint handle, out int processId);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint handle, StringBuilder text, int maxCount);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(nint handle, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    private sealed record NativeWindow(nint Handle, string Title);
    private delegate bool EnumWindowsCallback(nint handle, nint state);
}
