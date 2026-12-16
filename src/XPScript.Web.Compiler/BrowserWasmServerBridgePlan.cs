using XPScript.Compiler;
using XPScript.Compiler.Syntax;
using System.Security.Cryptography;
using System.Text;

namespace XPScript.Web.Compiler;

internal sealed record BrowserWasmServerBridgeParameter(string Name, string TypeName);

internal sealed record BrowserWasmServerBridgeProcedure(
    string Id,
    string Name,
    bool IsFunction,
    string ReturnType,
    IReadOnlyList<BrowserWasmServerBridgeParameter> Parameters,
    int SpinnerDelayMilliseconds,
    XPScript.Web.Runtime.XpsRoutePolicy Policy);

internal sealed record BrowserWasmServerBridgePlan(
    string BrowserSource,
    IReadOnlyDictionary<string, BrowserWasmServerBridgeProcedure> Procedures,
    bool UsesAi,
    bool UsesSqlite,
    bool UsesMsSql)
{
    private const string CapabilityVariable = "XpscriptWasmBridgeCapabilityCache";
    private const string CapabilityFunction = "XpscriptWasmBridgeCapability";
    private const string InvokeFunction = "XpscriptWasmBridgeInvoke";
    private static readonly HashSet<string> SerializableTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Variant", "String", "Integer", "Long", "Double", "Single", "Boolean", "Byte", "Currency", "Date"
    };

    public static BrowserWasmServerBridgePlan Create(string source, string sourceIdentity, IReadOnlyDictionary<string, BrowserWasmServerSideOptions> serverSideOptions,
        CompilationUnitSyntax? parsedSyntax = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);

        var lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var syntax = parsedSyntax ?? new DeclarationParser(source).ParseCompilationUnit();
        EnsureHelperNamesAreAvailable(syntax);
        var procedures = ParseProcedures(source, syntax);
        var moduleGlobals = ParseModuleGlobals(syntax);
        var serverStateGlobals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in moduleGlobals)
        {
            if (IsServerType(pair.Value)) serverStateGlobals.Add(pair.Key);
        }

        var remote = new HashSet<ProcedureBlock>();
        var runtimeFeatures = new Dictionary<ProcedureBlock, RuntimeFeatures>();
        foreach (var procedure in procedures)
        {
            var features = RuntimeFeatures.DetectAst(ProcedureSource(source, procedure));
            runtimeFeatures.Add(procedure, features);
            if (!HasServerRuntimeFeature(features) && !serverSideOptions.ContainsKey(procedure.Name)) continue;
            ValidateRemoteProcedure(procedure);
            remote.Add(procedure);

            foreach (var global in moduleGlobals.Keys)
                if (HasServerStateAssignment(ToCompilationUnit(procedure.Syntax), global)) serverStateGlobals.Add(global);
        }

        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var procedure in procedures)
            {
                if (remote.Contains(procedure)) continue;
                if (!serverStateGlobals.Any(global => ReferencesName(ToCompilationUnit(procedure.Syntax), global)))
                    continue;
                ValidateRemoteProcedure(procedure);
                remote.Add(procedure);
                changed = true;
            }
        }

        if (remote.Count == 0)
            return new BrowserWasmServerBridgePlan(source, new Dictionary<string, BrowserWasmServerBridgeProcedure>(StringComparer.Ordinal), false, false, false);

        var manifest = new Dictionary<string, BrowserWasmServerBridgeProcedure>(StringComparer.Ordinal);
        foreach (var procedure in remote.OrderBy(x => x.StartLine))
        {
            ValidateSerializableSignature(procedure);
            var id = ProcedureId(sourceIdentity, procedure.Name);
            var options = serverSideOptions.TryGetValue(procedure.Name, out var configured)
                ? configured
                : new BrowserWasmServerSideOptions(BrowserWasmServerSideOptions.DefaultSpinnerDelayMilliseconds, true, [], [], [], []);
            var policy = new XPScript.Web.Runtime.XpsRoutePolicy(
                options.AllowAnonymous,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "POST" },
                options.RequiredRules,
                options.ForbiddenRules,
                options.RequiredRoles,
                options.ForbiddenRoles);
            if (!manifest.TryAdd(id, new BrowserWasmServerBridgeProcedure(id, procedure.Name, procedure.IsFunction, procedure.ReturnType, procedure.Parameters, options.SpinnerDelayMilliseconds, policy)))
                throw new XpsWebCompilationException("browser-wasm server bridge generated a duplicate procedure id.");
        }

        var remoteByStart = remote.ToDictionary(x => x.StartLine);
        var browser = new StringBuilder(source.Length + 4096);
        for (var i = 0; i < lines.Length; i++)
        {
            if (IsServerStateGlobalLine(i, lines, procedures, moduleGlobals, serverStateGlobals))
            {
                browser.AppendLine("' browser-wasm server state is kept on the web server");
                continue;
            }

            if (!remoteByStart.TryGetValue(i, out var procedure))
            {
                browser.AppendLine(lines[i]);
                continue;
            }

            var headerEnd = procedure.Syntax switch
            {
                SubDeclarationSyntax sub => sub.CloseParenToken.Span.End,
                FunctionDeclarationSyntax function => function.CloseParenToken.Span.End,
                _ => procedure.Syntax.Span.End
            };
            var header = source[procedure.Syntax.Span.Start..headerEnd];
            var byValParameters = procedure.Syntax switch
            {
                SubDeclarationSyntax sub => sub.Parameters,
                FunctionDeclarationSyntax function => function.Parameters,
                _ => []
            };
            var insertions = byValParameters.Where(parameter => !parameter.IsByVal)
                .Select(parameter => parameter.Identifier.Span.Start - procedure.Syntax.Span.Start)
                .OrderByDescending(index => index)
                .ToArray();
            foreach (var insertion in insertions)
            {
                header = header.Insert(insertion, "ByVal ");
            }
            browser.AppendLine(header);
            AppendStub(browser, manifest.Values.Single(x => x.Name.Equals(procedure.Name, StringComparison.OrdinalIgnoreCase)));
            browser.AppendLine(lines[procedure.EndLine]);
            i = procedure.EndLine;
        }

        AppendClientRuntime(browser);

        return new BrowserWasmServerBridgePlan(
            browser.ToString(),
            manifest,
            remote.Any(x => runtimeFeatures[x].Ai),
            remote.Any(x => runtimeFeatures[x].Sqlite) || serverStateGlobals.Any(name => moduleGlobals.TryGetValue(name, out var type) && type.Equals("XPDBSQLite", StringComparison.OrdinalIgnoreCase)),
            remote.Any(x => runtimeFeatures[x].MsSql) || serverStateGlobals.Any(name => moduleGlobals.TryGetValue(name, out var type) && type.Equals("XPDbMsSql", StringComparison.OrdinalIgnoreCase)));
    }

    private static bool HasServerRuntimeFeature(RuntimeFeatures features)
    {
        return features.Ai || features.Sqlite || features.MsSql || features.UsesApplicationCrypto;
    }

    private static IReadOnlyList<ProcedureBlock> ParseProcedures(string source, CompilationUnitSyntax syntax)
    {
        var result = new List<ProcedureBlock>();
        foreach (var declaration in EnumerateDeclarations(syntax))
        {
            var name = declaration switch
            {
                SubDeclarationSyntax sub => sub.Identifier.Text,
                FunctionDeclarationSyntax function => function.Identifier.Text,
                _ => string.Empty
            };
            if (name.Length == 0) continue;
            var (isFunction, returnType, parameterNodes, span) = declaration switch
            {
                SubDeclarationSyntax sub => (false, "Void", sub.Parameters, sub.Span),
                FunctionDeclarationSyntax function => (true, function.ReturnType?.Identifier.Text ?? "Variant", function.Parameters, function.Span),
                _ => throw new InvalidOperationException()
            };
            var startLine = LineNumberAt(source, span.Start) - 1;
            var endLine = Math.Max(startLine, LineNumberAt(source, Math.Max(span.Start, span.End - 1)) - 1);
            foreach (var parameter in parameterNodes)
            {
                if (parameter.IsExplicitByRef) throw ServerBridgeSignatureError(parameter.Identifier.Text, "ByRef", "ByVal scalar or Variant", "browser-wasm server bridge does not support ByRef parameters. Split the server operation into a value-returning helper function.");
                if (parameter.IsArray || parameter.IsList) throw ServerBridgeSignatureError(parameter.Identifier.Text, "collection", "scalar or Variant", "browser-wasm server bridge does not support array or List parameters.");
            }
            var parameters = parameterNodes.Select(parameter => new BrowserWasmServerBridgeParameter(
                parameter.Identifier.Text, parameter.Type?.Identifier.Text ?? "Variant")).ToArray();
            var classDepth = IsNestedInClass(syntax, declaration) ? 1 : 0;
            var procedureSyntax = declaration switch
            {
                SubDeclarationSyntax sub => new CompilationUnitSyntax([sub]),
                FunctionDeclarationSyntax function => new CompilationUnitSyntax([function]),
                _ => throw new InvalidOperationException()
            };
            var moduleFields = syntax.Declarations.OfType<ModuleFieldDeclarationSyntax>()
                .Where(field => !IsNestedInClass(syntax, field))
                .SelectMany(field => field.Fields)
                .ToArray();
            result.Add(new ProcedureBlock(startLine, endLine, classDepth, name, isFunction, returnType, parameters, declaration, moduleFields));
        }
        return result.OrderBy(procedure => procedure.StartLine).ToArray();
    }

    private static Dictionary<string, string> ParseModuleGlobals(CompilationUnitSyntax syntax)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var declaration in EnumerateDeclarations(syntax))
        {
            if (declaration is not ModuleFieldDeclarationSyntax moduleFields) continue;
            foreach (var field in moduleFields.Fields)
                if (!IsNestedInClass(syntax, moduleFields) && field.TypeIdentifier is { } type)
                    result[field.Identifier.Text] = type.Text;
        }
        return result;
    }

    private static IEnumerable<SyntaxNode> EnumerateDeclarations(CompilationUnitSyntax syntax)
    {
        if (syntax.SourceFragments.Count > 0)
        {
            foreach (var fragment in syntax.SourceFragments)
                foreach (var declaration in EnumerateDeclarations(fragment.Syntax)) yield return declaration;
            yield break;
        }
        if (syntax.Fragments.Count > 0)
        {
            foreach (var fragment in syntax.Fragments)
                foreach (var declaration in EnumerateDeclarations(fragment)) yield return declaration;
            yield break;
        }
        foreach (var declaration in syntax.Declarations)
        {
            yield return declaration;
            if (declaration is ClassDeclarationSyntax @class)
                foreach (var member in @class.Members.OfType<SyntaxNode>()) yield return member;
        }
    }

    private static bool IsNestedInClass(CompilationUnitSyntax syntax, SyntaxNode target) =>
        EnumerateDeclarations(syntax).OfType<ClassDeclarationSyntax>().Any(@class =>
            @class.Members.Any(member => ReferenceEquals(member, target) ||
                member.Span.Start <= target.Span.Start && member.Span.End >= target.Span.End));

    private static int LineNumberAt(string source, int offset)
    {
        var line = 1;
        for (var index = 0; index < Math.Min(offset, source.Length); index++)
            if (source[index] == '\n') line++;
        return line;
    }

    private static void ValidateRemoteProcedure(ProcedureBlock procedure)
    {
        if (procedure.ClassDepth != 0)
            throw ServerSideContextError(
                procedure.Name,
                "ClassMethod",
                $"browser-wasm server bridge cannot proxy class method '{procedure.Name}' yet. Move the server-only operation to a module Function or Sub.");

        if (procedure.Name.Equals("Main", StringComparison.OrdinalIgnoreCase) || procedure.Name.Equals("Index", StringComparison.OrdinalIgnoreCase))
            throw ServerSideContextError(
                procedure.Name,
                "BrowserEntryPoint",
                $"browser-wasm entry procedure '{procedure.Name}' contains server-only code. Move XPAi/XPDB work into a helper Function or Sub so the browser entry point can remain local.");
    }

    private static XpsWebCompilationException ServerSideContextError(string symbol, string currentContext, string message) =>
        new(
            message,
            "XPS3002",
            "execution-context",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["symbol"] = symbol,
                ["target"] = "browser-wasm",
                ["currentContext"] = currentContext,
                ["requiredContext"] = "ServerSide"
            });

    private static void ValidateSerializableSignature(ProcedureBlock procedure)
    {
        foreach (var parameter in procedure.Parameters)
            if (!SerializableTypes.Contains(parameter.TypeName))
                throw ServerBridgeSignatureError(
                    procedure.Name + "." + parameter.Name,
                    parameter.TypeName,
                    "scalar or Variant",
                    $"browser-wasm server bridge parameter '{parameter.Name}' in '{procedure.Name}' uses non-serializable type '{parameter.TypeName}'. Use a scalar or Variant containing native JSON.");
        if (procedure.IsFunction && !SerializableTypes.Contains(procedure.ReturnType))
            throw ServerBridgeSignatureError(
                procedure.Name,
                procedure.ReturnType,
                "scalar or Variant",
                $"browser-wasm server bridge Function '{procedure.Name}' returns non-serializable type '{procedure.ReturnType}'. Use a scalar or Variant containing native JSON.");
    }

    private static XpsWebCompilationException ServerBridgeSignatureError(string symbol, string actualType, string expectedType, string message) =>
        new(
            message,
            "XPS2003",
            "type",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["symbol"] = symbol,
                ["target"] = "browser-wasm",
                ["currentContext"] = "ServerSide",
                ["actualType"] = actualType,
                ["expectedType"] = expectedType
            });

    private static bool IsServerStateGlobalLine(int lineIndex, string[] lines, IReadOnlyList<ProcedureBlock> procedures, IReadOnlyDictionary<string, string> moduleGlobals, IReadOnlySet<string> serverStateGlobals)
    {
        if (procedures.Any(p => lineIndex >= p.StartLine && lineIndex <= p.EndLine)) return false;
        var sourceOffset = lines.Take(lineIndex).Sum(line => line.Length + 1);
        return procedures.SelectMany(procedure => procedure.ModuleFields)
            .Where(field => field.Span.Start <= sourceOffset && field.Span.End >= sourceOffset)
            .Any(field => serverStateGlobals.Contains(field.Identifier.Text) && moduleGlobals.ContainsKey(field.Identifier.Text));
    }

    private static CompilationUnitSyntax ToCompilationUnit(SyntaxNode syntax) => syntax switch
    {
        SubDeclarationSyntax sub => new CompilationUnitSyntax([sub]),
        FunctionDeclarationSyntax function => new CompilationUnitSyntax([function]),
        _ => throw new InvalidOperationException("Unsupported bridge procedure syntax.")
    };

    private static void AppendStub(StringBuilder output, BrowserWasmServerBridgeProcedure procedure)
    {
        var suffix = procedure.Id[..8];
        var argsName = "XpscriptWasmBridgeArgs" + suffix;
        var resultName = "XpscriptWasmBridgeResult" + suffix;
        output.AppendLine($"    Dim {argsName} As New XPJsonArray");
        foreach (var parameter in procedure.Parameters) output.AppendLine($"    Call {argsName}.Add({parameter.Name})");
        if (!procedure.IsFunction)
        {
            output.AppendLine($"    Dim {resultName} As Variant");
            output.AppendLine($"    {resultName} = {InvokeFunction}(\"{procedure.Id}\", {argsName}, {procedure.SpinnerDelayMilliseconds})");
            return;
        }
        var call = $"{InvokeFunction}(\"{procedure.Id}\", {argsName}, {procedure.SpinnerDelayMilliseconds})";
        output.AppendLine($"    {procedure.Name} = {ConvertReturn(call, procedure.ReturnType)}");
    }

    private static string ConvertReturn(string expression, string typeName) => typeName.ToUpperInvariant() switch
    {
        "STRING" => $"CStr({expression})", "INTEGER" => $"CInt({expression})", "LONG" => $"CLng({expression})", "DOUBLE" => $"CDbl({expression})", "SINGLE" => $"CSng({expression})", "BOOLEAN" => $"CBool({expression})", "BYTE" => $"CByte({expression})", "CURRENCY" => $"CCur({expression})", "DATE" => $"CDate({expression})", _ => expression
    };

    private static void AppendClientRuntime(StringBuilder output)
    {
        output.AppendLine();
        output.AppendLine("Private " + CapabilityVariable + " As String");
        output.AppendLine();
        output.AppendLine("Private Function " + CapabilityFunction + "(ByVal spinnerDelay As Long) As String");
        output.AppendLine("    Dim http As New XPHttpClient");
        output.AppendLine("    Dim document As XPJsonDocument");
        output.AppendLine("    Dim root As Variant");
        output.AppendLine("    If " + CapabilityVariable + " = \"\" Then");
        output.AppendLine("        Call http.SetHeader(\"X-XPS-WASM-Bridge\", \"1\")");
        output.AppendLine("        Call http.SetHeader(\"X-XPS-WASM-Spinner-Delay\", CStr(spinnerDelay))");
        output.AppendLine("        Set document = http.GetJson(\"__xpscript_bridge/capability\")");
        output.AppendLine("        root = document.Root.AsObject()");
        output.AppendLine("        " + CapabilityVariable + " = CStr(root.Get(\"capability\"))");
        output.AppendLine("    End If");
        output.AppendLine("    Call http.Dispose()");
        output.AppendLine("    " + CapabilityFunction + " = " + CapabilityVariable);
        output.AppendLine("End Function");
        output.AppendLine();
        output.AppendLine("Private Function " + InvokeFunction + "(ByVal procedureId As String, ByVal bridgeArgs As XPJsonArray, ByVal spinnerDelay As Long) As Variant");
        output.AppendLine("    Dim http As New XPHttpClient");
        output.AppendLine("    Dim payload As New XPJsonObject");
        output.AppendLine("    Dim response As XPHttpResponse");
        output.AppendLine("    Dim document As XPJsonDocument");
        output.AppendLine("    Dim root As Variant");
        output.AppendLine("    Call http.SetHeader(\"X-XPS-WASM-Bridge\", \"1\")");
        output.AppendLine("    Call http.SetHeader(\"X-XPS-WASM-Spinner-Delay\", CStr(spinnerDelay))");
        output.AppendLine("    Call http.SetHeader(\"X-XPS-WASM-Capability\", " + CapabilityFunction + "(spinnerDelay))");
        output.AppendLine("    Call payload.Set(\"procedure\", procedureId)");
        output.AppendLine("    Call payload.Set(\"arguments\", bridgeArgs)");
        output.AppendLine("    Set response = http.PostJson(\"__xpscript_bridge\", payload)");
        output.AppendLine("    Set document = response.Json()");
        output.AppendLine("    root = document.Root.AsObject()");
        output.AppendLine("    Dim bridgeResult As Variant");
        output.AppendLine("    bridgeResult = root.Get(\"result\")");
        output.AppendLine("    If TypeName(bridgeResult) = \"XPScriptJsonArray\" Then");
        output.AppendLine("        If bridgeResult.Count = 1 Then bridgeResult = bridgeResult.Get(0)");
        output.AppendLine("    End If");
        output.AppendLine("    " + InvokeFunction + " = bridgeResult");
        output.AppendLine("    Call http.Dispose()");
        output.AppendLine("End Function");
    }

    private static void EnsureHelperNamesAreAvailable(CompilationUnitSyntax syntax)
    {
        var identifiers = Descendants(syntax).SelectMany(node => node switch
        {
            NameExpressionSyntax expression => new[] { expression.IdentifierToken.Text },
            ModuleFieldDeclaratorSyntax field => new[] { field.Identifier.Text },
            SubDeclarationSyntax sub => new[] { sub.Identifier.Text },
            FunctionDeclarationSyntax function => new[] { function.Identifier.Text },
            _ => Array.Empty<string>()
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { CapabilityVariable, CapabilityFunction, InvokeFunction })
            if (identifiers.Contains(name)) throw new XpsWebCompilationException("browser-wasm server bridge reserved identifier is already used by the source: " + name);
    }

    private static string ProcedureId(string sourceIdentity, string procedureName)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sourceIdentity + "\0" + procedureName.ToUpperInvariant()));
        return Convert.ToHexString(bytes).ToLowerInvariant()[..32];
    }

    private static bool IsServerType(string typeName) => typeName.Equals("XPAi", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPAiResponse", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPDBSQLite", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPDbMsSql", StringComparison.OrdinalIgnoreCase);
    private static string ProcedureSource(string source, ProcedureBlock procedure) =>
        source[procedure.Syntax.Span.Start..procedure.Syntax.Span.End];

    private static bool HasServerStateAssignment(CompilationUnitSyntax syntax, string global) =>
        Descendants(syntax).OfType<AssignmentStatementSyntax>().Any(assignment =>
            assignment.Target is NameExpressionSyntax name && name.IdentifierToken.Text.Equals(global, StringComparison.OrdinalIgnoreCase) &&
            assignment.Expression is NewExpressionSyntax created && IsServerType(created.TypeName.Text));

    private static bool ReferencesName(CompilationUnitSyntax syntax, string name) =>
        Descendants(syntax).OfType<NameExpressionSyntax>().Any(expression => expression.IdentifierToken.Text.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode root)
    {
        var pending = new Stack<SyntaxNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            yield return current;
            foreach (var property in current.GetType().GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
            {
                if (property.Name is "Parent" or "Span" or "Kind" || property.GetIndexParameters().Length != 0) continue;
                var value = property.GetValue(current);
                if (value is SyntaxNode child) pending.Push(child);
                else if (value is System.Collections.IEnumerable children and not string)
                    foreach (var item in children)
                        if (item is SyntaxNode childNode) pending.Push(childNode);
            }
        }
    }

    private sealed record ProcedureBlock(int StartLine, int EndLine, int ClassDepth, string Name, bool IsFunction, string ReturnType, IReadOnlyList<BrowserWasmServerBridgeParameter> Parameters, SyntaxNode Syntax, IReadOnlyList<ModuleFieldDeclaratorSyntax> ModuleFields);
}
