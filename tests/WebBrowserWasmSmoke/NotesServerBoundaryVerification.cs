using System.Runtime.CompilerServices;
using XPScript.Web.Compiler;

internal static class NotesServerBoundaryVerification
{
    [ModuleInitializer]
    internal static void Verify()
    {
        var root = Path.Combine(Path.GetTempPath(), "xps-wasm-notes-boundary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            VerifyRejected(root, "unannotated-notes.xps", """
[Platform:browser-wasm]

Function ReadServerName() As String
    Dim session As New NotesSession
    ReadServerName = session.ServerName
End Function

Sub Main()
    Print ReadServerName()
End Sub
""", "Notes runtime state", "ReadServerName", "Client");

            VerifyRejected(root, "unannotated-xpnotes-http.xps", """
[Platform:browser-wasm]

Function ReadServerValue() As String
    Dim request As New XPNotesHTTPRequest
    ReadServerValue = "server"
End Function

Sub Main()
    Print ReadServerValue()
End Sub
""", "Notes runtime state", "ReadServerValue", "Client");

            VerifyRejected(root, "module-notes.xps", """
[Platform:browser-wasm]

Dim session As NotesSession

Sub Main()
    Print "browser"
End Sub
""", "module-level state", "Notes", "Module");

            VerifyStructuredRejected(root, "class-method-notes.xps", """
[Platform:browser-wasm]

Class Customer
    Public Function ReadServerName() As String
        Dim session As New NotesSession
        ReadServerName = session.ServerName
    End Function
End Class

Sub Main()
    Print "browser"
End Sub
""", "ReadServerName", "ClassMethod", "XPS3002", "execution-context");

            VerifyRejected(root, "invalid-spinner-delay.xps", """
[Platform:browser-wasm]

[ServerSide(SpinnerDelay=-1)]
Function ReadServerName() As String
    Dim session As New NotesSession
    ReadServerName = session.ServerName
End Function

Sub Main()
    Print ReadServerName()
End Sub
""", "Invalid [ServerSide] syntax");

            VerifyRejected(root, "unknown-server-side-option.xps", """
[Platform:browser-wasm]

[ServerSide(Delay=1000)]
Function ReadServerName() As String
    Dim session As New NotesSession
    ReadServerName = session.ServerName
End Function

Sub Main()
    Print ReadServerName()
End Sub
""", "Invalid [ServerSide] syntax");

            VerifyRejected(root, "duplicate-server-side-directive.xps", """
[Platform:browser-wasm]

[ServerSide]
[ServerSide]
Function ReadServerName() As String
    ReadServerName = "server"
End Function

Sub Main()
    Print ReadServerName()
End Sub
""", "may only be declared once");

            VerifyStructuredRejected(root, "entry-server-side.xps", """
[Platform:browser-wasm]

[ServerSide]
Sub Main()
    Print "server"
End Sub
""", "Main", "BrowserEntryPoint", "XPS3002", "execution-context");

            VerifyStructuredRejected(root, "nonserializable-server-side.xps", """
[Platform:browser-wasm]

[ServerSide]
Function ReadValue(value As UIForm) As String
    ReadValue = "server"
End Function

Sub Main()
    Print ReadValue(New UIForm("browser"))
End Sub
""", "ReadValue.value", "ServerSide", "XPS2003", "type");

            VerifyAccepted(root, "spinner-delay-zero.xps", """
[Platform:browser-wasm]

[ServerSide(SpinnerDelay=0)]
Function ReadServerName() As String
    Dim session As New NotesSession
    ReadServerName = session.ServerName
End Function

Sub Main()
    Print ReadServerName()
End Sub
""");

            VerifyAccepted(root, "spinner-delay-custom.xps", """
[Platform:browser-wasm]

[ServerSide(SpinnerDelay=1000)]
Function ReadServerName() As String
    Dim session As New NotesSession
    ReadServerName = session.ServerName
End Function

Sub Main()
    Print ReadServerName()
End Sub
""");

            VerifyAccepted(root, "authorization-before-server-side.xps", """
[Platform:browser-wasm]

[Anonymous]
[ServerSide]
Function ReadServerName() As String
    ReadServerName = "server"
End Function

Sub Main()
    Print ReadServerName()
End Sub
""");

            VerifyAccepted(root, "server-side-xpnotes-http.xps", """
[Platform:browser-wasm]

[ServerSide]
Function ReadServerValue() As String
    Dim request As New XPNotesHTTPRequest
    ReadServerValue = "server"
End Function

Sub Main()
    Print ReadServerValue()
End Sub
""");

            VerifyAccepted(root, "server-side-json-compatibility-constructors.xps", """
[Platform:browser-wasm]

[ServerSide]
Function ReadServerValue() As String
    Dim navigator As New XPJSONNavigator("{""name"":""server""}")
    Dim jsonObject As New XPJSONObject
    Dim jsonArray As New XPJSONArray
    Dim jsonElement As New XPJSONElement("name", "server")
    ReadServerValue = "server"
End Function

Sub Main()
    Print ReadServerValue()
End Sub
""");

            VerifyAccepted(root, "runtime-names-in-comments-and-strings.xps", """
[Platform:browser-wasm]

Function ReadBrowserValue() As String
    ' NotesSession XPImage Archive are only comment text here
    ReadBrowserValue = "NotesSession XPImage Archive"
End Function

Sub Main()
    Print ReadBrowserValue()
End Sub
""");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    private static void VerifyRejected(
        string root,
        string fileName,
        string source,
        string expectedMessage,
        string? expectedSymbol = null,
        string? expectedContext = null)
    {
        var path = Path.Combine(root, fileName);
        File.WriteAllText(path, source);
        try
        {
            var unit = new XpsWebCompiler().CompileAsync(path, root).GetAwaiter().GetResult();
            unit.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw new Exception($"Browser-WASM Notes boundary verification unexpectedly compiled {fileName}.");
        }
        catch (XpsWebCompilationException ex) when (
            ex.Message.Contains(expectedMessage, StringComparison.OrdinalIgnoreCase) &&
            ex.Message.Contains("server", StringComparison.OrdinalIgnoreCase))
        {
            if (expectedSymbol is null) return;
            if (ex.DiagnosticCode != "XPS3002" || ex.Category != "execution-context")
                throw new Exception($"{fileName} did not produce structured XPS3002 execution-context metadata.");
            if (!ex.Properties.TryGetValue("symbol", out var symbol) || symbol != expectedSymbol)
                throw new Exception($"{fileName} did not identify the expected offending symbol.");
            if (!ex.Properties.TryGetValue("target", out var target) || target != "browser-wasm")
                throw new Exception($"{fileName} did not identify browser-wasm.");
            if (!ex.Properties.TryGetValue("currentContext", out var currentContext) || currentContext != expectedContext)
                throw new Exception($"{fileName} did not identify the expected current context.");
            if (!ex.Properties.TryGetValue("requiredContext", out var requiredContext) || requiredContext != "ServerSide")
                throw new Exception($"{fileName} did not identify ServerSide as the required context.");
        }
    }

    private static void VerifyStructuredRejected(
        string root,
        string fileName,
        string source,
        string expectedSymbol,
        string expectedContext,
        string expectedCode,
        string expectedCategory)
    {
        var path = Path.Combine(root, fileName);
        File.WriteAllText(path, source);
        try
        {
            var unit = new XpsWebCompiler().CompileAsync(path, root).GetAwaiter().GetResult();
            unit.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw new Exception($"Browser-WASM structured boundary verification unexpectedly compiled {fileName}.");
        }
        catch (XpsWebCompilationException ex)
        {
            if (ex.DiagnosticCode != expectedCode || ex.Category != expectedCategory)
                throw new Exception($"{fileName} produced {ex.DiagnosticCode}/{ex.Category}, expected {expectedCode}/{expectedCategory}.");
            if (!ex.Properties.TryGetValue("symbol", out var symbol) || symbol != expectedSymbol)
                throw new Exception($"{fileName} did not identify {expectedSymbol}.");
            if (!ex.Properties.TryGetValue("target", out var target) || target != "browser-wasm")
                throw new Exception($"{fileName} did not identify browser-wasm.");
            if (!ex.Properties.TryGetValue("currentContext", out var currentContext) || currentContext != expectedContext)
                throw new Exception($"{fileName} did not identify {expectedContext}.");
            if (expectedCode == "XPS3002" &&
                (!ex.Properties.TryGetValue("requiredContext", out var requiredContext) || requiredContext != "ServerSide"))
                throw new Exception($"{fileName} did not identify ServerSide as required context.");
        }
    }

    private static void VerifyAccepted(string root, string fileName, string source)
    {
        var path = Path.Combine(root, fileName);
        File.WriteAllText(path, source);
        var syntax = new XPScript.Compiler.Syntax.DeclarationParser(source).ParseCompilationUnit();
        var options = BrowserWasmServerSideMetadata.ReadAnnotatedProcedureOptions(source, syntax);
        var annotated = BrowserWasmServerSideMetadata.ReadAnnotatedProcedures(source, syntax);
        var planningSource = BrowserWasmServerSideMetadata.InjectPlanningMarkers(source, syntax, annotated);
        var plan = BrowserWasmServerBridgePlan.Create(planningSource, path, options);
        BrowserWasmServerSideMetadata.ValidateExplicitBoundary(plan, annotated);
        if (fileName == "authorization-before-server-side.xps")
        {
            var authorizationSource = BrowserWasmServerSideMetadata.TransformAuthorizationMetadata(source, syntax, annotated);
            var routes = XpsWebSourceTransforms.ParseRouteMetadata(authorizationSource,
                new XPScript.Compiler.Syntax.DeclarationParser(authorizationSource).ParseCompilationUnit());
            if (!options["ReadServerName"].AllowAnonymous || routes.Platform != "browser-wasm" || routes.Routes.Count != 0 ||
                routes.Source.Contains("[ServerSide]", StringComparison.Ordinal) || routes.Source.Contains("[Anonymous]", StringComparison.Ordinal))
                throw new Exception("Browser-WASM authorization and ServerSide metadata leaked into HTTP route parsing.");
        }
        if (fileName == "spinner-delay-custom.xps" &&
            (!options.TryGetValue("ReadServerName", out var serverOptions) || serverOptions.SpinnerDelayMilliseconds != 1000))
            throw new Exception("AST [ServerSide] metadata did not preserve the custom spinner delay.");
        if (fileName == "spinner-delay-zero.xps" &&
            (!options.TryGetValue("ReadServerName", out var zeroOptions) || zeroOptions.SpinnerDelayMilliseconds != 0))
            throw new Exception("AST [ServerSide] metadata did not preserve a zero spinner delay.");
        if (source.Contains("[Authenticated]", StringComparison.Ordinal) || source.Contains("[Role:", StringComparison.Ordinal))
        {
            var cleaned = BrowserWasmServerSideMetadata.TransformAuthorizationMetadata(source, syntax, annotated);
            if (cleaned.Contains("[Authenticated]", StringComparison.Ordinal) || cleaned.Contains("[Role:", StringComparison.Ordinal))
                throw new Exception("AST authorization metadata transform retained bridge-only authorization attributes.");
        }
        if (annotated.Count > 0 && !planningSource.Contains("__XPSCRIPT_SERVERSIDE__ SpinnerDelay=", StringComparison.Ordinal))
            throw new Exception("AST marker insertion missed the server-side procedure.");
    }
}
