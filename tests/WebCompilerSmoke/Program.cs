using XPScript.Web.Compiler;
using XPScript.Web.Runtime;

if (args.Length > 0)
{
    foreach (var input in args)
    {
        var fullPath = Path.GetFullPath(input);
        await using var sampleUnit = await new XpsWebCompiler().CompileAsync(fullPath);
        if (sampleUnit.Routes.Count == 0)
            throw new Exception($"Web sample '{Path.GetFileName(fullPath)}' did not export any routes.");
        Console.WriteLine($"WEB-SAMPLE-COMPILE=OK {Path.GetFileName(fullPath)} routes={sampleUnit.Routes.Count}");
    }
    return;
}

var root = Path.Combine(Path.GetTempPath(), "xps-web-compiler-smoke-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var sourcePath = Path.Combine(root, "index.xps");

var astTransformSource = "Dim payload As Variant\nSub Main()\n    Set payload = New XPJsonObject\nEnd Sub\n";
var astTransformPath = Path.Combine(root, "variant-set.xps");
await File.WriteAllTextAsync(astTransformPath, astTransformSource);
var astTransformOutput = await XPScript.Compiler.AstCompiler.GenerateRestrictedSourceAsync(
    astTransformSource, astTransformPath, Path.Combine(root, "variant-set-out"),
    "browser-wasm", [root]);
if (!astTransformOutput.Contains("Program.payload =", StringComparison.Ordinal) || astTransformOutput.Contains("Set payload =", StringComparison.OrdinalIgnoreCase))
    throw new Exception("AST compilation of a module Variant Set assignment failed.");
if (!XpsWebSourceTransforms.HasEntryPoint("' Sub Main()\nSub Initialize()\nEnd Sub\n", "Initialize"))
    throw new Exception("AST entry-point detection missed Initialize.");
var bindingTransform = "Sub ReadValue([FromRoute] value As String)\nEnd Sub\n";
var boundByVal = XpsWebSourceTransforms.AddByValToBoundRouteParameters(bindingTransform,
    new Dictionary<string, XpsWebRouteDescriptor>(StringComparer.OrdinalIgnoreCase)
    {
        ["ReadValue"] = new("ReadValue", new XpsRoutePolicy(true, new HashSet<string> { "GET" }, [], [], [], []),
            ParameterBindings: [new XpsParameterBinding("value", "Route")])
    });
if (!boundByVal.Contains("[FromRoute] ByVal value As String", StringComparison.Ordinal))
    throw new Exception("AST route binding lowering did not add ByVal to the bound parameter.");
var astBindingSource = "Sub Bind([FromRoute] id As String, [FromQuery] q As String, [FromBody] payload As Variant, [FromHeader:X-Tenant] tenant As String, [FromCookie:\"session-id\"] sid As String)\nEnd Sub\n";
var astBindingProcedure = new XPScript.Compiler.Syntax.DeclarationParser(astBindingSource).ParseCompilationUnit()
    .Declarations.OfType<XPScript.Compiler.Syntax.SubDeclarationSyntax>().Single();
var associatedMetadata = new XPScript.Compiler.Syntax.DeclarationParser("[Get]\n\nSub Attributed()\nEnd Sub\nClass RequestModel\n[Required]\nName As String\nEnd Class\n").ParseCompilationUnit();
var attributedProcedure = associatedMetadata.Declarations.OfType<XPScript.Compiler.Syntax.SubDeclarationSyntax>().Single();
var attributedClass = associatedMetadata.Declarations.OfType<XPScript.Compiler.Syntax.ClassDeclarationSyntax>().Single();
var attributedField = attributedClass.Members.OfType<XPScript.Compiler.Syntax.FieldDeclarationSyntax>().Single();
if (attributedProcedure.Attributes.Count != 1 || attributedProcedure.Attributes[0].Name?.Text != "Get" ||
    attributedField.Attributes.Count != 1 || attributedField.Attributes[0].Name?.Text != "Required")
    throw new Exception("AST attribute ownership did not preserve ordered procedure and field metadata.");
var valuedAttribute = new XPScript.Compiler.Syntax.DeclarationParser("[Route: /api/users/{id}]\nSub GetUser()\nEnd Sub\n").ParseCompilationUnit()
    .Declarations.OfType<XPScript.Compiler.Syntax.SubDeclarationSyntax>().Single().Attributes.Single();
if (valuedAttribute.NameText != "Route" || valuedAttribute.ValueText != "/api/users/{id}")
    throw new Exception("AST generic attribute did not retain its name and route value.");
var extractedBindings = XpsWebSourceTransforms.ExtractParameterBindings(astBindingSource, astBindingProcedure);
if (extractedBindings.Bindings.Count != 5 ||
    !extractedBindings.Bindings.Any(binding => binding.ParameterName == "tenant" && binding.SourceName == "X-Tenant") ||
    !extractedBindings.Bindings.Any(binding => binding.ParameterName == "sid" && binding.SourceName == "session-id") ||
    extractedBindings.Source.Contains("[From", StringComparison.Ordinal))
    throw new Exception("AST parameter binding extraction or source sanitation failed.");
AssertAstBindingFailure("[Get]\nSub Invalid([FromRoute] [FromQuery] id As String)\nEnd Sub\n", "more than one binding attribute");
AssertAstBindingFailure("[Get]\nSub Invalid([FromBody:payload] payload As Variant)\nEnd Sub\n", "FromBody does not accept a source name");
AssertAstBindingFailure("[Get]\nSub Invalid([FromQuery:" + new string('x', 257) + "] value As String)\nEnd Sub\n", "source name is invalid");
var astRouteSource = "[Get]\nSub Read([FromRoute] id As String)\nEnd Sub\n";
var astRouteSyntax = new XPScript.Compiler.Syntax.DeclarationParser(astRouteSource).ParseCompilationUnit();
var astRoute = XpsWebSourceTransforms.ParseRouteMetadata(astRouteSource, astRouteSyntax).Routes["Read"];
if (astRoute.ParameterBindings?.Single().ParameterName != "id" || !astRoute.Policy.Methods.Contains("GET"))
    throw new Exception("AST route metadata did not preserve the route method and parameter binding.");
var astTypedLines = new[]
{
    new XpsWebMetadataLine("opaque attribute text", XpsWebMetadataLineKind.Attribute, "Get"),
    new XpsWebMetadataLine("opaque procedure text", XpsWebMetadataLineKind.Procedure, "FromAst")
};
if (!new XpsWebRouteMetadataParser().ParsePolicyLines(astTypedLines).Routes.ContainsKey("FromAst"))
    throw new Exception("Structured web metadata parsing attempted to rediscover procedure names from source text.");
var astPolicySource = "[Platform:browser-wasm]\n[PreCompile: child.xps]\n[Authenticated]\n[Role:admin]\n[RoutePrefix: /api]\n\n' route docs\n[Get]\n[Route: /users/{id}]\nSub ReadUser([FromRoute] id As String)\nEnd Sub\nClass RequestModel\n[Required]\n[JsonName(\"display-name\")]\nName As String\nEnd Class\n";
var astPolicySyntax = new XPScript.Compiler.Syntax.DeclarationParser(astPolicySource).ParseCompilationUnit();
var astPolicy = XpsWebSourceTransforms.ParseRouteMetadata(astPolicySource, astPolicySyntax);
var readUser = astPolicy.Routes["ReadUser"];
if (astPolicy.Platform != "browser-wasm" || astPolicy.PrecompileTargets.Single() != "child.xps" || readUser.RouteTemplate != "/api/users/{id}" || readUser.Policy.AllowAnonymous ||
    readUser.Policy.RequiredRoles?.Single() != "admin" || readUser.ParameterBindings?.Single().ParameterName != "id" ||
    readUser.ValidationRules?.Single().MemberName != "Name")
    throw new Exception("AST route metadata projection lost platform, prefix, defaults, binding, or field validation metadata.");
if (astPolicy.Source.Contains("[Get]", StringComparison.Ordinal) || astPolicy.Source.Contains("[Route:", StringComparison.Ordinal) ||
    astPolicy.Source.Contains("[FromRoute]", StringComparison.Ordinal) || astPolicy.Source.Contains("[Required]", StringComparison.Ordinal) ||
    !astPolicy.Source.Contains("[JsonName", StringComparison.Ordinal))
    throw new Exception("AST route metadata projection did not sanitize only web-owned attributes.");
Console.WriteLine("WEB_ROUTE_METADATA_AST=OK");
Console.WriteLine("WEB_SOURCE_TRANSFORMS_AST=OK");

var recursivePath = Path.Combine(root, "recursive.xps");
await File.WriteAllTextAsync(recursivePath, "[Get]\nSub Main()\n    First()\nEnd Sub\nSub First()\n    Second()\nEnd Sub\nSub Second()\n    First()\nEnd Sub\n");
try
{
    await using var recursiveUnit = await new XpsWebCompiler().CompileAsync(recursivePath);
    throw new Exception("AST recursion validation accepted a procedure cycle.");
}
catch (XpsWebCompilationException exception) when (exception.Message.Contains("First", StringComparison.Ordinal) && exception.Message.Contains("Second", StringComparison.Ordinal))
{
    Console.WriteLine("WEB_RECURSION_AST_CYCLE_REJECTED");
}

var nonRecursivePath = Path.Combine(root, "nonrecursive.xps");
await File.WriteAllTextAsync(nonRecursivePath, "[Get]\nSub Main()\n    First()\nEnd Sub\nSub First()\n    Dim data As New XPJsonObject\n    Print \"Second()\"\n    ' First()\n    data.Get(\"name\")\nEnd Sub\nSub Second()\nEnd Sub\n");
await using (var nonRecursiveUnit = await new XpsWebCompiler().CompileAsync(nonRecursivePath)) { }
Console.WriteLine("WEB_RECURSION_AST_FALSE_POSITIVES_IGNORED");

await File.WriteAllTextAsync(sourcePath, """
[Anonymous]
[Get]
Sub WebMain()
End Sub

[Anonymous]
[Get]
Sub WebRequestResponseSurface()
    If False Then
        Dim path As String = Request.Path
        Dim query As String = Request.Query("id")
        Dim header As String = Request.Header("X-Test")
        Dim cookie As String = Request.Cookie("session")
        Dim form As String = Request.Form("name")
        Dim bodyText As String = Request.BodyText()
        Dim bodyBytes As Variant = Request.BodyBytes()
        Dim bearer As String = Request.BearerToken
        Response.AppendHeader("X-Test", "ok")
        Call Response.RemoveHeader("X-Old")
        Call Response.SetCookie("session", "value")
        Call Response.DeleteCookie("old")
        Call Response.Json("ok")
        Call Response.OK("ok")
        Call Response.Created("/created", "ok")
        Call Response.NoContent()
        Call Response.Unauthorized()
        Call Response.Forbidden()
        Call Response.BadRequest("bad")
        Call Response.NotFound("missing")
        Call Response.Conflict("conflict")
        Call Response.Problem(400, "Bad Request", "bad")
    End If
End Sub

[Authenticated]
[Post]
[Rule:admin]
[Rule:!blocked]
Sub Save()
End Sub

[Anonymous]
[Get]
Sub Sqlite()
    Dim db As New XPDBSQLite(":memory:")
    Dim parameters As New XPJsonObject
    Call db.Execute("CREATE TABLE values_table (value TEXT NOT NULL)")
    Call parameters.Set("value", "WEB-SQLITE")
    Call db.Execute("INSERT INTO values_table(value) VALUES ($value)", parameters)
    Call Response.Write(CStr(db.Scalar("SELECT value FROM values_table")))
    Call db.Close()
End Sub

[Anonymous]
[Get]
Sub MsSqlCompileOnly()
    If False Then
        Dim db As New XPDbMsSql("Server=localhost;Database=master;Integrated Security=True")
        Call db.Close()
    End If
End Sub

[Anonymous]
[Get]
Sub AiCompileOnly()
    If False Then
        Dim ai As New XPAi("https://api.example.com/v1/chat/completions", "test-key")
        ai.Model = "test-model"
        Call ai.AddMessage("user", "Hello")
        Call ai.Dispose()
        Dim openAiPreset As New XPAi("openai", "test-key")
        Dim azurePreset As New XPAi("azure", "test-key", "xpscript-test")
        Call openAiPreset.Dispose()
        Call azurePreset.Dispose()
    End If
End Sub
""");

try
{
    var parser = new XpsWebRouteMetadataParser();
    var parsed = parser.Parse(await File.ReadAllTextAsync(sourcePath));
    if (parsed.Source.Contains("[Anonymous]", StringComparison.Ordinal)) throw new Exception("Web attributes were not stripped from compiler source.");
    if (!parsed.Routes.TryGetValue("WebMain", out var webMain)) throw new Exception("WebMain route metadata missing.");
    if (!webMain.Policy.AllowAnonymous || !webMain.Policy.Methods.Contains("GET")) throw new Exception("Anonymous GET metadata mismatch.");
    if (!parsed.Routes.TryGetValue("Save", out var save)) throw new Exception("Save route metadata missing.");
    if (save.Policy.AllowAnonymous || !save.Policy.Methods.Contains("POST")) throw new Exception("Authenticated POST metadata mismatch.");
    if (!save.Policy.RequiredRules.Contains("admin") || !save.Policy.ForbiddenRules.Contains("blocked")) throw new Exception("Route rule metadata mismatch.");

    var roleParsed = parser.Parse("""
[Authenticated]
[Get]
[Role:admin;user]
[Role:editor]
[Role:!blocked]
Sub RoleProtected()
End Sub
""");
    if (!roleParsed.Routes.TryGetValue("RoleProtected", out var roleProtected))
        throw new Exception("Role route metadata missing.");
    if (roleProtected.Policy.RequiredRoles is null ||
        !roleProtected.Policy.RequiredRoles.Contains("admin") ||
        !roleProtected.Policy.RequiredRoles.Contains("user") ||
        !roleProtected.Policy.RequiredRoles.Contains("editor"))
        throw new Exception("Required role metadata mismatch.");
    if (roleProtected.Policy.ForbiddenRoles is null || !roleProtected.Policy.ForbiddenRoles.Contains("blocked"))
        throw new Exception("Forbidden role metadata mismatch.");

    var originalError = Console.Error;
    using var conflictError = new StringWriter();
    try
    {
        Console.SetError(conflictError);
        var conflict = parser.Parse("""
[Anonymous]
[Authenticated]
[Get]
Sub Protected()
End Sub
""");
        if (!conflict.Routes.TryGetValue("Protected", out var protectedRoute))
            throw new Exception("Authenticated/Anonymous conflict prevented route parsing.");
        if (protectedRoute.Policy.AllowAnonymous)
            throw new Exception("[Authenticated] must take precedence over [Anonymous].");
    }
    finally
    {
        Console.SetError(originalError);
    }
    if (!conflictError.ToString().Contains("[Authenticated] takes precedence", StringComparison.Ordinal))
        throw new Exception("Authenticated/Anonymous conflict did not produce a console error.");

    AssertMetadataFailure("""
[Anonymous]
Sub MissingMethod()
End Sub
""");

    using var capturedError = new StringWriter();
    try
    {
        Console.SetError(capturedError);
        var tolerant = parser.Parse("""
[Unknown]
[Get]
Sub BadAttribute()
End Sub
""");
        if (!tolerant.Routes.ContainsKey("BadAttribute"))
            throw new Exception("Unknown web route attribute prevented compilation.");
    }
    finally
    {
        Console.SetError(originalError);
    }
    if (!capturedError.ToString().Contains("Unsupported web route attribute '[Unknown]'", StringComparison.Ordinal))
        throw new Exception("Unknown web route attribute did not produce a console error.");

    capturedError.GetStringBuilder().Clear();
    try
    {
        Console.SetError(capturedError);
        var serverSide = parser.Parse("""
[Platform:browser-wasm]
[ServerSide]
[Get]
Function ReadServerValue()
    ReadServerValue = "server"
End Function
""");
        if (!serverSide.Routes.ContainsKey("ReadServerValue"))
            throw new Exception("[ServerSide] metadata prevented route parsing.");
    }
    finally
    {
        Console.SetError(originalError);
    }
    if (capturedError.ToString().Contains("Unsupported web route attribute '[ServerSide]'", StringComparison.Ordinal))
        throw new Exception("[ServerSide] was incorrectly treated as a web route attribute.");

    var previousLegacySetting = Environment.GetEnvironmentVariable("XPSCRIPT_WEB_LEGACY");
    XpsCompiledWebUnit compiledUnit;
    try
    {
        Environment.SetEnvironmentVariable("XPSCRIPT_WEB_LEGACY", "1");
        compiledUnit = await new XpsWebCompiler().CompileAsync(sourcePath);
    }
    finally
    {
        Environment.SetEnvironmentVariable("XPSCRIPT_WEB_LEGACY", previousLegacySetting);
    }
    await using var unit = compiledUnit;
    if (!unit.Routes.ContainsKey("WebMain") || !unit.Routes.ContainsKey("Save") || !unit.Routes.ContainsKey("Sqlite") || !unit.Routes.ContainsKey("MsSqlCompileOnly") || !unit.Routes.ContainsKey("AiCompileOnly"))
        throw new Exception("Compiled route table is incomplete.");

    var request = new XpsWebRequest(
        "GET", "/", "", "",
        new Dictionary<string, IReadOnlyList<string>>(), null, 0, ReadOnlyMemory<byte>.Empty,
        "localhost", "http", "127.0.0.1", "HTTP/1.1", new Dictionary<string, string>());
    var context = new XpsWebContext(
        request,
        new XpsWebResponse(),
        new XpsServerInfo("compiler-smoke", root, XpsWebHostingMode.Kestrel, DateTimeOffset.UtcNow, "test"),
        new XpsWebPrincipal(false),
        new SmokeApplicationState());

    await unit.InvokeAsync("WebMain", context);
    await unit.InvokeAsync("Sqlite", context);
    var sqliteBody = System.Text.Encoding.UTF8.GetString(context.Response.Body.Span);
    if (sqliteBody != "WEB-SQLITE")
        throw new Exception($"SQLite web route returned '{sqliteBody}'.");
    try
    {
        await unit.InvokeAsync("NotExported", context);
        throw new Exception("Unexported procedure invocation was not rejected.");
    }
    catch (XpsWebRouteException)
    {
    }

    Console.WriteLine("WEB-COMPILER-SMOKE=OK");
}
finally
{
    Directory.Delete(root, recursive: true);
}

static void AssertMetadataFailure(string source)
{
    try
    {
        _ = new XpsWebRouteMetadataParser().Parse(source);
    }
    catch (XpsWebRouteMetadataException)
    {
        return;
    }
    throw new Exception("Invalid web route metadata was accepted.");
}

static void AssertAstBindingFailure(string source, string expectedMessage)
{
    var syntax = new XPScript.Compiler.Syntax.DeclarationParser(source).ParseCompilationUnit();
    try
    {
        _ = XpsWebSourceTransforms.ParseRouteMetadata(source, syntax);
    }
    catch (XpsWebRouteMetadataException exception) when (exception.Message.Contains(expectedMessage, StringComparison.OrdinalIgnoreCase))
    {
        return;
    }
    throw new Exception($"AST parameter-binding validation did not reject the source with '{expectedMessage}'.");
}

sealed class SmokeApplicationState : IXpsApplicationState
{
    public int Count => 0;
    public IReadOnlyList<string> Keys => Array.Empty<string>();
    public object? Get(string name) => null;
    public void Set(string name, object? value) { }
    public bool Exists(string name) => false;
    public bool Remove(string name) => false;
    public bool Unset(string name) => false;
    public void Clear() { }
}
