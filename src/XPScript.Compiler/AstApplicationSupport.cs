using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using XPScript.Compiler.Binding;

namespace XPScript.Compiler;

/// <summary>Typed Application namespaces over the shared runtime, not a dynamic substitute.</summary>
internal static class AstApplicationSupport
{
    private static readonly Dictionary<string, string> Owners = new()
    {
        ["XPScriptApplicationRuntime"] = "Application", ["XPScriptApplicationExecutableRuntime"] = "Application.Executable",
        ["XPScriptStateProxy"] = "Application.State", ["XPScriptApplicationDebugRuntime"] = "Application.Debug",
        ["XPScriptApplicationRegistryRuntime"] = "Application.Registry", ["XPScriptApplicationRegistryStore"] = "Application.Registry.Store",
        ["XPScriptApplicationCryptoRuntime"] = "Application.Crypto", ["XPScriptApplicationLogRuntime"] = "Application.Log",
        ["XPScriptApplicationAuditRuntime"] = "Application.Audit", ["XPScriptApplicationSystemLogRuntime"] = "Application.SystemLog",
        ["XPScriptApplicationSecretsEncryptionRuntime"] = "Application.Secrets", ["XPScriptApplicationSecretsManagementRuntime"] = "Application.Secrets",
        ["XPScriptApplicationSecretsBackupRuntime"] = "Application.Secrets"
    };
    private static readonly ClassDeclarationSyntax[] Classes = CSharpSyntaxTree.ParseText(ApplicationRuntimeSource.Code).GetRoot()
        .DescendantNodes().OfType<ClassDeclarationSyntax>().ToArray();
    private static string LanguageType(string type) => type.TrimEnd('?') switch
    {
        "object" or "LSArray" or "string[]" => "Variant", "int" or "long" => "Long", "bool" => "Boolean", "string" => "String",
        _ => Owners.GetValueOrDefault(type.TrimEnd('?'), type.TrimEnd('?'))
    };
    internal static bool OwnsSymbol(string name) => name.Equals("Application", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Application.", StringComparison.OrdinalIgnoreCase);
    private static readonly AstNativeObjectSurface.Member[] Members = ReadMembers().GroupBy(m => m.Owner + "." + m.Name + ":" + m.IsProperty + ":" + string.Join(",", m.Parameters)).Select(g => g.First()).ToArray();
    private static IEnumerable<AstNativeObjectSurface.Member> ReadMembers()
    {
        foreach (var cls in Classes.Where(c => Owners.ContainsKey(c.Identifier.ValueText)))
        {
            var owner = Owners[cls.Identifier.ValueText];
            foreach (var member in AstNativeObjectSurface.ReadMembers([cls], [owner], LanguageType))
            {
                if (owner == "Application" && member.Name == "SetArgs") continue; // compiler bootstrap only
                // Backup.Get/Set are storage helpers, not the public encrypted-secret facade.
                if (cls.Identifier.ValueText == "XPScriptApplicationSecretsBackupRuntime" && member.Name is not ("Backup" or "Restore")) continue;
                var name = owner == "Application" && member.Name == "Arg" ? "Args" : member.Name;
                var result = LanguageType(member.Result) == "Variant" ? "object?" : member.Result;
                yield return member with { Name = name, Result = result, NativeTarget = member.IsStatic ? cls.Identifier.ValueText + "." + member.Name : null };
            }
        }
        foreach (var (name, type) in new[] { ("Executable", "Application.Executable"), ("Registry", "Application.Registry"), ("Secrets", "Application.Secrets"),
            ("Crypto", "Application.Crypto"), ("Log", "Application.Log"), ("Audit", "Application.Audit"), ("Debug", "Application.Debug"), ("SystemLog", "Application.SystemLog") })
            yield return new("Application", name, type, [], [], true, true, false, "XPScriptApplicationRuntime.Namespace");
        yield return new("Application", "Args", "object?", [], [], true, true, false, "XPScriptApplicationRuntime.Args()");
        yield return new("Application", "NewLine", "string", [], [], true, true, false, "XPScriptApplicationRuntime.NewLine");
        yield return new("Application", "IsDebugging", "bool", [], [], true, true, false, "XPScriptDebugRuntime.IsEnabled");
        foreach (var method in new[] { "Add", "Set" })
            yield return new("Application", method, "object?", ["object", "object"], ["name", "value"], true, true, false, "XPScriptApplicationRuntime." + method);
        foreach (var method in new[] { "Get", "Exists", "Remove", "Unset" })
            yield return new("Application", method, "object?", ["object"], ["name"], true, true, false, "XPScriptApplicationRuntime." + method);
        yield return new("Application", "Clear", "object?", [], [], true, true, false, "XPScriptApplicationRuntime.Clear");
        foreach (var property in new[] { "Count", "Keys" })
            yield return new("Application", property, property == "Count" ? "int" : "object", [], [], true, true, false, "XPScriptApplicationRuntime." + property);
        foreach (var name in new[] { "Process", "Session", "Request" })
            yield return new(name, "State", "XPScriptStateProxy", [], [], true, true, false, "XPScript" + name + "Runtime.State");
        foreach (var method in new[] { "Start", "Clear", "SignOut", "RotateId", "RegenerateId", "Abandon", "Destroy", "GetRoles" })
            yield return new("Session", method, "object?", [], [], true, false, false, "XPScriptSessionRuntime." + method);
        foreach (var method in new[] { "Add", "Set" })
            yield return new("Session", method, "object?", ["object", "object"], ["name", "value"], true, false, false, "XPScriptSessionRuntime." + method);
        foreach (var method in new[] { "Get", "Exists", "Remove", "Unset", "SetRole", "HasRole", "RemoveRole", "HasRule" })
            yield return new("Session", method, "object?", ["object"], ["name"], true, false, false, "XPScriptSessionRuntime." + method);
        yield return new("Session", "Authenticate", "object?", ["object", "object", "object"], ["userId", "userName", "rules"], true, false, false, "XPScriptSessionRuntime.Authenticate");
        foreach (var property in new[] { "Id", "Count", "Keys", "IsAuthenticated", "UserId", "UserName" })
            yield return new("Session", property, "object?", [], [], true, true, false, "XPScriptSessionRuntime." + property);
    }
    internal static IEnumerable<CompilerSymbolDefinition> Catalog => AstNativeObjectSurface.Catalog([], Members, LanguageType);
    internal static void Import(SymbolTable symbols)
    {
        AstNativeObjectSurface.Import(symbols, Members, LanguageType);
        foreach (var name in new[] { "Application", "Process", "Session", "Request" })
            symbols.Declare(new VariableSymbol(name, typeof(object), XpTypeSymbol.User(name)));
    }
    internal static bool IsReadOnly(string owner, string name) => Members.Any(m => m.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase) &&
        m.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && m.IsProperty && !m.Writable);
    internal static string? PropertyTarget(string owner, string name) => Members.FirstOrDefault(m => m.IsProperty &&
        m.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase) && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.NativeTarget;
    internal static string ConvertPropertyValue(string owner, string name, string value) =>
        Members.FirstOrDefault(m => m.IsProperty && m.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase) && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } member
            ? AstImageSupport.ConvertArgument(value, member.Result) : value;
    internal static string? RuntimeType(string name) => name switch
    {
        "Application.State" => "XPScriptStateProxy", "Application.Registry.Store" => "XPScriptApplicationRegistryStore",
        _ => OwnsSymbol(name) ? "object" : null
    };
    internal static string MemberName(string owner, string name) => Members.FirstOrDefault(m => m.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase) &&
        m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name ?? name;
    internal static bool UsesApplication(XPScript.Compiler.Syntax.CompilationUnitSyntax syntax) => AstRuntimeFeatureSupport.HasIdentifierIncludingTopLevel(syntax, "Application") ||
        AstRuntimeFeatureSupport.HasQualifiedReferenceIncludingTopLevel(syntax, "Process.State", "Session.State", "Request.State");
    private static bool Uses(XPScript.Compiler.Syntax.CompilationUnitSyntax syntax, string name) =>
        AstRuntimeFeatureSupport.HasQualifiedReferenceIncludingTopLevel(syntax, name);
    internal static string RuntimeCode(XPScript.Compiler.Syntax.CompilationUnitSyntax syntax)
    {
        if (!UsesApplication(syntax)) return "";
        var code = ApplicationRuntimeSource.CoreCode;
        if (Uses(syntax, "Application.Secrets")) code += ApplicationPersistenceRuntimeSource.Code;
        else if (Uses(syntax, "Application.Registry")) code += string.Join(Environment.NewLine,
            Classes.Where(c => c.Identifier.ValueText is "XPScriptApplicationRegistryRuntime" or "XPScriptApplicationRegistryStore").Select(c => c.ToFullString()));
        if (Uses(syntax, "Application.Crypto") || Uses(syntax, "Application.Secrets")) code += ApplicationCryptoRuntimeSource.Code;
        if (Uses(syntax, "Application.Secrets")) code += ApplicationSecretsEncryptionRuntimeSource.Code + ApplicationSecretsManagementRuntimeSource.Code + ApplicationSecretsBackupRuntimeSource.Code;
        if (Uses(syntax, "Application.Log") || Uses(syntax, "Application.Audit")) code += ApplicationLogRuntimeSource.Code;
        if (Uses(syntax, "Application.Debug")) code += ApplicationDebugRuntimeSource.Code;
        if (Uses(syntax, "Application.SystemLog")) code += Classes.Single(c => c.Identifier.ValueText == "XPScriptApplicationSystemLogRuntime").ToFullString();
        return code;
    }
    internal static string BuildMarkers(XPScript.Compiler.Syntax.CompilationUnitSyntax syntax, string source, string path)
    {
        var assignments = XPScript.Compiler.Syntax.SyntaxNodeTraversal.Descendants(syntax)
            .OfType<XPScript.Compiler.Syntax.AssignmentStatementSyntax>()
            .Concat(syntax.TopLevelStatements.SelectMany(XPScript.Compiler.Syntax.SyntaxNodeTraversal.Descendants)
                .OfType<XPScript.Compiler.Syntax.AssignmentStatementSyntax>())
            .OrderBy(assignment => assignment.Span.Start);
        var markers = new List<string>();
        foreach (var assignment in assignments)
        {
            if (assignment.Expression is not XPScript.Compiler.Syntax.LiteralExpressionSyntax literal ||
                literal.LiteralToken.Kind != XPScript.Compiler.Syntax.SyntaxKind.StringToken ||
                literal.Value is not string value)
                continue;

            var property = ApplicationPropertyName(assignment.Target);
            if (property is null) continue;
            var line = XPScript.Compiler.Syntax.SourceTextMap.GetPosition(source, assignment.Span.Start).Line;
            var marker = CompilerSourceMetadata.BuildApplicationExecutableMetadata(property, value, path, line);
            if (marker is not null) markers.Add("// " + marker);
        }

        return string.Join(Environment.NewLine, markers);
    }

    private static string? ApplicationPropertyName(XPScript.Compiler.Syntax.ExpressionSyntax expression) => expression switch
    {
        XPScript.Compiler.Syntax.NameExpressionSyntax name => name.IdentifierToken.Text,
        XPScript.Compiler.Syntax.MemberAccessExpressionSyntax member =>
            ApplicationPropertyName(member.Expression) + "." + member.NameToken.Text,
        XPScript.Compiler.Syntax.ParenthesizedExpressionSyntax parenthesized =>
            ApplicationPropertyName(parenthesized.Expression),
        _ => null
    };
}
