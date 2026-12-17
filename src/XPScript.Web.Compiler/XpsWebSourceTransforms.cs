using XPScript.Compiler.Syntax;
using XPScript.Web.Runtime;

namespace XPScript.Web.Compiler;

public static class XpsWebSourceTransforms
{
    public static (IReadOnlyList<XpsParameterBinding> Bindings, string Source) ExtractParameterBindings(
        string source, FunctionDeclarationSyntax procedure) => ExtractParameterBindingsCore(source, procedure.Parameters);

    public static (IReadOnlyList<XpsParameterBinding> Bindings, string Source) ExtractParameterBindings(
        string source, SyntaxNode declaration) => declaration switch
        {
            SubDeclarationSyntax sub => ExtractParameterBindingsCore(source, sub.Parameters),
            FunctionDeclarationSyntax function => ExtractParameterBindingsCore(source, function.Parameters),
            _ => (Array.Empty<XpsParameterBinding>(), source)
        };

    private static (IReadOnlyList<XpsParameterBinding> Bindings, string Source) ExtractParameterBindingsCore(
        string source, IReadOnlyList<ParameterSyntax> parameters)
    {
        var bindings = new List<XpsParameterBinding>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var spans = new List<TextSpan>();
        foreach (var parameter in parameters)
        foreach (var attribute in parameter.Attributes)
        {
            var kind = attribute.Name.Text;
            if (!kind.Equals("FromRoute", StringComparison.OrdinalIgnoreCase) &&
                !kind.Equals("FromQuery", StringComparison.OrdinalIgnoreCase) &&
                !kind.Equals("FromBody", StringComparison.OrdinalIgnoreCase) &&
                !kind.Equals("FromHeader", StringComparison.OrdinalIgnoreCase) &&
                !kind.Equals("FromCookie", StringComparison.OrdinalIgnoreCase))
                continue;
            var sourceName = attribute.RawValue?.Trim();
            if (sourceName is { Length: > 0 } && sourceName.Length >= 2 && sourceName[0] == '"' && sourceName[^1] == '"')
                sourceName = sourceName[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal);
            if (!seen.Add(parameter.Identifier.Text))
                throw new XpsWebRouteMetadataException($"Parameter '{parameter.Identifier.Text}' has more than one binding attribute.");
            if (kind.Equals("FromBody", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(sourceName))
                throw new XpsWebRouteMetadataException("FromBody does not accept a source name.");
            if (sourceName is { Length: > 0 } && (sourceName.Length > 256 || sourceName.Any(char.IsControl)))
                throw new XpsWebRouteMetadataException("Parameter binding source name is invalid.");
            bindings.Add(new XpsParameterBinding(parameter.Identifier.Text, kind[4..].ToUpperInvariant(),
                string.IsNullOrWhiteSpace(sourceName) ? null : sourceName));
            spans.Add(attribute.Span);
        }

        foreach (var span in spans.OrderByDescending(span => span.Start))
        {
            var end = span.End;
            while (end < source.Length && source[end] is ' ' or '\t') end++;
            source = source.Remove(span.Start, end - span.Start);
        }
        return (bindings.AsReadOnly(), source);
    }

    public static XpsWebRouteParseResult ParseRouteMetadata(string source, CompilationUnitSyntax syntax)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(syntax);
        var declarations = EnumerateDeclarations(syntax).ToArray();
        var metadataLines = ProjectRouteMetadataLines(source, syntax, declarations);
        var parsed = new XpsWebRouteMetadataParser().ParsePolicyLines(metadataLines);
        var routes = new Dictionary<string, XpsWebRouteDescriptor>(parsed.Routes, StringComparer.OrdinalIgnoreCase);
        foreach (var routeName in routes.Keys.ToArray())
        {
            var declaration = declarations.FirstOrDefault(node => node switch
            {
                SubDeclarationSyntax sub => sub.Identifier.Text.Equals(routeName, StringComparison.OrdinalIgnoreCase),
                FunctionDeclarationSyntax function => function.Identifier.Text.Equals(routeName, StringComparison.OrdinalIgnoreCase),
                _ => false
            });
            if (declaration is null) continue;
            var extracted = ExtractParameterBindings(source, declaration);
            routes[routeName] = routes[routeName] with { ParameterBindings = extracted.Bindings };
        }
        var sourceEdits = new List<TextSpan>();
        foreach (var declaration in declarations)
        {
            var attributes = declaration switch
            {
                SubDeclarationSyntax sub => sub.Attributes,
                FunctionDeclarationSyntax function => function.Attributes,
                ClassDeclarationSyntax @class => @class.Attributes,
                FieldDeclarationSyntax field => field.Attributes,
                _ => Array.Empty<AttributeDeclarationSyntax>()
            };
            foreach (var attribute in attributes)
            {
                if (declaration is FieldDeclarationSyntax && attribute.NameText.Equals("JsonName", StringComparison.OrdinalIgnoreCase)) continue;
                sourceEdits.Add(attribute.Span);
            }
        }
        foreach (var directive in syntax.Declarations.OfType<SourceDirectiveDeclarationSyntax>())
            if (directive.DirectiveKind == SourceDirectiveKind.ServerSide) sourceEdits.Add(directive.Span);
        foreach (var parameter in EnumerateDeclarations(syntax).OfType<SubDeclarationSyntax>().SelectMany(sub => sub.Parameters)
                     .Concat(EnumerateDeclarations(syntax).OfType<FunctionDeclarationSyntax>().SelectMany(function => function.Parameters)))
            sourceEdits.AddRange(parameter.Attributes.Where(attribute => IsBindingKind(attribute.Name.Text)).Select(attribute =>
                TextSpan.FromBounds(attribute.OpenBracket.Span.Start, attribute.CloseBracket.Span.End)));
        foreach (var span in sourceEdits.OrderByDescending(span => span.Start).Distinct())
            if (span.Start >= 0 && span.End <= source.Length) source = source.Remove(span.Start, span.Length);
        return parsed with { Source = source.TrimEnd('\r', '\n'), Routes = routes };
    }

    private static IReadOnlyList<XpsWebMetadataLine> ProjectRouteMetadataLines(string source, CompilationUnitSyntax syntax, IReadOnlyList<SyntaxNode> declarations)
    {
        var lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var projected = lines.Select(line => new XpsWebMetadataLine(line)).ToArray();
        var lineOffsets = new List<int> { 0 };
        for (var index = 0; index < source.Length; index++)
            if (source[index] == '\n' || source[index] == '\r' && (index + 1 >= source.Length || source[index + 1] != '\n'))
            {
                if (source[index] == '\r' && index + 1 < source.Length && source[index + 1] == '\n') index++;
                lineOffsets.Add(index + 1);
            }
        void SetLine(int offset, string value, XpsWebMetadataLineKind kind = XpsWebMetadataLineKind.Other, string? name = null, string? attributeValue = null)
        {
            if (offset < 0 || offset > source.Length) return;
            var line = lineOffsets.BinarySearch(offset);
            if (line < 0) line = ~line - 1;
            if (line >= 0 && line < projected.Length) projected[line] = new XpsWebMetadataLine(value, kind, name, attributeValue);
        }
        foreach (var declaration in declarations)
        {
            var attributes = declaration switch
            {
                SubDeclarationSyntax sub => sub.Attributes,
                FunctionDeclarationSyntax function => function.Attributes,
                ClassDeclarationSyntax @class => @class.Attributes,
                FieldDeclarationSyntax field => field.Attributes,
                _ => Array.Empty<AttributeDeclarationSyntax>()
            };
            foreach (var attribute in attributes)
                SetLine(attribute.Span.Start, attribute.SourceText, XpsWebMetadataLineKind.Attribute,
                    attribute.NameText, attribute.ValueText.Length == 0 ? null : attribute.ValueText);
            switch (declaration)
            {
                case SubDeclarationSyntax sub:
                    SetLine(sub.SubKeyword.Span.Start, "Sub " + sub.Identifier.Text + "()", XpsWebMetadataLineKind.Procedure, sub.Identifier.Text);
                    break;
                case FunctionDeclarationSyntax function:
                    SetLine(function.FunctionKeyword.Span.Start, "Function " + function.Identifier.Text + "()", XpsWebMetadataLineKind.Procedure, function.Identifier.Text);
                    break;
                case ClassDeclarationSyntax @class:
                    SetLine(@class.ClassKeyword.Span.Start, "Class " + @class.Identifier.Text, XpsWebMetadataLineKind.ClassStart, @class.Identifier.Text);
                    SetLine(@class.EndClassKeyword.Span.Start, "End Class", XpsWebMetadataLineKind.ClassEnd);
                    break;
                case FieldDeclarationSyntax field:
                    if (field.JsonNameAttribute is { } jsonName)
                        SetLine(jsonName.Span.Start, "[JsonName(\"" + (jsonName.Name.Value as string ?? jsonName.Name.Text) + "\")]");
                    SetLine(field.Span.Start, field.Identifier.Text + " As " + field.Type.Identifier.Text, XpsWebMetadataLineKind.Field, field.Identifier.Text);
                    break;
            }
        }
        foreach (var directive in syntax.Declarations.OfType<SourceDirectiveDeclarationSyntax>())
        {
            if (directive.DirectiveKind is SourceDirectiveKind.Platform or SourceDirectiveKind.Compile)
            {
                var name = directive.DirectiveKind == SourceDirectiveKind.Platform ? "Platform" : "Compile";
                var separator = directive.Arguments.FirstOrDefault(argument => argument.Kind == SyntaxKind.ColonToken);
                var value = separator is null ? null : string.Concat(directive.Arguments.SkipWhile(argument => argument != separator).Skip(1)
                    .TakeWhile(argument => argument.Kind != SyntaxKind.CloseBracketToken).Select(argument => argument.Text)).Trim();
                SetLine(directive.Span.Start, directive.DirectiveToken.Text, XpsWebMetadataLineKind.Attribute, name, value);
            }
            else SetLine(directive.Span.Start, directive.DirectiveToken.Text);
        }
        return projected;
    }

    private static bool IsCommentLine(string line) => line.TrimStart().StartsWith("'", StringComparison.Ordinal);

    private static bool IsBindingKind(string kind) =>
        kind.Equals("FromRoute", StringComparison.OrdinalIgnoreCase) || kind.Equals("FromQuery", StringComparison.OrdinalIgnoreCase) ||
        kind.Equals("FromBody", StringComparison.OrdinalIgnoreCase) || kind.Equals("FromHeader", StringComparison.OrdinalIgnoreCase) ||
        kind.Equals("FromCookie", StringComparison.OrdinalIgnoreCase);

    public static bool HasEntryPoint(string source, params string[] names)
    {
        var syntax = new DeclarationParser(source).ParseCompilationUnit();
        return EnumerateDeclarations(syntax).Any(declaration => declaration switch
        {
            SubDeclarationSyntax sub => names.Contains(sub.Identifier.Text, StringComparer.OrdinalIgnoreCase),
            FunctionDeclarationSyntax function => names.Contains(function.Identifier.Text, StringComparer.OrdinalIgnoreCase),
            _ => false
        });
    }

    public static string EnsureEntryPoint(string source, IReadOnlyDictionary<string, XpsWebRouteDescriptor> routes)
    {
        if (HasEntryPoint(source, "Main")) return source;
        var entry = routes.ContainsKey("Index") ? "Index" : routes.Count == 1 ? routes.Keys.Single() : null;
        if (entry is null) throw new XpsWebCompilationException("browser-wasm source must define Main, Index, or exactly one exported route.");
        return source + Environment.NewLine + Environment.NewLine + "Public Sub Main()" + Environment.NewLine + "    Call " + entry + "()" + Environment.NewLine + "End Sub" + Environment.NewLine;
    }

    public static string EnsureCompilerEntryPoint(string source)
    {
        if (HasEntryPoint(source, "Main", "Initialize")) return source;
        return source + Environment.NewLine + Environment.NewLine + "Public Sub Main()" + Environment.NewLine + "End Sub" + Environment.NewLine;
    }

    public static string AddByValToBoundRouteParameters(string source, IReadOnlyDictionary<string, XpsWebRouteDescriptor> routes)
    {
        var syntax = new DeclarationParser(source).ParseCompilationUnit();
        var parameters = EnumerateDeclarations(syntax).SelectMany(declaration => declaration switch
        {
            SubDeclarationSyntax sub => sub.Parameters.Select(parameter => (Procedure: sub.Identifier.Text, Parameter: parameter)),
            FunctionDeclarationSyntax function => function.Parameters.Select(parameter => (Procedure: function.Identifier.Text, Parameter: parameter)),
            _ => Enumerable.Empty<(string Procedure, ParameterSyntax Parameter)>()
        });
        var bound = routes.Values.SelectMany(route => (route.ParameterBindings ?? []).Select(binding => (Procedure: route.ProcedureName, binding.ParameterName)))
            .ToHashSet();
        var edits = parameters
            .Where(item => bound.Contains((item.Procedure, item.Parameter.Identifier.Text)) && item.Parameter.IsByRef)
            .Select(item => (Start: item.Parameter.Identifier.Span.Start, Length: 0, Text: "ByVal "))
            .OrderByDescending(edit => edit.Start)
            .ToArray();
        foreach (var edit in edits) source = source.Insert(edit.Start, edit.Text);
        return source;
    }

    public static string AddByValToProcedures(string source, IEnumerable<string> procedureNames)
    {
        var names = procedureNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var syntax = new DeclarationParser(source).ParseCompilationUnit();
        var parameters = EnumerateDeclarations(syntax).SelectMany(declaration => declaration switch
        {
            SubDeclarationSyntax sub => names.Contains(sub.Identifier.Text) ? sub.Parameters : [],
            FunctionDeclarationSyntax function => names.Contains(function.Identifier.Text) ? function.Parameters : [],
            _ => []
        });
        var insertions = parameters
            .Where(parameter => parameter.IsByRef)
            .Select(parameter => parameter.Identifier.Span.Start)
            .Distinct()
            .OrderDescending()
            .ToArray();
        foreach (var insertion in insertions) source = source.Insert(insertion, "ByVal ");
        return source;
    }

    private static IEnumerable<SyntaxNode> EnumerateDeclarations(CompilationUnitSyntax syntax)
    {
        foreach (var declaration in syntax.Declarations)
        {
            yield return declaration;
            if (declaration is ClassDeclarationSyntax @class)
                foreach (var member in @class.Members) yield return member;
        }
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode root)
    {
        var pending = new Stack<SyntaxNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            yield return current;
            IEnumerable<SyntaxNode> children = current switch
            {
                CompilationUnitSyntax unit => unit.Declarations.Concat(unit.TopLevelStatements),
                ClassDeclarationSyntax @class => @class.Members,
                SubDeclarationSyntax sub => sub.Statements,
                FunctionDeclarationSyntax function => function.Statements,
                IfStatementSyntax conditional => conditional.ThenStatements.Cast<SyntaxNode>().Concat(conditional.ElseIfClauses).Concat(conditional.ElseStatements),
                ElseIfClauseSyntax clause => clause.Statements,
                SelectStatementSyntax select => select.Cases,
                CaseClauseSyntax clause => clause.Statements,
                WhileStatementSyntax loop => loop.Statements,
                DoStatementSyntax loop => loop.Statements,
                ForStatementSyntax loop => loop.Statements,
                ForAllStatementSyntax loop => loop.Statements,
                WithStatementSyntax with => with.Statements,
                _ => []
            };
            foreach (var child in children) pending.Push(child);
        }
    }
}
