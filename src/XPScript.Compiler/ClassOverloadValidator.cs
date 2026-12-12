using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class ClassOverloadValidator
{
    private sealed record Parameter(string Name, string Type, bool IsArray, bool IsOptional, bool IsByRef);
    private sealed record Method(string ClassName, string Name, bool IsFunction, IReadOnlyList<Parameter> Parameters, int Line);
    private sealed record InheritanceMember(string Name, string Kind, string Visibility, int Line);
    private sealed record InheritanceClass(string Name, string? BaseName, Dictionary<string, List<InheritanceMember>> Members);
    private sealed record OverrideMember(string ClassName, string Name, string Kind, string Visibility, string Signature, int Line);

    private static readonly Dictionary<string, int> NumericRank = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Byte"] = 0, ["Integer"] = 1, ["Long"] = 2, ["Single"] = 3, ["Double"] = 4, ["Currency"] = 5
    };

    public void Validate(string source, string sourceName, CompilationUnitSyntax syntax)
    {
        var lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        ValidateMemberConflicts(syntax, source, lines, sourceName);
        ValidateParentVisibility(syntax, source, lines, sourceName);
        ValidateOverrideSignatures(syntax, source, lines, sourceName);
        var methods = CollectMethods(syntax, source);
        if (methods.Count == 0) return;
        ValidateDuplicateSignatures(methods, source, sourceName);
        ValidateCalls(syntax, source, methods, sourceName);
    }

    private static void ValidateOverrideSignatures(CompilationUnitSyntax syntax, string source, string[] lines, string sourceName)
    {
        var bases = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var members = new Dictionary<string, List<OverrideMember>>(StringComparer.OrdinalIgnoreCase);
        foreach (var declaration in syntax.Declarations.OfType<ClassDeclarationSyntax>())
        {
            var className = declaration.Identifier.Text;
            bases[className] = declaration.BaseType?.Identifier.Text;
            if (!members.TryGetValue(className, out var classMembers))
            {
                classMembers = [];
                members[className] = classMembers;
            }

            foreach (var member in declaration.Members)
            {
                switch (member)
                {
                    case SubDeclarationSyntax sub when !IsConstructorOrDestructor(sub.Identifier.Text):
                        classMembers.Add(new OverrideMember(className, sub.Identifier.Text, "Sub",
                            NormalizeVisibilityForInheritance(sub.Visibility?.Text ?? string.Empty),
                            BuildOverrideParameterSignature(ParseParameters(sub.Parameters)) + "->",
                            LineNumberAt(source, sub.SubKeyword.Span.Start)));
                        break;
                    case FunctionDeclarationSyntax function when !IsConstructorOrDestructor(function.Identifier.Text):
                        classMembers.Add(new OverrideMember(className, function.Identifier.Text, "Function",
                            NormalizeVisibilityForInheritance(function.Visibility?.Text ?? string.Empty),
                            BuildOverrideParameterSignature(ParseParameters(function.Parameters)) + "->" +
                            NormalizeType(function.ReturnType?.Identifier.Text ?? "Variant"),
                            LineNumberAt(source, function.FunctionKeyword.Span.Start)));
                        break;
                    case PropertyDeclarationSyntax property:
                        var accessor = property.AccessorKeyword.Text.ToUpperInvariant();
                        var type = NormalizeType(property.Type?.Identifier.Text ?? "Variant");
                        var signature = accessor + ":" + BuildOverrideParameterSignature(ParseParameters(property.Parameters)) + "->" + type;
                        classMembers.Add(new OverrideMember(className, property.Identifier.Text, "Property",
                            NormalizeVisibilityForInheritance(property.Visibility?.Text ?? string.Empty), signature,
                            LineNumberAt(source, property.PropertyKeyword.Span.Start)));
                        break;
                }
            }
        }

        foreach (var pair in members)
        {
            if (!bases.TryGetValue(pair.Key, out var baseName) || string.IsNullOrWhiteSpace(baseName) || !members.TryGetValue(baseName, out var baseMembers))
                continue;

            foreach (var child in pair.Value)
            {
                var inherited = FindInheritedOverrideMembers(baseName, child.Name, bases, members).ToArray();
                if (inherited.Length == 0) continue;
                if (inherited.Any(parent => parent.Kind.Equals(child.Kind, StringComparison.OrdinalIgnoreCase) && parent.Signature.Equals(child.Signature, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var original = lines[child.Line - 1];
                var safeSource = CompilerDiagnosticRedaction.MaskStringLiterals(original).TrimEnd();
                var description = $"Class '{child.ClassName}' has an incompatible override for inherited member '{child.Name}'.";
                var diagnostic = new CompileDiagnostic
                {
                    File = sourceName,
                    Line = child.Line,
                    Position = 1,
                    Description = description,
                    DiagnosticCode = CompilerDiagnosticCodes.ConflictingClassMember,
                    Category = "member-resolution",
                    Properties =
                    [
                        new() { Name = "receiverType", Value = child.ClassName },
                        new() { Name = "symbol", Value = child.Name },
                        new() { Name = "symbolKind", Value = child.Kind },
                        new() { Name = "signature", Value = child.Signature },
                        new() { Name = "baseType", Value = baseName },
                        new() { Name = "baseSignature", Value = string.Join(" | ", inherited.Select(m => m.Kind + ":" + m.Signature)) }
                    ],
                    SourceCode = safeSource,
                    MarkedCode = safeSource + Environment.NewLine + "^"
                };
                throw new CompilerException(description, CompilerDiagnosticCodes.ConflictingClassMember, "member-resolution", [diagnostic]);
            }
        }
    }

    private static string BuildOverrideParameterSignature(IReadOnlyList<Parameter> parameters) =>
        string.Join("|", parameters.Select(p => $"{NormalizeType(p.Type)}:{p.IsArray}:{p.IsByRef}"));

    private static IReadOnlyList<Parameter> ParseParameters(IReadOnlyList<ParameterSyntax> parameters) => parameters
        .Select(parameter => new Parameter(parameter.Identifier.Text, parameter.Type?.Identifier.Text ?? "Variant",
            parameter.IsArray, parameter.IsOptional, parameter.Modifier?.Kind == SyntaxKind.ByRefKeyword))
        .ToArray();

    private static bool IsConstructorOrDestructor(string name) =>
        name.Equals("New", StringComparison.OrdinalIgnoreCase) || name.Equals("Delete", StringComparison.OrdinalIgnoreCase);

    private static int LineNumberAt(string source, int offset)
    {
        var line = 1;
        var end = Math.Clamp(offset, 0, source.Length);
        for (var index = 0; index < end; index++)
        {
            if (source[index] == '\r')
            {
                line++;
                if (index + 1 < end && source[index + 1] == '\n') index++;
            }
            else if (source[index] == '\n') line++;
        }
        return line;
    }

    private static int ColumnNumberAt(string source, int offset)
    {
        var lineStart = 0;
        var end = Math.Clamp(offset, 0, source.Length);
        for (var index = 0; index < end; index++)
        {
            if (source[index] == '\r')
            {
                lineStart = index + 1;
                if (index + 1 < end && source[index + 1] == '\n') lineStart = ++index + 1;
            }
            else if (source[index] == '\n') lineStart = index + 1;
        }
        return end - lineStart + 1;
    }

    private static IEnumerable<OverrideMember> FindInheritedOverrideMembers(
        string baseName,
        string memberName,
        IReadOnlyDictionary<string, string?> bases,
        IReadOnlyDictionary<string, List<OverrideMember>> members)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var current = baseName;
        while (!string.IsNullOrWhiteSpace(current) && visited.Add(current))
        {
            if (members.TryGetValue(current, out var declared))
            {
                var accessible = declared
                    .Where(m => m.Name.Equals(memberName, StringComparison.OrdinalIgnoreCase) &&
                                !m.Visibility.Equals("Private", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (accessible.Length > 0)
                    return accessible;
            }

            if (!bases.TryGetValue(current, out var next) || string.IsNullOrWhiteSpace(next))
                break;
            current = next;
        }

        return [];
    }

    private static void ValidateParentVisibility(CompilationUnitSyntax syntax, string source, string[] lines, string sourceName)
    {
        var classes = new Dictionary<string, InheritanceClass>(StringComparer.OrdinalIgnoreCase);
        foreach (var declaration in syntax.Declarations.OfType<ClassDeclarationSyntax>())
        {
            var name = declaration.Identifier.Text;
            var current = new InheritanceClass(name, declaration.BaseType?.Identifier.Text,
                new Dictionary<string, List<InheritanceMember>>(StringComparer.OrdinalIgnoreCase));
            foreach (var member in declaration.Members)
            {
                switch (member)
                {
                    case ConstructorDeclarationSyntax constructor:
                        AddInheritanceMember(current, new InheritanceMember("New", "Constructor",
                            NormalizeVisibilityForInheritance(constructor.Visibility?.Text ?? string.Empty),
                            LineNumberAt(source, constructor.SubKeyword.Span.Start)));
                        break;
                    case SubDeclarationSyntax sub when !sub.Identifier.Text.Equals("Delete", StringComparison.OrdinalIgnoreCase):
                        AddInheritanceMember(current, new InheritanceMember(sub.Identifier.Text, "Sub",
                            NormalizeVisibilityForInheritance(sub.Visibility?.Text ?? string.Empty),
                            LineNumberAt(source, sub.SubKeyword.Span.Start)));
                        break;
                    case FunctionDeclarationSyntax function when !function.Identifier.Text.Equals("Delete", StringComparison.OrdinalIgnoreCase):
                        AddInheritanceMember(current, new InheritanceMember(function.Identifier.Text, "Function",
                            NormalizeVisibilityForInheritance(function.Visibility?.Text ?? string.Empty),
                            LineNumberAt(source, function.FunctionKeyword.Span.Start)));
                        break;
                    case PropertyDeclarationSyntax property:
                        AddInheritanceMember(current, new InheritanceMember(property.Identifier.Text, "Property",
                            NormalizeVisibilityForInheritance(property.Visibility?.Text ?? string.Empty),
                            LineNumberAt(source, property.PropertyKeyword.Span.Start)));
                        break;
                }
            }
            classes[name] = current;
        }

        foreach (var declaration in syntax.Declarations.OfType<ClassDeclarationSyntax>())
        {
            if (declaration.BaseType is null || !classes.TryGetValue(declaration.BaseType.Identifier.Text, out var baseClass))
                continue;

            foreach (var member in declaration.Members)
            {
                foreach (var access in SyntaxNodeTraversal.Descendants(member).OfType<MemberAccessExpressionSyntax>()
                             .Where(access => access.Expression is NameExpressionSyntax receiver &&
                                 receiver.IdentifierToken.Text.Equals("Parent", StringComparison.OrdinalIgnoreCase)))
                {
                    var name = access.NameToken.Text;
                    // Parent.New has structural constructor-placement rules. Leave it
                    // to AstClassConstructorSupport.Body so late, duplicate, nested and
                    // root Parent.New uses retain the dedicated XPS1012 diagnostic
                    // instead of being classified as an unknown base member here.
                    if (name.Equals("New", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var lineNumber = LineNumberAt(source, access.Span.Start);
                    var position = ColumnNumberAt(source, access.Span.Start);
                    var safeSource = CompilerDiagnosticRedaction.MaskStringLiterals(lines[lineNumber - 1]).TrimEnd();
                    if (!baseClass.Members.TryGetValue(name, out var members) || members.Count == 0)
                    {
                        var description = $"Parent base type '{baseClass.Name}' has no member '{name}'.";
                        var diagnostic = new CompileDiagnostic
                        {
                            File = sourceName,
                            Line = lineNumber,
                            Position = position,
                            Description = description,
                            DiagnosticCode = CompilerDiagnosticCodes.UnknownMember,
                            Category = "member-resolution",
                            Properties =
                            [
                                new() { Name = "receiverType", Value = baseClass.Name },
                                new() { Name = "symbol", Value = name },
                                new() { Name = "symbolKind", Value = "member" }
                            ],
                            SourceCode = safeSource,
                            MarkedCode = safeSource + Environment.NewLine + new string(' ', Math.Max(0, position - 1)) + "^"
                        };
                        throw new CompilerException(description, CompilerDiagnosticCodes.UnknownMember, "member-resolution", [diagnostic]);
                    }

                    if (members.Any(member => !member.Visibility.Equals("Private", StringComparison.OrdinalIgnoreCase)))
                        continue;

                    var privateDescription = $"Parent cannot access Private base member '{baseClass.Name}.{name}'.";
                    var privateDiagnostic = new CompileDiagnostic
                    {
                        File = sourceName,
                        Line = lineNumber,
                        Position = position,
                        Description = privateDescription,
                        DiagnosticCode = CompilerDiagnosticCodes.UnknownMember,
                        Category = "member-resolution",
                        Properties =
                        [
                            new() { Name = "receiverType", Value = baseClass.Name },
                            new() { Name = "symbol", Value = name },
                            new() { Name = "symbolKind", Value = members[0].Kind },
                            new() { Name = "visibility", Value = "Private" }
                        ],
                        SourceCode = safeSource,
                        MarkedCode = safeSource + Environment.NewLine + new string(' ', Math.Max(0, position - 1)) + "^"
                    };
                    throw new CompilerException(privateDescription, CompilerDiagnosticCodes.UnknownMember, "member-resolution", [privateDiagnostic]);
                }
            }
        }
    }

    private static void AddInheritanceMember(InheritanceClass target, InheritanceMember member)
    {
        if (!target.Members.TryGetValue(member.Name, out var members))
            target.Members[member.Name] = members = [];
        members.Add(member);
    }

    private static string NormalizeVisibilityForInheritance(string value) =>
        value.Equals("Private", StringComparison.OrdinalIgnoreCase) ? "Private" : "Public";

    private static void ValidateMemberConflicts(CompilationUnitSyntax syntax, string source, string[] lines, string sourceName)
    {
        foreach (var declaration in syntax.Declarations.OfType<ClassDeclarationSyntax>())
        {
            var members = new Dictionary<string, (string Kind, int Line)>(StringComparer.OrdinalIgnoreCase);
            foreach (var member in declaration.Members.OrderBy(member => member.Span.Start))
            {
                var (name, kind, start) = member switch
                {
                    FieldDeclarationSyntax field => (field.Identifier.Text, "field", field.Span.Start),
                    PropertyDeclarationSyntax property => (property.Identifier.Text, "property", property.PropertyKeyword.Span.Start),
                    _ => (string.Empty, string.Empty, -1)
                };
                if (start < 0) continue;
                var lineNumber = LineNumberAt(source, start);
                ValidateMemberKind(name, kind, declaration.Identifier.Text, lineNumber,
                    lines[lineNumber - 1], sourceName, members);
            }
        }
    }

    private static void ValidateMemberKind(
        string name,
        string kind,
        string className,
        int lineNumber,
        string original,
        string sourceName,
        Dictionary<string, (string Kind, int Line)> members)
    {
        if (members.TryGetValue(name, out var previous))
        {
            if (previous.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase)) return;
            var safeSource = CompilerDiagnosticRedaction.MaskStringLiterals(original).TrimEnd();
            var description = $"Class '{className}' cannot declare field and property '{name}' with the same name; the conflicting {previous.Kind} was declared on line {previous.Line}.";
            var diagnostic = new CompileDiagnostic
            {
                File = sourceName,
                Line = lineNumber,
                Position = 1,
                Description = description,
                DiagnosticCode = CompilerDiagnosticCodes.ConflictingClassMember,
                Category = "member-resolution",
                Properties =
                [
                    new() { Name = "receiverType", Value = className },
                    new() { Name = "symbol", Value = name },
                    new() { Name = "symbolKind", Value = kind },
                    new() { Name = "conflictingSymbolKind", Value = previous.Kind },
                    new() { Name = "previousLine", Value = previous.Line.ToString() }
                ],
                SourceCode = safeSource,
                MarkedCode = safeSource + Environment.NewLine + "^"
            };
            throw new CompilerException(description, CompilerDiagnosticCodes.ConflictingClassMember, "member-resolution", [diagnostic]);
        }

        members[name] = (kind, lineNumber);
    }

    private static List<Method> CollectMethods(CompilationUnitSyntax syntax, string source)
    {
        var result = new List<Method>();
        foreach (var declaration in syntax.Declarations.OfType<ClassDeclarationSyntax>())
        {
            foreach (var member in declaration.Members)
            {
                var method = member switch
                {
                    SubDeclarationSyntax sub => new Method(declaration.Identifier.Text, sub.Identifier.Text, false,
                        ParseParameters(sub.Parameters), LineNumberAt(source, sub.Identifier.Span.Start)),
                    FunctionDeclarationSyntax function => new Method(declaration.Identifier.Text, function.Identifier.Text, true,
                        ParseParameters(function.Parameters), LineNumberAt(source, function.Identifier.Span.Start)),
                    ConstructorDeclarationSyntax constructor => new Method(declaration.Identifier.Text, "New", false,
                        ParseParameters(constructor.Parameters), LineNumberAt(source, constructor.NewKeyword.Span.Start)),
                    _ => null
                };
                if (method is not null && !IsConstructorOrDestructor(method.Name)) result.Add(method);
            }
        }
        return result;
    }

    private static void ValidateDuplicateSignatures(IReadOnlyList<Method> methods, string source, string sourceName)
    {
        var lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        foreach (var group in methods.GroupBy(m => (m.ClassName.ToUpperInvariant(), m.Name.ToUpperInvariant())))
        {
            var seen = new Dictionary<string, Method>(StringComparer.OrdinalIgnoreCase);
            foreach (var method in group)
            {
                var signature = string.Join("|", method.Parameters.Select(p => $"{EffectiveClrType(p.Type)}:{p.IsArray}:{p.IsByRef}"));
                if (seen.TryGetValue(signature, out var previous))
                {
                    var safeSource = CompilerDiagnosticRedaction.MaskStringLiterals(lines[method.Line - 1]).TrimEnd();
                    var description = $"Duplicate overload '{method.ClassName}.{method.Name}' has the same effective parameter signature as line {previous.Line}.";
                    var diagnostic = new CompileDiagnostic
                    {
                        File = sourceName,
                        Line = method.Line,
                        Position = 1,
                        Description = description,
                        DiagnosticCode = CompilerDiagnosticCodes.DuplicateOverload,
                        Category = "overload-resolution",
                        Properties =
                        [
                            new() { Name = "receiverType", Value = method.ClassName },
                            new() { Name = "symbol", Value = method.Name },
                            new() { Name = "symbolKind", Value = "method" },
                            new() { Name = "signature", Value = FormatSignature(method) },
                            new() { Name = "previousLine", Value = previous.Line.ToString() }
                        ],
                        SourceCode = safeSource,
                        MarkedCode = safeSource + Environment.NewLine + "^"
                    };
                    throw new CompilerException(description, CompilerDiagnosticCodes.DuplicateOverload, "overload-resolution", [diagnostic]);
                }
                seen[signature] = method;
            }
        }
    }

    private static void ValidateCalls(CompilationUnitSyntax syntax, string source, IReadOnlyList<Method> methods, string sourceName)
    {
        var sourceLines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        foreach (var declaration in syntax.Declarations)
        {
            if (declaration is ClassDeclarationSyntax classDeclaration)
            {
                foreach (var member in classDeclaration.Members)
                    switch (member)
                    {
                        case SubDeclarationSyntax sub:
                            ValidateProcedureCalls(sub.Statements, sub.Parameters, classDeclaration.Identifier.Text);
                            break;
                        case FunctionDeclarationSyntax function:
                            ValidateProcedureCalls(function.Statements, function.Parameters, classDeclaration.Identifier.Text);
                            break;
                        case ConstructorDeclarationSyntax constructor:
                            ValidateProcedureCalls(constructor.Statements, constructor.Parameters, classDeclaration.Identifier.Text);
                            break;
                    }
                continue;
            }

            switch (declaration)
            {
                case SubDeclarationSyntax sub:
                    ValidateProcedureCalls(sub.Statements, sub.Parameters, null);
                    break;
                case FunctionDeclarationSyntax function:
                    ValidateProcedureCalls(function.Statements, function.Parameters, null);
                    break;
            }
        }

        void ValidateProcedureCalls(IReadOnlyList<StatementSyntax> statements, IReadOnlyList<ParameterSyntax> parameters, string? currentClass)
        {
            var variables = new Dictionary<string, (string Type, bool IsArray)>(StringComparer.OrdinalIgnoreCase);
            foreach (var parameter in ParseParameters(parameters))
                variables[parameter.Name] = (parameter.Type, parameter.IsArray);

            var nodes = statements.SelectMany(SyntaxNodeTraversal.Descendants)
                .OrderBy(node => node.Span.Start)
                .ThenBy(node => node.Span.Length);
            foreach (var node in nodes)
            {
                if (node is DimStatementSyntax dim && dim.TypeNameToken is { } typeName)
                {
                    variables[dim.IdentifierToken.Text] = (NormalizeType(typeName.Text), dim.IsArray);
                    continue;
                }
                if (node is not CallExpressionSyntax call || call.Target is not MemberAccessExpressionSyntax member ||
                    member.Expression is not NameExpressionSyntax receiver)
                    continue;

                var target = receiver.IdentifierToken.Text;
                string? receiverType = target.Equals("Me", StringComparison.OrdinalIgnoreCase)
                    ? currentClass
                    : variables.TryGetValue(target, out var variable) && !variable.IsArray ? variable.Type : null;
                if (receiverType is null) continue;

                var candidates = methods.Where(method => method.ClassName.Equals(receiverType, StringComparison.OrdinalIgnoreCase) &&
                    method.Name.Equals(member.NameToken.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (candidates.Length < 2) continue;

                var arguments = call.Arguments;
                var lineNumber = LineNumberAt(source, call.Span.Start);
                var original = lineNumber <= sourceLines.Length ? sourceLines[lineNumber - 1] : string.Empty;
                ResolveCall(candidates, arguments, variables, sourceName, lineNumber,
                    CompilerDiagnosticRedaction.MaskStringLiterals(original).TrimEnd(), target + "." + member.NameToken.Text);
            }
        }
    }

    private static void ResolveCall(IReadOnlyList<Method> candidates, IReadOnlyList<ExpressionSyntax> arguments, Dictionary<string, (string Type, bool IsArray)> variables, string sourceName, int lineNumber, string original, string displayName)
    {
        var scored = new List<(Method Method, int Score)>();
        foreach (var candidate in candidates)
        {
            var required = candidate.Parameters.Count(p => !p.IsOptional);
            if (arguments.Count < required || arguments.Count > candidate.Parameters.Count) continue;
            var total = (candidate.Parameters.Count - arguments.Count) * 2;
            var valid = true;
            for (var index = 0; index < arguments.Count; index++)
            {
                var parameter = candidate.Parameters[index];
                var argument = arguments[index];
                if (parameter.IsByRef && argument is not NameExpressionSyntax) { valid = false; break; }
                var score = MatchScore(parameter, InferType(argument, variables));
                if (score < 0) { valid = false; break; }
                total += score;
            }
            if (valid) scored.Add((candidate, total));
        }

        var safeSource = CompilerDiagnosticRedaction.MaskStringLiterals(original).TrimEnd();
        if (scored.Count == 0)
        {
            var supplied = string.Join(", ", arguments.Select(a => InferType(a, variables)?.Type ?? "Unknown"));
            throw OverloadDiagnosticException(
                sourceName, lineNumber, safeSource,
                $"No overload of '{displayName}' matches supplied signature ({supplied}).",
                CompilerDiagnosticCodes.NoMatchingOverload,
                displayName, supplied, candidates);
        }
        var bestScore = scored.Min(x => x.Score);
        var best = scored.Where(x => x.Score == bestScore).ToArray();
        if (best.Length > 1)
            throw OverloadDiagnosticException(
                sourceName, lineNumber, safeSource,
                $"Ambiguous overload call '{displayName}'; {best.Length} overloads are equally specific.",
                CompilerDiagnosticCodes.AmbiguousOverload,
                displayName,
                string.Join(", ", arguments.Select(a => InferType(a, variables)?.Type ?? "Unknown")),
                best.Select(x => x.Method).ToArray());
    }


    private static CompilerException OverloadDiagnosticException(
        string sourceName,
        int lineNumber,
        string safeSource,
        string description,
        string diagnosticCode,
        string symbol,
        string suppliedSignature,
        IReadOnlyList<Method> candidates)
    {
        var properties = new List<CompileDiagnosticProperty>
        {
            new() { Name = "symbol", Value = symbol },
            new() { Name = "symbolKind", Value = "method" },
            new() { Name = "receiverType", Value = candidates.Count > 0 ? candidates[0].ClassName : "" },
            new() { Name = "suppliedSignature", Value = suppliedSignature }
        };
        foreach (var candidate in candidates.OrderBy(FormatSignature, StringComparer.OrdinalIgnoreCase))
            properties.Add(new CompileDiagnosticProperty { Name = "candidateSignature", Value = FormatSignature(candidate) });

        var diagnostic = new CompileDiagnostic
        {
            File = sourceName,
            Line = lineNumber,
            Position = 1,
            Description = description,
            DiagnosticCode = diagnosticCode,
            Category = "overload-resolution",
            Properties = properties,
            SourceCode = safeSource,
            MarkedCode = safeSource + Environment.NewLine + "^"
        };
        return new CompilerException(description, diagnosticCode, "overload-resolution", [diagnostic]);
    }

    private static string FormatSignature(Method method) =>
        method.ClassName + "." + method.Name + "(" +
        string.Join(", ", method.Parameters.Select(p => (p.IsByRef ? "ByRef " : "ByVal ") + p.Name + " As " + p.Type + (p.IsArray ? "()" : "") + (p.IsOptional ? " Optional" : ""))) + ")";

    private static int MatchScore(Parameter parameter, (string Type, bool IsArray)? actual)
    {
        if (actual is null) return parameter.Type.Equals("Variant", StringComparison.OrdinalIgnoreCase) ? 40 : 25;
        if (parameter.IsArray != actual.Value.IsArray) return -1;
        var expected = NormalizeType(parameter.Type); var actualType = NormalizeType(actual.Value.Type);
        if (expected.Equals(actualType, StringComparison.OrdinalIgnoreCase)) return 0;
        if (expected.Equals("Variant", StringComparison.OrdinalIgnoreCase)) return 30;
        if (actualType.Equals("Variant", StringComparison.OrdinalIgnoreCase)) return 20;
        if (expected.Equals("Object", StringComparison.OrdinalIgnoreCase) && !IsScalarBuiltIn(actualType)) return 10;
        if (NumericRank.TryGetValue(expected, out var er) && NumericRank.TryGetValue(actualType, out var ar)) return er >= ar ? 1 + er - ar : 8 + ar - er;
        return -1;
    }

    private static (string Type, bool IsArray)? InferType(ExpressionSyntax expression, Dictionary<string, (string Type, bool IsArray)> variables)
    {
        return expression switch
        {
            NameExpressionSyntax name when variables.TryGetValue(name.IdentifierToken.Text, out var variable) => variable,
            LiteralExpressionSyntax literal => literal.LiteralToken.Kind switch
            {
                SyntaxKind.StringToken => ("String", false),
                SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword => ("Boolean", false),
                SyntaxKind.NumberToken when literal.Value is float or double or decimal => ("Double", false),
                SyntaxKind.NumberToken => ("Integer", false),
                SyntaxKind.NothingKeyword => ("Object", false),
                _ => null
            },
            ParenthesizedExpressionSyntax parenthesized => InferType(parenthesized.Expression, variables),
            UnaryExpressionSyntax unary => InferType(unary.Operand, variables),
            CallExpressionSyntax { Target: NameExpressionSyntax target }
                when target.IdentifierToken.Text.Equals("DateNumber", StringComparison.OrdinalIgnoreCase) ||
                     target.IdentifierToken.Text.Equals("DateValue", StringComparison.OrdinalIgnoreCase) ||
                     target.IdentifierToken.Text.Equals("CDate", StringComparison.OrdinalIgnoreCase) ||
                     target.IdentifierToken.Text.Equals("CDat", StringComparison.OrdinalIgnoreCase) => ("Date", false),
            _ => null
        };
    }

    private static bool IsScalarBuiltIn(string type) => type.Equals("String", StringComparison.OrdinalIgnoreCase) || type.Equals("Date", StringComparison.OrdinalIgnoreCase) || type.Equals("Boolean", StringComparison.OrdinalIgnoreCase) || NumericRank.ContainsKey(type);
    private static string EffectiveClrType(string type) => type.Equals("Variant", StringComparison.OrdinalIgnoreCase) || type.Equals("Object", StringComparison.OrdinalIgnoreCase) ? "Object" : NormalizeType(type);
    private static string NormalizeType(string type) => type.Trim() switch { var x when x.Equals("Int", StringComparison.OrdinalIgnoreCase) => "Integer", var x when x.Equals("Bool", StringComparison.OrdinalIgnoreCase) => "Boolean", _ => type.Trim() };

}
