using System.Collections;
using System.Reflection;
using XPScript.Compiler;
using XPScript.Compiler.Syntax;

namespace XPScript.Web.Compiler;

internal sealed record BrowserWasmServerSideOptions(int SpinnerDelayMilliseconds, bool AllowAnonymous, IReadOnlyList<string> RequiredRules, IReadOnlyList<string> ForbiddenRules, IReadOnlyList<string> RequiredRoles, IReadOnlyList<string> ForbiddenRoles)
{
    public const int DefaultSpinnerDelayMilliseconds = 300;
}

internal static class BrowserWasmServerSideMetadata
{
    private const string MarkerPrefix = "' XPAi __XPSCRIPT_SERVERSIDE__ SpinnerDelay=";

    private sealed class AnnotatedProcedureSet : IReadOnlySet<string>
    {
        private readonly IReadOnlyDictionary<string, BrowserWasmServerSideOptions> _options;
        private readonly HashSet<string> _names;

        public AnnotatedProcedureSet(IReadOnlyDictionary<string, BrowserWasmServerSideOptions> options)
        {
            _options = options;
            _names = options.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public IReadOnlyDictionary<string, BrowserWasmServerSideOptions> Options => _options;
        public int Count => _names.Count;
        public bool Contains(string item) => _names.Contains(item);
        public IEnumerator<string> GetEnumerator() => _names.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public bool IsProperSubsetOf(IEnumerable<string> other) => _names.IsProperSubsetOf(other);
        public bool IsProperSupersetOf(IEnumerable<string> other) => _names.IsProperSupersetOf(other);
        public bool IsSubsetOf(IEnumerable<string> other) => _names.IsSubsetOf(other);
        public bool IsSupersetOf(IEnumerable<string> other) => _names.IsSupersetOf(other);
        public bool Overlaps(IEnumerable<string> other) => _names.Overlaps(other);
        public bool SetEquals(IEnumerable<string> other) => _names.SetEquals(other);
    }

    public static string TransformAuthorizationMetadata(string source, CompilationUnitSyntax syntax, IReadOnlySet<string> annotated)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(syntax);
        ArgumentNullException.ThrowIfNull(annotated);
        if (annotated.Count == 0) return source;
        var edits = new List<TextSpan>();
        foreach (var declaration in EnumerateProcedures(syntax))
        {
            if (!annotated.Contains(ProcedureName(declaration))) continue;
            edits.AddRange(ProcedureAttributes(declaration)
                .Where(attribute => IsBridgeAuthorizationAttribute(attribute.SourceText.Trim()))
                .Select(attribute => attribute.Span));
        }
        foreach (var span in edits.OrderByDescending(span => span.Start))
            if (span.Start >= 0 && span.End <= source.Length) source = source.Remove(span.Start, span.Length);
        return source;
    }

    private static bool IsBridgeAuthorizationAttribute(string trimmed) =>
        trimmed.Equals("[Anonymous]", StringComparison.OrdinalIgnoreCase) ||
        trimmed.Equals("[Authenticated]", StringComparison.OrdinalIgnoreCase) ||
        trimmed.StartsWith("[Role:", StringComparison.OrdinalIgnoreCase) ||
        trimmed.StartsWith("[Rule:", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlySet<string> ReadAnnotatedProcedures(string source, CompilationUnitSyntax syntax) =>
        new AnnotatedProcedureSet(ReadAnnotatedProcedureOptions(source, syntax));

    public static IReadOnlyDictionary<string, BrowserWasmServerSideOptions> ReadAnnotatedProcedureOptions(string source, CompilationUnitSyntax syntax)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(syntax);
        var units = Units(syntax).ToArray();
        var result = new Dictionary<string, BrowserWasmServerSideOptions>(StringComparer.OrdinalIgnoreCase);
        foreach (var unit in units)
        {
            var directives = unit.Declarations.OfType<SourceDirectiveDeclarationSyntax>()
                .Where(directive => directive.DirectiveKind == SourceDirectiveKind.ServerSide)
                .OrderBy(directive => directive.Span.Start)
                .ToArray();
            var followingNodes = unit.Declarations.Concat(unit.TopLevelStatements)
                .OrderBy(declaration => declaration.Span.Start)
                .ToArray();
            foreach (var directive in directives)
            {
                if (!directive.IsValid)
                    throw new XpsWebCompilationException("Invalid [ServerSide] syntax. Use [ServerSide] or [ServerSide(SpinnerDelay=<milliseconds>)].");
                var next = followingNodes.FirstOrDefault(declaration => ProcedureStart(declaration) >= directive.Span.End);
                if (next is null)
                    throw new XpsWebCompilationException("[ServerSide] is not followed by a Sub or Function declaration.");
                if (next is SourceDirectiveDeclarationSyntax nextDirective && nextDirective.DirectiveKind == SourceDirectiveKind.ServerSide)
                    throw new XpsWebCompilationException("[ServerSide] may only be declared once immediately before a Sub or Function.");
                if (next is ClassDeclarationSyntax)
                    throw new XpsWebCompilationException("[ServerSide] cannot be applied to a Class. Apply it to a module Sub or Function.");
                var name = ProcedureName(next);
                if (name.Length == 0)
                    throw new XpsWebCompilationException("[ServerSide] must immediately precede a Sub or Function declaration.");
                if (unit.Declarations.OfType<ClassDeclarationSyntax>().Any(classDeclaration =>
                        classDeclaration.Span.Start < next.Span.Start && classDeclaration.Span.End > next.Span.Start))
                    throw ServerSideRequired(name, "[ServerSide] class methods are not supported for browser-wasm. Move the server operation to a module Sub or Function marked [ServerSide].", "ClassMethod");
                if (name.Equals("Main", StringComparison.OrdinalIgnoreCase) || name.Equals("Index", StringComparison.OrdinalIgnoreCase))
                    throw ServerSideRequired(name, $"browser-wasm entry procedure '{name}' cannot be [ServerSide]. Move server work into a helper Function or Sub.", "BrowserEntryPoint");
                if (result.ContainsKey(name))
                    throw new XpsWebCompilationException($"Duplicate [ServerSide] procedure '{name}'.");
                var delay = BrowserWasmServerSideOptions.DefaultSpinnerDelayMilliseconds;
                var rawDelay = directive.Arguments.FirstOrDefault(token => token.Kind == SyntaxKind.NumberToken)?.Text;
                if (rawDelay is not null)
                {
                    if (!int.TryParse(rawDelay, out delay))
                        throw new XpsWebCompilationException("[ServerSide] SpinnerDelay must be a non-negative 32-bit integer number of milliseconds.");
                }
                result.Add(name, BuildOptions(delay, ReadAuthorizationAttributes(next)));
            }
        }

        var annotatedProcedures = result.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        ValidateRuntimeBoundary(syntax, annotatedProcedures, "XPImage", "browser-wasm XPImage objects cannot be module-level state. Create and use XPImage inside a module Sub or Function marked [ServerSide].", "browser-wasm XPImage access is not supported inside class methods. Move image work to a module Sub or Function marked [ServerSide].", "browser-wasm procedure '{0}' uses XPImage but is not marked [ServerSide]. XPImage and Magick.NET execute on the web server, never in the client WebAssembly runtime.");
        ValidateRuntimeBoundary(syntax, annotatedProcedures, "Archive", "browser-wasm Archive objects cannot be module-level state. Create and use Archive inside a module Sub or Function marked [ServerSide].", "browser-wasm Archive access is not supported inside class methods. Move archive work to a module Sub or Function marked [ServerSide].", "browser-wasm procedure '{0}' uses Archive but is not marked [ServerSide]. Archive and SharpCompress execute on the web server, never in the client WebAssembly runtime.");
        ValidateNotesBoundary(syntax, annotatedProcedures);
        return result;
    }

    public static string InjectPlanningMarkers(string parsedSource, CompilationUnitSyntax syntax, IReadOnlySet<string> annotatedProcedures)
    {
        ArgumentNullException.ThrowIfNull(parsedSource);
        ArgumentNullException.ThrowIfNull(syntax);
        ArgumentNullException.ThrowIfNull(annotatedProcedures);
        if (annotatedProcedures.Count == 0) return parsedSource;

        var options = annotatedProcedures is AnnotatedProcedureSet metadata
            ? metadata.Options
            : annotatedProcedures.ToDictionary(
                name => name,
                _ => BuildOptions(BrowserWasmServerSideOptions.DefaultSpinnerDelayMilliseconds, []),
                StringComparer.OrdinalIgnoreCase);
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var insertions = new List<(int Offset, string Text)>();
        foreach (var procedure in EnumerateProcedures(syntax))
        {
            var name = ProcedureName(procedure);
            if (!annotatedProcedures.Contains(name)) continue;
            if (!found.Add(name))
                throw new XpsWebCompilationException($"[ServerSide] procedure '{name}' is ambiguous after web metadata parsing.");
            var keyword = procedure is SubDeclarationSyntax sub ? sub.SubKeyword : ((FunctionDeclarationSyntax)procedure).FunctionKeyword;
            var lineStart = parsedSource.LastIndexOf('\n', Math.Max(0, keyword.Span.Start - 1));
            lineStart = lineStart < 0 ? 0 : lineStart + 1;
            var indentEnd = lineStart;
            while (indentEnd < parsedSource.Length && parsedSource[indentEnd] is ' ' or '\t') indentEnd++;
            var indent = parsedSource[lineStart..indentEnd];
            var headerEnd = parsedSource.IndexOf('\n', keyword.Span.End);
            headerEnd = headerEnd < 0 ? parsedSource.Length : headerEnd + 1;
            insertions.Add((headerEnd, indent + "    " + MarkerPrefix + options[name].SpinnerDelayMilliseconds + Environment.NewLine));
        }

        foreach (var name in annotatedProcedures)
            if (!found.Contains(name))
                throw new XpsWebCompilationException($"[ServerSide] procedure '{name}' was not found after web metadata parsing.");

        foreach (var insertion in insertions.OrderByDescending(insertion => insertion.Offset))
            parsedSource = parsedSource.Insert(insertion.Offset, insertion.Text);
        return parsedSource;
    }

    public static void ValidateExplicitBoundary(BrowserWasmServerBridgePlan plan, IReadOnlySet<string> annotatedProcedures)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(annotatedProcedures);
        foreach (var procedure in plan.Procedures.Values)
            if (!annotatedProcedures.Contains(procedure.Name))
                throw ServerSideRequired(
                    procedure.Name,
                    $"browser-wasm procedure '{procedure.Name}' uses server-only state but is not marked [ServerSide]. Add [ServerSide] above the whole Function or Sub.");
        foreach (var name in annotatedProcedures)
            if (!plan.Procedures.Values.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                throw ServerSideRequired(name, $"[ServerSide] procedure '{name}' could not be converted into a browser-wasm server call.", "ServerSide");
    }

    private static BrowserWasmServerSideOptions BuildOptions(int delay, IReadOnlyList<string> attributes)
    {
        var allowAnonymous = true;
        var requiredRules = new List<string>();
        var forbiddenRules = new List<string>();
        var requiredRoles = new List<string>();
        var forbiddenRoles = new List<string>();
        foreach (var attribute in attributes)
        {
            if (attribute.Equals("[Authenticated]", StringComparison.OrdinalIgnoreCase)) { allowAnonymous = false; continue; }
            if (attribute.Equals("[Anonymous]", StringComparison.OrdinalIgnoreCase)) { allowAnonymous = true; continue; }
            if (TryReadAuthorizationValue(attribute, "Role", out var role)) { (role.StartsWith('!') ? forbiddenRoles : requiredRoles).Add(role.TrimStart('!').Trim()); continue; }
            if (TryReadAuthorizationValue(attribute, "Rule", out var rule)) { (rule.StartsWith('!') ? forbiddenRules : requiredRules).Add(rule.TrimStart('!').Trim()); continue; }
        }
        return new BrowserWasmServerSideOptions(delay, allowAnonymous, requiredRules, forbiddenRules, requiredRoles, forbiddenRoles);
    }

    private static XpsWebCompilationException ServerSideRequired(string symbol, string message, string currentContext = "Client") =>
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

    private static void ValidateNotesBoundary(CompilationUnitSyntax unit, IReadOnlySet<string> annotatedProcedures)
    {
        foreach (var statement in unit.TopLevelStatements)
            ValidateProcedureBoundary(statement, false, annotatedProcedures, IsNotesIdentifier, "Notes", "", "browser-wasm Notes runtime objects cannot be module-level state. Create and use Notes objects inside a module Sub or Function marked [ServerSide].", "");
        if (unit.SourceFragments.Count > 0)
        {
            foreach (var fragment in unit.SourceFragments) ValidateNotesBoundary(fragment.Syntax, annotatedProcedures);
            return;
        }
        if (unit.Fragments.Count > 0)
        {
            foreach (var fragment in unit.Fragments) ValidateNotesBoundary(fragment, annotatedProcedures);
            return;
        }
        foreach (var declaration in unit.Declarations)
        {
            if (declaration is ClassDeclarationSyntax classDeclaration)
            {
                foreach (var member in classDeclaration.Members.OfType<DeclarationSyntax>())
                    ValidateProcedureBoundary(member, isClassMember: true, annotatedProcedures, IsNotesIdentifier, "Notes",
                        "browser-wasm Notes runtime access is not supported inside class methods. Move Notes work to a module Sub or Function marked [ServerSide].",
                        "browser-wasm Notes runtime objects cannot be module-level state. Create and use Notes objects inside a module Sub or Function marked [ServerSide].",
                        "browser-wasm procedure '{0}' uses Notes runtime state but is not marked [ServerSide]. Notes objects and functions must execute on the web server, never in the client WebAssembly runtime.");
                continue;
            }
            if (declaration is ModuleFieldDeclarationSyntax or FieldDeclarationSyntax)
                ValidateProcedureBoundary(declaration, isClassMember: false, annotatedProcedures, IsNotesIdentifier, "Notes",
                    "", "browser-wasm Notes runtime objects cannot be module-level state. Create and use Notes objects inside a module Sub or Function marked [ServerSide].", "");
            else if (declaration is SubDeclarationSyntax or FunctionDeclarationSyntax)
                ValidateProcedureBoundary(declaration, isClassMember: false, annotatedProcedures, IsNotesIdentifier, "Notes", "", "", "browser-wasm procedure '{0}' uses Notes runtime state but is not marked [ServerSide]. Notes objects and functions must execute on the web server, never in the client WebAssembly runtime.");
        }
    }

    private static bool IsNotesIdentifier(string name) =>
        (name.StartsWith("Notes", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("NotesConst", StringComparison.OrdinalIgnoreCase)) ||
        name.StartsWith("XPNotes", StringComparison.OrdinalIgnoreCase);

    private static void ValidateRuntimeBoundary(
        CompilationUnitSyntax unit,
        IReadOnlySet<string> annotatedProcedures,
        string runtimeName,
        string moduleMessage,
        string classMessage,
        string procedureMessage)
    {
        bool IsRuntime(string name) => name.Equals(runtimeName, StringComparison.OrdinalIgnoreCase);
        foreach (var statement in unit.TopLevelStatements)
            ValidateProcedureBoundary(statement, false, annotatedProcedures, IsRuntime, runtimeName, classMessage, moduleMessage, procedureMessage);
        if (unit.SourceFragments.Count > 0)
        {
            foreach (var fragment in unit.SourceFragments) ValidateRuntimeBoundary(fragment.Syntax, annotatedProcedures, runtimeName, moduleMessage, classMessage, procedureMessage);
            return;
        }
        if (unit.Fragments.Count > 0)
        {
            foreach (var fragment in unit.Fragments) ValidateRuntimeBoundary(fragment, annotatedProcedures, runtimeName, moduleMessage, classMessage, procedureMessage);
            return;
        }
        foreach (var declaration in unit.Declarations)
        {
            if (declaration is ClassDeclarationSyntax classDeclaration)
            {
                foreach (var member in classDeclaration.Members.OfType<DeclarationSyntax>())
                    ValidateProcedureBoundary(member, true, annotatedProcedures, IsRuntime, runtimeName, classMessage, moduleMessage, procedureMessage);
            }
            else if (declaration is ModuleFieldDeclarationSyntax or FieldDeclarationSyntax)
                ValidateProcedureBoundary(declaration, false, annotatedProcedures, IsRuntime, runtimeName, classMessage, moduleMessage, procedureMessage);
            else if (declaration is SubDeclarationSyntax or FunctionDeclarationSyntax)
                ValidateProcedureBoundary(declaration, false, annotatedProcedures, IsRuntime, runtimeName, classMessage, moduleMessage, procedureMessage);
        }
    }

    private static void ValidateProcedureBoundary(
        SyntaxNode node,
        bool isClassMember,
        IReadOnlySet<string> annotatedProcedures,
        Func<string, bool> matchesRuntime,
        string runtimeName,
        string classMessage,
        string moduleMessage,
        string procedureMessage)
    {
        var identifiers = Descendants(node).SelectMany(IdentifierTokens).Where(token => matchesRuntime(token.Text)).ToArray();
        if (identifiers.Length == 0) return;
        if (isClassMember)
        {
            var name = node switch
            {
                SubDeclarationSyntax sub => sub.Identifier.Text,
                FunctionDeclarationSyntax function => function.Identifier.Text,
                _ => runtimeName
            };
            throw ServerSideRequired(name, classMessage, "ClassMethod");
        }
        var procedureName = node switch
        {
            SubDeclarationSyntax sub => sub.Identifier.Text,
            FunctionDeclarationSyntax function => function.Identifier.Text,
            _ => null
        };
        if (procedureName is null)
            throw ServerSideRequired(runtimeName, moduleMessage, "Module");
        if (!annotatedProcedures.Contains(procedureName))
            throw ServerSideRequired(procedureName, string.Format(procedureMessage, procedureName));
    }

    private static IEnumerable<SyntaxToken> IdentifierTokens(SyntaxNode root)
    {
        foreach (var node in Descendants(root))
            foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (property.GetIndexParameters().Length != 0 || property.Name is nameof(SyntaxNode.Kind) or nameof(SyntaxNode.Span)) continue;
                object? value;
                try { value = property.GetValue(node); }
                catch (TargetInvocationException) { continue; }
                if (value is SyntaxToken token && token.Kind == SyntaxKind.IdentifierToken) yield return token;
                else if (value is System.Collections.IEnumerable children)
                    foreach (var child in children)
                        if (child is SyntaxToken childToken && childToken.Kind == SyntaxKind.IdentifierToken) yield return childToken;
            }
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode root)
    {
        var seen = new HashSet<SyntaxNode>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<SyntaxNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (!seen.Add(node)) continue;
            yield return node;
            foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (property.GetIndexParameters().Length != 0 || property.Name is nameof(SyntaxNode.Kind) or nameof(SyntaxNode.Span)) continue;
                object? value;
                try { value = property.GetValue(node); }
                catch (TargetInvocationException) { continue; }
                if (value is SyntaxNode child) pending.Push(child);
                else if (value is System.Collections.IEnumerable children)
                    foreach (var item in children)
                        if (item is SyntaxNode syntaxChild) pending.Push(syntaxChild);
            }
        }
    }

    private static string ProcedureName(SyntaxNode declaration) => declaration switch
    {
        SubDeclarationSyntax sub => sub.Identifier.Text,
        FunctionDeclarationSyntax function => function.Identifier.Text,
        _ => string.Empty
    };

    private static int ProcedureStart(SyntaxNode declaration) => declaration switch
    {
        SubDeclarationSyntax sub => sub.SubKeyword.Span.Start,
        FunctionDeclarationSyntax function => function.FunctionKeyword.Span.Start,
        _ => declaration.Span.Start
    };

    private static IEnumerable<CompilationUnitSyntax> Units(CompilationUnitSyntax syntax) =>
        syntax.SourceFragments.Count > 0
            ? syntax.SourceFragments.SelectMany(fragment => Units(fragment.Syntax))
            : syntax.Fragments.Count == 0 ? [syntax] : syntax.Fragments.SelectMany(Units);

    private static IReadOnlyList<string> ReadAuthorizationAttributes(SyntaxNode declaration)
    {
        return ProcedureAttributes(declaration).Where(attribute => IsBridgeAuthorizationAttribute(attribute.SourceText.Trim()))
            .Select(attribute => attribute.SourceText.Trim()).ToArray();
    }

    private static bool TryReadAuthorizationValue(string attribute, string name, out string value)
    {
        var open = attribute.IndexOf('[');
        var close = attribute.LastIndexOf(']');
        var colon = attribute.IndexOf(':');
        value = string.Empty;
        if (open < 0 || close <= open || colon <= open || !attribute.AsSpan(open + 1, colon - open - 1).Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) return false;
        value = attribute[(colon + 1)..close].Trim();
        return value.Length > 0;
    }

    private static IEnumerable<SyntaxNode> EnumerateProcedures(CompilationUnitSyntax syntax) => Units(syntax)
        .SelectMany(unit => unit.Declarations.Concat(unit.Declarations.OfType<ClassDeclarationSyntax>().SelectMany(@class => @class.Members)))
        .Where(declaration => declaration is SubDeclarationSyntax or FunctionDeclarationSyntax);

    private static IReadOnlyList<AttributeDeclarationSyntax> ProcedureAttributes(SyntaxNode declaration) => declaration switch
    {
        SubDeclarationSyntax sub => sub.Attributes,
        FunctionDeclarationSyntax function => function.Attributes,
        _ => []
    };
}
