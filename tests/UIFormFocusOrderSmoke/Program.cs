using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

var sourcePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
var source = File.ReadAllText(sourcePath);
const string signature = "private IReadOnlyList<XPScriptUIField> OrderedFocusableFields() => _fields";
var start = source.IndexOf(signature, StringComparison.Ordinal);
var expressionStart = start < 0 ? -1 : source.IndexOf("=>", start, StringComparison.Ordinal) + 2;
var expressionEnd = expressionStart < 2 ? -1 : source.IndexOf(".ToArray();", expressionStart, StringComparison.Ordinal);
if (start < 0 || expressionStart < 2 || expressionEnd < 0)
    throw new InvalidOperationException("Shared UIForm focus-order helper was not found or did not close.");

var focusExpression = source[expressionStart..(expressionEnd + ".ToArray();".Length)];
var probeSource = "using System; using System.Linq; using System.Collections.Generic; " +
    "public sealed record RuntimeField(string Name, bool Enabled, bool Focusable, bool IsTabStop, bool AccessibilityHidden, int TabIndex); " +
    "public static class Probe { private static readonly List<RuntimeField> _fields = new(); " +
    "private static IReadOnlyList<RuntimeField> OrderedFocusableFields() => " + focusExpression +
    " public static string Verify() { _fields.AddRange(new[]{new RuntimeField(\"first\",true,true,true,false,0)," +
    "new RuntimeField(\"disabled\",false,true,true,false,1),new RuntimeField(\"last\",true,true,true,false,2)," +
    "new RuntimeField(\"tieAnchor\",true,true,true,false,3),new RuntimeField(\"insertedAfterTieAnchor\",true,true,true,false,3)}); " +
    "var result=OrderedFocusableFields().Select(field=>field.Name).ToArray(); " +
    "if(!result.SequenceEqual(new[]{\"first\",\"last\",\"tieAnchor\",\"insertedAfterTieAnchor\"})) throw new Exception(\"UIForm tab order included a disabled field or moved an inserted equal-TabIndex field: \"+string.Join(\"|\",result)); " +
    "return \"UIFORM_DISABLED_FIELD_TAB_SKIP_AND_EQUAL_TABINDEX_INSERT_ORDER_OK\"; } }";
var syntax = CSharpSyntaxTree.ParseText(probeSource);
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
var compilation = CSharpCompilation.Create("UIFormFocusOrderProbe", [syntax], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using var image = new MemoryStream();
var emitted = compilation.Emit(image);
if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
var marker = (string)Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
Console.WriteLine(marker);

var mauiSourcePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
var mauiSource = File.ReadAllText(mauiSourcePath);
foreach (var contract in new[]
{
    "nativeElement.TabIndex = focusProperties.TabIndex;",
    "nativeButton.IsTabStop = focusProperties.Focusable && focusProperties.IsTabStop && !focusProperties.AccessibilityHidden;",
    "state.ButtonFocusProperties.TryGetValue(button.Name, out var focus)",
    "ApplyButtonFocusProperties(view, focusProperties, accessibleNameValue, accessibleDescriptionValue, accessibleHelpTextValue);",
    "button.AccessibilityHidden, button.TabIndex",
    "if (button.Handler is null && !ButtonFocusHandlers.TryGetValue(button, out _))",
    "ApplyButtonHotKey(action, button.HotKey);",
    "nativeButton.KeyboardAccelerators.Add(accelerator);",
    "button.SendClicked();"
})
    if (!mauiSource.Contains(contract, StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI button focus/shortcut contract is missing: " + contract);

Console.WriteLine("MAUI_BUTTON_TABINDEX_HOTKEY_WIRING_OK");
