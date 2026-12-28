using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

if (args.Length != 1) throw new ArgumentException("Usage: MauiWindowsScrollFocusSmoke <Generated.exe>");
var executable = Path.GetFullPath(args[0]);
if (!File.Exists(executable)) throw new FileNotFoundException("Generated MAUI fixture executable was not found.", executable);
using var process = Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true })
    ?? throw new InvalidOperationException("Could not start generated MAUI fixture.");
try
{
    var deadline = DateTime.UtcNow.AddSeconds(30);
    AutomationElement? window = null;
    AutomationElement? rootWindow = null;
    while (DateTime.UtcNow < deadline && !process.HasExited)
    {
        var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
            new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id));
        if (windows.Count > 0) rootWindow = windows[0];
        foreach (AutomationElement candidate in windows)
        {
            if (candidate.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.NameProperty, "Name")) is not null)
            {
                window = candidate;
                break;
            }
        }
        if (window is not null) break;
        Thread.Sleep(150);
    }
    if (window is null)
    {
        if (rootWindow is not null)
            foreach (AutomationElement element in rootWindow.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                Console.WriteLine($"UIA_TIMEOUT|{element.Current.ControlType.ProgrammaticName}|{element.Current.AutomationId}|{element.Current.Name}");
        throw new TimeoutException("Generated MAUI fixture did not open a form window exposing the name label within 30 seconds.");
    }

    var labels = window.FindAll(TreeScope.Descendants,
        new PropertyCondition(AutomationElement.NameProperty, "Name"));
    var editor = window.FindFirst(TreeScope.Descendants,
        new PropertyCondition(AutomationElement.AutomationIdProperty, "name"));
    if (labels.Count != 1 || editor is null) throw new InvalidOperationException("MAUI fixture did not expose the expected name label and editor.");
    var labelRect = labels[0].Current.BoundingRectangle;
    var editorRect = editor.Current.BoundingRectangle;
    if (labelRect.IsEmpty || editorRect.IsEmpty || editorRect.Top < labelRect.Bottom - 1)
        throw new InvalidOperationException($"MAUI label/editor overlap: label={labelRect}, editor={editorRect}.");
    var fieldNames = new[] { "name", "password", "notes", "emailAddress", "website", "phone", "richNotes", "enabled", "notifications", "age", "rating", "billingMonth", "meetingDate", "startTime", "startsAt", "priority", "tags", "delivery", "alerts", "location" };
    var visibleLabels = 0;
    foreach (var fieldName in fieldNames)
    {
        var fieldLabel = window.FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, fieldName + "__label"));
        var fieldEditor = window.FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, fieldName));
        if (fieldLabel is null || fieldEditor is null) continue;
        var fieldLabelRect = fieldLabel.Current.BoundingRectangle;
        var fieldEditorRect = fieldEditor.Current.BoundingRectangle;
        if (fieldLabelRect.IsEmpty || fieldEditorRect.IsEmpty) continue;
        if (fieldEditorRect.Top < fieldLabelRect.Bottom - 1)
            throw new InvalidOperationException($"MAUI label/editor overlap for {fieldName}: label={fieldLabelRect}, editor={fieldEditorRect}.");
        visibleLabels++;
    }
    if (visibleLabels < 5) throw new InvalidOperationException($"Expected at least five rendered label/editor pairs, found {visibleLabels}.");    Console.WriteLine($"AST_MAUI_NATIVE_LABEL_LAYOUT_OK|visible={visibleLabels}|firstGap={editorRect.Top - labelRect.Bottom:0.0}");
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
