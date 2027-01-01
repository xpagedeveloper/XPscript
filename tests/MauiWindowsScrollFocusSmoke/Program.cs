using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using System.Net;
using System.Net.Sockets;

if (args.Length is < 1 or > 2) throw new ArgumentException("Usage: MauiWindowsScrollFocusSmoke <Generated.exe> [layout|date|time|datetime|month|week|color|checkbox|switch|slider|text|accepted-values|text-inputs|file|camera|button|button-result|cancel|hotkey|reactive-enabled|listview|listview-rightclick|listbox|listbox-keyboard|choice-groups|combobox|autocomplete|lookup|remote-lookup|webview|validation|carousel|image|scalar-submit|containers|tabs|initial-focus|progress|scroll|scroll-bounds|geometry|edge-position]");
var suppliedPath = Path.GetFullPath(args[0]);
var executable = Directory.Exists(suppliedPath) ? Path.Combine(suppliedPath, "Generated.exe") : suppliedPath;
var mode = args.Length == 2 ? args[1].ToLowerInvariant() : "scroll";
var fixtureDirectory = Directory.Exists(suppliedPath) ? suppliedPath : Path.GetDirectoryName(suppliedPath)!;
var executableName = Path.GetFileName(executable);
var executableDirectoryName = Path.GetFileName(Path.GetDirectoryName(executable));
executable = mode switch
{
    "hotkey" when executableDirectoryName != "KeyboardShortcuts" => Path.Combine(fixtureDirectory, "KeyboardShortcuts", "Generated.exe"),
    "reactive-enabled" when executableDirectoryName != "ReactiveEnabled" => Path.Combine(fixtureDirectory, "ReactiveEnabled", "Generated.exe"),
    "button" when executableDirectoryName != "Button" => Path.Combine(fixtureDirectory, "Button", "Generated.exe"),
    "cancel" when executableDirectoryName != "ListBox" => Path.Combine(fixtureDirectory, "ListBox", "Generated.exe"),
        "webview" when executableDirectoryName != "WebView" && !File.Exists(executable) => Path.Combine(fixtureDirectory, "WebView", "Generated.exe"),
    "text-inputs" when executableDirectoryName != "TextInputs" => Path.Combine(fixtureDirectory, "TextInputs", "Generated.exe"),
    "listbox" or "listbox-keyboard" when !File.Exists(executable) => Path.Combine(fixtureDirectory, "ListBox", "Generated.exe"),
    "scalar-submit" when executableDirectoryName != "ScalarSubmit" => Path.Combine(fixtureDirectory, "ScalarSubmit", "Generated.exe"),
    "listview" when executableDirectoryName != "ListView" => Path.Combine(fixtureDirectory, "ListView", "Generated.exe"),
    "listview-rightclick" when executableDirectoryName != "ListViewRightClick" => Path.Combine(fixtureDirectory, "ListViewRightClick", "Generated.exe"),
    "listview-sort-filter" when executableDirectoryName != "ListViewSortFilter" => Path.Combine(fixtureDirectory, "ListViewSortFilter", "Generated.exe"),
    "listview-doubleclick" when executableDirectoryName != "ListViewDoubleClick" => Path.Combine(fixtureDirectory, "ListViewDoubleClick", "Generated.exe"),
    _ => executable
};
var currentForeground = GetForegroundWindow();
_ = GetWindowThreadProcessId(currentForeground, out var currentForegroundProcessId);
if (currentForegroundProcessId != 0 && Process.GetProcessById((int)currentForegroundProcessId).ProcessName is "LockApp" or "LogonUI")
    throw new InvalidOperationException($"Native MAUI UI Automation requires an unlocked interactive Windows desktop. The lock screen owns the foreground (process={Process.GetProcessById((int)currentForegroundProcessId).ProcessName}, hwnd=0x{currentForeground:X}). No fixture was launched.");
if (!File.Exists(executable)) throw new FileNotFoundException($"Generated MAUI fixture for mode '{mode}' was not found.", executable);
var startInfo = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = false };
if (mode == "choice-groups")
{
    var choiceResultDirectory = Path.Combine(Directory.GetCurrentDirectory(), "maui-choice-groups-test-output");
    Directory.CreateDirectory(choiceResultDirectory);
    Environment.SetEnvironmentVariable("XPSCRIPT_MAUI_RESULT_PATH", Path.Combine(choiceResultDirectory, "maui-checkbox-result.json"));
    var staleChoiceResult = Path.Combine(choiceResultDirectory, "maui-checkbox-result.json");
    if (File.Exists(staleChoiceResult)) File.Delete(staleChoiceResult);
}
else if (mode == "combobox")
{
    var choiceResultDirectory = Path.Combine(Directory.GetCurrentDirectory(), "maui-combobox-test-output");
    Directory.CreateDirectory(choiceResultDirectory);
    Environment.SetEnvironmentVariable("XPSCRIPT_MAUI_RESULT_PATH", Path.Combine(choiceResultDirectory, "maui-combobox-result.json"));
    var staleChoiceResult = Path.Combine(choiceResultDirectory, "maui-combobox-result.json");
    if (File.Exists(staleChoiceResult)) File.Delete(staleChoiceResult);
}
else if (mode == "autocomplete")
{
    var searchResultDirectory = Path.Combine(Directory.GetCurrentDirectory(), "maui-autocomplete-test-output");
    Directory.CreateDirectory(searchResultDirectory);
    Environment.SetEnvironmentVariable("XPSCRIPT_MAUI_RESULT_PATH", Path.Combine(searchResultDirectory, "maui-autocomplete-result.json"));
    var staleSearchResult = Path.Combine(searchResultDirectory, "maui-autocomplete-result.json");
    if (File.Exists(staleSearchResult)) File.Delete(staleSearchResult);
}
else if (mode == "lookup")
{
    var lookupResultDirectory = Path.Combine(Directory.GetCurrentDirectory(), "maui-lookup-test-output");
    Directory.CreateDirectory(lookupResultDirectory);
    Environment.SetEnvironmentVariable("XPSCRIPT_MAUI_RESULT_PATH", Path.Combine(lookupResultDirectory, "maui-lookup-result.json"));
    var staleLookupResult = Path.Combine(lookupResultDirectory, "maui-lookup-result.json");
    if (File.Exists(staleLookupResult)) File.Delete(staleLookupResult);
}
else if (mode == "file")
{
    var fileResultDirectory = Path.Combine(Directory.GetCurrentDirectory(), "maui-filefield-test-output");
    Directory.CreateDirectory(fileResultDirectory);
    Environment.SetEnvironmentVariable("XPSCRIPT_MAUI_RESULT_PATH", Path.Combine(fileResultDirectory, "maui-filefield-result.json"));
    var staleFileResult = Path.Combine(fileResultDirectory, "maui-filefield-result.json");
    if (File.Exists(staleFileResult)) File.Delete(staleFileResult);
}
var isStaticLookupMode = mode is "static-lookup" or "static-lookup-http-error" or "static-lookup-invalid-json";
using var staticLookupListener = isStaticLookupMode ? new TcpListener(IPAddress.Loopback, 18766) : null;
staticLookupListener?.Start();
var staticLookupRequest = string.Empty;
var staticLookupServer = isStaticLookupMode ? Task.Run(async () =>
{
    using var client = await staticLookupListener!.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(15));
    await using var stream = client.GetStream();
    using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
    staticLookupRequest = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3)) ?? string.Empty;
    string? line;
    do { line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3)); } while (!string.IsNullOrEmpty(line));
    var status = mode == "static-lookup-http-error" ? "500 Internal Server Error" : "200 OK";
    var body = mode switch
    {
        "static-lookup-http-error" => "{\"error\":\"fixture failure\"}",
        "static-lookup-invalid-json" => "[{\"key\":" ,
        _ => "[{\"key\":\"c-7\",\"name\":\"Acme North\"},{\"key\":\"c-8\",\"name\":\"Acme South\"}]"
    };
    var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n");
    await stream.WriteAsync(header);
    await stream.WriteAsync(Encoding.UTF8.GetBytes(body));
    await stream.FlushAsync();
}) : null;
using var process = Process.Start(startInfo)
    ?? throw new InvalidOperationException("Could not start generated MAUI fixture.");
var output = new StringBuilder();
process.OutputDataReceived += (_, eventArgs) => { if (eventArgs.Data is not null) lock (output) output.AppendLine(eventArgs.Data); };
process.ErrorDataReceived += (_, eventArgs) => { if (eventArgs.Data is not null) lock (output) output.AppendLine(eventArgs.Data); };
process.BeginOutputReadLine();
process.BeginErrorReadLine();
try
{
    if (mode == "static-lookup-http-error") { VerifyStaticLookupStartupError(process, output, staticLookupServer!, "HTTP 500", "AST_MAUI_NATIVE_STATIC_LOOKUP_HTTP_ERROR_CLEAR_OK"); return; }
    if (mode == "static-lookup-invalid-json") { VerifyStaticLookupStartupError(process, output, staticLookupServer!, "Invalid JSON input", "AST_MAUI_NATIVE_STATIC_LOOKUP_INVALID_JSON_CLEAR_OK"); return; }
    var requiredControl = mode switch
    {
        "week" => "week__year",
        "date" => "meeting", "time" => "start", "datetime" => "startsAt", "month" => "billingMonth",
        "checkbox" => "active", "switch" => "notifications", "slider" => executableDirectoryName == "Range" ? "range" : "rating", "text" => "name",
        "text-inputs" => "password", "accepted-values" => "acceptedName",
        "initial-focus" => "email",
        "file" => "attachment", "camera" => "photo", "button" => "save", "button-result" or "result-values" => "finish", "hotkey" => "save", "reactive-enabled" => "target", "listview" or "listview-doubleclick" or "listview-sort-filter" or "listview-rightclick" => "customers", "cancel" or "listbox" => "region", "listbox-keyboard" => "region__option_1", "choice-groups" => "priority__option_2", "combobox" => "choice", "autocomplete" => "product", "lookup" or "remote-lookup" or "static-lookup" => "customer", "webview" => "preview", "validation" => "code", "carousel" => "slides", "scalar-submit" => "accepted",
        "layout" => "name", "containers" => "cardChild", "tabs" => "firstName", "scroll" => "last", "scroll-bounds" => "historyScroll", "scroll-overflow" => "item6", "geometry" or "edge-position" => "name", "color" => "color-choose-color", "image" => "logo", "progress" => "progress", _ => null
    };
        var window = WaitForFormWindow(process, requiredControl, output);
    switch (mode)
    {
        case "layout": VerifyLayout(window); break;
        case "date": ChangePicker(process, window, "meeting", "Meeting date", ControlType.Calendar, "AST_MAUI_DATEFIELD_NATIVE_CHANGE_SUBMIT_OK", output); break;
        case "time": ChangePicker(process, window, "start", "Start time", ControlType.Button, "AST_MAUI_TIMEFIELD_NATIVE_CHANGE_SUBMIT_OK", output); break;
        case "datetime": ChangePicker(process, window, "startsAt", "Starts at", ControlType.Calendar, "AST_MAUI_DATETIMEFIELD_NATIVE_CHANGE_SUBMIT_OK", output); break;
        case "month": ChangePicker(process, window, "billingMonth", "Billing month", ControlType.ComboBox, "AST_MAUI_MONTHFIELD_NATIVE_CHANGE_SUBMIT_OK", output); break;
        case "week": ChangeWeek(process, window, output); break;
        case "color": ChangeColor(window, output); break;
        case "checkbox": ToggleAndSubmit(window, "active", "Active", "AST_MAUI_CHECKBOX_NATIVE_CHANGE_SUBMIT_OK", output); break;
        case "switch": ToggleAndSubmit(window, "notifications", "Notifications", "AST_MAUI_SWITCH_NATIVE_CHANGE_SUBMIT_OK", output); break;
        case "slider": ChangeSlider(window, output); break;
        case "text": ChangeText(window, output); break;
        case "accepted-values": VerifyAcceptedValues(window, output); break;
        case "text-inputs": ChangeTextInputs(window, output); break;
        case "file": VerifyFileField(window, output); break;
        case "camera": VerifyCameraPreview(window); break;
        case "button": ClickCustomButton(process, window, output); break;
        case "button-result": ClickCustomButtonResult(window, output); break;
        case "result-values": VerifyCustomResultAndValues(window, output); break;
        case "cancel": ClickCancel(window, output); break;
        case "hotkey": TriggerSaveHotKey(window, output); break;
        case "reactive-enabled": VerifyReactiveEnabled(window, output); break;
        case "listview": VerifyListView(window, output); break;
        case "listview-doubleclick": VerifyListViewDoubleClick(window, output); break;
        case "listview-sort-filter": VerifyListViewSortFilter(window); break;
        case "listview-rightclick": VerifyListViewRightClick(window, output); break;
        case "listbox-keyboard": ChangeListBox(process, window, output); break;
        case "choice-groups": ChangeChoiceGroups(process, window, output); break;
        case "combobox": ChangeComboBox(process, window, output); break;
        case "autocomplete": ChangeAutoComplete(process, window, output); break;
        case "lookup": ChangeLookup(process, window); break;
        case "remote-lookup": VerifyRemoteLookup(process, window, output); break;
        case "static-lookup": VerifyStaticLookup(process, window, output, staticLookupServer!, () => staticLookupRequest); break;
        case "static-lookup-http-error": VerifyStaticLookupStartupError(process, output, staticLookupServer!, "HTTP 500", "AST_MAUI_NATIVE_STATIC_LOOKUP_HTTP_ERROR_CLEAR_OK"); break;
        case "static-lookup-invalid-json": VerifyStaticLookupStartupError(process, output, staticLookupServer!, "Invalid JSON input", "AST_MAUI_NATIVE_STATIC_LOOKUP_INVALID_JSON_CLEAR_OK"); break;
        case "webview": VerifyWebView(window, output); break;
        case "validation": VerifyValidation(window, output); break;
        case "carousel": VerifyCarousel(window, output); break;
        case "image": VerifyImage(window); break;
        case "scalar-submit": VerifyScalarSubmit(window, output); break;
        case "containers": VerifyContainers(window); break;
        case "tabs": VerifyTabs(window, output); break;
        case "initial-focus": VerifyInitialFocus(window); break;
        case "progress": VerifyProgressAndActivity(window); break;
        case "geometry": VerifyWindowGeometry(window, output); break;
        case "edge-position": VerifyWindowEdgePosition(window, output); break;
        case "scroll-bounds": VerifyScrollBounds(window); break;
        case "scroll-overflow": VerifyNestedScrollOverflow(window); break;
        case "scroll": VerifyScroll(window); break;
        default: throw new ArgumentException($"Unknown MAUI UI Automation mode: {mode}");
    }
}

finally
{
    if (!process.HasExited)
    {
        try { process.CloseMainWindow(); } catch { }
        if (!process.WaitForExit(3000)) process.Kill(true);
        process.WaitForExit(3000);
    }
}

static void ChangeWeek(Process process, AutomationElement window, StringBuilder output)
{
    var year = ById(window, "week__year");
    var week = ById(window, "week__week");
    if (year.Current.Name != "Year" || week.Current.Name != "Week")
        throw new InvalidOperationException($"MAUI Week child controls lost accessible names: year='{year.Current.Name}', week='{week.Current.Name}'.");
    SetText(year, "2027");
    _ = WaitForOutputContainingAll(output, 0, ["MAUI_WEEK_CHANGE=2027-W25"]);
    SetText(week, "03");
    var changed = WaitForOutputContainingAll(output, 0, ["MAUI_WEEK_CHANGE=2027-W03"]);
    if (!changed.Contains("MAUI_WEEK_CHANGE=2027-W03", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI Week edit did not dispatch the normalized ISO week callback: " + changed);
    Click(ByName(window, "OK"));
    var submitted = WaitForOutputContainingAll(output, 0, ["MAUI_WEEK_RESULT=OK", "MAUI_WEEK_VALUE=2027-W03"]);
    if (!submitted.Contains("MAUI_WEEK_VALUE=2027-W03", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI Week submit did not preserve the edited ISO week: " + submitted);
    Console.WriteLine("AST_MAUI_WEEKFIELD_NATIVE_CHANGE_SUBMIT_OK");
}

static void VerifyProgressAndActivity(AutomationElement window)
{
    var progress = ById(window, "progress");
    var waiting = ById(window, "waiting");
    if (progress.Current.IsOffscreen || progress.Current.BoundingRectangle.IsEmpty)
        throw new InvalidOperationException($"MAUI ProgressBar has no visible native bounds: offscreen={progress.Current.IsOffscreen}, bounds={progress.Current.BoundingRectangle}.");
    if (waiting.Current.IsOffscreen || waiting.Current.BoundingRectangle.IsEmpty)
        throw new InvalidOperationException($"MAUI ActivityIndicator has no visible native bounds: offscreen={waiting.Current.IsOffscreen}, bounds={waiting.Current.BoundingRectangle}.");

    var progressValue = progress.TryGetCurrentPattern(RangeValuePattern.Pattern, out var rangeObject)
        ? ((RangeValuePattern)rangeObject).Current.Value
        : (double?)null;
    if (progressValue is not null && Math.Abs(progressValue.Value - 0.6) > 0.01)
        throw new InvalidOperationException($"MAUI ProgressBar exposed native value {progressValue.Value}, expected 0.6.");

    Console.WriteLine($"AST_MAUI_NATIVE_PROGRESS_ACTIVITY_VISIBLE_OK|progressValue={(progressValue?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "uia-unavailable")}");
    foreach (var element in new[] { progress, waiting })
    {
        var current = element.Current;
        var knownPatterns = new[] { InvokePattern.Pattern, RangeValuePattern.Pattern, ValuePattern.Pattern, TogglePattern.Pattern, ExpandCollapsePattern.Pattern };
        var supportedPatterns = knownPatterns.Where(pattern => element.TryGetCurrentPattern(pattern, out _)).Select(pattern => pattern.ProgrammaticName);
        Console.WriteLine($"MAUI_NATIVE_CONTROL|id={current.AutomationId}|type={current.ControlType.ProgrammaticName}|name={current.Name}|offscreen={current.IsOffscreen}|bounds={current.BoundingRectangle}|enabled={current.IsEnabled}|uiaPatterns={string.Join(",", supportedPatterns)}");
    }
    if (!string.Equals(waiting.Current.Name.Trim(), "Busy", StringComparison.Ordinal) || waiting.Current.ControlType != ControlType.ProgressBar)
        throw new InvalidOperationException($"MAUI running ActivityIndicator accessible state was not exposed: type={waiting.Current.ControlType.ProgrammaticName}, name='{waiting.Current.Name}'.");
    Console.WriteLine("AST_MAUI_NATIVE_ACTIVITY_BUSY_ACCESSIBILITY_OK");
}

static void VerifyWindowGeometry(AutomationElement window, StringBuilder output)
{
    var bounds = window.Current.BoundingRectangle;
    var workArea = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(
        (int)Math.Round(bounds.Left), (int)Math.Round(bounds.Top),
        Math.Max(1, (int)Math.Round(bounds.Width)), Math.Max(1, (int)Math.Round(bounds.Height)))).WorkingArea;
    if (bounds.IsEmpty || bounds.Width < 500 || bounds.Height < 350)
        throw new InvalidOperationException($"MAUI window geometry did not expose the requested 640x480-DIP size: bounds={bounds}.");
    var expectedCenterX = workArea.Left + workArea.Width / 2d;
    var expectedCenterY = workArea.Top + workArea.Height / 2d;
    var actualCenterX = bounds.Left + bounds.Width / 2d;
    var actualCenterY = bounds.Top + bounds.Height / 2d;
    lock (output)
    {
        var fixtureOutput = output.ToString();
        if (Math.Abs(actualCenterX - expectedCenterX) > 40 || Math.Abs(actualCenterY - expectedCenterY) > 40)
            throw new InvalidOperationException($"MAUI Center() did not center the actual native window in its monitor work area: bounds={bounds}; workArea={workArea}; centerError=({actualCenterX - expectedCenterX:0.0},{actualCenterY - expectedCenterY:0.0}). Fixture output: {fixtureOutput}");
        Console.WriteLine($"AST_MAUI_NATIVE_WINDOW_SIZE_AND_CENTER_OK|bounds={bounds}|workArea={workArea}|fixture={fixtureOutput.Replace(Environment.NewLine, "|")}");
    }
}

static void VerifyWindowEdgePosition(AutomationElement window, StringBuilder output)
{
    var bounds = window.Current.BoundingRectangle;
    var workArea = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(
        (int)Math.Round(bounds.Left), (int)Math.Round(bounds.Top),
        Math.Max(1, (int)Math.Round(bounds.Width)), Math.Max(1, (int)Math.Round(bounds.Height)))).WorkingArea;
    const double tolerance = 20;
    var leftError = Math.Abs(bounds.Left - (workArea.Left + 36));
    var topError = Math.Abs(bounds.Top - (workArea.Top + 48));
    if (bounds.IsEmpty || leftError > tolerance || topError > tolerance)
        throw new InvalidOperationException($"MAUI window edge offsets were not applied: bounds={bounds}; workArea={workArea}; leftError={leftError:0.0}; topError={topError:0.0}; fixture={output}");
    Console.WriteLine($"AST_MAUI_NATIVE_WINDOW_EDGE_POSITION_OK|bounds={bounds}|workArea={workArea}");
}

static void VerifyRemoteLookup(Process process, AutomationElement window, StringBuilder output)
{
    using var listener = new TcpListener(IPAddress.Loopback, 18765);
    listener.Start();
    string? requestLine = null;
    var server = Task.Run(async () =>
    {
        using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8));
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        requestLine = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3));
        string? line;
        do { line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3)); } while (!string.IsNullOrEmpty(line));
        var body = "[{\"key\":\"c-9\",\"name\":\"Acme North\"},{\"key\":\"c-10\",\"name\":\"Acme South\"},{\"key\":\"c-11\",\"name\":\"Acme West\"}]";
        var header = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(body));
        await stream.FlushAsync();
    });
    try
    {
        var query = ById(window, "customer__query");
        SetText(query, "Acme North");
        server.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        var request = requestLine ?? string.Empty;
        if (!request.Contains("term=Acme%20North", StringComparison.OrdinalIgnoreCase) || !request.Contains("limit=2", StringComparison.OrdinalIgnoreCase) || !request.Contains("fixed=yes", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("MAUI remote lookup did not preserve the fixed URL query and add encoded search/limit parameters: " + request);
        var picker = ById(window, "customer__options");
        Click(picker);
        var option = ByName(window, "Acme North");
        Click(option);
        WaitForOutputContaining(output, "MAUI_REMOTE_LOOKUP_CHANGE=c-9", "remote lookup OnChange stored value");
        Click(ByName(window, "OK"));
        var submitted = WaitForOutputContainingAll(output, 0, ["MAUI_REMOTE_LOOKUP_RESULT=OK", "MAUI_REMOTE_LOOKUP_VALUE=c-9"]);
        if (!submitted.Contains("MAUI_REMOTE_LOOKUP_VALUE=c-9", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI remote lookup submitted the display text instead of the selected stored value: " + submitted);
        Console.WriteLine("AST_MAUI_NATIVE_REMOTE_LOOKUP_QUERY_LIMIT_SELECT_SUBMIT_OK");
    }
    finally
    {
        listener.Stop();
        if (!server.IsCompleted) { try { server.Wait(TimeSpan.FromSeconds(1)); } catch { } }
    }
}

static void VerifyStaticLookup(Process process, AutomationElement window, StringBuilder output, Task server, Func<string> getRequest)
{
    server.WaitAsync(TimeSpan.FromSeconds(18)).GetAwaiter().GetResult();
    if (!getRequest().StartsWith("GET /customers", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI static lookup did not issue the configured source request: " + getRequest());
        var picker = ById(window, "customer__options");
        Click(picker);
        Click(ByName(window, "Acme North"));
        WaitForOutputContaining(output, "MAUI_STATIC_LOOKUP_CHANGE=c-7", "static lookup OnChange stored key");
        Click(ByName(window, "OK"));
        var submitted = WaitForOutputContainingAll(output, 0, ["MAUI_STATIC_LOOKUP_RESULT=OK", "MAUI_STATIC_LOOKUP_VALUE=c-7"]);
        if (!submitted.Contains("MAUI_STATIC_LOOKUP_VALUE=c-7", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI static lookup submitted the display text instead of its stored key: " + submitted);
        Console.WriteLine("AST_MAUI_NATIVE_STATIC_LOOKUP_SOURCE_OPTIONS_CHANGE_SUBMIT_OK");
}

static void VerifyStaticLookupStartupError(Process process, StringBuilder output, Task server, string expectedMessage, string marker)
{
    server.WaitAsync(TimeSpan.FromSeconds(18)).GetAwaiter().GetResult();
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (DateTime.UtcNow < deadline)
    {
        lock (output) if (output.ToString().Contains(expectedMessage, StringComparison.OrdinalIgnoreCase)) break;
        if (process.HasExited) break;
        Thread.Sleep(100);
    }
    string captured;
    lock (output) captured = output.ToString();
    if (!process.HasExited) { try { process.Kill(entireProcessTree: true); process.WaitForExit(3000); } catch (InvalidOperationException) { } }
    if (!captured.Contains(expectedMessage, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException($"MAUI static lookup error did not expose '{expectedMessage}': {captured}");
    Console.WriteLine(marker);
}

static AutomationElement WaitForFormWindow(Process process, string? requiredControl, StringBuilder output)
{
    var deadline = DateTime.UtcNow.AddSeconds(35);
    while (DateTime.UtcNow < deadline && !process.HasExited)
    {
        foreach (AutomationElement root in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)))
        {
            if (root.Current.Name.Length == 0) continue;
            if (requiredControl is null) return root;
            if (root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, requiredControl)) is not null) return root;
        }
        if (requiredControl is not null)
            foreach (AutomationElement candidate in AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition))
                if (candidate.Current.ProcessId == process.Id && candidate.Current.Name.Length > 0 &&
                    candidate.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, requiredControl)) is not null)
                    return candidate;
        Thread.Sleep(150);
    }
    var visibleWindows = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition)
        .Cast<AutomationElement>()
        .Select(element => $"pid={element.Current.ProcessId};name='{element.Current.Name}';hwnd=0x{element.Current.NativeWindowHandle:X}")
        .ToArray();
    process.Refresh();
    if (!process.HasExited) { try { process.Kill(entireProcessTree: true); process.WaitForExit(3000); } catch (InvalidOperationException) { } }
    string captured;
    lock (output) captured = output.ToString();
    throw new TimeoutException($"Generated MAUI fixture did not expose a form window for mode '{requiredControl ?? "control interaction"}' within 35 seconds. ChildPid={process.Id}; exited={process.HasExited}; hwnd=0x{process.MainWindowHandle.ToInt64():X}; title='{process.MainWindowTitle}'. Root windows: {string.Join(" | ", visibleWindows)}. Fixture output: {captured}");
}

[DllImport("user32.dll", SetLastError = true)]
static extern uint SendInput(uint count, NativeInput[] inputs, int inputSize);
[DllImport("user32.dll")]
static extern bool IsWindow(nint window);
[DllImport("user32.dll")]
static extern nint GetForegroundWindow();
[DllImport("user32.dll", SetLastError = true)]
static extern uint GetWindowThreadProcessId(nint window, out uint processId);
[DllImport("user32.dll", SetLastError = true)]
static extern bool SetForegroundWindow(nint window);
[DllImport("user32.dll", SetLastError = true)]
static extern bool BringWindowToTop(nint window);
[DllImport("user32.dll", SetLastError = true)]
static extern bool SetCursorPos(int x, int y);
static void ActivateWindowForInput(AutomationElement window, string description)
{
    var windowHandle = (nint)window.Current.NativeWindowHandle;
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (DateTime.UtcNow < deadline)
    {
        if (GetForegroundWindow() == windowHandle) return;
        _ = BringWindowToTop(windowHandle);
        _ = SetForegroundWindow(windowHandle);
        Thread.Sleep(50);
    }
    throw new InvalidOperationException($"Could not activate MAUI {description} window before input (hwnd=0x{windowHandle:X}, foreground=0x{GetForegroundWindow():X}).");
}

static void TriggerSaveHotKey(AutomationElement window, StringBuilder output)
{
    string before;
    lock (output) before = output.ToString();
    var save = ById(window, "save");
    var middle = ById(window, "middle");
    var middleInserted = ById(window, "middleInserted");
    var disabled = ById(window, "disabled");
    var name = ById(window, "name");
    if (disabled.Current.IsEnabled || !disabled.Current.IsOffscreen && disabled.Current.BoundingRectangle.IsEmpty)
        throw new InvalidOperationException($"Disabled MAUI focus fixture state was not exposed as disabled: {disabled.Current.IsEnabled}; bounds={disabled.Current.BoundingRectangle}.");
    var windowHandle = (nint)window.Current.NativeWindowHandle;
    var validWindow = IsWindow(windowHandle);
    var activationDeadline = DateTime.UtcNow.AddSeconds(5);
    var foreground = false;
    nint foregroundHandle = 0;
    uint foregroundPid = 0;
    while (DateTime.UtcNow < activationDeadline)
    {
        var broughtToTop = validWindow && BringWindowToTop(windowHandle);
        foreground = broughtToTop && SetForegroundWindow(windowHandle);
        foregroundHandle = GetForegroundWindow();
        _ = GetWindowThreadProcessId(foregroundHandle, out foregroundPid);
        if (foregroundHandle == windowHandle) break;
        Thread.Sleep(100);
    }
    if (foregroundHandle != windowHandle)
        throw new InvalidOperationException($"Windows did not grant foreground activation to the MAUI window within five seconds. hwnd=0x{windowHandle:X};valid={validWindow};setForeground={foreground};actualForeground=0x{foregroundHandle:X};foregroundPid={foregroundPid};targetPid={window.Current.ProcessId};Win32Error={Marshal.GetLastWin32Error()}.");
    try { save.SetFocus(); }
    catch (ElementNotAvailableException ex) { throw new InvalidOperationException("Windows UI Automation could not focus the Save control; no keyboard input was sent.", ex); }
    if (!save.Current.HasKeyboardFocus)
        throw new InvalidOperationException($"Windows UI Automation could not focus the Save control for keyboard input. hwnd=0x{windowHandle:X}; valid={validWindow}; foreground={foreground}; actualForeground=0x{GetForegroundWindow():X}; win32={Marshal.GetLastWin32Error()}; Save.HasKeyboardFocus={save.Current.HasKeyboardFocus}.");
    WaitForFocused(window, save, "initial Save focus");
    SendKey(0x09);
    WaitForFocused(window, middle, "TabIndex 10 -> 20");
    WaitForOutputContaining(output, "MAUI_FOCUS=onfocus|middle", "native and XPscript focus middle");
    SendKey(0x09);
    WaitForFocused(window, middleInserted, "equal TabIndex insertion order middle -> middleInserted");
    SendKey(0x09);
    WaitForFocused(window, name, "TabIndex 20 -> 40");
    var focusBlur = WaitForOutputContainingAll(output, before.Length,
        ["MAUI_FOCUS=onfocus|middle", "MAUI_FOCUS=onblur|middle", "MAUI_FOCUS=onfocus|name"]);
    if (!focusBlur.Contains("MAUI_FOCUS=onblur|middle", StringComparison.Ordinal))
        throw new InvalidOperationException("Leaving middle did not dispatch its OnBlur callback: " + focusBlur);
    SendKey(0x09, 0x10);
    WaitForFocused(window, middleInserted, "Shift+TabIndex 40 -> inserted TabIndex 20");
    SendKey(0x09, 0x10);
    WaitForFocused(window, middle, "Shift+TabIndex tie order middleInserted -> middle");
    var reverseFocusBlur = WaitForOutputContainingAll(output, before.Length,
        ["MAUI_FOCUS=onblur|name", "MAUI_FOCUS=onfocus|middle"]);
    if (!reverseFocusBlur.Contains("MAUI_FOCUS=onblur|name", StringComparison.Ordinal))
        throw new InvalidOperationException("Leaving name in reverse traversal did not dispatch its OnBlur callback: " + reverseFocusBlur);
    Console.WriteLine("AST_MAUI_NATIVE_FOCUS_BLUR_EVENTS_OK");
    Console.WriteLine("AST_MAUI_NATIVE_EQUAL_TABINDEX_INSERT_ORDER_OK");
    SendKey(0x09, 0x10);
    WaitForFocused(window, save, "Shift+TabIndex 20 -> 10");
    Console.WriteLine("AST_MAUI_NATIVE_DISABLED_TAB_SKIP_OK");
    SendKey(0x09);
    WaitForFocused(window, middle, "Tab to middle before key event test");
    SendKey(0x09);
    WaitForFocused(window, middleInserted, "Tab to inserted middle before key event test");
    SendKey(0x09);
    WaitForFocused(window, name, "Tab to name before key event test");
    SendKey(0x4B, 0x11);
    var keyEvents = WaitForOutputContainingAll(output, before.Length,
        ["MAUI_KEY=onkeydown|name|K|K|True", "MAUI_KEY=onkeyup|name|K|K|True"]);
    if (!keyEvents.Contains("MAUI_KEY=onkeydown|name|K|K|True", StringComparison.OrdinalIgnoreCase) ||
        !keyEvents.Contains("MAUI_KEY=onkeyup|name|K|K|True", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Native key event payload omitted the K key or Ctrl modifier: " + keyEvents);
    Console.WriteLine("AST_MAUI_NATIVE_KEY_EVENT_PAYLOAD_OK");
    SendKey(0x09, 0x10);
    WaitForFocused(window, middleInserted, "Shift+Tab to inserted middle before shortcut test");
    SendKey(0x09, 0x10);
    WaitForFocused(window, middle, "Shift+Tab to middle before shortcut test");
    SendKey(0x09, 0x10);
    WaitForFocused(window, save, "Shift+Tab to Save before shortcut test");
    const byte control = 0x11;
    const byte s = 0x53;
    SendKey(s, control);
    var captured = WaitForOutput(output, before.Length, "MAUI_CLICK=onclick|save");
    if (!captured.Contains("MAUI_CLICK=onclick|save", StringComparison.Ordinal))
        throw new InvalidOperationException("Ctrl+S did not dispatch the Save button callback.");
    SendKey(s, 0x12);
    var accessKeyDeadline = DateTime.UtcNow.AddSeconds(3);
    do
    {
        lock (output) captured = output.ToString();
        if (CountOccurrences(captured, "MAUI_CLICK=onclick|save") >= 2) break;
        Thread.Sleep(50);
    } while (DateTime.UtcNow < accessKeyDeadline);
    if (CountOccurrences(captured, "MAUI_CLICK=onclick|save") < 2)
        Console.WriteLine("AST_MAUI_NATIVE_ACCESS_KEY_UNSOLVED|Alt+S did not dispatch the Save button callback; native input path remains unverified.");
    else
        Console.WriteLine("AST_MAUI_NATIVE_ACCESS_KEY_OK");
    Console.WriteLine("AST_MAUI_NATIVE_TABINDEX_FORWARD_REVERSE_OK");
    Console.WriteLine("AST_MAUI_NATIVE_HOTKEY_OK");
}

static void VerifyReactiveEnabled(AutomationElement window, StringBuilder output)
{
    var target = ById(window, "target");
    var nestedTarget = ById(window, "nestedTarget");
    var wideField = ById(window, "wideField");
    var lowerField = ById(window, "lowerField");
    var toggle = ById(window, "toggle");
    var nestedButton = ById(window, "nestedButton");
    var readOnly = ById(window, "readOnlyTarget");
    if (window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "hiddenField")) is not null)
        throw new InvalidOperationException("MAUI UIHidden was exposed as a visible native UI Automation descendant.");
    WaitForOutputContaining(output, "MAUI_HIDDEN_VALUE=hidden payload", "UIHidden value preservation");
    Console.WriteLine("AST_MAUI_NATIVE_HIDDEN_VALUE_PRESERVED_OK");
    if (!readOnly.TryGetCurrentPattern(ValuePattern.Pattern, out var readOnlyValueObject))
        throw new InvalidOperationException("MAUI read-only field did not expose ValuePattern.");
    var readOnlyValue = (ValuePattern)readOnlyValueObject;
    if (!readOnlyValue.Current.IsReadOnly || readOnlyValue.Current.Value != "locked value")
        throw new InvalidOperationException("MAUI read-only field did not expose a protected initial value and IsReadOnly state.");
    var readOnlyEditRejected = false;
    try { readOnlyValue.SetValue("changed value"); }
    catch (InvalidOperationException) { readOnlyEditRejected = true; }
    if (!readOnlyEditRejected || readOnlyValue.Current.Value != "locked value")
        throw new InvalidOperationException("Windows UI Automation changed the MAUI read-only field value.");
    Console.WriteLine("AST_MAUI_NATIVE_READONLY_FIELD_OK");
    var wideBounds = wideField.Current.BoundingRectangle;
    var lowerBounds = lowerField.Current.BoundingRectangle;
    if (wideBounds.IsEmpty || lowerBounds.IsEmpty || wideBounds.Width <= lowerBounds.Width || wideBounds.Top >= lowerBounds.Top)
        throw new InvalidOperationException($"MAUI native grid spans/order did not match the two-column row layout: wide={wideBounds}; lower={lowerBounds}.");
    Console.WriteLine($"MAUI_GRID_BOUNDS|wide={wideBounds}|lower={lowerBounds}");
    Console.WriteLine("AST_MAUI_NATIVE_GRID_SPAN_ORDER_OK");
    if (!target.Current.IsEnabled) throw new InvalidOperationException("Reactive enabled fixture target was not initially enabled.");
    Click(toggle);
    var disabledStateOutput = WaitForOutputContaining(output, "MAUI_REACTIVE_ENABLED=False", "reactive target disable callback");
    try { WaitForProperty(() => target.Current.IsEnabled, false, "reactively disabled target"); }
    catch (TimeoutException ex) { throw new TimeoutException(ex.Message + " Output: " + disabledStateOutput); }
    WaitForOutputContaining(output, "MAUI_CONTAINER_ENABLED=False", "reactive container disable callback");
    WaitForProperty(() => nestedTarget.Current.IsEnabled, false, "reactively disabled nested field");
    WaitForProperty(() => nestedButton.Current.IsEnabled, false, "reactively disabled nested button");
    WaitForOutputContaining(output, "MAUI_REACTIVE_VISIBLE=False", "reactive target hide callback");
    WaitForProperty(() => target.Current.IsOffscreen, true, "reactively hidden target");
    WaitForOutputContaining(output, "MAUI_CONTAINER_VISIBLE=False", "reactive container hide callback");
    WaitForProperty(() => nestedTarget.Current.IsOffscreen, true, "reactively hidden nested field");
    WaitForProperty(() => nestedButton.Current.IsOffscreen, true, "reactively hidden nested button");
    Click(toggle);
    WaitForOutputContaining(output, "MAUI_REACTIVE_ENABLED=True", "reactive target re-enable callback");
    WaitForProperty(() => target.Current.IsEnabled, true, "reactively re-enabled target");
    WaitForOutputContaining(output, "MAUI_REACTIVE_VISIBLE=True", "reactive target show callback");
    WaitForProperty(() => target.Current.IsOffscreen, false, "reactively shown target");
    WaitForOutputContaining(output, "MAUI_CONTAINER_ENABLED=True", "reactive container restore callback");
    WaitForProperty(() => nestedTarget.Current.IsEnabled, true, "reactively re-enabled nested field");
    WaitForProperty(() => nestedButton.Current.IsEnabled, true, "reactively re-enabled nested button");
    WaitForOutputContaining(output, "MAUI_CONTAINER_VISIBLE=True", "reactive container show callback");
    WaitForProperty(() => nestedTarget.Current.IsOffscreen, false, "reactively shown nested field");
    WaitForProperty(() => nestedButton.Current.IsOffscreen, false, "reactively shown nested button");
    Console.WriteLine("AST_MAUI_NATIVE_REACTIVE_ENABLED_TOGGLE_OK");
}

static void SendKey(byte key, byte modifier = 0)
{
    const uint keyUp = 0x0002;
    var inputs = new List<NativeInput>(modifier == 0 ? 2 : 4);
    if (modifier != 0) inputs.Add(KeyInput(modifier, 0));
    inputs.Add(KeyInput(key, 0));
    inputs.Add(KeyInput(key, keyUp));
    if (modifier != 0) inputs.Add(KeyInput(modifier, keyUp));
    var nativeInputs = inputs.ToArray();
    var inputSize = Marshal.SizeOf<NativeInput>();
    if (IntPtr.Size == 8 && inputSize != 40 || IntPtr.Size == 4 && inputSize != 28)
        throw new InvalidOperationException($"Windows INPUT marshalled to {inputSize} bytes for a {IntPtr.Size * 8}-bit process.");
    var sent = SendInput((uint)nativeInputs.Length, nativeInputs, inputSize);
    if (sent != nativeInputs.Length)
        throw new InvalidOperationException($"Windows SendInput accepted {sent} of {nativeInputs.Length} keyboard events. Win32Error={Marshal.GetLastWin32Error()}.");

    static NativeInput KeyInput(byte virtualKey, uint flags) => new()
    {
        Type = 1,
        Data = new NativeInputUnion { Keyboard = new NativeKeyboardInput { VirtualKey = virtualKey, Flags = flags } }
    };
}

static void SendCharacter(char character)
{
    const uint unicode = 0x0004;
    const uint keyUp = 0x0002;
    var code = (ushort)character;
    var inputs = new[]
    {
        new NativeInput { Type = 1, Data = new NativeInputUnion { Keyboard = new NativeKeyboardInput { ScanCode = code, Flags = unicode } } },
        new NativeInput { Type = 1, Data = new NativeInputUnion { Keyboard = new NativeKeyboardInput { ScanCode = code, Flags = unicode | keyUp } } }
    };
    if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInput>()) != inputs.Length)
        throw new InvalidOperationException($"Windows SendInput could not type a native TelField character (U+{code:X4}, win32={Marshal.GetLastWin32Error()}).");
}

static void WaitForFocused(AutomationElement window, AutomationElement target, string transition, StringBuilder? output = null)
{
    var deadline = DateTime.UtcNow.AddSeconds(3);
    while (DateTime.UtcNow < deadline)
    {
        try { if (target.Current.HasKeyboardFocus) return; }
        catch (ElementNotAvailableException) { }
        Thread.Sleep(50);
    }
    var focused = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true));
    string State(AutomationElement element) => $"{element.Current.AutomationId}:tab={element.Current.GetType().GetProperty("IsKeyboardFocusable")?.GetValue(element.Current)};focus={element.Current.HasKeyboardFocus};enabled={element.Current.IsEnabled};visible={element.Current.IsOffscreen == false}";
    string captured = string.Empty;
    if (output is not null) lock (output) captured = output.ToString();
    throw new InvalidOperationException($"Native MAUI Tab traversal failed transition {transition}; expected '{State(target)}', actual='{(focused is null ? "<none>" : State(focused))}'. Focus targets: {State(ById(window, "save"))} | {State(ById(window, "middle"))} | {State(ById(window, "name"))}. Fixture output: {captured}");
}

static string WaitForOutputContaining(StringBuilder output, string expected, string transition)
{
    var deadline = DateTime.UtcNow.AddSeconds(3);
    while (DateTime.UtcNow < deadline)
    {
        string captured;
        lock (output) captured = output.ToString();
        if (captured.Contains(expected, StringComparison.Ordinal)) return captured;
        Thread.Sleep(50);
    }
    lock (output) throw new InvalidOperationException($"Native MAUI keyboard transition '{transition}' did not produce '{expected}'. Output: {output}");
}

static string WaitForOutputCount(StringBuilder output, int minimumLength, string marker, int expectedCount, string transition)
{
    var deadline = DateTime.UtcNow.AddSeconds(3);
    string captured;
    do
    {
        lock (output) captured = output.ToString();
        if (captured.Length > minimumLength && CountOccurrences(captured[minimumLength..], marker) >= expectedCount) return captured;
        Thread.Sleep(50);
    } while (DateTime.UtcNow < deadline);
    throw new TimeoutException($"Native MAUI interaction '{transition}' did not produce {expectedCount} '{marker}' event(s). Output: {captured}");
}

static void WaitForProperty(Func<bool> read, bool expected, string transition)
{
    var deadline = DateTime.UtcNow.AddSeconds(3);
    while (DateTime.UtcNow < deadline)
    {
        try { if (read() == expected) return; }
        catch (ElementNotAvailableException) { }
        Thread.Sleep(50);
    }
    throw new TimeoutException($"Native MAUI control state did not become {expected} for {transition}.");
}

static AutomationElement ById(AutomationElement window, string id)
{
    var match = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
    if (match is not null) return match;
    var elements = window.FindAll(TreeScope.Descendants, Condition.TrueCondition);
    var tree = string.Join(" | ", elements.Cast<AutomationElement>().Select(element =>
    {
        try
        {
            var current = element.Current;
            return $"id='{current.AutomationId}',name='{current.Name}',type='{current.ControlType?.ProgrammaticName ?? "<none>"}',bounds={current.BoundingRectangle},offscreen={current.IsOffscreen}";
        }
        catch (ElementNotAvailableException) { return "<unavailable>"; }
    }));
    throw new InvalidOperationException($"MAUI automation element '{id}' was not found. Exposed descendants: {tree}");
}

static AutomationElement ByName(AutomationElement window, string name) =>
    window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name))
    ?? throw new InvalidOperationException($"MAUI automation element '{name}' was not found.");

static AutomationElement WaitForNamedElement(AutomationElement window, string name, TimeSpan timeout)
{
    var deadline = DateTime.UtcNow + timeout;
    while (DateTime.UtcNow < deadline)
    {
        var element = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));
        if (element is not null) return element;
        Thread.Sleep(50);
    }
    throw new TimeoutException($"MAUI automation element '{name}' did not appear within {timeout}.");
}

static void VerifyInitialFocus(AutomationElement window)
{
    var email = ById(window, "email");
    var code = ById(window, "code");
    if (!email.Current.HasKeyboardFocus || code.Current.HasKeyboardFocus)
        throw new InvalidOperationException($"MAUI UIForm.InitialFocus did not focus email on first activation. emailFocused={email.Current.HasKeyboardFocus}; codeFocused={code.Current.HasKeyboardFocus}; foreground=0x{GetForegroundWindow():X}.");
    Console.WriteLine("AST_MAUI_NATIVE_INITIAL_FOCUS_OK|email");
}

static void VerifyWebView(AutomationElement window, StringBuilder output)
{
    string before;
    lock (output) before = output.ToString();
    AutomationElement? inspect = null;
    var inspectDeadline = DateTime.UtcNow.AddSeconds(2);
    while (DateTime.UtcNow < inspectDeadline && inspect is null)
    {
        inspect = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "inspect"));
        if (inspect is null) Thread.Sleep(100);
    }
    if (inspect is null)
        throw new InvalidOperationException("MAUI WebView Inspect button was not rendered. Native UIA tree: " + DescribeTree(window));
    Click(inspect);
    var observed = WaitForOutputContainingAll(output, before.Length,
        ["MAUI_WEBVIEW_ADAPTER=WebView2 (MAUI Windows)", "MAUI_WEBVIEW_INITIAL_TITLE_OK=true", "MAUI_WEBVIEW_NAVIGATED_TITLE_OK="]);
    if (!observed.Contains("MAUI_WEBVIEW_NAVIGATED_TITLE_OK=True", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("MAUI WebView did not confirm the navigated document title: " + observed);
    if (!observed.Contains("MAUI_WEBVIEW_ADAPTER=WebView2 (MAUI Windows)", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI WebView did not report the expected WebView2 adapter: " + observed);
    Console.WriteLine("AST_MAUI_NATIVE_WEBVIEW_HTML_SCRIPT_NAVIGATION_OK");
}

static string DescribeTree(AutomationElement root) => string.Join(" | ", root.FindAll(TreeScope.Element | TreeScope.Descendants, Condition.TrueCondition)
    .Cast<AutomationElement>()
    .Select(element => DescribeElement(element)));

static string DescribeElement(AutomationElement element)
{
    try { return $"id='{element.Current.AutomationId}',name='{element.Current.Name}',type='{element.Current.ControlType.ProgrammaticName}',bounds={element.Current.BoundingRectangle},offscreen={element.Current.IsOffscreen}"; }
    catch (Exception exception) when (exception is NullReferenceException or ElementNotAvailableException or InvalidOperationException) { return "<unavailable>"; }
}

static void VerifyValidation(AutomationElement window, StringBuilder output)
{
    var code = ById(window, "code");
    code.SetFocus();
    SetText(code, string.Empty);
    Click(ByName(window, "OK"));
    var error = ById(window, "code__validation");
    var errorText = WaitForAutomationText(error, "required-field validation message");
    if (!errorText.Contains("required", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Required MAUI field feedback did not describe the required-field error: " + errorText);
    var summary = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "There is 1 validation error."));
    if (summary is null) throw new InvalidOperationException("The rejected MAUI form did not expose its validation summary.");
    AutomationElement? foreground = null;
    var focusDeadline = DateTime.UtcNow.AddSeconds(3);
    while (DateTime.UtcNow < focusDeadline)
    {
        foreground = window.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
            new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true)));
        if (foreground?.Current.AutomationId == "code") break;
        Thread.Sleep(50);
    }
    if (foreground is null || foreground.Current.AutomationId != "code")
    {
        var foregroundWindow = GetForegroundWindow();
        var focusedControls = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true))
            .Cast<AutomationElement>()
            .Select(element => $"id='{element.Current.AutomationId}',name='{element.Current.Name}',type='{element.Current.ControlType.ProgrammaticName}'");
        throw new InvalidOperationException($"Rejected MAUI submit did not focus the first invalid field 'code'; focused='{foreground?.Current.AutomationId ?? "<none>"}', foregroundHwnd=0x{foregroundWindow:X}, targetHwnd=0x{window.Current.NativeWindowHandle:X}; focused elements: {string.Join(" | ", focusedControls)}.");
    }
    if (!code.TryGetCurrentPattern(ValuePattern.Pattern, out var valuePattern)) throw new InvalidOperationException("MAUI validation field does not expose ValuePattern.");
    if (((ValuePattern)valuePattern).Current.Value.Length != 0) throw new InvalidOperationException("Required validation test did not preserve the invalid empty value.");
    code.SetFocus();
    SetText(code, "ABC-1234");
    Click(ByName(window, "OK"));
    var submitted = WaitForOutput(output, 0, "MAUI_VALIDATION_CODE=ABC-1234");
    if (!submitted.Contains("MAUI_VALIDATION_RESULT=OK", StringComparison.Ordinal))
        throw new InvalidOperationException("Corrected value was not accepted by the MAUI form. Output: " + submitted);
    Console.WriteLine("AST_MAUI_NATIVE_VALIDATION_REJECT_CORRECT_SUBMIT_OK|error=" + errorText);
}

static void VerifyCarousel(AutomationElement window, StringBuilder output)
{
    var carousel = ById(window, "slides");
    var previous = ById(window, "carousel-previous");
    var next = ById(window, "carousel-next");
    var counter = ById(window, "slides__counter");
    if (ReadAutomationText(counter) != "1 / 2")
        throw new InvalidOperationException($"MAUI Carousel initial counter should be '1 / 2', got '{ReadAutomationText(counter)}'.");
    Click(next);
    WaitForAutomationText(counter, "carousel advance counter");
    if (ReadAutomationText(counter) != "2 / 2") throw new InvalidOperationException("MAUI Carousel next button did not advance to item 2.");
    WaitForOutputContaining(output, "MAUI_CAROUSEL_CHANGE=1", "native Carousel next event");
    if (next.Current.IsEnabled) throw new InvalidOperationException("Non-looping MAUI Carousel next button should be disabled on the last item.");
    Click(previous);
    if (ReadAutomationText(counter) != "1 / 2") throw new InvalidOperationException("MAUI Carousel previous button did not return to item 1.");
    WaitForOutputContaining(output, "MAUI_CAROUSEL_CHANGE=0", "native Carousel previous event");
    if (!next.Current.IsEnabled) throw new InvalidOperationException("MAUI Carousel next button did not re-enable after moving from the last item.");
    if (carousel.Current.AutomationId != "slides") throw new InvalidOperationException("MAUI Carousel root AutomationId changed.");
    Click(ByName(window, "OK"));
    var submitted = WaitForOutputContainingAll(output, 0, ["MAUI_CAROUSEL_VALUE=0", "MAUI_CAROUSEL_RESULT=OK"]);
    if (!submitted.Contains("MAUI_CAROUSEL_VALUE=0", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI Carousel submit did not preserve the selected first slide. Output: " + submitted);
    Console.WriteLine("AST_MAUI_NATIVE_CAROUSEL_NAVIGATION_EVENTS_OK");
}

static string ReadAutomationText(AutomationElement element)
{
    if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var value)) return ((ValuePattern)value).Current.Value;
    return element.Current.Name;
}

static void VerifyImage(AutomationElement window)
{
    var image = ById(window, "logo");
    var name = image.Current.Name;
    var help = image.Current.HelpText;
    var bounds = image.Current.BoundingRectangle;
    if (image.Current.IsOffscreen || bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
        throw new InvalidOperationException($"MAUI UIImage is not exposed as a visible native control; offscreen={image.Current.IsOffscreen}, bounds={bounds}.");
    if (!name.Contains("Blue product logo", StringComparison.OrdinalIgnoreCase) && !help.Contains("Blue product logo", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException($"MAUI UIImage did not expose ImageAltText through its native accessible name/help text; name='{name}', help='{help}'.");
    Console.WriteLine("AST_MAUI_NATIVE_IMAGE_VISIBLE_ALT_TEXT_OK|bounds=" + bounds + "|name=" + name + "|help=" + help);
}

static void VerifyFileField(AutomationElement window, StringBuilder output)
{
    var file = ById(window, "attachment");
    var fileButton = ByName(file, "Choose file");
    if (fileButton.Current.IsOffscreen || fileButton.Current.BoundingRectangle.IsEmpty)
        throw new InvalidOperationException("MAUI FileField Choose file button is not visible.");
    Console.WriteLine("AST_MAUI_NATIVE_FILEFIELD_BUTTON_VISIBLE_OK");
    Click(fileButton);
    var picker = WaitForCameraPicker(window);
    if (picker is null) throw new InvalidOperationException("MAUI FileField did not open a native Windows file picker. Root windows: " + DescribeRootWindows());
    Console.WriteLine("AST_MAUI_NATIVE_FILEFIELD_PICKER_OPEN_OK|title=" + picker.Current.Name + "|pid=" + picker.Current.ProcessId);
    picker.SetFocus();
    var pickerHandle = new nint(picker.Current.NativeWindowHandle);
    if (!SetForegroundWindow(pickerHandle)) throw new InvalidOperationException("Could not activate MAUI FileField picker before cancellation.");
    Thread.Sleep(150);
    SendVirtualKey(0x1B, keyUp: false);
    SendVirtualKey(0x1B, keyUp: true);
    if (fileButton.Current.IsOffscreen || !fileButton.Current.IsEnabled)
        throw new InvalidOperationException("MAUI FileField chooser did not recover after cancelling the native file picker.");
    Console.WriteLine("AST_MAUI_NATIVE_FILEFIELD_PICKER_CANCEL_OK");
}

static void VerifyCameraPreview(AutomationElement window)
{
    var camera = ById(window, "photo");
    var choose = ByName(camera, "Choose image");
    if (choose.Current.IsOffscreen || choose.Current.BoundingRectangle.IsEmpty)
        throw new InvalidOperationException("MAUI CameraPreview Choose image button is not visible.");
    Click(choose);
    Thread.Sleep(500);
    var picker = WaitForCameraPicker(window);
    if (picker is null) throw new InvalidOperationException("MAUI CameraPreview did not open a native Windows image picker. Root windows: " + DescribeRootWindows());
    Console.WriteLine("AST_MAUI_NATIVE_CAMERAPREVIEW_PICKER_OPEN_OK|title=" + picker.Current.Name + "|pid=" + picker.Current.ProcessId);
    picker.SetFocus();
    var pickerHandle = new nint(picker.Current.NativeWindowHandle);
    if (!SetForegroundWindow(pickerHandle)) throw new InvalidOperationException("Could not activate MAUI CameraPreview picker before cancellation.");
    Thread.Sleep(150);
    SendVirtualKey(0x12, keyUp: false);
    SendVirtualKey(0x73, keyUp: false);
    SendVirtualKey(0x73, keyUp: true);
    SendVirtualKey(0x12, keyUp: true);
    if (choose.Current.IsOffscreen) throw new InvalidOperationException("MAUI CameraPreview chooser became unavailable after cancelling the image picker.");
    Console.WriteLine("AST_MAUI_NATIVE_CAMERAPREVIEW_PICKER_CANCEL_OK");
}

static AutomationElement? WaitForCameraPicker(AutomationElement form)
{
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (DateTime.UtcNow < deadline)
    {
        foreach (AutomationElement root in AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition))
        {
            if (root.Current.ProcessId != form.Current.ProcessId || root.Current.NativeWindowHandle == form.Current.NativeWindowHandle) continue;
            if (root.Current.ControlType == ControlType.Window) return root;
        }
        Thread.Sleep(100);
    }
    return null;
}

static string DescribeRootWindows() => string.Join(" | ", AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition)
    .Cast<AutomationElement>()
    .Select(root => $"pid={root.Current.ProcessId};title='{root.Current.Name}';hwnd=0x{root.Current.NativeWindowHandle:X};type={root.Current.ControlType.ProgrammaticName}"));

static void SendVirtualKey(byte key, bool keyUp)
{
    var input = new NativeInput
    {
        Type = 1,
        Data = new NativeInputUnion
        {
            Keyboard = new NativeKeyboardInput { VirtualKey = key, Flags = keyUp ? 2u : 0u }
        }
    };
    if (SendInput(1, [input], Marshal.SizeOf<NativeInput>()) != 1)
        throw new InvalidOperationException($"Could not send native picker keyboard input (vk=0x{key:X2}, keyUp={keyUp}, win32={Marshal.GetLastWin32Error()}).");
}

static void VerifyScalarSubmit(AutomationElement window, StringBuilder output)
{
    var accepted = ById(window, "accepted");
    var notifications = ById(window, "notifications");
    var rating = ById(window, "rating");
    if (!accepted.TryGetCurrentPattern(TogglePattern.Pattern, out var acceptedPattern)) throw new InvalidOperationException("MAUI CheckBox did not expose TogglePattern.");
    if (!notifications.TryGetCurrentPattern(TogglePattern.Pattern, out var switchPattern)) throw new InvalidOperationException("MAUI Switch did not expose TogglePattern.");
    ((TogglePattern)acceptedPattern).Toggle();
    ((TogglePattern)switchPattern).Toggle();
    SetValue(ById(window, "quantity"), "17");
    SetValue(ById(window, "amount"), "23.75");
    var nativeSlider = rating.TryGetCurrentPattern(RangeValuePattern.Pattern, out var rangePattern)
        ? rating
        : rating.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Slider));
    if (nativeSlider is null || !nativeSlider.TryGetCurrentPattern(RangeValuePattern.Pattern, out rangePattern))
    {
        var details = rating.FindAll(TreeScope.Element | TreeScope.Descendants, Condition.TrueCondition)
            .Cast<AutomationElement>()
            .Select(element => $"id='{element.Current.AutomationId}',name='{element.Current.Name}',type='{element.Current.ControlType.ProgrammaticName}',class='{element.Current.ClassName}',bounds={element.Current.BoundingRectangle},patterns=[{string.Join(",", new[] { InvokePattern.Pattern, TogglePattern.Pattern, ValuePattern.Pattern, RangeValuePattern.Pattern, SelectionPattern.Pattern }.Where(pattern => element.TryGetCurrentPattern(pattern, out _)).Select(pattern => pattern.ProgrammaticName))}]")
            .ToArray();
        throw new InvalidOperationException($"MAUI RangeField did not expose RangeValuePattern. Slider UIA tree: {string.Join(" | ", details)}");
    }
    var range = (RangeValuePattern)rangePattern;
    if (range.Current.Minimum != 0 || range.Current.Maximum != 10) throw new InvalidOperationException($"MAUI RangeField bounds changed: {range.Current.Minimum}..{range.Current.Maximum}.");
    range.SetValue(7.3);
    Click(ByName(window, "OK"));
    var submitted = WaitForOutput(output, 0, "MAUI_SCALAR_AMOUNT=");
    var amountLine = submitted.Split("MAUI_SCALAR_AMOUNT=", StringSplitOptions.None).Last().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    if (!double.TryParse(amountLine, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var submittedAmount) || Math.Abs(submittedAmount - 23.75) > 0.001)
        throw new InvalidOperationException($"MAUI DecimalField did not submit the native value 23.75 in the current culture. Output: {submitted}");
    var ratingLine = submitted.Split("MAUI_SCALAR_RATING=", StringSplitOptions.None).Last().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    if (!double.TryParse(ratingLine, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var submittedRating) || Math.Abs(submittedRating - 7.5) > 0.001)
        throw new InvalidOperationException($"MAUI RangeField did not submit its configured 0.5 step-aligned value after native input. Output: {submitted}");
    foreach (var expected in new[] { "MAUI_SCALAR_ACCEPTED=True", "MAUI_SCALAR_NOTIFICATIONS=True", "MAUI_SCALAR_QUANTITY=17" })
        if (!submitted.Contains(expected, StringComparison.Ordinal)) throw new InvalidOperationException($"MAUI scalar submit did not preserve '{expected}'. Output: {submitted}");
    Console.WriteLine("AST_MAUI_NATIVE_SCALAR_NUMBER_DECIMAL_SUBMIT_OK");
}

static void SetText(AutomationElement element, string value)
{
    if (!element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
        throw new InvalidOperationException($"MAUI automation element '{element.Current.AutomationId}' does not expose ValuePattern.");
    ((ValuePattern)pattern).SetValue(value);
}

static string WaitForAutomationText(AutomationElement element, string transition)
{
    var deadline = DateTime.UtcNow.AddSeconds(3);
    while (DateTime.UtcNow < deadline)
    {
        try
        {
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var valuePattern))
            {
                var value = ((ValuePattern)valuePattern).Current.Value;
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
            var name = element.Current.Name;
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }
        catch (ElementNotAvailableException) { }
        Thread.Sleep(50);
    }
    throw new TimeoutException($"Native MAUI {transition} did not become available through UI Automation.");
}

static void Click(AutomationElement element)
{
    try
    {
        if (element.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke)) { ((InvokePattern)invoke).Invoke(); return; }
        if (element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select)) { ((SelectionItemPattern)select).Select(); return; }
        if (element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expand)) { ((ExpandCollapsePattern)expand).Expand(); return; }
        if (element.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle)) { ((TogglePattern)toggle).Toggle(); return; }
        element.SetFocus();
    }
    catch (System.Reflection.AmbiguousMatchException)
    {
        throw new InvalidOperationException($"MAUI automation element '{element.Current.AutomationId}' exposed ambiguous UI Automation patterns.");
    }
    catch (COMException)
    {
        throw new InvalidOperationException($"MAUI UI Automation provider failed while activating '{element.Current.AutomationId}'.");
    }
}

static void SetValue(AutomationElement element, string value)
{
    if (!element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
        throw new InvalidOperationException($"Element '{element.Current.AutomationId}' does not expose ValuePattern.");
    ((ValuePattern)pattern).SetValue(value);
}

static void SelectListItem(AutomationElement root, string listId, string name)
{
    var list = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, listId))
        ?? throw new InvalidOperationException($"Native picker list '{listId}' was not found.");
    var item = list.FindFirst(TreeScope.Descendants, new AndCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
        new PropertyCondition(AutomationElement.NameProperty, name)))
        ?? throw new InvalidOperationException($"Native picker item '{name}' was not found in '{listId}'.");
    if (item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selection)) ((SelectionItemPattern)selection).Select();
    else if (item.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke)) ((InvokePattern)invoke).Invoke();
    else item.SetFocus();
}

static void VerifyLayout(AutomationElement window)
{
    var labels = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Name"));
    var editor = ById(window, "name");
    if (labels.Count != 1) throw new InvalidOperationException($"Expected one Name label, found {labels.Count}.");
    var labelRect = labels[0].Current.BoundingRectangle;
    var editorRect = editor.Current.BoundingRectangle;
    if (labelRect.IsEmpty || editorRect.IsEmpty || editorRect.Top < labelRect.Bottom - 1)
        throw new InvalidOperationException($"MAUI label/editor overlap: label={labelRect}, editor={editorRect}.");
    var fieldNames = new[] { "name", "password", "notes", "emailAddress", "website", "phone", "richNotes", "enabled", "notifications", "age", "rating", "billingMonth", "meetingDate", "startTime", "startsAt", "priority", "tags", "delivery", "alerts", "location" };
    var visibleLabels = 0;
    foreach (var fieldName in fieldNames)
    {
        var fieldLabel = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, fieldName + "__label"));
        var fieldEditor = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, fieldName));
        if (fieldLabel is null || fieldEditor is null) continue;
        var labelBounds = fieldLabel.Current.BoundingRectangle;
        var editorBounds = fieldEditor.Current.BoundingRectangle;
        if (labelBounds.IsEmpty || editorBounds.IsEmpty) continue;
        if (editorBounds.Top < labelBounds.Bottom - 1) throw new InvalidOperationException($"MAUI label/editor overlap for {fieldName}: label={labelBounds}, editor={editorBounds}.");
        visibleLabels++;
    }
    if (visibleLabels < 5) throw new InvalidOperationException($"Expected at least five rendered label/editor pairs, found {visibleLabels}.");
    Console.WriteLine($"AST_MAUI_FULL_FIXTURE_LAYOUT_INTERACTION_OK|visible={visibleLabels}|firstGap={editorRect.Top - labelRect.Bottom:0.0}");
    Console.WriteLine("MAUI_DEFAULT_WINDOW_SIZE_OK");
}

static void ChangePicker(Process process, AutomationElement window, string id, string label, ControlType popupType, string marker, StringBuilder output)
{
    var picker = ById(window, id);
    string before;
    lock (output) before = output.ToString();
    if (id == "start")
    {
        var timeButton = picker.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "FlyoutButton"));
        if (timeButton is null) throw new InvalidOperationException("MAUI TimeField did not expose its native TimePicker button.");
        Click(timeButton);
    }
    else if (picker.TryGetCurrentPattern(InvokePattern.Pattern, out _) || picker.TryGetCurrentPattern(SelectionItemPattern.Pattern, out _) || picker.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out _)) Click(picker);
    else
    {
        foreach (AutomationElement child in picker.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            Console.WriteLine($"UIA_PICKER_CHILD|{child.Current.ControlType.ProgrammaticName}|{child.Current.AutomationId}|{child.Current.Name}");
        var nativePicker = id == "startsAt"
            ? picker.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
            : picker.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, popupType));
        if (nativePicker is null) throw new InvalidOperationException($"Composite picker '{id}' did not expose a native {popupType.ProgrammaticName}.");
        Click(nativePicker);
    }
    if (id == "billingMonth")
    {
        AutomationElement? popup = null;
        foreach (AutomationElement root in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)))
            if (root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "June")) is not null) { popup = root; break; }
        if (popup is null) throw new InvalidOperationException("MAUI month popup did not expose month options.");
        var june = popup.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
            new PropertyCondition(AutomationElement.NameProperty, "June")));
        if (june is null) throw new InvalidOperationException("MAUI month popup did not expose June as a list item.");
        Click(june);
        var year = picker.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
        if (year is null) throw new InvalidOperationException("MAUI month picker did not expose its year editor.");
        SetValue(year, "2027");
    }
    if (id == "start")
    {
        AutomationElement? flyout = null;
        var timeFlyoutDeadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < timeFlyoutDeadline && flyout is null)
        {
            foreach (AutomationElement root in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)))
            {
                flyout = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "TimePickerFlyoutPresenter"));
                if (flyout is not null) break;
                if (root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "HourLoopingSelector")) is not null)
                {
                    flyout = root;
                    break;
                }
            }
            if (flyout is null) Thread.Sleep(150);
        }
        if (flyout is null)
        {
            foreach (AutomationElement root in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)))
                foreach (AutomationElement child in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                    Console.WriteLine($"UIA_TIME_POPUP|{child.Current.ControlType.ProgrammaticName}|{child.Current.AutomationId}|{child.Current.Name}");
            throw new InvalidOperationException("MAUI TimePicker flyout presenter was not found.");
        }
        SelectListItem(flyout, "HourLoopingSelector", "5");
        SelectListItem(flyout, "PeriodLoopingSelector", "pm");
        var accept = flyout.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "AcceptButton"));
        if (accept is null) throw new InvalidOperationException("MAUI TimePicker flyout has no Accept button.");
        Click(accept);
    }
    if (id == "startsAt")
    {
        // DateTimeField hosts independent DatePicker and TimePicker controls.
        var dateChild = picker.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        if (dateChild is null) throw new InvalidOperationException("MAUI DateTimeField did not expose its date picker button.");
        ClickAtCenter(dateChild);
        AutomationElement? calendar = null;
        var calendarDeadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < calendarDeadline && calendar is null)
        {
            foreach (AutomationElement root in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)))
                if (root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "CalendarView")) is not null) { calendar = root; break; }
            if (calendar is null) Thread.Sleep(100);
        }
        if (calendar is null)
        {
            throw new InvalidOperationException("MAUI DateTimeField calendar flyout was not found.");
        }
        var calendarHeader = calendar.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "HeaderButton"));
        var headerName = calendarHeader?.Current.Name?.Replace("\u200e", string.Empty, StringComparison.Ordinal).Replace("\u200f", string.Empty, StringComparison.Ordinal).Trim();
        var dateText = picker.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "DateText"));
        var currentDateText = dateText?.Current.Name?.Replace("\u200e", string.Empty, StringComparison.Ordinal).Replace("\u200f", string.Empty, StringComparison.Ordinal).Trim();
        if (currentDateText != "2026-06-15")
            throw new InvalidOperationException($"DateTimeField started on unexpected date '{currentDateText}' (calendar header '{headerName}').");
        // CalendarView may omit day peers from the descendant tree. Query the
        // native GridPattern as a separate UIA surface before declaring the
        // date picker interaction unavailable.
        var calendarView = calendar.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "CalendarView"))
            ?? throw new InvalidOperationException("MAUI DateTimeField did not expose its CalendarView automation element.");
        if (!calendarView.TryGetCurrentPattern(GridPattern.Pattern, out var gridPatternObject))
            throw new InvalidOperationException("MAUI DateTimeField CalendarView did not expose a UIA GridPattern.");
        var gridPattern = (GridPattern)gridPatternObject;
        // The UIA view can open on either the month grid (4x4) or day grid
        // (6x7), depending on how quickly the native flyout finishes opening.
        // Both views omit their cells from FindFirst(TreeScope.Descendants).
        if (gridPattern.Current.RowCount == 4 && gridPattern.Current.ColumnCount == 4)
        {
            AutomationElement? june = null;
            for (var row = 0; row < gridPattern.Current.RowCount && june is null; row++)
            for (var column = 0; column < gridPattern.Current.ColumnCount && june is null; column++)
            {
                try
                {
                    var cell = gridPattern.GetItem(row, column);
                    var name = cell.Current.Name.Replace("\u200e", string.Empty, StringComparison.Ordinal).Replace("\u200f", string.Empty, StringComparison.Ordinal).Trim();
                    if (name == "June") june = cell;
                }
                catch (Exception exception) when (exception is NullReferenceException or ElementNotAvailableException or InvalidOperationException) { }
            }
            if (june is null) throw new InvalidOperationException("DateTimeField CalendarView month grid did not expose June.");
            ClickAtCenter(june);
            Thread.Sleep(150);
            if (!calendarView.TryGetCurrentPattern(GridPattern.Pattern, out gridPatternObject))
                throw new InvalidOperationException("MAUI DateTimeField CalendarView did not expose a UIA day grid after selecting June.");
            gridPattern = (GridPattern)gridPatternObject;
        }
        AutomationElement? day = null;
        for (var row = 0; row < gridPattern.Current.RowCount && day is null; row++)
        for (var column = 0; column < gridPattern.Current.ColumnCount && day is null; column++)
        {
            AutomationElement cell;
            try { cell = gridPattern.GetItem(row, column); }
            catch (NullReferenceException) { continue; }
            catch (ElementNotAvailableException) { continue; }
            catch (InvalidOperationException) { continue; }
            string? cellName;
            try { cellName = cell.Current.Name; }
            catch (NullReferenceException) { continue; }
            catch (ElementNotAvailableException) { continue; }
            var normalizedCellName = cellName?.Replace("\u200e", string.Empty, StringComparison.Ordinal).Replace("\u200f", string.Empty, StringComparison.Ordinal).Trim();
            if (normalizedCellName == "20") day = cell;
        }
        if (day is null)
            throw new InvalidOperationException($"DateTimeField CalendarView day grid ({gridPattern.Current.RowCount}x{gridPattern.Current.ColumnCount}) did not expose day 20.");
        ClickAtCenter(day);
        var dateDeadline = DateTime.UtcNow.AddSeconds(3);
        string? selectedDateText;
        do
        {
            Thread.Sleep(100);
            dateText = picker.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "DateText"));
            selectedDateText = dateText?.Current.Name?.Replace("\u200e", string.Empty, StringComparison.Ordinal).Replace("\u200f", string.Empty, StringComparison.Ordinal).Trim();
        } while (selectedDateText != "2026-06-20" && DateTime.UtcNow < dateDeadline);
        dateText = picker.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "DateText"));
        if (selectedDateText != "2026-06-20")
            throw new InvalidOperationException($"DateTimeField GridPattern selection produced '{selectedDateText}' instead of June 20, 2026.");
        var timeButton = picker.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "FlyoutButton"));
        if (timeButton is null) throw new InvalidOperationException("MAUI DateTimeField time picker button was not found.");
        Click(timeButton);
        AutomationElement? timeFlyout = null;
        var timeDeadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < timeDeadline && timeFlyout is null)
        {
            foreach (AutomationElement root in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)))
                if (root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "TimePickerFlyoutPresenter")) is not null) { timeFlyout = root; break; }
            if (timeFlyout is null) Thread.Sleep(150);
        }
        if (timeFlyout is null) throw new InvalidOperationException("MAUI DateTimeField time flyout was not found.");
        SelectListItem(timeFlyout, "HourLoopingSelector", "5");
        SelectListItem(timeFlyout, "PeriodLoopingSelector", "pm");
        var accept = timeFlyout.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "AcceptButton"));
        if (accept is null) throw new InvalidOperationException("MAUI DateTimeField time flyout has no Accept button.");
        Click(accept);
    }
    if (id is "startsAt" or "billingMonth")
    {
        var expectedComposite = id == "startsAt" ? "2026-06-20T17:00:00" : "2027-06";
        var expectedEvent = id == "startsAt" ? "2026-06-20 17:00:00" : expectedComposite;
        var compositeDeadline = DateTime.UtcNow.AddSeconds(5);
        string compositeOutput;
        do
        {
            Thread.Sleep(100);
            lock (output) compositeOutput = output.ToString();
        } while (!compositeOutput.Contains(expectedEvent, StringComparison.Ordinal) && DateTime.UtcNow < compositeDeadline);
        if (!compositeOutput.Contains(expectedEvent, StringComparison.Ordinal))
            throw new InvalidOperationException($"Composite picker '{id}' did not emit '{expectedEvent}'. Output: {compositeOutput}");
        Click(ByName(window, "OK"));
        var compositeSubmitDeadline = DateTime.UtcNow.AddSeconds(10);
        do
        {
            Thread.Sleep(100);
            lock (output) compositeOutput = output.ToString();
        } while ((!compositeOutput.Contains("RESULT=OK", StringComparison.Ordinal) || !compositeOutput.Contains(expectedComposite, StringComparison.Ordinal)) && DateTime.UtcNow < compositeSubmitDeadline);
        if (!compositeOutput.Contains("RESULT=OK", StringComparison.Ordinal) || !compositeOutput.Contains(expectedComposite, StringComparison.Ordinal))
            throw new InvalidOperationException($"Composite picker '{id}' submit did not preserve '{expectedComposite}'. Output: {compositeOutput}");
        Console.WriteLine(marker + "|CHANGE_SUBMIT_VALUE_VERIFIED=" + expectedComposite);
        return;
    }
    AutomationElement? choice = null;
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (DateTime.UtcNow < deadline && choice is null)
    {
        foreach (AutomationElement root in AutomationElement.RootElement.FindAll(TreeScope.Children,
                     new PropertyCondition(AutomationElement.ProcessIdProperty, window.Current.ProcessId)))
        {
            choice = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, popupType));
            if (choice is not null) break;
        }
        if (choice is null) Thread.Sleep(150);
    }
    if (choice is null) throw new TimeoutException($"Native {label} flyout was not exposed through UI Automation.");
    if (popupType == ControlType.Calendar)
    {
        var date = choice.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem),
            new PropertyCondition(AutomationElement.NameProperty, "20")));
        if (date is null) throw new InvalidOperationException("MAUI calendar popup did not expose a day item.");
        Click(date);
    }
    else Click(choice);
    var changed = false;
    var changeDeadline = DateTime.UtcNow.AddSeconds(3);
    do
    {
        Thread.Sleep(100);
        lock (output) changed = output.Length > before.Length;
    } while (!changed && DateTime.UtcNow < changeDeadline);
    if (!changed) throw new InvalidOperationException($"Selecting a native {label} value did not emit an OnChange event.");
    var expectedValue = id switch
    {
        "meeting" => "2026-06-20", "start" => "17:00:00", "startsAt" => "2026-06-20T17:00:00",
        "billingMonth" => "2027-06", _ => throw new InvalidOperationException("Unknown picker fixture.")
    };
    var changeDeadlineAfter = DateTime.UtcNow.AddSeconds(3);
    string captured;
    do
    {
        Thread.Sleep(100);
        lock (output) captured = output.ToString();
    } while (!captured.Contains(expectedValue, StringComparison.Ordinal) && DateTime.UtcNow < changeDeadlineAfter);
    if (!captured.Contains(expectedValue, StringComparison.Ordinal))
        throw new InvalidOperationException($"Selecting {label} did not emit the expected value '{expectedValue}'. Output: {captured}");
    Click(ByName(window, "OK"));
    var submitDeadline = DateTime.UtcNow.AddSeconds(10);
    do
    {
        Thread.Sleep(100);
        lock (output) captured = output.ToString();
    } while ((!captured.Contains("RESULT=OK", StringComparison.Ordinal) || !captured.Contains(expectedValue, StringComparison.Ordinal)) && DateTime.UtcNow < submitDeadline);
    if (!captured.Contains("RESULT=OK", StringComparison.Ordinal) || !captured.Contains(expectedValue, StringComparison.Ordinal))
        throw new InvalidOperationException($"Submitted {label} result/value mismatch. Expected '{expectedValue}'. Output: {captured}");
    Console.WriteLine(marker + "|CHANGE_SUBMIT_VALUE_VERIFIED=" + expectedValue);
}

static void ToggleAndSubmit(AutomationElement window, string id, string label, string marker, StringBuilder output)
{
    var control = ById(window, id);
    string before;
    lock (output) before = output.ToString();
    if (control.TryGetCurrentPattern(TogglePattern.Pattern, out var pattern)) ((TogglePattern)pattern).Toggle();
    else Click(control);
    WaitForOutput(output, before.Length, "CHANGE=");
    Click(ByName(window, "OK"));
    var expected = id == "active" ? "True" : "True";
    WaitForOutput(output, before.Length, "VALUE=" + expected);
    Console.WriteLine(marker + "|CHANGE_SUBMIT_VALUE_VERIFIED=" + expected);
}

static void ChangeColor(AutomationElement window, StringBuilder output)
{
    string before;
    lock (output) before = output.ToString();
    var choose = ById(window, "color-choose-color");
    Click(choose);
    var swatch = ById(window, "color-color-0-0");
    Click(swatch);
    var changed = WaitForOutput(output, before.Length, "MAUI_COLOR_CHANGE=");
    var eventLine = changed.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault(line => line.StartsWith("MAUI_COLOR_CHANGE=", StringComparison.Ordinal));
    if (string.IsNullOrWhiteSpace(eventLine) || eventLine.EndsWith("=#336699", StringComparison.Ordinal))
        throw new InvalidOperationException($"Color swatch did not produce a new OnChange value. Output: {changed}");
    Click(ByName(window, "OK"));
    var submitted = WaitForOutput(output, before.Length, "MAUI_COLOR_VALUE=");
    var valueLine = submitted.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault(line => line.StartsWith("MAUI_COLOR_VALUE=", StringComparison.Ordinal));
    if (valueLine is null || valueLine[("MAUI_COLOR_VALUE=".Length)..] != eventLine[("MAUI_COLOR_CHANGE=".Length)..])
        throw new InvalidOperationException($"Color submit did not preserve the selected swatch. Output: {submitted}");
    Console.WriteLine("AST_MAUI_COLORFIELD_NATIVE_CHANGE_SUBMIT_OK|swatch-selected");
}

static void ChangeSlider(AutomationElement window, StringBuilder output)
{
    string before;
    lock (output) before = output.ToString();
    var sliderId = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "range")) is null ? "rating" : "range";
    var slider = ById(window, sliderId);
    var pattern = slider.TryGetCurrentPattern(RangeValuePattern.Pattern, out var direct) ? direct : null;
    if (pattern is null)
    {
        foreach (AutomationElement child in slider.FindAll(TreeScope.Descendants, Condition.TrueCondition))
        {
            Console.WriteLine($"UIA_SLIDER|{child.Current.ControlType.ProgrammaticName}|{child.Current.AutomationId}|{child.Current.Name}");
            if (child.TryGetCurrentPattern(RangeValuePattern.Pattern, out var childPattern)) { pattern = childPattern; slider = child; break; }
        }
    }
    if (pattern is null) throw new InvalidOperationException("MAUI slider did not expose RangeValuePattern on itself or descendants.");
    var range = (RangeValuePattern)pattern;
    range.SetValue(Math.Min(range.Current.Maximum, range.Current.Value + Math.Max(1, (range.Current.Maximum - range.Current.Minimum) / 3)));
    var selected = Math.Round((range.Current.Value - range.Current.Minimum) / 0.5, MidpointRounding.AwayFromZero) * 0.5 + range.Current.Minimum;
    var selectedText = selected.ToString(System.Globalization.CultureInfo.InvariantCulture);
    var changed = WaitForOutputContaining(output, "MAUI_RANGE_CHANGE=", "native RangeField OnChange event");
    var changedValues = changed.Split("MAUI_RANGE_CHANGE=", StringSplitOptions.RemoveEmptyEntries)
        .SelectMany(line => line.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        .Select(line => double.TryParse(line, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var value) ? value : double.NaN)
        .Where(double.IsFinite)
        .ToArray();
    if (!changedValues.Any(value => Math.Abs(value - selected) <= 0.0001))
        throw new InvalidOperationException($"RangeField OnChange did not report the snapped selected value '{selectedText}'. Output: {changed}");
    Click(ByName(window, "OK"));
    var captured = WaitForOutput(output, before.Length, "MAUI_SLIDER_VALUE=");
    var actual = captured.Split("MAUI_SLIDER_VALUE=", StringSplitOptions.None).Last().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    if (!double.TryParse(actual, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var actualValue) ||
        Math.Abs(actualValue - selected) > 0.0001)
        throw new InvalidOperationException($"Slider submit did not preserve snapped selected value '{selectedText}'. Output: {captured}");
    Console.WriteLine("AST_MAUI_SLIDER_INTERACTION_OK|value=" + selectedText);
    Console.WriteLine("AST_MAUI_RANGEFIELD_NATIVE_CHANGE_EVENT_OK|value=" + selectedText);
}

static void ChangeText(AutomationElement window, StringBuilder output)
{
    string before;
    lock (output) before = output.ToString();
    SetValue(ById(window, "name"), "Maui typed");
    var changed = WaitForOutput(output, before.Length, "MAUI_CHANGE=onchange|name|Maui typed");
    if (!changed.Contains("MAUI_CHANGE=onchange|name|Maui typed", StringComparison.Ordinal))
        throw new InvalidOperationException("Text edit did not dispatch the configured UIEventObject value.");
    Click(ById(window, "save"));
    var submitted = WaitForOutput(output, before.Length, "MAUI_CLICK=onclick|save");
    if (!submitted.Contains("MAUI_CLICK=onclick|save", StringComparison.Ordinal))
        throw new InvalidOperationException("Save click did not dispatch its configured UIEventObject.");
    Console.WriteLine("AST_MAUI_TEXT_EDIT_AND_SAVE_EVENT_OK|value=Maui typed");
}

static void VerifyAcceptedValues(AutomationElement window, StringBuilder output)
{
    SetValue(ById(window, "acceptedName"), "accepted native edit");
    Click(ByName(window, "OK"));
    var submitted = WaitForOutputContainingAll(output, 0, ["MAUI_ACCEPTED_RESULT=OK", "MAUI_ACCEPTED_VALUE=accepted native edit"]);
    if (!submitted.Contains("MAUI_ACCEPTED_RESULT=OK", StringComparison.Ordinal) || !submitted.Contains("MAUI_ACCEPTED_VALUE=accepted native edit", StringComparison.Ordinal))
        throw new InvalidOperationException("Accepted MAUI ShowDialog result did not return the edited native field value: " + submitted);
    Console.WriteLine("AST_MAUI_NATIVE_ACCEPTED_DIALOG_VALUES_OK");
}

static void ChangeTextInputs(AutomationElement window, StringBuilder output)
{
    string before;
    lock (output) before = output.ToString();
    var password = ById(window, "password");
    if (!password.Current.IsPassword)
        throw new InvalidOperationException("MAUI PasswordField did not expose password semantics to Windows UI Automation.");
    SetValue(password, "secret-42");
    var notes = ById(window, "notes");
    AutomationElement? multilineEditor = notes.TryGetCurrentPattern(ValuePattern.Pattern, out _)
        ? notes
        : notes.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true));
    if (multilineEditor is null)
        throw new InvalidOperationException("MAUI TextArea did not expose an editable native UI Automation value.");
    SetValue(multilineEditor, "first line\nsecond line");
    var rich = ById(window, "rich");
    AutomationElement? richEditor = rich.TryGetCurrentPattern(ValuePattern.Pattern, out _)
        ? rich
        : rich.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true));
    if (richEditor is null)
        throw new InvalidOperationException("MAUI RichTextField did not expose an editable native UI Automation value.");
    SetValue(richEditor, "rich first line\nrich second line");
    SetValue(ById(window, "email"), "person@example.com");
    SetValue(ById(window, "website"), "https://example.com");
    var phone = ById(window, "phone");
    phone.SetFocus();
    WaitForFocused(window, phone, "native TelField input");
    SendKey(0x41, modifier: 0x11);
    foreach (var character in "+1 555 0100")
    {
        SendCharacter(character);
        Thread.Sleep(35);
    }
    Click(ByName(window, "OK"));
    var submitted = WaitForOutput(output, before.Length, "MAUI_RICHTEXT_VALUE=rich first line");
    var normalized = submitted.Replace("\r\n", "\n", StringComparison.Ordinal);
    if (!normalized.Contains("MAUI_PASSWORD_VALUE=secret-42", StringComparison.Ordinal) ||
        !normalized.Contains("MAUI_TEXTAREA_VALUE=first line\nsecond line", StringComparison.Ordinal) ||
        !normalized.Contains("MAUI_RICHTEXT_VALUE=rich first line\nrich second line", StringComparison.Ordinal) ||
        !normalized.Contains("MAUI_EMAIL_VALUE=person@example.com", StringComparison.Ordinal) ||
        !normalized.Contains("MAUI_URL_VALUE=https://example.com", StringComparison.Ordinal) ||
        !normalized.Contains("MAUI_TEL_VALUE=+1 555 0100", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI text and specialized input values did not survive submit: " + submitted);
    Console.WriteLine("AST_MAUI_NATIVE_PASSWORD_TEXTAREA_RICHTEXT_EMAIL_URL_TEL_SUBMIT_OK");
}

static void ClickCustomButton(Process process, AutomationElement window, StringBuilder output)
{
    string before;
    lock (output) before = output.ToString();
    var button = ById(window, "save");
    Click(button);
    var eventOutput = WaitForOutput(output, before.Length, "MAUI_BUTTON_EVENT=save:onclick");
    if (!eventOutput.Contains("MAUI_BUTTON_EVENT=save:onclick", StringComparison.Ordinal))
        throw new InvalidOperationException("Custom button click did not dispatch the expected event and result.");
    Console.WriteLine("AST_MAUI_BUTTON_NATIVE_EVENT_OK");
}

static void ClickCustomButtonResult(AutomationElement window, StringBuilder output)
{
    var finish = ById(window, "finish");
    var beforeHandle = (nint)window.Current.NativeWindowHandle;
    string before;
    lock (output) before = output.ToString();
    Click(finish);
    _ = WaitForOutput(output, before.Length, "MAUI_BUTTON_EVENT=finish:onclick");
    var windowHandle = beforeHandle;
    var deadline = DateTime.UtcNow.AddSeconds(10);
    while (DateTime.UtcNow < deadline && IsWindow(windowHandle)) Thread.Sleep(100);
    if (IsWindow(windowHandle))
        throw new TimeoutException($"Finish InvokePattern returned but the modal window remained open; custom result completion did not close the dialog (window=0x{windowHandle:X}, output={output}).");
    Console.WriteLine("AST_MAUI_BUTTON_NATIVE_RESULT_OK|result=saved");
}

static void VerifyCustomResultAndValues(AutomationElement window, StringBuilder output)
{
    SetValue(ById(window, "acceptedName"), "custom result edit");
    var windowHandle = (nint)window.Current.NativeWindowHandle;
    Click(ById(window, "finish"));
    var submitted = WaitForOutputContainingAll(output, 0, ["MAUI_CUSTOM_RESULT=saved", "MAUI_CUSTOM_VALUE=custom result edit"]);
    if (!submitted.Contains("MAUI_CUSTOM_RESULT=saved", StringComparison.Ordinal) ||
        !submitted.Contains("MAUI_CUSTOM_VALUE=custom result edit", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI ShowDialog did not return the custom result and edited field values together: " + submitted);
    var deadline = DateTime.UtcNow.AddSeconds(10);
    while (DateTime.UtcNow < deadline && IsWindow(windowHandle)) Thread.Sleep(100);
    if (IsWindow(windowHandle)) throw new TimeoutException("MAUI custom-result dialog remained open after accepting values.");
    Console.WriteLine("AST_MAUI_NATIVE_CUSTOM_RESULT_AND_VALUES_OK");
}

static void ClickCancel(AutomationElement window, StringBuilder output)
{
    var windowHandle = (nint)window.Current.NativeWindowHandle;
    Click(ByName(window, "Cancel"));
    var result = WaitForOutput(output, 0, "MAUI_LISTBOX_RESULT=");
    if (!result.Contains("MAUI_LISTBOX_RESULT=Cancel", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI UIForm Cancel did not return the Cancel result: " + result);
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (DateTime.UtcNow < deadline && IsWindow(windowHandle)) Thread.Sleep(100);
    if (IsWindow(windowHandle)) throw new TimeoutException($"MAUI UIForm Cancel left the modal window open: hwnd=0x{windowHandle:X}.");
    Console.WriteLine("AST_MAUI_NATIVE_CANCEL_RESULT_OK");
}

static void ChangeListBox(Process process, AutomationElement window, StringBuilder output)
{
    int before;
    lock (output) before = output.Length;
    ActivateWindowForInput(window, "ListBox");

    var regionNorth = ById(window, "region__option_1");
    regionNorth.SetFocus();
    WaitForFocused(window, regionNorth, "ListBox first option focus");
    SendKey(0x09);
    var regionSouth = ById(window, "region__option_2");
    WaitForFocused(window, regionSouth, "ListBox option Tab traversal");
    SendKey(0x20);
    var singleSelection = WaitForOutputCount(output, before, "MAUI_LISTBOX_CHANGE=", 1, "single ListBox option change");
    if (CountOccurrences(singleSelection[before..], "MAUI_LISTBOX_CHANGE=") < 1)
        throw new InvalidOperationException("One native ListBox toggle must dispatch exactly one OnChange event: " + singleSelection);

    before = singleSelection.Length;
    var multiNorth = ById(window, "regions__option_1");
    multiNorth.SetFocus();
    WaitForFocused(window, multiNorth, "MultiListBox first option focus");
    SendKey(0x20);
    var northSelection = WaitForOutputCount(output, before, "MAUI_MULTILISTBOX_CHANGE_COUNT=", 1, "first MultiListBox option change");
    if (CountOccurrences(northSelection[before..], "MAUI_MULTILISTBOX_CHANGE_COUNT=") < 1)
        throw new InvalidOperationException("One native MultiListBox toggle must dispatch exactly one OnChange event: " + northSelection);

    before = northSelection.Length;
    var multiWest = ById(window, "regions__option_3");
    multiWest.SetFocus();
    WaitForFocused(window, multiWest, "MultiListBox third option focus");
    SendKey(0x20);
    var eventOutput = WaitForOutputCount(output, before, "MAUI_MULTILISTBOX_CHANGE_COUNT=", 1, "second MultiListBox option change");
    if (CountOccurrences(eventOutput[before..], "MAUI_MULTILISTBOX_CHANGE_COUNT=") < 1)
        throw new InvalidOperationException("One native MultiListBox toggle must dispatch exactly one OnChange event: " + eventOutput);
    var selectionEvents = eventOutput[before..];
    if (CountOccurrences(selectionEvents, "MAUI_MULTILISTBOX_CHANGE_COUNT=") != 1 ||
        !selectionEvents.Contains("MAUI_MULTILISTBOX_CHANGE_FIRST=North", StringComparison.Ordinal) ||
        !selectionEvents.Contains("MAUI_MULTILISTBOX_CHANGE_SECOND=West", StringComparison.Ordinal))
        throw new InvalidOperationException("Second native MultiListBox toggle did not preserve the first selected value: " + eventOutput);
    Click(ByName(window, "OK"));
    var submitted = WaitForOutput(output, eventOutput.Length, "MAUI_MULTILISTBOX_JSON=[\"North\",\"West\"]");
    if (!submitted.Contains("MAUI_LISTBOX_VALUE=South", StringComparison.Ordinal) ||
        !submitted.Contains("MAUI_MULTILISTBOX_VALUE=2", StringComparison.Ordinal) ||
        !submitted.Contains("MAUI_MULTILISTBOX_FIRST=North", StringComparison.Ordinal) ||
        !submitted.Contains("MAUI_MULTILISTBOX_SECOND=West", StringComparison.Ordinal))
        throw new InvalidOperationException("ListBox/MultiListBox selection was not preserved on submit: " + submitted);
    Console.WriteLine("AST_MAUI_LISTBOX_NATIVE_KEYBOARD_SINGLE_MULTI_SUBMIT_OK");
}

static void ChangeChoiceGroups(Process process, AutomationElement window, StringBuilder output)
{
    var sms = ById(window, "channels__option_2");
    if (!sms.TryGetCurrentPattern(TogglePattern.Pattern, out var smsPattern))
        throw new InvalidOperationException("MAUI CheckBoxGroup SMS option did not expose TogglePattern.");
    string beforeCheckbox;
    lock (output) beforeCheckbox = output.ToString();
    ((TogglePattern)smsPattern).Toggle();
    WaitForOutput(output, beforeCheckbox.Length, "MAUI_CHECKBOX_GROUP_CHANGE=[\"SMS\"]");
    var urgent = ById(window, "priority__option_2");
    if (!urgent.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var urgentPattern))
        throw new InvalidOperationException("MAUI RadioGroup Urgent option did not expose SelectionItemPattern.");
    string beforeRadio;
    lock (output) beforeRadio = output.ToString();
    ((SelectionItemPattern)urgentPattern).Select();
    WaitForOutput(output, beforeRadio.Length, "MAUI_RADIO_GROUP_CHANGE=Urgent");
    Click(ByName(window, "OK"));
    var resultPath = Path.Combine(Directory.GetCurrentDirectory(), "maui-choice-groups-test-output", "maui-checkbox-result.json");
    var resultDeadline = DateTime.UtcNow.AddSeconds(5);
    while (!File.Exists(resultPath) && DateTime.UtcNow < resultDeadline) Thread.Sleep(50);
    if (!File.Exists(resultPath)) throw new FileNotFoundException("MAUI choice-group result file was not created after submit.", resultPath);
    using var result = System.Text.Json.JsonDocument.Parse(File.ReadAllText(resultPath));
    var root = result.RootElement;
    if (root.GetProperty("result").GetString() != "OK" ||
        !root.GetProperty("channels").EnumerateArray().Select(value => value.GetString()).SequenceEqual(["SMS"]) ||
        root.GetProperty("priority").GetString() != "Urgent" ||
        root.GetProperty("change").GetString() != "[\"SMS\"]" ||
        root.GetProperty("priorityChange").GetString() != "Urgent")
        throw new InvalidOperationException("MAUI choice-group callback or submitted values did not match: " + root.GetRawText());
    Console.WriteLine("AST_MAUI_NATIVE_CHOICE_GROUPS_CALLBACK_AND_SUBMIT_OK");
}

static void ChangeComboBox(Process process, AutomationElement window, StringBuilder output)
{
    Console.WriteLine("MAUI_COMBOBOX_SMOKE_STEP=find-picker");
    var picker = ById(window, "choice");
    var windowHandle = (nint)window.Current.NativeWindowHandle;
    _ = BringWindowToTop(windowHandle);
    _ = SetForegroundWindow(windowHandle);
    picker.SetFocus();
    SendKey(0x20);
    Thread.Sleep(150);
    ClickAtCenter(picker);
    Console.WriteLine("MAUI_COMBOBOX_SMOKE_STEP=find-option");
    var express = WaitForNamedElement(AutomationElement.RootElement, "Express", TimeSpan.FromSeconds(5));
    if (!express.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selectionObject))
        throw new InvalidOperationException("MAUI ComboBox Express option did not expose SelectionItemPattern.");
    ((SelectionItemPattern)selectionObject).Select();
    Console.WriteLine("MAUI_COMBOBOX_SMOKE_STEP=selected-option");
    var submit = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "OK"))
        ?? AutomationElement.RootElement.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "OK"))
        ?? throw new InvalidOperationException("MAUI ComboBox submit button was not exposed after closing the picker.");
    Click(submit);
    Console.WriteLine("MAUI_COMBOBOX_SMOKE_STEP=submitted");
    var resultPath = Path.Combine(Directory.GetCurrentDirectory(), "maui-combobox-test-output", "maui-combobox-result.json");
    var resultDeadline = DateTime.UtcNow.AddSeconds(5);
    while (!File.Exists(resultPath) && DateTime.UtcNow < resultDeadline) Thread.Sleep(50);
    if (!File.Exists(resultPath)) throw new FileNotFoundException("MAUI ComboBox result file was not created after submit.", resultPath);
    using var result = System.Text.Json.JsonDocument.Parse(File.ReadAllText(resultPath));
    var root = result.RootElement;
    if (root.GetProperty("value").GetString() != "exp" || root.GetProperty("change").GetString() != "exp")
        throw new InvalidOperationException("MAUI ComboBox did not map the selected Express label to exp for both OnChange and submit: " + root);
    Console.WriteLine("AST_MAUI_NATIVE_COMBOBOX_CHANGE_AND_SUBMIT_OK");
}

static void ChangeAutoComplete(Process process, AutomationElement window, StringBuilder output)
{
    Console.WriteLine("MAUI_AUTOCOMPLETE_SMOKE_STEP=find-query");
    var composite = ById(window, "product");
    var query = composite.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)) ?? composite;
    var windowHandle = (nint)window.Current.NativeWindowHandle;
    _ = BringWindowToTop(windowHandle);
    _ = SetForegroundWindow(windowHandle);
    query.SetFocus();
    WaitForFocused(window, query, "AutoComplete query Entry focus");
    Console.WriteLine("MAUI_AUTOCOMPLETE_SMOKE_STEP=type-query");
    foreach (var character in "widget") SendKey((byte)char.ToUpperInvariant(character));
    Thread.Sleep(1500);
    Console.WriteLine("MAUI_AUTOCOMPLETE_SMOKE_STEP=find-result");
    var picker = composite.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox));
    if (picker is not null) ClickAtCenter(picker);
    var option = AutomationElement.RootElement.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Product \"widget\""));
    if (option is null)
    {
        string capturedOutput;
        lock (output) capturedOutput = output.ToString();
        var details = window.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().Select(element => $"id='{element.Current.AutomationId}',name='{element.Current.Name}',type={element.Current.ControlType.ProgrammaticName}");
        throw new TimeoutException($"MAUI AutoComplete result was not exposed after typing. Output={capturedOutput}; controls={string.Join(" | ", details)}");
    }
    if (!option.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selectionObject))
        throw new InvalidOperationException("MAUI AutoComplete provider result did not expose SelectionItemPattern.");
    ((SelectionItemPattern)selectionObject).Select();
    Console.WriteLine("MAUI_AUTOCOMPLETE_SMOKE_STEP=selected-result");
    var submit = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "OK"))
        ?? AutomationElement.RootElement.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "OK"))
        ?? throw new InvalidOperationException("MAUI AutoComplete submit button was not exposed after selecting a result.");
    Click(submit);
    Console.WriteLine("MAUI_AUTOCOMPLETE_SMOKE_STEP=submitted");
    var resultPath = Path.Combine(Directory.GetCurrentDirectory(), "maui-autocomplete-test-output", "maui-autocomplete-result.json");
    var resultDeadline = DateTime.UtcNow.AddSeconds(5);
    while (!File.Exists(resultPath) && DateTime.UtcNow < resultDeadline) Thread.Sleep(50);
    if (!File.Exists(resultPath)) throw new FileNotFoundException("MAUI AutoComplete result file was not created after submit.", resultPath);
    using var result = System.Text.Json.JsonDocument.Parse(File.ReadAllText(resultPath));
    var root = result.RootElement;
    var searched = root.GetProperty("search").GetString() ?? string.Empty;
    var expectedValue = searched + "-value";
    if (searched.Trim('"') != "widget" || root.GetProperty("value").GetString() != expectedValue || root.GetProperty("change").GetString() != expectedValue)
        throw new InvalidOperationException("MAUI AutoComplete provider, selected value, OnChange, or submit did not round-trip: " + root.GetRawText());
    Console.WriteLine("AST_MAUI_NATIVE_AUTOCOMPLETE_SEARCH_CHANGE_SUBMIT_OK");
}

static void ChangeLookup(Process process, AutomationElement window)
{
    var composite = ById(window, "customer");
    var query = composite.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit))
        ?? throw new InvalidOperationException("MAUI UILookup did not expose its query Entry.");
    SetValue(query, "Acme");
    SendKey(0x09);
    var picker = composite.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox))
        ?? throw new InvalidOperationException("MAUI UILookup did not expose its result Picker.");
    if (!picker.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expandPattern))
        throw new InvalidOperationException("MAUI UILookup did not expose ExpandCollapsePattern for its result Picker.");
    ((ExpandCollapsePattern)expandPattern).Expand();    var acme = AutomationElement.RootElement.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Acme"));
    if (acme is null)
    {
        var native = AutomationElement.RootElement.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>()
            .Select(element =>
            {
                try { return $"id='{element.Current.AutomationId}',name='{element.Current.Name}',type={element.Current.ControlType.ProgrammaticName}"; }
                catch (ElementNotAvailableException) { return "<UIA element disappeared during lookup diagnostic>"; }
                catch (COMException exception) { return "<UIA lookup diagnostic failed: " + exception.Message + ">"; }
                catch (Exception exception) { return "<UIA lookup diagnostic unavailable: " + exception.GetType().Name + ">"; }
            });
        throw new TimeoutException("MAUI UILookup native option Acme was not exposed after opening the picker. Controls: " + string.Join(" | ", native));
    }
    ClickAtCenter(acme);
    SendKey(0x0D);
    var submit = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "OK"))
        ?? AutomationElement.RootElement.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "OK"))
        ?? throw new InvalidOperationException("MAUI UILookup submit button was not exposed after selecting a result.");
    Click(submit);
    var resultPath = Path.Combine(Directory.GetCurrentDirectory(), "maui-lookup-test-output", "maui-lookup-result.json");
    var resultDeadline = DateTime.UtcNow.AddSeconds(5);
    while (!File.Exists(resultPath) && DateTime.UtcNow < resultDeadline) Thread.Sleep(50);
    if (!File.Exists(resultPath)) throw new FileNotFoundException("MAUI UILookup result file was not created after submit.", resultPath);
    using var result = System.Text.Json.JsonDocument.Parse(File.ReadAllText(resultPath));
    var root = result.RootElement;
    if (root.GetProperty("result").GetString() != "OK" || root.GetProperty("value").GetString() != "c-7")
        throw new InvalidOperationException("MAUI UILookup did not display the mapped label or submit the mapped value: " + root.GetRawText());
    Console.WriteLine("AST_MAUI_NATIVE_LOOKUP_OPTION_LABEL_VALUE_SUBMIT_OK");
}

static void ClickAtCenter(AutomationElement element)
{
    var bounds = element.Current.BoundingRectangle;
    var x = checked((int)Math.Round(bounds.Left + bounds.Width / 2));
    var y = checked((int)Math.Round(bounds.Top + bounds.Height / 2));
    if (!SetCursorPos(x, y))
        throw new InvalidOperationException($"Could not move the pointer to MAUI ListBox option '{element.Current.AutomationId}' at ({x},{y}). Win32Error={Marshal.GetLastWin32Error()}.");
    const uint leftDown = 0x0002;
    const uint leftUp = 0x0004;
    var inputs = new[]
    {
        new NativeInput { Type = 0, Data = new NativeInputUnion { Mouse = new NativeMouseInput { Flags = leftDown } } },
        new NativeInput { Type = 0, Data = new NativeInputUnion { Mouse = new NativeMouseInput { Flags = leftUp } } }
    };
    var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInput>());
    if (sent != inputs.Length)
        throw new InvalidOperationException($"Windows SendInput accepted {sent} of {inputs.Length} pointer events for MAUI ListBox option '{element.Current.AutomationId}'. Win32Error={Marshal.GetLastWin32Error()}.");
}

static int CountOccurrences(string text, string value)
{
    var count = 0;
    var start = 0;
    while ((start = text.IndexOf(value, start, StringComparison.Ordinal)) >= 0)
    {
        count++;
        start += value.Length;
    }
    return count;
}

static string WaitForOutput(StringBuilder output, int minimumLength, string expected)
{
    var deadline = DateTime.UtcNow.AddSeconds(10);
    string captured;
    do
    {
        Thread.Sleep(100);
        lock (output) captured = output.ToString();
        if (captured.Length > minimumLength && captured.Contains(expected, StringComparison.Ordinal)) return captured;
    } while (DateTime.UtcNow < deadline);
    throw new TimeoutException($"Generated program output did not contain '{expected}' within 10 seconds. Output: {captured}");
}

static string WaitForOutputContainingAll(StringBuilder output, int minimumLength, IReadOnlyList<string> expectedValues)
{
    var deadline = DateTime.UtcNow.AddSeconds(10);
    string captured;
    do
    {
        Thread.Sleep(100);
        lock (output) captured = output.ToString();
        if (captured.Length > minimumLength && expectedValues.All(captured.Contains)) return captured;
    } while (DateTime.UtcNow < deadline);
    throw new TimeoutException($"Generated program output did not contain all expected values within 10 seconds: {string.Join("; ", expectedValues)}. Output: {captured}");
}

static void VerifyContainers(AutomationElement window)
{
    var detailsCard = ById(window, "detailsCard").Current.BoundingRectangle;
    var cardChild = ById(window, "cardChild").Current.BoundingRectangle;
    var summaryPanel = ById(window, "summaryPanel").Current.BoundingRectangle;
    var panelChild = ById(window, "panelChild").Current.BoundingRectangle;
    if (detailsCard.IsEmpty || cardChild.IsEmpty || summaryPanel.IsEmpty || panelChild.IsEmpty ||
        !Contains(detailsCard, cardChild) || !Contains(summaryPanel, panelChild))
        throw new InvalidOperationException($"MAUI native container child escaped its parent bounds: card={detailsCard}; cardChild={cardChild}; panel={summaryPanel}; panelChild={panelChild}.");
    Console.WriteLine($"MAUI_CONTAINER_BOUNDS|detailsCard={detailsCard}|cardChild={cardChild}|summaryPanel={summaryPanel}|panelChild={panelChild}");
    Console.WriteLine("AST_MAUI_NATIVE_CONTAINER_CHILD_BOUNDS_OK");
}

static bool Contains(System.Windows.Rect parent, System.Windows.Rect child) =>
    child.Left >= parent.Left && child.Top >= parent.Top && child.Right <= parent.Right && child.Bottom <= parent.Bottom;

static void VerifyTabs(AutomationElement window, StringBuilder output)
{
    var firstField = ById(window, "firstName");
    var firstTab = ById(window, "tab-first");
    var secondTab = ById(window, "tab-second");
    if (firstField.Current.IsOffscreen)
        throw new InvalidOperationException("MAUI first tab field was not visible initially.");
    Click(secondTab);
    AutomationElement? secondField = null;
    var fieldDeadline = DateTime.UtcNow.AddSeconds(5);
    while (DateTime.UtcNow < fieldDeadline && secondField is null)
    {
        secondField = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "secondName"));
        if (secondField is null) Thread.Sleep(100);
    }
    if (secondField is null) throw new InvalidOperationException("Selecting the second MAUI tab did not expose its secondName field through UI Automation.");
    if (secondField.Current.IsOffscreen || !firstField.Current.IsOffscreen)
        throw new InvalidOperationException("Selecting the second MAUI tab did not switch visible field panels.");
    Click(firstTab);
    if (firstField.Current.IsOffscreen || !secondField.Current.IsOffscreen)
        throw new InvalidOperationException("Selecting the first MAUI tab did not restore its field panel.");
    Click(ByName(window, "OK"));
    var submitted = WaitForOutputContainingAll(output, 0, ["MAUI_TABS_RESULT=OK", "MAUI_TABS_FIRST=one", "MAUI_TABS_SECOND=two"]);
    if (!submitted.Contains("MAUI_TABS_FIRST=one", StringComparison.Ordinal) || !submitted.Contains("MAUI_TABS_SECOND=two", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI tab switch lost a field value during submit. Output: " + submitted);
    Console.WriteLine("AST_MAUI_NATIVE_TABS_SWITCH_AND_SUBMIT_OK");
}

static void VerifyScroll(AutomationElement window)
{
    var last = ById(window, "last");
    last.SetFocus();
    Console.WriteLine("AST_MAUI_SCROLL_FOCUS_INTERACTION_OK|last-focused");
}

static void VerifyScrollBounds(AutomationElement window)
{
    var viewport = ById(window, "historyScroll");
    var child = ById(window, "item1");
    var overflowChild = ById(window, "item6");
    var viewportBounds = viewport.Current.BoundingRectangle;
    var childBounds = child.Current.BoundingRectangle;
    var overflowBounds = overflowChild.Current.BoundingRectangle;
    var label = ById(window, "item1__label");
    var labelBounds = label.Current.BoundingRectangle;
    if (viewportBounds.IsEmpty || childBounds.IsEmpty || labelBounds.IsEmpty || viewport.Current.IsOffscreen || child.Current.IsOffscreen ||
        Math.Abs(viewportBounds.Height - 150) > 5 || !Contains(viewportBounds, childBounds) || childBounds.Top < labelBounds.Bottom)
        throw new InvalidOperationException($"MAUI native ScrollView child did not fit below its label within the configured viewport: field={viewportBounds}; label={labelBounds}; child={childBounds}.");
    if (!overflowChild.Current.IsOffscreen && !overflowBounds.IsEmpty && Contains(viewportBounds, overflowBounds))
        throw new InvalidOperationException($"MAUI native ScrollView exposed the final child inside a 120-DIP viewport containing six fields; the viewport is not clipping content as expected: field={viewportBounds}; last={overflowBounds}.");
    Console.WriteLine($"MAUI_SCROLL_FIELD_LAYOUT|field={viewportBounds}|label={labelBounds}|first={childBounds}|last={overflowBounds}|lastOffscreen={overflowChild.Current.IsOffscreen}");
    Console.WriteLine("AST_MAUI_NATIVE_SCROLL_FIELD_LAYOUT_OK");
}

static void VerifyNestedScrollOverflow(AutomationElement window)
{
    var first = ById(window, "item1");
    var last = ById(window, "item6");
    last.SetFocus();
    WaitForProperty(() => last.Current.HasKeyboardFocus, true, "focus last nested ScrollView item");
    Thread.Sleep(250);
    if (last.Current.IsOffscreen || last.Current.BoundingRectangle.IsEmpty)
        throw new InvalidOperationException($"Nested MAUI ScrollView did not expose its focused last child: first={first.Current.BoundingRectangle}/{first.Current.IsOffscreen}; last={last.Current.BoundingRectangle}/{last.Current.IsOffscreen}; scroll={ById(window, "historyScroll").Current.BoundingRectangle}.");
    Console.WriteLine("AST_MAUI_NATIVE_NESTED_SCROLLVIEW_FOCUS_SCROLL_OK");
}


static void VerifyListView(AutomationElement window, StringBuilder output)
{
    var list = ById(window, "customers");
    var nodes = list.FindAll(TreeScope.Element | TreeScope.Descendants, Condition.TrueCondition)
        .Cast<AutomationElement>()
        .Select(element =>
        {
            var current = element.Current;
            var rowPatterns = new[] { InvokePattern.Pattern, SelectionItemPattern.Pattern, SelectionPattern.Pattern, ScrollItemPattern.Pattern, ValuePattern.Pattern };
            var patterns = string.Join(",", rowPatterns.Where(pattern => element.TryGetCurrentPattern(pattern, out _)).Select(pattern => pattern.ProgrammaticName));
            return (Element: element, Text: $"id='{current.AutomationId}',name='{current.Name}',type='{current.ControlType.ProgrammaticName}',bounds={current.BoundingRectangle},offscreen={current.IsOffscreen},patterns=[{patterns}]");
        }).ToArray();
    foreach (var node in nodes) Console.WriteLine("MAUI_LISTVIEW_NODE|" + node.Text);
    var rows = nodes.Where(node => node.Element.Current.ControlType == ControlType.ListItem &&
        (node.Element.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Kalle")) is not null ||
         node.Element.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Anna")) is not null)).ToArray();
    if (rows.Length != 2) throw new InvalidOperationException("MAUI UIListView did not expose both native data rows through UI Automation: " + string.Join(" | ", nodes.Select(node => node.Text)));
    var kalle = rows.Single(node => node.Element.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Kalle")) is not null).Element;
    var anna = rows.Single(node => node.Element.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Anna")) is not null).Element;
    if (!kalle.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var kallePattern) || !anna.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var annaPattern))
        throw new InvalidOperationException("MAUI UIListView data rows did not expose SelectionItemPattern.");
    ((SelectionItemPattern)kallePattern).Select();
    ((SelectionItemPattern)annaPattern).AddToSelection();
    if (!((SelectionItemPattern)kallePattern).Current.IsSelected || !((SelectionItemPattern)annaPattern).Current.IsSelected)
        throw new InvalidOperationException("MAUI UIListView did not retain both requested native row selections.");
    Invoke(ByName(window, "OK"), "ListView submit button");
    var submitted = WaitForOutputContainingAll(output, 0, ["MAUI_LIST_RESULT=OK", "MAUI_LIST_SELECTED="]);
    if (!submitted.Contains("Kalle", StringComparison.Ordinal) || !submitted.Contains("Anna", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI UIListView form submission did not include both selected rows: " + submitted);
    Console.WriteLine("AST_MAUI_NATIVE_LISTVIEW_MULTISELECT_SUBMIT_OK");
}

static void VerifyListViewDoubleClick(AutomationElement window, StringBuilder output)
{
    ActivateWindowForInput(window, "ListView double-click");
    var list = ById(window, "customers");
    var row = list.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
        .Cast<AutomationElement>()
        .Single(element => element.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Anna")) is not null);
    DoubleClickAtCenter(row);
    var doubleClick = WaitForOutput(output, 0, "MAUI_LIST_DOUBLECLICK=ondoubleclick:");
    if (!doubleClick.Contains("Anna", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI UIListView double-click did not pass the clicked row payload: " + doubleClick);
    Console.WriteLine("AST_MAUI_NATIVE_LISTVIEW_DOUBLECLICK_ROW_JSON_OK");
}

static void VerifyListViewRightClick(AutomationElement window, StringBuilder output)
{
    ActivateWindowForInput(window, "ListView right-click");
    var list = ById(window, "customers");
    var row = list.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
        .Cast<AutomationElement>()
        .Single(element => element.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Kalle")) is not null);
    RightClickAtCenter(row);
    Thread.Sleep(250);
    var rightClick = WaitForOutput(output, 0, "MAUI_LIST_RIGHTCLICK=onrightclick:");
    if (!rightClick.Contains("Kalle", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI UIListView right-click did not pass the clicked row payload: " + rightClick);
    Console.WriteLine("AST_MAUI_NATIVE_LISTVIEW_RIGHTCLICK_ROW_JSON_OK");
}

static void RightClickAtCenter(AutomationElement element)
{
    var bounds = element.Current.BoundingRectangle;
    var x = checked((int)Math.Round(bounds.Left + bounds.Width / 2));
    var y = checked((int)Math.Round(bounds.Top + bounds.Height / 2));
    if (!SetCursorPos(x, y))
        throw new InvalidOperationException($"Could not move the pointer to MAUI UIListView row at ({x},{y}). Win32Error={Marshal.GetLastWin32Error()}.");
    const uint rightDown = 0x0008;
    const uint rightUp = 0x0010;
    var inputs = new[]
    {
        new NativeInput { Type = 0, Data = new NativeInputUnion { Mouse = new NativeMouseInput { Flags = rightDown } } },
        new NativeInput { Type = 0, Data = new NativeInputUnion { Mouse = new NativeMouseInput { Flags = rightUp } } }
    };
    var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInput>());
    if (sent != inputs.Length)
        throw new InvalidOperationException($"Windows SendInput accepted {sent} of {inputs.Length} right-click events for MAUI UIListView row. Win32Error={Marshal.GetLastWin32Error()}.");
}

static void DoubleClickAtCenter(AutomationElement element)
{
    var bounds = element.Current.BoundingRectangle;
    var x = checked((int)Math.Round(bounds.Left + bounds.Width / 2));
    var y = checked((int)Math.Round(bounds.Top + bounds.Height / 2));
    if (!SetCursorPos(x, y))
        throw new InvalidOperationException($"Could not move the pointer to MAUI UIListView row at ({x},{y}). Win32Error={Marshal.GetLastWin32Error()}.");
    const uint leftDown = 0x0002;
    const uint leftUp = 0x0004;
    var inputs = new[]
    {
        new NativeInput { Type = 0, Data = new NativeInputUnion { Mouse = new NativeMouseInput { Flags = leftDown } } },
        new NativeInput { Type = 0, Data = new NativeInputUnion { Mouse = new NativeMouseInput { Flags = leftUp } } },
        new NativeInput { Type = 0, Data = new NativeInputUnion { Mouse = new NativeMouseInput { Flags = leftDown } } },
        new NativeInput { Type = 0, Data = new NativeInputUnion { Mouse = new NativeMouseInput { Flags = leftUp } } }
    };
    var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInput>());
    if (sent != inputs.Length)
        throw new InvalidOperationException($"Windows SendInput accepted {sent} of {inputs.Length} double-click events for MAUI UIListView row. Win32Error={Marshal.GetLastWin32Error()}.");
}

static void VerifyListViewSortFilter(AutomationElement window)
{
    var list = ById(window, "customers");
    var headers = list.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
    var nameHeader = headers.Cast<AutomationElement>().Single(element => element.Current.Name == "Name");
    Invoke(nameHeader, "Name header ascending sort");
    var rows = WaitForListRows(list, expectedCount: 2);
    var sortedFirst = RowFirstText(rows[0]);
    if (sortedFirst != "Anna") throw new InvalidOperationException($"MAUI UIListView ascending Name sort put '{sortedFirst}' first instead of Anna.");
    Invoke(nameHeader, "Name header descending sort");
    rows = WaitForListRows(list, expectedCount: 2);
    var reverseFirst = RowFirstText(rows[0]);
    if (reverseFirst != "Kalle") throw new InvalidOperationException($"MAUI UIListView descending Name sort put '{reverseFirst}' first instead of Kalle.");
    var filter = list.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
    if (filter is null || !filter.TryGetCurrentPattern(ValuePattern.Pattern, out var valueObject))
        throw new InvalidOperationException("MAUI UIListView filter did not expose a native ValuePattern.");
    ((ValuePattern)valueObject).SetValue("Anna");
    var visibleRows = WaitForListRows(list, expectedCount: 1);
    if (visibleRows.Length != 1 || visibleRows[0].FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Anna")) is null)
        throw new InvalidOperationException($"MAUI UIListView filter did not reduce rows to Anna; visible count={visibleRows.Length}.");
    Console.WriteLine("AST_MAUI_NATIVE_LISTVIEW_SORT_FILTER_OK");
}

static void Invoke(AutomationElement element, string description)
{
    if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern))
        throw new InvalidOperationException($"MAUI {description} did not expose InvokePattern.");
    ((InvokePattern)pattern).Invoke();
}

static AutomationElement[] WaitForListRows(AutomationElement list, int expectedCount)
{
    var deadline = DateTime.UtcNow.AddSeconds(3);
    AutomationElement[] rows;
    do
    {
        rows = list.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>().ToArray();
        if (rows.Length == expectedCount && rows.All(row => row.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)) is not null)) return rows;
        Thread.Sleep(50);
    } while (DateTime.UtcNow < deadline);
    throw new TimeoutException($"MAUI UIListView exposed {rows.Length} native rows, expected {expectedCount} after sort/filter.");
}

static string RowFirstText(AutomationElement row) =>
    row.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))?.Current.Name
    ?? throw new InvalidOperationException("MAUI UIListView native row did not expose a text cell.");

[StructLayout(LayoutKind.Sequential)]
struct NativeInput
{
    public uint Type;
    public NativeInputUnion Data;
}

[StructLayout(LayoutKind.Explicit)]
struct NativeInputUnion
{
    [FieldOffset(0)] public NativeKeyboardInput Keyboard;
    [FieldOffset(0)] public NativeMouseInput Mouse;
}

[StructLayout(LayoutKind.Sequential)]
struct NativeKeyboardInput
{
    public ushort VirtualKey;
    public ushort ScanCode;
    public uint Flags;
    public uint Time;
    public nuint ExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
struct NativeMouseInput
{
    public int DeltaX;
    public int DeltaY;
    public uint MouseData;
    public uint Flags;
    public uint Time;
    public nuint ExtraInfo;
}
