using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class ArchiveCapabilityValidator
{
    private sealed record ArchiveFieldState(ArchiveMode Mode, bool PasswordConfigured);
    private sealed record ProcedureScope(
        int StartLine,
        int EndLine,
        IReadOnlyList<string> Parameters,
        IReadOnlyDictionary<string, ArchiveFieldState> ClassArchiveFields,
        bool IsClassConstructor);
    private sealed record ClassScope(
        ClassDeclarationSyntax Declaration,
        int StartLine,
        int EndLine,
        IReadOnlyDictionary<string, ArchiveFieldState> ArchiveFields);

    private enum ArchiveMode
    {
        Unknown,
        ZipOnly,
        Extended
    }

    private static readonly HashSet<string> ExtendedFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "7Z", "7ZIP", "SEVENZIP",
        "RAR",
        "TAR",
        "GZ", "GZIP",
        "TAR.GZ", "TGZ", "TARGZIP",
        "TAR.BZ2", "TBZ", "TBZ2", "TARBZIP2",
        "TAR.LZ", "TLZ", "TARLZIP",
        "BZ2", "BZIP2",
        "LZ", "LZIP",
        "XZ",
        "ZST", "ZSTD", "ZSTANDARD"
    };

    private static readonly HashSet<string> ExtendedWritableFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "7Z", "7ZIP", "SEVENZIP",
        "TAR",
        "GZ", "GZIP",
        "TAR.GZ", "TGZ", "TARGZIP",
        "TAR.BZ2", "TBZ", "TBZ2", "TARBZIP2",
        "TAR.LZ", "TLZ", "TARLZIP"
    };

    private static readonly HashSet<string> ReadOnlyCreateFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "RAR",
        "BZ2", "BZIP2",
        "LZ", "LZIP",
        "XZ",
        "ZST", "ZSTD", "ZSTANDARD"
    };

    public void Validate(string source, string sourceName)
    {
        var normalizedSource = source.Replace("\r\n", "\n").Replace('\r', '\n');
        var compilation = new DeclarationParser(normalizedSource).ParseCompilationUnit();
        ValidateParsed(compilation, normalizedSource, sourceName);
    }

    public void ValidateParsed(CompilationUnitSyntax compilation, string source, string sourceName)
    {
        var normalizedSource = source.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalizedSource.Split('\n');
        var classScopes = compilation.Declarations.OfType<ClassDeclarationSyntax>()
            .Select(declaration => new ClassScope(
                declaration,
                LineNumberAt(source, declaration.Span.Start),
                LineNumberAt(source, Math.Max(declaration.Span.Start, declaration.Span.End - 1)),
                GetClassArchiveFieldStates(declaration)))
            .ToArray();
        var procedureScopes = GetProcedureScopes(compilation, source, classScopes);
        var statementsByLine = GetProcedureStatements(compilation, source);
        var topLevelStatementsByLine = compilation.TopLevelStatements
            .SelectMany(FlattenStatements)
            .GroupBy(statement => LineNumberAt(source, statement.Span.Start))
            .ToDictionary(group => group.Key,
                group => (IReadOnlyList<StatementSyntax>)group.OrderBy(statement => statement.Span.Start).ToArray());
        var moduleFieldsByLine = compilation.Declarations.OfType<ModuleFieldDeclarationSyntax>()
            .SelectMany(declaration => declaration.Fields)
            .GroupBy(field => LineNumberAt(source, field.Span.Start))
            .ToDictionary(group => group.Key, group => (IReadOnlyList<ModuleFieldDeclaratorSyntax>)group.ToArray());
        var moduleModes = new Dictionary<string, ArchiveMode>(StringComparer.OrdinalIgnoreCase);
        var modulePasswordConfigured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var modes = moduleModes;
        var passwordConfigured = modulePasswordConfigured;
        HashSet<string>? procedureLocals = null;

        var eventLines = procedureScopes.SelectMany(scope => new[] { scope.StartLine, scope.EndLine + 1 })
            .Concat(moduleFieldsByLine.Keys)
            .Concat(statementsByLine.Keys)
            .Concat(topLevelStatementsByLine.Keys)
            .Concat(classScopes.SelectMany(scope => new[] { scope.StartLine, scope.EndLine + 1 }))
            .Where(line => line > 0 && line <= lines.Length)
            .Distinct()
            .Order()
            .ToArray();

        foreach (var lineNumber in eventLines)
        {
            var original = lines[lineNumber - 1];

            var procedureScope = procedureScopes.FirstOrDefault(scope => scope.StartLine == lineNumber);
            if (procedureScope is not null)
            {
                modes = new Dictionary<string, ArchiveMode>(moduleModes, StringComparer.OrdinalIgnoreCase);
                passwordConfigured = new HashSet<string>(modulePasswordConfigured, StringComparer.OrdinalIgnoreCase);
                procedureLocals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (name, state) in procedureScope.ClassArchiveFields)
                {
                    modes[name] = procedureScope.IsClassConstructor ? ArchiveMode.Unknown : state.Mode;
                    if (!procedureScope.IsClassConstructor && state.PasswordConfigured)
                        passwordConfigured.Add(name);
                }
                foreach (var name in procedureScope.Parameters)
                {
                    procedureLocals.Add(name);
                    modes.Remove(name);
                    passwordConfigured.Remove(name);
                }
                continue;
            }

            if (procedureLocals is not null && procedureScopes.Any(scope => scope.EndLine + 1 == lineNumber))
            {
                foreach (var name in moduleModes.Keys.ToArray())
                {
                    if (procedureLocals.Contains(name)) continue;
                    if (modes.TryGetValue(name, out var mode)) moduleModes[name] = mode;
                    else moduleModes.Remove(name);
                    modulePasswordConfigured.Remove(name);
                    if (passwordConfigured.Contains(name)) modulePasswordConfigured.Add(name);
                }

                modes = moduleModes;
                passwordConfigured = modulePasswordConfigured;
                procedureLocals = null;
                continue;
            }

            if (procedureLocals is null && moduleFieldsByLine.TryGetValue(lineNumber, out var moduleFields))
            {
                foreach (var field in moduleFields)
                    UpdateModuleArchiveState(field, modes, passwordConfigured, sourceName, lineNumber, original);
                continue;
            }

            if (procedureLocals is null && classScopes.Any(scope => scope.StartLine <= lineNumber && scope.EndLine >= lineNumber))
                continue;

            IEnumerable<StatementSyntax> statements;
            if (procedureLocals is not null)
            {
                statements = statementsByLine.GetValueOrDefault(lineNumber) ?? [];
            }
            else
            {
                statements = topLevelStatementsByLine.GetValueOrDefault(lineNumber) ?? [];
            }

            foreach (var parsedStatement in statements)
            {
                if (parsedStatement is DimStatementSyntax dim)
                {
                    var name = dim.IdentifierToken.Text;
                    procedureLocals?.Add(name);
                    if (dim.TypeNameToken?.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        modes[name] = dim.Initializer is NewExpressionSyntax dimConstruction &&
                            dimConstruction.TypeName.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase)
                            ? DetermineMode(dimConstruction.Arguments, sourceName, lineNumber, original)
                            : ArchiveMode.Unknown;
                        passwordConfigured.Remove(name);
                    }
                    else
                    {
                        modes.Remove(name);
                        passwordConfigured.Remove(name);
                    }
                    continue;
                }

                var assignment = parsedStatement switch
                {
                    AssignmentStatementSyntax plain => (plain.Target, plain.Expression),
                    SetStatementSyntax set => (set.Target, set.Expression),
                    _ => (null, null)
                };
                if (assignment.Item1 is NameExpressionSyntax target &&
                    assignment.Item2 is NewExpressionSyntax assignmentConstruction &&
                    assignmentConstruction.TypeName.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase) &&
                    modes.ContainsKey(target.IdentifierToken.Text))
                {
                    var name = target.IdentifierToken.Text;
                    modes[name] = DetermineMode(assignmentConstruction.Arguments, sourceName, lineNumber, original);
                    passwordConfigured.Remove(name);
                }

                foreach (var item in modes)
                {
                    var accesses = MemberAccesses(parsedStatement).Where(access => IsDirectMemberOf(access, item.Key)).ToArray();
                    var passwordSet = accesses.Any(access => IsMember(access, "Password") && IsAssignmentTarget(parsedStatement, access));
                    if (item.Value == ArchiveMode.ZipOnly)
                    {
                        if (passwordSet)
                            throw RequiresExtended(sourceName, lineNumber, original, item.Key,
                                "Archive.Password for ZIP encryption/decryption");
                        if (accesses.Any(access => IsMember(access, "IsEncrypted")))
                            throw RequiresExtended(sourceName, lineNumber, original, item.Key,
                                "Archive.IsEncrypted for ZIP encryption detection");
                        if (TryCreateFormat(parsedStatement, item.Key, out var zipOnlyFormat))
                        {
                            if (ReadOnlyCreateFormats.Contains(zipOnlyFormat))
                                throw UnsupportedCreate(sourceName, lineNumber, original, zipOnlyFormat);
                            if (!zipOnlyFormat.Equals("ZIP", StringComparison.OrdinalIgnoreCase) && ExtendedFormats.Contains(zipOnlyFormat))
                                throw RequiresExtended(sourceName, lineNumber, original, item.Key,
                                    $"Archive.Create(\"{zipOnlyFormat}\")");
                        }
                        continue;
                    }

                    if (item.Value != ArchiveMode.Extended) continue;
                    if (TryCreateFormat(parsedStatement, item.Key, out var extendedFormat))
                    {
                        if (ReadOnlyCreateFormats.Contains(extendedFormat) ||
                            (!extendedFormat.Equals("ZIP", StringComparison.OrdinalIgnoreCase) &&
                             ExtendedFormats.Contains(extendedFormat) && !ExtendedWritableFormats.Contains(extendedFormat)))
                            throw UnsupportedCreate(sourceName, lineNumber, original, extendedFormat);
                    }

                    if (passwordSet) passwordConfigured.Add(item.Key);
                    if (passwordConfigured.Contains(item.Key) && IsZipMutation(parsedStatement, item.Key))
                        throw Diagnostic(sourceName, lineNumber, original,
                            $"Password-protected ZIP writing is not supported. '{item.Key}' can use Password for reading encrypted ZIP archives, but creating or modifying an encrypted ZIP is not supported.");
                }
            }
        }
    }

    private static IReadOnlyList<ProcedureScope> GetProcedureScopes(
        CompilationUnitSyntax compilation,
        string source,
        IReadOnlyList<ClassScope> classScopes)
    {
        var procedures = new List<ProcedureScope>();
        foreach (var declaration in compilation.Declarations)
        {
            if (declaration is ClassDeclarationSyntax @class)
            {
                var classScope = classScopes.Single(scope => ReferenceEquals(scope.Declaration, @class));
                foreach (var procedure in @class.Members.SelectMany(ProcedureDeclarations))
                    procedures.Add(CreateProcedureScope(procedure, classScope.ArchiveFields));
                continue;
            }

            foreach (var procedure in ProcedureDeclarations(declaration))
                procedures.Add(CreateProcedureScope(procedure, new Dictionary<string, ArchiveFieldState>(StringComparer.OrdinalIgnoreCase)));
        }

        return procedures;

        ProcedureScope CreateProcedureScope(SyntaxNode procedure, IReadOnlyDictionary<string, ArchiveFieldState> classArchiveFields) => new(
            LineNumberAt(source, procedure.Span.Start),
            LineNumberAt(source, Math.Max(procedure.Span.Start, procedure.Span.End - 1)),
            ProcedureParameters(procedure).Select(parameter => parameter.Identifier.Text).ToArray(),
            classArchiveFields,
            procedure is ConstructorDeclarationSyntax);
    }

    private static IReadOnlyDictionary<string, ArchiveFieldState> GetClassArchiveFieldStates(ClassDeclarationSyntax declaration)
    {
        var fields = declaration.Members.OfType<FieldDeclarationSyntax>()
            .Where(field => field.Type.Identifier.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase))
            .Select(field => field.Identifier.Text)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var states = fields.ToDictionary(
            name => name,
            _ => new ArchiveFieldState(ArchiveMode.Unknown, false),
            StringComparer.OrdinalIgnoreCase);
        var constructors = declaration.Members.OfType<ConstructorDeclarationSyntax>().ToArray();
        if (constructors.Length == 0) return states;

        var helpers = declaration.Members.OfType<SubDeclarationSyntax>()
            .GroupBy(sub => sub.Identifier.Text, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        var constructorStates = new List<IReadOnlyDictionary<string, ArchiveFieldState>>();
        foreach (var constructor in constructors)
        {
            if (constructor.Statements.Any(ContainsUnsupportedControlFlow)) return states;
            var analyzed = new Dictionary<string, ArchiveFieldState>(states, StringComparer.OrdinalIgnoreCase);
            var activeHelpers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!TryAnalyzeConstructorStatements(constructor.Statements, fields,
                    ShadowedNames(constructor.Parameters, constructor.Statements), helpers, activeHelpers, analyzed))
                return states;
            constructorStates.Add(analyzed);
        }

        var mergedStates = new Dictionary<string, ArchiveFieldState>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            var outcomes = constructorStates.Select(constructor => constructor[field]).ToArray();
            var mode = outcomes.All(outcome => outcome.Mode == outcomes[0].Mode)
                ? outcomes[0].Mode
                : ArchiveMode.Unknown;
            mergedStates[field] = new ArchiveFieldState(mode, outcomes.Any(outcome => outcome.PasswordConfigured));
        }

        return mergedStates;

        static HashSet<string> ShadowedNames(
            IReadOnlyList<ParameterSyntax> parameters,
            IReadOnlyList<StatementSyntax> statements) => parameters.Select(parameter => parameter.Identifier.Text)
            .Concat(statements.SelectMany(FlattenStatements)
                .OfType<DimStatementSyntax>().Select(statement => statement.IdentifierToken.Text))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        static bool ContainsUnsupportedControlFlow(StatementSyntax statement) => statement switch
        {
            IfStatementSyntax conditional => conditional.ThenStatements.Any(ContainsUnsupportedControlFlow) ||
                conditional.ElseIfClauses.Any(clause => clause.Statements.Any(ContainsUnsupportedControlFlow)) ||
                conditional.ElseStatements.Any(ContainsUnsupportedControlFlow),
            ForStatementSyntax or ForAllStatementSyntax or DoStatementSyntax or WhileStatementSyntax or
                SelectStatementSyntax or WithStatementSyntax => true,
            _ => false
        };

        static bool TryAnalyzeConstructorStatements(
            IReadOnlyList<StatementSyntax> statements,
            IReadOnlyList<string> archiveFields,
            IReadOnlySet<string> shadowedNames,
            IReadOnlyDictionary<string, SubDeclarationSyntax[]> helpers,
            HashSet<string> activeHelpers,
            Dictionary<string, ArchiveFieldState> current)
        {
            foreach (var statement in statements)
            {
                if (statement is IfStatementSyntax conditional)
                {
                    var branchStates = new List<Dictionary<string, ArchiveFieldState>>();
                    var thenState = new Dictionary<string, ArchiveFieldState>(current, StringComparer.OrdinalIgnoreCase);
                    if (!TryAnalyzeConstructorStatements(conditional.ThenStatements, archiveFields, shadowedNames, helpers, activeHelpers, thenState)) return false;
                    branchStates.Add(thenState);

                    foreach (var clause in conditional.ElseIfClauses)
                    {
                        var elseIfState = new Dictionary<string, ArchiveFieldState>(current, StringComparer.OrdinalIgnoreCase);
                        if (!TryAnalyzeConstructorStatements(clause.Statements, archiveFields, shadowedNames, helpers, activeHelpers, elseIfState)) return false;
                        branchStates.Add(elseIfState);
                    }

                    if (conditional.ElseStatements.Count > 0)
                    {
                        var elseState = new Dictionary<string, ArchiveFieldState>(current, StringComparer.OrdinalIgnoreCase);
                        if (!TryAnalyzeConstructorStatements(conditional.ElseStatements, archiveFields, shadowedNames, helpers, activeHelpers, elseState)) return false;
                        branchStates.Add(elseState);
                    }
                    else
                    {
                        branchStates.Add(new Dictionary<string, ArchiveFieldState>(current, StringComparer.OrdinalIgnoreCase));
                    }

                    foreach (var fieldName in archiveFields)
                    {
                        var branchValues = branchStates.Select(branch => branch[fieldName]).ToArray();
                        current[fieldName] = new ArchiveFieldState(
                            branchValues.All(value => value.Mode == branchValues[0].Mode) ? branchValues[0].Mode : ArchiveMode.Unknown,
                            branchValues.Any(value => value.PasswordConfigured));
                    }
                    continue;
                }

                if (TryGetProcedureInvocation(statement, out var helperName, out var argumentCount))
                {
                    if (argumentCount != 0 || !helpers.TryGetValue(helperName, out var candidates) || candidates.Length != 1)
                        return false;
                    var helper = candidates[0];
                    if (helper.Statements.Any(ContainsUnsupportedControlFlow) || !activeHelpers.Add(helperName))
                        return false;
                    try
                    {
                        var helperState = new Dictionary<string, ArchiveFieldState>(current, StringComparer.OrdinalIgnoreCase);
                        if (!TryAnalyzeConstructorStatements(helper.Statements, archiveFields,
                                ShadowedNames(helper.Parameters, helper.Statements), helpers, activeHelpers, helperState))
                            return false;
                        foreach (var fieldName in archiveFields)
                            current[fieldName] = helperState[fieldName];
                    }
                    finally
                    {
                        activeHelpers.Remove(helperName);
                    }
                    continue;
                }

                if (HasUnresolvedProcedureInvocation(statement))
                    return false;

                if (statement is not (AssignmentStatementSyntax or SetStatementSyntax)) continue;
                var (target, expression) = statement switch
                {
                    AssignmentStatementSyntax assignment => (assignment.Target, assignment.Expression),
                    SetStatementSyntax set => (set.Target, set.Expression),
                    _ => (null, null)
                };

                if (target is NameExpressionSyntax nameTarget && current.ContainsKey(nameTarget.IdentifierToken.Text) &&
                    !shadowedNames.Contains(nameTarget.IdentifierToken.Text))
                {
                    current[nameTarget.IdentifierToken.Text] = expression is NewExpressionSyntax construction &&
                        construction.TypeName.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase)
                        ? new ArchiveFieldState(TryGetStaticArchiveMode(construction.Arguments), false)
                        : new ArchiveFieldState(ArchiveMode.Unknown, false);
                }

                foreach (var fieldName in archiveFields)
                {
                    var accesses = MemberAccesses(statement).Where(access => IsDirectMemberOf(access, fieldName)).ToArray();
                    if (accesses.Any(access => IsMember(access, "Password") && IsAssignmentTarget(statement, access)))
                        current[fieldName] = current[fieldName] with { PasswordConfigured = true };
                }
            }

            return true;
        }

        static bool TryGetProcedureInvocation(StatementSyntax statement, out string name, out int argumentCount)
        {
            ExpressionSyntax? expression = statement switch
            {
                CallStatementSyntax call => call.Expression,
                ExpressionStatementSyntax invocation => invocation.Expression,
                _ => null
            };
            switch (expression)
            {
                case NameExpressionSyntax target when statement is CallStatementSyntax:
                    name = target.IdentifierToken.Text;
                    argumentCount = 0;
                    return true;
                case CallExpressionSyntax call when call.Target is NameExpressionSyntax target:
                    name = target.IdentifierToken.Text;
                    argumentCount = call.Arguments.Count;
                    return true;
                default:
                    name = string.Empty;
                    argumentCount = 0;
                    return false;
            }
        }

        static bool HasUnresolvedProcedureInvocation(StatementSyntax statement)
        {
            if (statement is CallStatementSyntax { Expression: NameExpressionSyntax })
                return true;

            return statement is ExpressionStatementSyntax
            {
                Expression: CallExpressionSyntax { Target: NameExpressionSyntax }
            };
        }
    }

    private static ArchiveMode TryGetStaticArchiveMode(IReadOnlyList<ExpressionSyntax> arguments)
    {
        if (arguments.Count <= 1) return ArchiveMode.ZipOnly;
        if (arguments.Count != 2) return ArchiveMode.Unknown;
        if (arguments[1] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.TrueKeyword }) return ArchiveMode.Extended;
        if (arguments[1] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.FalseKeyword }) return ArchiveMode.ZipOnly;
        return ArchiveMode.Unknown;
    }

    private static IReadOnlyDictionary<int, IReadOnlyList<StatementSyntax>> GetProcedureStatements(
        CompilationUnitSyntax compilation, string source) => compilation.Declarations
        .SelectMany(ProcedureStatements)
        .SelectMany(FlattenStatements)
        .GroupBy(statement => LineNumberAt(source, statement.Span.Start))
        .ToDictionary(group => group.Key,
            group => (IReadOnlyList<StatementSyntax>)group.OrderBy(statement => statement.Span.Start).ToArray());

    private static IEnumerable<StatementSyntax> ProcedureStatements(SyntaxNode declaration)
    {
        if (declaration is ClassDeclarationSyntax @class)
            return @class.Members.SelectMany(ProcedureStatements);

        return declaration switch
        {
            SubDeclarationSyntax sub => sub.Statements.SelectMany(FlattenStatements),
            FunctionDeclarationSyntax function => function.Statements.SelectMany(FlattenStatements),
            PropertyDeclarationSyntax property => property.Statements.SelectMany(FlattenStatements),
            ConstructorDeclarationSyntax constructor => constructor.Statements.SelectMany(FlattenStatements),
            DestructorDeclarationSyntax destructor => destructor.Statements.SelectMany(FlattenStatements),
            _ => []
        };
    }

    private static IEnumerable<StatementSyntax> FlattenStatements(StatementSyntax statement)
    {
        yield return statement;
        var children = statement switch
        {
            IfStatementSyntax conditional => conditional.ThenStatements
                .Concat(conditional.ElseIfClauses.SelectMany(clause =>
                    new StatementSyntax[] { new ExpressionStatementSyntax(clause.Condition) }.Concat(clause.Statements)))
                .Concat(conditional.ElseStatements),
            ForStatementSyntax loop => loop.Statements,
            ForAllStatementSyntax loop => loop.Statements,
            DoStatementSyntax loop => loop.Statements,
            WhileStatementSyntax loop => loop.Statements,
            WithStatementSyntax with => with.Statements,
            SelectStatementSyntax select => select.Cases.SelectMany(clause => clause.Statements),
            _ => []
        };
        foreach (var child in children)
            foreach (var nested in FlattenStatements(child))
                yield return nested;
    }

    private static IEnumerable<SyntaxNode> ProcedureDeclarations(SyntaxNode declaration)
    {
        if (declaration is ClassDeclarationSyntax @class)
        {
            return @class.Members.SelectMany(ProcedureDeclarations);
        }

        return declaration is SubDeclarationSyntax or FunctionDeclarationSyntax or PropertyDeclarationSyntax
            or ConstructorDeclarationSyntax or DestructorDeclarationSyntax ? [declaration] : [];
    }

    private static IReadOnlyList<ParameterSyntax> ProcedureParameters(SyntaxNode declaration) => declaration switch
    {
        SubDeclarationSyntax sub => sub.Parameters,
        FunctionDeclarationSyntax function => function.Parameters,
        PropertyDeclarationSyntax property => property.Parameters,
        ConstructorDeclarationSyntax constructor => constructor.Parameters,
        _ => []
    };

    private static int LineNumberAt(string source, int position) =>
        source.AsSpan(0, Math.Clamp(position, 0, source.Length)).Count('\n') + 1;

    private static void UpdateModuleArchiveState(
        ModuleFieldDeclaratorSyntax field,
        Dictionary<string, ArchiveMode> modes,
        HashSet<string> passwordConfigured,
        string sourceName,
        int lineNumber,
        string sourceLine)
    {
        var name = field.Identifier.Text;
        if (field.TypeIdentifier is null || !field.TypeIdentifier.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase))
        {
            modes.Remove(name);
            passwordConfigured.Remove(name);
            return;
        }

        IReadOnlyList<ExpressionSyntax> arguments = [];
        var archiveConstruction = false;
        if (field.Initializer is NewExpressionSyntax initializer &&
            initializer.TypeName.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase))
        {
            arguments = initializer.Arguments;
            archiveConstruction = true;
        }
        else if (field.IsNewInitializer)
        {
            archiveConstruction = TryParseArchiveTypeInitializerArguments(field, out arguments);
        }

        modes[name] = !field.IsArray && archiveConstruction
            ? DetermineMode(arguments, sourceName, lineNumber, sourceLine)
            : ArchiveMode.Unknown;
        passwordConfigured.Remove(name);
    }

    private static bool TryParseArchiveTypeInitializerArguments(ModuleFieldDeclaratorSyntax field, out IReadOnlyList<ExpressionSyntax> arguments)
    {
        arguments = [];
        if (field.TypeIdentifier is null) return false;
        if (field.InitializerTokens.Count == 0) return true;

        var end = field.InitializerTokens[^1].Span.End;
        var endToken = new SyntaxToken(SyntaxKind.EndOfFileToken, string.Empty, null, new TextSpan(end, 0));
        var parser = new ExpressionParser([field.TypeIdentifier, .. field.InitializerTokens, endToken]);
        if (parser.ParseExpression() is not CallExpressionSyntax { Target: NameExpressionSyntax target } call ||
            !target.IdentifierToken.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase) || parser.Diagnostics.Count != 0)
            return false;
        arguments = call.Arguments;
        return true;
    }

    private static ArchiveMode DetermineMode(IReadOnlyList<ExpressionSyntax> arguments, string sourceName, int lineNumber, string original)
    {
        if (arguments.Count <= 1) return ArchiveMode.ZipOnly;
        if (arguments.Count != 2) return ArchiveMode.Unknown;

        if (arguments[1] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.TrueKeyword }) return ArchiveMode.Extended;
        if (arguments[1] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.FalseKeyword }) return ArchiveMode.ZipOnly;

        throw Diagnostic(sourceName, lineNumber, original,
            "Archive extendedSupport must be the literal True or False so dependencies can be resolved at compile time.");
    }

    private static bool IsAssignmentTarget(StatementSyntax statement, MemberAccessExpressionSyntax member) => statement switch
    {
        AssignmentStatementSyntax assignment => ReferenceEquals(assignment.Target, member),
        SetStatementSyntax set => ReferenceEquals(set.Target, member),
        _ => false
    };

    private static bool IsDirectMemberOf(MemberAccessExpressionSyntax member, string variableName) =>
        member.Expression is NameExpressionSyntax name &&
        name.IdentifierToken.Text.Equals(variableName, StringComparison.OrdinalIgnoreCase);

    private static bool IsMember(MemberAccessExpressionSyntax member, string name) =>
        member.NameToken.Text.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<MemberAccessExpressionSyntax> MemberAccesses(StatementSyntax statement) =>
        StatementExpressions(statement).SelectMany(DescendantExpressions).OfType<MemberAccessExpressionSyntax>();

    private static bool TryCreateFormat(StatementSyntax statement, string variableName, out string format)
    {
        foreach (var call in StatementExpressions(statement).SelectMany(DescendantExpressions).OfType<CallExpressionSyntax>())
        {
            if (call.Target is not MemberAccessExpressionSyntax member || !IsDirectMemberOf(member, variableName) ||
                !IsMember(member, "Create") || call.Arguments.Count == 0 ||
                call.Arguments[0] is not LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.StringToken, LiteralToken.Value: string value })
                continue;
            format = NormalizeFormat(value);
            return true;
        }

        format = string.Empty;
        return false;
    }

    private static bool IsZipMutation(StatementSyntax statement, string variableName)
    {
        foreach (var call in StatementExpressions(statement).SelectMany(DescendantExpressions).OfType<CallExpressionSyntax>())
        {
            if (call.Target is not MemberAccessExpressionSyntax member || !IsDirectMemberOf(member, variableName)) continue;
            if (member.NameToken.Text.Equals("AddFile", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("AddFolder", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("AddText", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("AddBytes", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("Remove", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("Rename", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("Save", StringComparison.OrdinalIgnoreCase)) return true;
            if (member.NameToken.Text.Equals("Create", StringComparison.OrdinalIgnoreCase) &&
                (call.Arguments.Count == 0 || call.Arguments[0] is LiteralExpressionSyntax
                    { LiteralToken.Kind: SyntaxKind.StringToken, LiteralToken.Value: string format } &&
                 format.Equals("ZIP", StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    private static IEnumerable<ExpressionSyntax> StatementExpressions(StatementSyntax statement)
    {
        switch (statement)
        {
            case AssignmentStatementSyntax assignment:
                yield return assignment.Target;
                yield return assignment.Expression;
                break;
            case SetStatementSyntax set:
                yield return set.Target;
                yield return set.Expression;
                break;
            case CallStatementSyntax call:
                yield return call.Expression;
                break;
            case ExpressionStatementSyntax expression:
                yield return expression.Expression;
                break;
            case RuntimeFileStatementSyntax runtime:
                foreach (var argument in runtime.Arguments) yield return argument;
                break;
            case FileOutputStatementSyntax fileOutput:
                foreach (var value in fileOutput.Values) yield return value;
                break;
            case IfStatementSyntax conditional:
                yield return conditional.Condition;
                break;
        }
    }

    private static IEnumerable<ExpressionSyntax> DescendantExpressions(ExpressionSyntax expression)
    {
        yield return expression;
        switch (expression)
        {
            case MemberAccessExpressionSyntax member:
                foreach (var child in DescendantExpressions(member.Expression)) yield return child;
                break;
            case CallExpressionSyntax call:
                foreach (var child in DescendantExpressions(call.Target)) yield return child;
                foreach (var argument in call.Arguments)
                    foreach (var child in DescendantExpressions(argument)) yield return child;
                break;
            case BinaryExpressionSyntax binary:
                foreach (var child in DescendantExpressions(binary.Left)) yield return child;
                foreach (var child in DescendantExpressions(binary.Right)) yield return child;
                break;
            case UnaryExpressionSyntax unary:
                foreach (var child in DescendantExpressions(unary.Operand)) yield return child;
                break;
            case ParenthesizedExpressionSyntax parenthesized:
                foreach (var child in DescendantExpressions(parenthesized.Expression)) yield return child;
                break;
            case IndexExpressionSyntax index:
                foreach (var child in DescendantExpressions(index.Expression)) yield return child;
                foreach (var child in DescendantExpressions(index.Index)) yield return child;
                break;
            case ArrayExpressionSyntax array:
                foreach (var item in array.Elements)
                    foreach (var child in DescendantExpressions(item)) yield return child;
                break;
        }
    }

    private static string NormalizeFormat(string value) => value.Trim().TrimStart('.').ToUpperInvariant();

    private static CompilerException RequiresExtended(string sourceName, int lineNumber, string original, string variableName, string feature) =>
        Diagnostic(sourceName, lineNumber, original,
            $"{feature} requires extended archive support. Change '{variableName}' to New Archive(..., True).");

    private static CompilerException UnsupportedCreate(string sourceName, int lineNumber, string original, string format) =>
        Diagnostic(sourceName, lineNumber, original,
            $"Archive.Create(\"{format}\") is not supported for writing. This format can only be opened/read when supported.");

    private static CompilerException Diagnostic(string sourceName, int lineNumber, string original, string description)
    {
        var masked = CompilerDiagnosticRedaction.MaskStringLiterals(original).TrimEnd();
        var diagnostic = new CompileDiagnostic
        {
            File = Path.GetFileName(sourceName),
            Line = lineNumber,
            Position = 1,
            EndLine = lineNumber,
            EndColumn = Math.Max(2, original.Length + 1),
            Description = description,
            Severity = "error",
            Category = "semantic",
            SourceCode = masked,
            MarkedCode = masked + Environment.NewLine + "^"
        };
        return new CompilerException(
            $"{sourceName}({lineNumber},1): {description}{Environment.NewLine}  {masked}",
            diagnosticCode: null, category: "semantic", generatedDiagnostics: [diagnostic]);
    }

}
