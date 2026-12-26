using XPScript.Compiler.Syntax;

namespace XPScript.Compiler.Binding;

public sealed class ExpressionBinder(SymbolTable? symbols = null, bool allowDynamicMembers = false,
    string? functionName = null, LocalSymbol? functionResult = null, ExpressionSyntax? listByRefStatementCall = null,
    BoundExpression? implicitReceiver = null, ExpressionSyntax? assignmentTarget = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>>? typeArrayFields = null)
{
    private readonly SymbolTable _symbols = symbols ?? new SymbolTable();
    private readonly bool _allowDynamicMembers = allowDynamicMembers;
    private readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>> _typeArrayFields = typeArrayFields ??
        new Dictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>>(StringComparer.OrdinalIgnoreCase);
    private readonly List<SyntaxDiagnostic> _diagnostics = [];
    public IReadOnlyList<SyntaxDiagnostic> Diagnostics => _diagnostics;

    public BoundExpression Bind(ExpressionSyntax syntax)
    {
        BoundExpression bound = syntax switch
        {
        LiteralExpressionSyntax literal => BindLiteral(literal),
        NameExpressionSyntax name => BindName(name),
        CallExpressionSyntax call => BindCall(call),
        ArrayExpressionSyntax array => BindArray(array),
        MemberAccessExpressionSyntax member => BindMemberAccess(member),
        IndexExpressionSyntax index => BindIndex(index),
        NewExpressionSyntax @new => BindNew(@new),
        UnaryExpressionSyntax unary => BindUnary(unary),
        BinaryExpressionSyntax binary => BindBinary(binary),
        ParenthesizedExpressionSyntax parenthesized => Bind(parenthesized.Expression),
        ImplicitMemberAccessExpressionSyntax implicitMember => BindImplicitMemberAccess(implicitMember),
        EmptyArgumentExpressionSyntax empty => new BoundLiteralExpression(null, typeof(object), XpTypeSymbol.Nothing),
        FileNumberExpressionSyntax fileNumber => Bind(fileNumber.Expression),
        _ => Error(syntax, $"Binding is not implemented for {syntax.Kind}.")
        };
        bound.Span = syntax.Span;
        return bound;
    }

    private BoundExpression BindImplicitMemberAccess(ImplicitMemberAccessExpressionSyntax syntax)
    {
        if (implicitReceiver is null)
            return Error(syntax, CompilerDiagnosticCodes.UnknownMember, $"Implicit member '{syntax.NameToken.Text}' requires an active With scope.");
        if (_symbols.TryLookupMember(implicitReceiver.SemanticType, syntax.NameToken.Text, out var symbol))
        {
            if (symbol is PropertySymbol property)
                return BindProperty(syntax, implicitReceiver, property);
            if (symbol is FunctionSymbol function)
                return new BoundMemberAccessExpression(implicitReceiver, syntax.NameToken.Text, function.ReturnType, function.SemanticReturnType);
        }
        return _allowDynamicMembers && implicitReceiver.SemanticType.IsVariant
            ? new BoundMemberAccessExpression(implicitReceiver, syntax.NameToken.Text, typeof(object), XpTypeSymbol.Variant)
            : Error(syntax.NameToken, CompilerDiagnosticCodes.UnknownMember, $"Undefined member '{syntax.NameToken.Text}' on '{implicitReceiver.SemanticType.Name}'.");
    }
    private BoundExpression BindLiteral(LiteralExpressionSyntax syntax)
    {
        if (syntax.LiteralToken.Kind == SyntaxKind.TrueKeyword)
            return new BoundLiteralExpression(true, typeof(bool));
        if (syntax.LiteralToken.Kind == SyntaxKind.FalseKeyword)
            return new BoundLiteralExpression(false, typeof(bool));
        if (syntax.LiteralToken.Kind == SyntaxKind.EmptyKeyword)
            return new BoundLiteralExpression(null, typeof(object), XpTypeSymbol.Empty);
        if (syntax.LiteralToken.Kind == SyntaxKind.NullKeyword)
            return new BoundLiteralExpression(DBNull.Value, typeof(object), XpTypeSymbol.Null);
        if (syntax.LiteralToken.Kind == SyntaxKind.NothingKeyword)
            return new BoundLiteralExpression(null, typeof(object), XpTypeSymbol.Nothing);
        if (syntax.LiteralToken.Kind == SyntaxKind.NumberToken)
            return syntax.Value switch
            {
                long => new BoundLiteralExpression(syntax.Value, typeof(long)),
                double => new BoundLiteralExpression(syntax.Value, typeof(double)),
                _ => Error(syntax, "Unsupported numeric literal.")
            };
        if (syntax.LiteralToken.Kind == SyntaxKind.StringToken)
            return new BoundLiteralExpression(syntax.Value, typeof(string));
        return Error(syntax, "Unsupported literal.");
    }

    private BoundExpression BindName(NameExpressionSyntax syntax)
    {
        var name = syntax.IdentifierToken.Text;
        if (_symbols.TryLookup(name, out var nativeType) && nativeType is TypeSymbol && (AstSpreadsheetSupport.IsSpreadsheet(name) || AstHttpSupport.IsHttp(name) || AstImageSupport.IsImage(name) || AstCsvSupport.IsCsv(name) || AstXmlSupport.IsXml(name) || name.Equals("XPScriptArchiveFactory", StringComparison.OrdinalIgnoreCase) || name.Equals("XPScriptExtendedArchiveWriterFactory", StringComparison.OrdinalIgnoreCase)))
            return new BoundNameExpression(nativeType);
        // A bare function name denotes its result slot; a call still resolves
        // the procedure signature, so recursion is unaffected.
        if (functionResult is not null && name.Equals(functionName, StringComparison.OrdinalIgnoreCase))
            return new BoundNameExpression(functionResult);
        if (_symbols.TryLookup(name, out var ownProperty) && ownProperty is PropertySymbol property &&
            _symbols.TryLookup("Me", out var me))
            return BindProperty(syntax, new BoundNameExpression(me), property);
        // Statement-specific parsers can recover an omitted optional argument
        // with a zero-width identifier. Dynamic AST compilation must preserve
        // the surrounding statement and let its runtime helper supply the
        // default, rather than reporting a second synthetic unknown-variable
        // error for the recovery token.
        if (_allowDynamicMembers && string.IsNullOrEmpty(name))
            return new BoundLiteralExpression(null, typeof(object));
        if (_symbols.TryLookup(name, out var symbol) && symbol is ConstantSymbol constant)
            return new BoundLiteralExpression(constant.Value, constant.Type, constant.SemanticType);
        if (_symbols.TryLookup(name, out symbol) &&
            symbol is VariableSymbol or LocalSymbol or ParameterSymbol or FieldSymbol)
            return new BoundNameExpression(symbol);
        if (_symbols.LookupAll(CanonicalFunctionName(name)).OfType<FunctionSymbol>().FirstOrDefault(function => function.ParameterTypes.Count == 0) is { } zeroArgumentFunction)
            return new BoundCallExpression(null, zeroArgumentFunction, []);
        if (_allowDynamicMembers && name.Equals("Object", StringComparison.OrdinalIgnoreCase))
            return new BoundLiteralExpression(null, typeof(object));
        if (AstNotesConstSupport.TryGetBareValue(name, out var notesConstant))
            return new BoundLiteralExpression(notesConstant, typeof(long));
        return Error(syntax.IdentifierToken, CompilerDiagnosticCodes.UnknownSymbol, $"Undefined variable '{name}'.");
    }

    private BoundExpression BindNew(NewExpressionSyntax syntax)
    {
        var typeName = syntax.TypeName.Text;
        if (syntax.Arguments.Count == 0 && NativeConstructorArgument(typeName) is { } requiredArgument)
        {
            return Error(syntax.TypeName, CompilerDiagnosticCodes.InvalidSyntax,
                requiredArgument.Message,
                [
                    new() { Name = "foundToken", Value = typeName },
                    new() { Name = "expectedConstruct", Value = requiredArgument.Expected }
                ]);
        }
        var archiveExtendedSupport = syntax.Arguments.Count == 2 &&
            syntax.Arguments[1] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.TrueKeyword };
        var archiveStandardConstructor = syntax.Arguments.Count <= 1 ||
            syntax.Arguments.Count == 2 && syntax.Arguments[1] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.FalseKeyword };
        if (typeName.Equals("Archive", StringComparison.OrdinalIgnoreCase) && (archiveStandardConstructor || archiveExtendedSupport))
        {
            var factoryClass = archiveExtendedSupport ? "XPScriptExtendedArchiveWriterFactory" : "XPScriptArchiveFactory";
            var factoryName = new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, factoryClass, null, syntax.TypeName.Span));
            var factory = new MemberAccessExpressionSyntax(factoryName,
                new SyntaxToken(SyntaxKind.DotToken, ".", null, syntax.TypeName.Span),
                new SyntaxToken(SyntaxKind.IdentifierToken, "Create", null, syntax.TypeName.Span));
            var open = syntax.OpenParenToken ?? new SyntaxToken(SyntaxKind.OpenParenToken, "(", null, syntax.TypeName.Span);
            var close = syntax.CloseParenToken ?? new SyntaxToken(SyntaxKind.CloseParenToken, ")", null, syntax.TypeName.Span);
            IReadOnlyList<ExpressionSyntax> factoryArguments = archiveExtendedSupport ? [syntax.Arguments[0]] : syntax.Arguments;
            return Bind(new CallExpressionSyntax(factory, open, factoryArguments, archiveExtendedSupport ? [] : syntax.CommaTokens, close));
        }
        if (typeName.Equals("NotesSession", StringComparison.OrdinalIgnoreCase))
        {
            var notes = new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, "XPScriptNotes", null, syntax.TypeName.Span));
            var factory = new MemberAccessExpressionSyntax(notes,
                new SyntaxToken(SyntaxKind.DotToken, ".", null, syntax.TypeName.Span),
                new SyntaxToken(SyntaxKind.IdentifierToken, "CreateSession", null, syntax.TypeName.Span));
            var open = syntax.OpenParenToken ?? new SyntaxToken(SyntaxKind.OpenParenToken, "(", null, syntax.TypeName.Span);
            var close = syntax.CloseParenToken ?? new SyntaxToken(SyntaxKind.CloseParenToken, ")", null, syntax.TypeName.Span);
            return Bind(new CallExpressionSyntax(factory, open, syntax.Arguments, syntax.CommaTokens, close));
        }
        if (typeName.Equals("XPAi", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count is < 1 or > 3)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "No matching constructor for 'XPAi'.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User("XPAi"));
        }
        if (typeName.Equals("XPAITool", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count != 1)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "No matching constructor for 'XPAITool'.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User("XPAITool"));
        }
        if (AstApplicationSupport.OwnsSymbol(typeName))
            return Error(syntax.TypeName, CompilerDiagnosticCodes.InvalidNativeConstructor, "Application is runtime state and cannot be created with New.");
        if (typeName.Equals("NetworkTools", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count != 0)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "No matching constructor for 'NetworkTools'.");
            return new BoundNewExpression(typeof(object), [], XpTypeSymbol.User("NetworkTools"));
        }
        if (typeName.Equals("NotesHTTPRequest", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPNotesHTTPRequest", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count != 0)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching constructor for '{typeName}'.");
            return new BoundNewExpression(typeof(object), [], XpTypeSymbol.User("NotesHTTPRequest"));
        }
        if (typeName.Equals("XPHttpDbSupabase", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPHttpDbDominoRest", StringComparison.OrdinalIgnoreCase))
        {
            var required = typeName.Equals("XPHttpDbSupabase", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
            if (syntax.Arguments.Count != required)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"'{typeName}' requires {required} constructor arguments.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User(typeName));
        }
        if (typeName.Equals("XPDBSQLite", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count != 1)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "'XPDBSQLite' requires a database path argument.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User("XPDBSQLite"));
        }
        if (typeName.Equals("XPDbSupabase", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPSupabaseDB", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count is < 1 or > 2)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "'XPDbSupabase' requires a connection string or REST base URL and API key.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User("XPDbSupabase"));
        }
        if (typeName.Equals("XPJSONObject", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPJSONArray", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPJSONElement", StringComparison.OrdinalIgnoreCase))
        {
            var maxArguments = typeName.Equals("XPJSONElement", StringComparison.OrdinalIgnoreCase) ? 2 : 0;
            if (syntax.Arguments.Count > maxArguments)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching constructor for '{typeName}'.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User(typeName));
        }
        if (typeName.Equals("XPDbMsSql", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPDBMsSQL", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count != 1)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"'{typeName}' requires a connection string argument.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User(typeName));
        }
        if (typeName.Equals("Path", StringComparison.OrdinalIgnoreCase) || typeName.Equals("XPPathValue", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count != 1) return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "'Path' requires a path argument.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User("XPPathValue"));
        }
        if (typeName.Equals("XPFileInfoValue", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count != 1) return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "'XPFileInfoValue' requires a path argument.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User(typeName));
        }
        if (AstSpreadsheetSupport.IsSpreadsheet(typeName))
        {
            if (!typeName.Equals("XPSpreadsheet", StringComparison.OrdinalIgnoreCase))
                return Error(syntax.TypeName, CompilerDiagnosticCodes.InvalidNativeConstructor, AstSpreadsheetSupport.ConstructorMessage);
            if (syntax.Arguments.Count > 1)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "No matching constructor for 'XPSpreadsheet'.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User("XPSpreadsheet"));
        }
        if (typeName.Equals("UIForm", StringComparison.OrdinalIgnoreCase))
        {
            if (!typeName.Equals("UIForm", StringComparison.OrdinalIgnoreCase))
                return Error(syntax.TypeName, CompilerDiagnosticCodes.InvalidNativeConstructor, AstUiFormSupport.ConstructorMessage);
            if (syntax.Arguments.Count > 4)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "No matching constructor for 'UIForm'.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User("UIForm"));
        }
        if (AstUiFormSupport.ComponentKinds.TryGetValue(typeName, out _) || typeName is "UIButton" or "UIGrid")
        {
            if (syntax.Arguments.Count != 1)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"'{typeName}' requires exactly one name argument.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User(typeName));
        }
        if (AstUiFormSupport.RuntimeType(typeName) is { } uiRuntimeType && typeName.StartsWith("UI", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count != 1)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"'{typeName}' requires exactly one name argument.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User(typeName));
        }
        if (typeName.Equals("UIListColumn", StringComparison.OrdinalIgnoreCase))
        {
            return Error(syntax.TypeName, CompilerDiagnosticCodes.InvalidNativeConstructor, AstUiListViewSupport.ConstructorMessage);
        }
        if (AstHttpSupport.IsHttp(typeName))
        {
            if (!typeName.Equals("XPHttpClient", StringComparison.OrdinalIgnoreCase) && !typeName.Equals("XPHttpRequest", StringComparison.OrdinalIgnoreCase))
                return Error(syntax.TypeName, CompilerDiagnosticCodes.InvalidNativeConstructor, "Only XPHttpClient and XPHttpRequest can be created with New.");
            if (syntax.Arguments.Count != 0)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching constructor for '{typeName}'.");
            return new BoundNewExpression(typeof(object), [], XpTypeSymbol.User(typeName.Equals("XPHttpClient", StringComparison.OrdinalIgnoreCase) ? "XPHttpClient" : "XPHttpRequest"));
        }
        if (AstXmlSupport.IsXml(typeName))
        {
            if (!typeName.Equals("XPXmlDocument", StringComparison.OrdinalIgnoreCase) && !typeName.Equals("XPXmlElement", StringComparison.OrdinalIgnoreCase))
                return Error(syntax.TypeName, CompilerDiagnosticCodes.InvalidNativeConstructor,
                    "Only XPXmlDocument and XPXmlElement can be created with New.",
                    [new() { Name = "symbol", Value = typeName }, new() { Name = "symbolKind", Value = "type" },
                     new() { Name = "expectedConstruct", Value = "New XPXmlDocument or New XPXmlElement" }]);
            if (typeName.Equals("XPXmlElement", StringComparison.OrdinalIgnoreCase) && syntax.Arguments.Count == 0)
                return Error(syntax.TypeName, CompilerDiagnosticCodes.MissingConstructorArgument,
                    "XPXmlElement requires an element name argument.",
                    [new() { Name = "symbol", Value = "XPXmlElement" }, new() { Name = "symbolKind", Value = "type" },
                     new() { Name = "expectedArgument", Value = "element name" }]);
            if (syntax.Arguments.Count > 1)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching constructor for '{typeName}'.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(),
                XpTypeSymbol.User(typeName.Equals("XPXmlDocument", StringComparison.OrdinalIgnoreCase) ? "XPXmlDocument" : "XPXmlElement"));
        }
        if (AstCsvSupport.IsCsv(typeName))
        {
            if (!typeName.Equals("XPCsvDocument", StringComparison.OrdinalIgnoreCase))
                return Error(syntax.TypeName, CompilerDiagnosticCodes.InvalidNativeConstructor, "Only XPCsvDocument can be created with New.");
            if (syntax.Arguments.Count > 3)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "No matching constructor for 'XPCsvDocument'.");
            return new BoundNewExpression(typeof(object), syntax.Arguments.Select(Bind).ToArray(), XpTypeSymbol.User("XPCsvDocument"));
        }
        if (AstImageSupport.IsImage(typeName))
        {
            var imageArguments = syntax.Arguments.Select(Bind).ToArray();
            var imageConstructor = AstImageSupport.Constructors.FirstOrDefault(c => c.NativeTypes.Length == imageArguments.Length &&
                c.NativeTypes.Select(AstImageSupport.SemanticType).Zip(imageArguments,
                    (parameter, argument) => _symbols.ClassifyConversion(argument.SemanticType, parameter).IsImplicit).All(matches => matches));
            if (imageConstructor is null)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "No matching constructor for 'XPImage'.");
            var function = new FunctionSymbol("XPImage.New", typeof(object), imageConstructor.NativeTypes.Select(AstImageSupport.SemanticType).Select(t => t.RuntimeType).ToArray(),
                XpTypeSymbol.User("XPImage"), imageConstructor.NativeTypes.Select(AstImageSupport.SemanticType).ToArray());
            return new BoundNewExpression(typeof(object), ConvertArguments(function, imageArguments), XpTypeSymbol.User("XPImage"));
        }
        var userConstructors = AstClassConstructorSupport.FindAll(_symbols, typeName);
        if (userConstructors.Length > 0)
        {
            var values = syntax.Arguments.Select(Bind).ToArray();
            var arityMatches = userConstructors.Where(candidate =>
                values.Length >= (candidate.RequiredConstructorArgumentCount ?? candidate.ParameterTypes.Count) &&
                values.Length <= candidate.ParameterTypes.Count).ToArray();
            var compatible = arityMatches.Where(candidate =>
                values.Select((value, i) => candidate.ByRefParameters?[i] == true
                    ? _symbols.ClassifyConversion(value.SemanticType, candidate.SemanticParameterTypes![i]).IsIdentity &&
                        value.Type == candidate.ParameterTypes[i] && IsConstructorReference(value)
                    : _symbols.ClassifyConversion(value.SemanticType, candidate.SemanticParameterTypes![i]).IsImplicit).All(match => match)).ToArray();
            var candidates = compatible.Where(candidate => !candidate.IsPrivateConstructor).ToArray();
            if (candidates.Length == 0 && compatible.Any(candidate => candidate.IsPrivateConstructor))
                return Error(syntax, CompilerDiagnosticCodes.UnknownMember, $"Constructor for '{typeName}' is private.");
            // Preserve precise address/type diagnostics for a single signature.
            var userConstructor = candidates.Length == 1 ? candidates[0]
                : candidates.Length == 0 && arityMatches.Length == 1 ? arityMatches[0] : null;
            if (candidates.Length > 1)
            {
                var best = candidates.Where(candidate => candidates.All(other => ReferenceEquals(candidate, other) ||
                    BetterConstructor(candidate, other, values))).ToArray();
                if (best.Length != 1)
                    return Error(syntax, CompilerDiagnosticCodes.AmbiguousOverload, $"Ambiguous constructor for '{typeName}'.");
                userConstructor = best[0];
            }
            if (userConstructor is null)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching constructor for '{typeName}'.");
            if (userConstructor.IsPrivateConstructor)
                return Error(syntax, CompilerDiagnosticCodes.UnknownMember, $"Constructor for '{typeName}' is private.");
            if (values.Length < (userConstructor.RequiredConstructorArgumentCount ?? userConstructor.ParameterTypes.Count) ||
                values.Length > userConstructor.ParameterTypes.Count)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching constructor for '{typeName}'.");
            for (var i = 0; i < values.Length; i++)
            {
                var target = userConstructor.SemanticParameterTypes![i];
                if (userConstructor.ByRefParameters?[i] == true)
                {
                    if (ValidateScalarReference(syntax.Arguments[i], values[i], userConstructor.ParameterTypes[i], target,
                        $"constructor argument {i + 1} to '{typeName}'") is { } failure) return failure;
                }
                else if (!_symbols.ClassifyConversion(values[i].SemanticType, target).IsImplicit)
                    return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching constructor for '{typeName}'.");
            }
            return new BoundNewExpression(typeof(object), ConvertArguments(userConstructor, values), userConstructor.SemanticReturnType)
                { Constructor = userConstructor };
        }
        if (_allowDynamicMembers && (!_symbols.TryLookup(typeName, out var knownSymbol) || knownSymbol is not TypeSymbol))
        {
            var dynamicArguments = syntax.Arguments.Select(Bind).ToArray();
            return new BoundNewExpression(typeof(object), dynamicArguments, XpTypeSymbol.User(typeName));
        }
        if (!_symbols.TryLookup(typeName, out var typeSymbol) || typeSymbol is not TypeSymbol typeEntry)
        {
            if (_allowDynamicMembers)
            {
                var dynamicArguments = syntax.Arguments.Select(Bind).ToArray();
                return new BoundNewExpression(typeof(object), dynamicArguments, XpTypeSymbol.User(typeName));
            }
            return new BoundNewExpression(typeof(object), [], XpTypeSymbol.User(typeName));
        }
        var type = typeEntry.Type;

        var arguments = syntax.Arguments.Select(Bind).ToArray();
        if (_allowDynamicMembers && type == typeof(object))
            return new BoundNewExpression(typeof(object), arguments, typeEntry.SemanticType ?? XpTypeSymbol.User(typeName));
        var constructors = type.GetConstructors();
        var constructor = constructors.FirstOrDefault(c =>
            c.GetParameters().Length == arguments.Length &&
            c.GetParameters().Select(p => p.ParameterType).SequenceEqual(arguments.Select(a => a.Type)));

        if (constructor is null)
            return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching constructor for '{typeName}'.");

        return new BoundNewExpression(type, arguments, typeEntry.SemanticType ?? new XpTypeSymbol(typeEntry.Name, type));
    }

    private static (string Message, string Expected)? NativeConstructorArgument(string typeName) => typeName.ToUpperInvariant() switch
    {
        "XPHTTPDBSUPABASE" => ("XPHttpDbSupabase requires baseUrl and apiKey arguments.", "baseUrl and apiKey arguments"),
        "XPDBSUPABASE" => ("XPDbSupabase requires either a PostgreSQL connection string or REST baseUrl and API key arguments.", "PostgreSQL connection string or REST baseUrl and apiKey arguments"),
        "XPHTTPDBDOMINOREST" => ("XPHttpDbDominoRest requires baseUrl, bearerToken and dataSource arguments.", "baseUrl, bearerToken and dataSource arguments"),
        "XPDBSQLITE" => ("XPDBSQLite requires a database path argument.", "database path argument"),
        "XPDBMSSQL" => ("XPDbMsSql requires a connection string argument.", "connection string argument"),
        "XPDBMYSQL" => ("XPDbMySql requires a connection string argument.", "connection string argument"),
        "XPAI" => ("XPAi requires an endpoint argument.", "endpoint argument"),
        "XPAITOOL" => ("XPAITool requires a name argument.", "name argument"),
        _ => null
    };

    private static bool IsConstructorReference(BoundExpression value) => value is
        BoundNameExpression { Symbol: LocalSymbol or ParameterSymbol or FieldSymbol } or
        BoundNameExpression { Symbol: VariableSymbol { HasTypedStorage: true } } or
        BoundMemberAccessExpression { IsFieldStorage: true } ||
        value is BoundIndexExpression index && (index.Expression.SemanticType.IsArray || index.Expression.SemanticType.IsList);

    private bool BetterConstructor(FunctionSymbol left, FunctionSymbol right, BoundExpression[] values)
    {
        var better = false;
        for (var i = 0; i < values.Length; i++)
        {
            var a = left.SemanticParameterTypes![i];
            var b = right.SemanticParameterTypes![i];
            var ca = _symbols.ClassifyConversion(values[i].SemanticType, a);
            var cb = _symbols.ClassifyConversion(values[i].SemanticType, b);
            if (ca.IsIdentity != cb.IsIdentity)
            {
                if (!ca.IsIdentity) return false;
                better = true;
            }
            else
            {
                var ab = _symbols.ClassifyConversion(a, b).IsImplicit;
                var ba = _symbols.ClassifyConversion(b, a).IsImplicit;
                if (ba && !ab) return false;
                if (ab && !ba) better = true;
            }
        }
        return better || left.ParameterTypes.Count < right.ParameterTypes.Count;
    }

    private BoundExpression BindIndex(IndexExpressionSyntax syntax)
    {
        var expression = Bind(syntax.Expression);
        var index = Bind(syntax.Index);
        if (AstXmlSupport.IterationType(expression.SemanticType.Name) is { } xmlElement)
            return new BoundIndexExpression(expression, index, xmlElement.RuntimeType, xmlElement);
        if (AstCsvSupport.IndexType(expression.SemanticType.Name) is { } csvElement)
            return new BoundIndexExpression(expression, index, csvElement.RuntimeType, csvElement);
        if (expression.SemanticType is { IsList: true, ElementType: { } element })
            return new BoundIndexExpression(expression, index, element.RuntimeType, element);
        if (expression.SemanticType.IsVariant)
            return new BoundIndexExpression(expression, index, typeof(object), XpTypeSymbol.Variant);
        if (index.Type != typeof(long))
            return Error(syntax.Index, CompilerDiagnosticCodes.ArgumentTypeMismatch, "Array index must be an integer.");
        if (expression.SemanticType.IsArray && expression.SemanticType.ElementType is not null)
            return new BoundIndexExpression(
                expression,
                index,
                expression.SemanticType.ElementType.RuntimeType,
                expression.SemanticType.ElementType);
        if (_allowDynamicMembers && (expression.Type == typeof(object) || expression.SemanticType.IsVariant))
            return new BoundIndexExpression(expression, index, typeof(object), XpTypeSymbol.Variant);
        return Error(syntax, CompilerDiagnosticCodes.TypeMismatch, $"Indexing is not defined for {expression.SemanticType.Name}.");
    }

    private BoundExpression BindMemberAccess(MemberAccessExpressionSyntax syntax)
    {
        if (syntax.Expression is NameExpressionSyntax { IdentifierToken.Text: var typeName } &&
            typeName.Equals("NotesConst", StringComparison.OrdinalIgnoreCase) &&
            AstNotesConstSupport.TryGetValue(syntax.NameToken.Text, out var constantValue))
            return new BoundLiteralExpression(constantValue, typeof(long));

        var receiver = Bind(syntax.Expression);
        if (!ReferenceEquals(syntax, assignmentTarget) &&
            syntax.NameToken.Text.Equals("Values", StringComparison.OrdinalIgnoreCase) &&
            IsNotesItemType(receiver.SemanticType.Name))
            return BindNotesValueHelper("XPScriptNotesValueApi.GetItemValues", [receiver]);

        if (receiver.SemanticType.Name.Equals("ArchiveEntry", StringComparison.OrdinalIgnoreCase) &&
            syntax.NameToken.Text.Equals("IsDirectory", StringComparison.OrdinalIgnoreCase))
            return Error(syntax.NameToken, CompilerDiagnosticCodes.RemovedNativeApi,
                "ArchiveEntry.IsDirectory is not available. Use ArchiveEntry.IsFile or ArchiveEntry.IsFolder.");
        if (_symbols.TryLookupMember(receiver.SemanticType, syntax.NameToken.Text, out var symbol))
        {
            if (ReferenceEquals(syntax, assignmentTarget) && symbol is PropertySymbol { Name: var eventProperty } &&
                AstUiFormSupport.IsDirectHandlerProperty(receiver.SemanticType.Name, syntax.NameToken.Text))
                return new BoundMemberAccessExpression(receiver, syntax.NameToken.Text, typeof(string), XpTypeSymbol.FromClr(typeof(string)));
            if (symbol is PropertySymbol property)
            {
                if (AstSpreadsheetSupport.IsSpreadsheet(receiver.SemanticType.Name) && receiver is BoundNameExpression { Symbol: TypeSymbol })
                    return Error(syntax.NameToken, CompilerDiagnosticCodes.UnknownMember, "Spreadsheet property requires an instance.");
                if (AstHttpSupport.IsHttp(receiver.SemanticType.Name) && receiver is BoundNameExpression { Symbol: TypeSymbol })
                    return Error(syntax.NameToken, CompilerDiagnosticCodes.UnknownMember, "HTTP property requires an instance.");
                if (AstXmlSupport.IsXml(receiver.SemanticType.Name) && receiver is BoundNameExpression { Symbol: TypeSymbol })
                    return Error(syntax.NameToken, CompilerDiagnosticCodes.UnknownMember, $"XML property '{property.Name.Split('.').Last()}' requires an instance.");
                if (AstCsvSupport.IsCsv(receiver.SemanticType.Name) && receiver is BoundNameExpression { Symbol: TypeSymbol })
                    return Error(syntax.NameToken, CompilerDiagnosticCodes.UnknownMember, $"CSV property '{property.Name.Split('.').Last()}' requires an instance.");
                if (AstImageSupport.IsImage(receiver.SemanticType.Name) && receiver is BoundNameExpression { Symbol: TypeSymbol })
                    return Error(syntax.NameToken, CompilerDiagnosticCodes.UnknownMember, $"XPImage property '{property.Name.Split('.').Last()}' requires an image instance.");
                return BindProperty(syntax, receiver, property);
            }
            if (symbol is FunctionSymbol function)
                return new BoundMemberAccessExpression(receiver, function.Name.Split('.').Last(), function.ReturnType, function.SemanticReturnType);
        }
        // CLR object storage also backs declared user types. Only the XPscript
        // Variant semantic type authorizes unresolved dynamic member lookup.
        return receiver.SemanticType.IsVariant || receiver.SemanticType.Name.Equals("Variant", StringComparison.OrdinalIgnoreCase) ||
            _allowDynamicMembers && AstObjectSupportRegistry.NotesRuntimeType(receiver.SemanticType.Name) is not null
            ? new BoundMemberAccessExpression(receiver, syntax.NameToken.Text, typeof(object), XpTypeSymbol.Variant)
            : Error(syntax.NameToken, CompilerDiagnosticCodes.UnknownMember, $"Undefined member '{syntax.NameToken.Text}' on '{receiver.SemanticType.Name}'.");
    }

    private BoundExpression BindArray(ArrayExpressionSyntax syntax)
    {
        if (_symbols.TryLookup(syntax.ArrayIdentifier.Text, out var symbol) && symbol is LocalSymbol { SemanticType.IsList: true } list && syntax.Elements.Count == 1)
        {
            var element = list.SemanticType!.ElementType!;
            return new BoundIndexExpression(new BoundNameExpression(list), Bind(syntax.Elements[0]), element.RuntimeType, element);
        }
        if (syntax.Elements.Count == 1 && _symbols.TryLookup(syntax.ArrayIdentifier.Text, out symbol) &&
            symbol is VariableSymbol or LocalSymbol or ParameterSymbol or FieldSymbol)
        {
            var array = new BoundNameExpression(symbol);
            if (array.SemanticType.IsArray && array.SemanticType.ElementType is { } element)
                return new BoundIndexExpression(array, Bind(syntax.Elements[0]), element.RuntimeType, element);
            if (array.SemanticType.IsVariant)
                return new BoundIndexExpression(array, Bind(syntax.Elements[0]), typeof(object), XpTypeSymbol.Variant);
        }
        if (syntax.Elements.Count == 1 && implicitReceiver is not null &&
            _symbols.TryLookupMember(implicitReceiver.SemanticType, syntax.ArrayIdentifier.Text, out var field) &&
            field is PropertySymbol { SemanticType.IsArray: true, SemanticType.ElementType: { } fieldElement } arrayField)
            return new BoundIndexExpression(BindProperty(syntax, implicitReceiver, arrayField), Bind(syntax.Elements[0]),
                fieldElement.RuntimeType, fieldElement);
        if (syntax.ArrayIdentifier.Text.Equals("Array", StringComparison.OrdinalIgnoreCase))
        {
            var arrayArguments = syntax.Elements.Select(Bind).ToArray();
            var imageArray = arrayArguments.Length > 0 && arrayArguments.All(argument => AstImageSupport.IsImage(argument.SemanticType.Name));
            var arrayType = imageArray ? XpTypeSymbol.ArrayOf(XpTypeSymbol.User("XPImage")) : XpTypeSymbol.Variant;
            var arrayFunction = new FunctionSymbol("Array", imageArray ? typeof(Array) : typeof(object[]), arrayArguments.Select(argument => argument.Type).ToArray(), arrayType, arrayArguments.Select(_ => XpTypeSymbol.Variant).ToArray());
            return new BoundCallExpression(null, arrayFunction, arrayArguments);
        }
        if (_allowDynamicMembers && (syntax.ArrayIdentifier.Text.Equals("Files", StringComparison.OrdinalIgnoreCase) || syntax.ArrayIdentifier.Text.Equals("Directories", StringComparison.OrdinalIgnoreCase)))
        {
            var fileArguments = syntax.Elements.Select(Bind).ToArray();
            var function = new FunctionSymbol(syntax.ArrayIdentifier.Text, typeof(object), fileArguments.Select(argument => argument.Type).ToArray(), XpTypeSymbol.Variant, fileArguments.Select(_ => XpTypeSymbol.Variant).ToArray());
            return new BoundCallExpression(null, function, fileArguments);
        }
        if (_allowDynamicMembers && syntax.Elements.Count >= 1 &&
            !_symbols.LookupAll(syntax.ArrayIdentifier.Text).OfType<FunctionSymbol>().Any())
        {
            var local = _symbols.TryLookup(syntax.ArrayIdentifier.Text, out var localSymbol) && localSymbol is LocalSymbol found && found.Type == typeof(object)
                ? found
                : new LocalSymbol(syntax.ArrayIdentifier.Text, typeof(object), XpTypeSymbol.Variant);
            var index = Bind(syntax.Elements[0]);
            return new BoundIndexExpression(new BoundNameExpression(local), index, typeof(object), XpTypeSymbol.Variant);
        }
        var functions = _symbols.LookupAll(syntax.ArrayIdentifier.Text).OfType<FunctionSymbol>().ToArray();
        if (functions.Length == 0)
        {
            if (_allowDynamicMembers)
                return new BoundNameExpression(new LocalSymbol(syntax.ArrayIdentifier.Text, typeof(object), XpTypeSymbol.Variant));
            return Error(syntax.ArrayIdentifier, CompilerDiagnosticCodes.UnknownSymbol, $"Undefined function '{syntax.ArrayIdentifier.Text}'.");
        }

        var arguments = syntax.Elements.Select(Bind).ToArray();
        var candidates = functions
            .Where(function => function.ParameterTypes.Count == arguments.Length)
            .Where(function => ParametersMatch(function, arguments))
            .Where(function => ParameterModesMatch(function, arguments, syntax))
            .ToArray();

        if (candidates.Length == 0)
            return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching overload for function '{syntax.ArrayIdentifier.Text}'.");
        if (candidates.Length > 1)
            return Error(syntax, CompilerDiagnosticCodes.AmbiguousOverload, $"Call to function '{syntax.ArrayIdentifier.Text}' is ambiguous.");

        return new BoundCallExpression(null, candidates[0], arguments);
    }

    private BoundExpression BindCall(CallExpressionSyntax syntax)
    {
        if (TryBindNotesValueCall(syntax, out var notesValueCall))
            return notesValueCall;

        // Parenthesized call results can be indexed in XPscript (for example,
        // NotesDocument.GetItemValue("Subject")(1)). Bind this as indexing
        // when the inner call returns Variant; other call-result invocation
        // shapes remain unsupported.
        if (syntax.Target is CallExpressionSyntax callResult && syntax.Arguments.Count == 1)
        {
            var value = Bind(callResult);
            if (value.SemanticType.IsVariant)
                return new BoundIndexExpression(value, Bind(syntax.Arguments[0]), typeof(object), XpTypeSymbol.Variant);
        }
        if (syntax.Target is MemberAccessExpressionSyntax jsonSchemaFactory &&
            jsonSchemaFactory.Expression is NameExpressionSyntax { IdentifierToken.Text: var typeName } &&
            typeName.Equals("XPJsonSchema", StringComparison.OrdinalIgnoreCase) &&
            (jsonSchemaFactory.NameToken.Text.Equals("Parse", StringComparison.OrdinalIgnoreCase) ||
             jsonSchemaFactory.NameToken.Text.Equals("FromJson", StringComparison.OrdinalIgnoreCase)))
        {
            var typeSymbol = new TypeSymbol("XPJsonSchema", typeof(object), XpTypeSymbol.User("XPJsonSchema"));
            if (syntax.Arguments.Count != 1)
                return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, "XPJsonSchema factory requires one argument.");
            var argument = Bind(syntax.Arguments[0]);
            var memberName = jsonSchemaFactory.NameToken.Text;
            var function = new FunctionSymbol(memberName, typeof(object), [typeof(object)],
                XpTypeSymbol.User("XPJsonSchema"), [XpTypeSymbol.Variant])
            { IsNativeStatic = true, NativeTargetName = "XPScriptJsonSchema." + memberName };
            return new BoundCallExpression(new BoundNameExpression(typeSymbol), function, [argument]);
        }
        BoundExpression? target;
        string name;
        if (syntax.Target is NameExpressionSyntax nameSyntax)
        {
            target = null;
            name = nameSyntax.IdentifierToken.Text;
            if (name.Equals("Input$", StringComparison.OrdinalIgnoreCase) && syntax.Arguments.Count == 2 &&
                syntax.Arguments[1] is FileNumberExpressionSyntax fileNumberArgument)
            {
                var count = Bind(syntax.Arguments[0]);
                var fileNumber = Bind(fileNumberArgument.Expression);
                var function = new FunctionSymbol("AstInputChars", typeof(string), [typeof(object), typeof(object)],
                    XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]);
                return new BoundCallExpression(null, function, [count, fileNumber]);
            }
            if (name.Equals("Spc", StringComparison.OrdinalIgnoreCase) || name.Equals("Tab", StringComparison.OrdinalIgnoreCase))
            {
                var printArguments = syntax.Arguments.Select(Bind).ToArray();
                var printFunction = new FunctionSymbol("Print." + name, typeof(object),
                    printArguments.Select(argument => argument.Type).ToArray(), XpTypeSymbol.Variant,
                    printArguments.Select(_ => XpTypeSymbol.Variant).ToArray());
                return new BoundCallExpression(null, printFunction, printArguments);
            }
            if (_symbols.TryLookup(name, out var ownIndexed) && ownIndexed is IndexedPropertySymbol indexed && _symbols.TryLookup("Me", out var me))
                return BindIndexedProperty(syntax, new BoundNameExpression(me), indexed);
            if (name.Equals("CsvSave", StringComparison.OrdinalIgnoreCase) || name.Equals("CsvWriteFile", StringComparison.OrdinalIgnoreCase))
                return Error(nameSyntax.IdentifierToken, CompilerDiagnosticCodes.RemovedNativeApi,
                    "CSV file output is available only through XPCsvDocument.Save or XPCsvDocument.SaveFile.",
                    [new() { Name = "symbol", Value = "CsvSave/CsvWriteFile" },
                     new() { Name = "expectedConstruct", Value = "XPCsvDocument.Save or XPCsvDocument.SaveFile" }]);
            if (_symbols.TryLookup(name, out var collectionSymbol) && collectionSymbol is LocalSymbol or ParameterSymbol &&
                new BoundNameExpression(collectionSymbol).SemanticType.IsList && syntax.Arguments.Count != 1)
                return Error(syntax, CompilerDiagnosticCodes.ArgumentCountMismatch, "List access requires exactly one tag.");
            if (_symbols.TryLookup(name, out var listSymbol) && listSymbol is LocalSymbol or ParameterSymbol && syntax.Arguments.Count == 1 &&
                new BoundNameExpression(listSymbol).SemanticType.IsList)
            {
                var receiver = new BoundNameExpression(listSymbol);
                var element = receiver.SemanticType.ElementType!;
                return new BoundIndexExpression(receiver, Bind(syntax.Arguments[0]), element.RuntimeType, element);
            }
            if (_symbols.TryLookup(name, out var indexedSymbol) &&
                (((indexedSymbol is LocalSymbol local) &&
                  (local.Type.IsArray || local.SemanticType?.IsArray == true || local.IsDynamicArray || local.ArrayRank > 1)) ||
                 ((indexedSymbol is VariableSymbol variable) &&
                  (variable.Type.IsArray || variable.SemanticType?.IsArray == true || variable.IsDynamicArray)) ||
                 indexedSymbol is ParameterSymbol { SemanticType.IsArray: true } or FieldSymbol { SemanticType.IsArray: true }) && syntax.Arguments.Count > 0)
            {
                var array = new BoundNameExpression(indexedSymbol);
                var indices = syntax.Arguments.Select(Bind).ToArray();
                if (indices.Any(index => index.Type != typeof(long)))
                    return Error(syntax, CompilerDiagnosticCodes.ArgumentTypeMismatch, "Array index must be an integer.");
                var elementType = array.SemanticType.ElementType ?? XpTypeSymbol.FromClr(array.Type.GetElementType() ?? typeof(object));
                return new BoundIndexExpression(array, indices, elementType.RuntimeType, elementType);
            }
            if (_symbols.TryLookup(name, out indexedSymbol) && indexedSymbol is LocalSymbol arrayLocal && arrayLocal.Type.IsArray && syntax.Arguments.Count == 0)
                return new BoundNameExpression(arrayLocal);
            if (_symbols.TryLookup(name, out indexedSymbol) && indexedSymbol is LocalSymbol or ParameterSymbol or FieldSymbol &&
                new BoundNameExpression(indexedSymbol).SemanticType.IsVariant && syntax.Arguments.Count == 1)
            {
                var receiver = new BoundNameExpression(indexedSymbol);
                return new BoundIndexExpression(receiver, Bind(syntax.Arguments[0]), typeof(object), XpTypeSymbol.Variant);
            }
            if (_allowDynamicMembers && _symbols.TryLookup(name, out var dynamicSymbol) && dynamicSymbol is LocalSymbol dynamicLocal && dynamicLocal.Type == typeof(object) && dynamicLocal.SemanticType?.IsVariant == true && syntax.Arguments.Count == 1)
            {
                var index = Bind(syntax.Arguments[0]);
                return new BoundIndexExpression(new BoundNameExpression(dynamicLocal), index, typeof(object), XpTypeSymbol.Variant);
            }
        }
        else if (syntax.Target is MemberAccessExpressionSyntax or ImplicitMemberAccessExpressionSyntax)
        {
            var memberSyntax = syntax.Target as MemberAccessExpressionSyntax;
            var memberName = memberSyntax?.NameToken ?? ((ImplicitMemberAccessExpressionSyntax)syntax.Target).NameToken;
            var receiver = memberSyntax is null ? implicitReceiver : Bind(memberSyntax.Expression);
            if (receiver is null)
                return Error(memberName, CompilerDiagnosticCodes.UnknownMember, $"Implicit member '{memberName.Text}' requires an active With scope.");
            name = memberName.Text;
            if (receiver.SemanticType.Name.Equals("XPCsvDocument", StringComparison.OrdinalIgnoreCase) && name.Equals("WriteFile", StringComparison.OrdinalIgnoreCase))
                return Error(memberName, CompilerDiagnosticCodes.RemovedNativeApi, "XPCsvDocument.WriteFile was removed. Use Save or SaveFile.");
            if (receiver.SemanticType.Name.Equals("XPCsvDocument", StringComparison.OrdinalIgnoreCase) && name.Equals("Load", StringComparison.OrdinalIgnoreCase) && syntax.Arguments.Count is < 1 or > 4)
                return Error(syntax, CompilerDiagnosticCodes.InvalidNativeArgumentList, "XPCsvDocument.Load requires path and optional encoding, delimiter, and hasHeaders arguments.",
                    NativeArgumentProperties("XPCsvDocument.Load", "1..4", syntax.Arguments.Count));
            if (receiver.SemanticType.Name.Equals("XPCsvDocument", StringComparison.OrdinalIgnoreCase) &&
                (name.Equals("Save", StringComparison.OrdinalIgnoreCase) || name.Equals("SaveFile", StringComparison.OrdinalIgnoreCase)) && syntax.Arguments.Count is < 1 or > 2)
                return Error(syntax, CompilerDiagnosticCodes.InvalidNativeArgumentList, "XPCsvDocument.Save requires path and optional encoding arguments.",
                    NativeArgumentProperties("XPCsvDocument.Save", "1..2", syntax.Arguments.Count));
            if (receiver.SemanticType.Name.Equals("XPCsvDocument", StringComparison.OrdinalIgnoreCase) && name.Equals("FromBytes", StringComparison.OrdinalIgnoreCase) && syntax.Arguments.Count is < 1 or > 2)
                return Error(syntax, CompilerDiagnosticCodes.InvalidNativeArgumentList, "XPCsvDocument.FromBytes requires bytes and an optional encoding argument.",
                    NativeArgumentProperties("XPCsvDocument.FromBytes", "1..2", syntax.Arguments.Count));
            var memberKey = receiver.SemanticType.Name + "." + name;
            if (_typeArrayFields.TryGetValue(receiver.SemanticType.Name, out var typeArrays) &&
                typeArrays.TryGetValue(name, out var arrayMetadata) && syntax.Arguments.Count > 0)
            {
                if (syntax.Arguments.Count > 8 || !arrayMetadata.IsDynamic && syntax.Arguments.Count != arrayMetadata.Rank)
                    return Error(syntax, CompilerDiagnosticCodes.ArgumentCountMismatch,
                        $"Type array member '{name}' requires {(arrayMetadata.IsDynamic ? "between one and eight" : arrayMetadata.Rank.ToString(System.Globalization.CultureInfo.InvariantCulture))} indices.");
                var indexes = syntax.Arguments.Select(Bind).ToArray();
                for (var index = 0; index < indexes.Length; index++)
                    if (indexes[index].Type != typeof(long))
                        return Error(syntax.Arguments[index], CompilerDiagnosticCodes.ArgumentTypeMismatch, "Array index must be an integer.");
                var elementType = XpTypeSymbol.FromClr(AstCompiler.ResolveRuntimeType(arrayMetadata.ElementType));
                var rank = arrayMetadata.IsDynamic ? indexes.Length : arrayMetadata.Rank;
                var array = new BoundMemberAccessExpression(receiver, name, typeof(Array), XpTypeSymbol.ArrayOf(elementType, rank),
                    isFieldStorage: true);
                return new BoundIndexExpression(array, indexes, elementType.RuntimeType, elementType);
            }
            var memberSymbols = _symbols.LookupMembers(receiver.SemanticType, name);
            if (memberSymbols.Count == 0 && _symbols.TryLookup(memberKey, out var qualifiedMember))
                memberSymbols = [qualifiedMember];
            // XPscript uses parentheses for both calls and indexed access. When
            // the member is a scalar property, bind it as the argument value;
            // otherwise a read-only Property Get such as box.Value is mistaken
            // for a zero-argument member call and loses its accessor metadata.
            if (syntax.Arguments.Count == 0 &&
                !memberSymbols.OfType<FunctionSymbol>().Any() &&
                memberSymbols.OfType<PropertySymbol>().LastOrDefault() is { } scalarProperty)
                return BindProperty(syntax, receiver, scalarProperty);
            if (memberSymbols.Count == 0 && (receiver.SemanticType.IsVariant ||
                _allowDynamicMembers && AstObjectSupportRegistry.NotesRuntimeType(receiver.SemanticType.Name) is not null))
            {
                var arguments = syntax.Arguments.Select(Bind).ToArray();
                var dynamicFunction = new FunctionSymbol(name, typeof(object), arguments.Select(argument => argument.Type).ToArray(), XpTypeSymbol.Variant);
                target = new BoundMemberAccessExpression(receiver, name, typeof(object), XpTypeSymbol.Variant);
                return new BoundCallExpression(target, dynamicFunction, arguments);
            }
            if (memberSymbols.Count == 0)
                return Error(memberName, CompilerDiagnosticCodes.UnknownMember, $"Undefined member '{name}' on '{receiver.SemanticType.Name}'.");
            var indexedProperty = memberSymbols.OfType<IndexedPropertySymbol>().LastOrDefault();
            if (indexedProperty is not null)
                return BindIndexedProperty(syntax, receiver, indexedProperty);
            var memberFunctions = memberSymbols.OfType<FunctionSymbol>().ToArray();
            if (AstSpreadsheetSupport.IsSpreadsheet(receiver.SemanticType.Name) || AstHttpSupport.IsHttp(receiver.SemanticType.Name) || AstImageSupport.IsImage(receiver.SemanticType.Name) || AstCsvSupport.IsCsv(receiver.SemanticType.Name) || AstXmlSupport.IsXml(receiver.SemanticType.Name))
                memberFunctions = memberFunctions.Where(f => f.IsNativeStatic == (receiver is BoundNameExpression { Symbol: TypeSymbol })).ToArray();
            if (AstCsvSupport.IsCsv(receiver.SemanticType.Name) && name.Equals("FromBytes", StringComparison.OrdinalIgnoreCase) && receiver is not BoundNameExpression)
                return Error(syntax, CompilerDiagnosticCodes.InvalidSyntax, "XPCsvDocument.FromBytes requires a writable document variable.");
            if (memberFunctions.Length == 0)
                return Error(memberName, CompilerDiagnosticCodes.UnknownMember, $"Member '{name}' on '{receiver.SemanticType.Name}' is not callable.");
            target = new BoundMemberAccessExpression(receiver, memberFunctions[0].Name.Split('.').Last(), memberFunctions[0].ReturnType, memberFunctions[0].SemanticReturnType);
            return BindOverloadSet(syntax, target, memberKey, memberFunctions);
        }
        else
        {
            return Error(syntax, "Unsupported call target.");
        }

        var functionName = CanonicalFunctionName(name);
        var functions = _symbols.LookupAll(functionName).OfType<FunctionSymbol>().ToArray();
        if (functions.Length == 0)
        {
            if (_allowDynamicMembers && syntax.Arguments.Count == 0)
                return new BoundNameExpression(new LocalSymbol(name, typeof(object), XpTypeSymbol.Variant));
        if (_allowDynamicMembers && syntax.Arguments.Count >= 1)
        {
            var dynamicLocal = new LocalSymbol(name, typeof(object), XpTypeSymbol.Variant);
            return new BoundIndexExpression(new BoundNameExpression(dynamicLocal), Bind(syntax.Arguments[0]), typeof(object), XpTypeSymbol.Variant);
        }
        return Error(nameSyntax.IdentifierToken, CompilerDiagnosticCodes.UnknownSymbol, $"Undefined function '{name}'.");
        }
        return BindOverloadSet(syntax, target, functionName, functions);
    }

    private static string CanonicalFunctionName(string name) => name.ToUpperInvariant() switch
    {
        "ERROR$" => "Error",
        "FORMAT$" => "Format",
        _ => name
    };

    private bool TryBindNotesValueCall(CallExpressionSyntax syntax, out BoundExpression bound)
    {
        // NotesDocument.GetItemValue is a runtime member now. Typed calls bind
        // through its imported signature, while Variant receivers retain the
        // ordinary dynamic call path and dispatch at runtime.
        if (syntax.Target is MemberAccessExpressionSyntax documentGetItemValue &&
            documentGetItemValue.NameToken.Text.Equals("GetItemValue", StringComparison.OrdinalIgnoreCase) &&
            syntax.Arguments.Count == 1)
        {
            var receiver = Bind(documentGetItemValue.Expression);
            if (receiver.SemanticType.Name.Equals("NotesDocument", StringComparison.OrdinalIgnoreCase) ||
                receiver.SemanticType.IsVariant)
            {
                bound = new BoundCallExpression(
                    new BoundMemberAccessExpression(receiver, "GetItemValue", typeof(object), XpTypeSymbol.Variant),
                    new FunctionSymbol("GetItemValue", typeof(object), [typeof(object)], XpTypeSymbol.Variant),
                    [Bind(syntax.Arguments[0])]);
                return true;
            }
        }

        if (syntax.Target is MemberAccessExpressionSyntax itemValues &&
            itemValues.NameToken.Text.Equals("Values", StringComparison.OrdinalIgnoreCase))
        {
            var receiver = Bind(itemValues.Expression);
            if (IsNotesItemType(receiver.SemanticType.Name) && syntax.Arguments.Count <= 1)
            {
                bound = syntax.Arguments.Count == 0
                    ? BindNotesValueHelper("XPScriptNotesValueApi.GetItemValues", [receiver])
                    : BindNotesValueHelper("XPScriptNotesValueApi.GetItemValueAt", [receiver, Bind(syntax.Arguments[0])]);
                return true;
            }
        }

        bound = null!;
        return false;
    }

    private static bool IsNotesItemType(string name) =>
        name.Equals("NotesItem", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("NotesRichTextItem", StringComparison.OrdinalIgnoreCase);

    private BoundExpression BindNotesValueHelper(string functionName, IReadOnlyList<BoundExpression> arguments)
    {
        var function = _symbols.LookupAll(functionName).OfType<FunctionSymbol>()
            .FirstOrDefault(candidate => candidate.ParameterTypes.Count == arguments.Count);
        if (function is null)
            throw new InvalidOperationException($"Notes value helper '{functionName}' is not declared for {arguments.Count} arguments.");
        return new BoundCallExpression(null, function, arguments);
    }

    private BoundExpression BindProperty(ExpressionSyntax syntax, BoundExpression receiver, PropertySymbol property)
    {
        var writing = ReferenceEquals(syntax, assignmentTarget);
        if (writing ? !property.CanWrite : !property.CanRead)
            return Error(syntax, CompilerDiagnosticCodes.TypeMismatch,
                $"Property '{property.Name.Split('.').Last()}' is {(writing ? "read-only" : "write-only")}.");
        return new BoundMemberAccessExpression(receiver, property.Name.Split('.').Last(), property.PropertyType,
            property.SemanticType, property.IsFieldStorage, property.AssignmentKind, property.CanWrite, property.AssignmentType);
    }

    private BoundExpression BindOverloadSet(CallExpressionSyntax syntax, BoundExpression? target, string name, IReadOnlyList<FunctionSymbol> functions)
    {
        var arguments = syntax.Arguments.Select(Bind).ToArray();
        if (target is null && name.Equals("IsElement", StringComparison.OrdinalIgnoreCase) &&
            (arguments.Length != 1 || arguments[0] is not BoundIndexExpression element ||
             !(element.Expression.SemanticType.IsList || element.Expression.SemanticType.IsVariant)))
            return Error(syntax, CompilerDiagnosticCodes.InvalidSyntax, "IsElement requires one keyed List access, for example IsElement(values(tag)).");
        var candidates = functions
            .Where(function => function.IsParamArray
                ? arguments.Length >= function.ParameterTypes.Count - 1
                : function.ParameterTypes.Count == arguments.Length)
            .Where(function => ParametersMatch(function, arguments))
            .Where(function => ParameterModesMatch(function, arguments, syntax))
            .ToArray();

        if (candidates.Length == 0)
        {
            if (functions.Count > 0 && functions.All(function => function.IsUserDefined))
            {
                var acceptedArities = functions.Select(function => function.ParameterTypes.Count).Distinct().Order().ToArray();
                if (acceptedArities.Length > 0 && !acceptedArities.Contains(arguments.Length))
                {
                    var requiredCount = acceptedArities[0];
                    var maximumCount = acceptedArities[^1];
                    var isContiguousRange = acceptedArities.Skip(1)
                        .Select((arity, index) => arity == acceptedArities[index] + 1)
                        .All(isNext => isNext);
                    var expectedText = requiredCount == maximumCount
                        ? $"{maximumCount} parameter(s)"
                        : isContiguousRange
                            ? $"between {requiredCount} and {maximumCount} parameter(s)"
                            : string.Join(" or ", acceptedArities.Select(arity => arity.ToString(System.Globalization.CultureInfo.InvariantCulture))) + " parameter(s)";
                    return Error(syntax, CompilerDiagnosticCodes.ArgumentCountMismatch,
                        $"Function/Sub '{name}' expects {expectedText} but received {arguments.Length}.",
                        [
                            new() { Name = "symbol", Value = name },
                            new() { Name = "requiredArgumentCount", Value = requiredCount.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                            new() { Name = "maximumArgumentCount", Value = maximumCount.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                            new() { Name = "actualArgumentCount", Value = arguments.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) }
                        ]);
                }

                var sameArityFunctions = functions.Where(function => function.ParameterTypes.Count == arguments.Length).ToArray();
                if (sameArityFunctions.Length == 1)
                {
                    var userFunction = sameArityFunctions[0];
                    for (var index = 0; index < arguments.Length; index++)
                    {
                        var expectedType = userFunction.SemanticParameterTypes?[index] ?? XpTypeSymbol.FromClr(userFunction.ParameterTypes[index]);
                        var actualType = arguments[index].SemanticType;
                        var conversion = _symbols.ClassifyConversion(actualType, expectedType);
                        var byRef = userFunction.ByRefParameters?[index] == true;
                        if (expectedType.IsVariant || conversion.IsImplicit && (!byRef || conversion.IsIdentity || actualType.IsVariant))
                            continue;

                        var parameterName = userFunction.ParameterNames is { Count: > 0 } names && index < names.Count
                            ? names[index]
                            : (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        var expectedName = userFunction.ParameterTypeNames is { Count: > 0 } sourceTypes && index < sourceTypes.Count
                            ? sourceTypes[index]
                            : FormatArgumentType(expectedType);
                        var actualName = FormatArgumentType(actualType);
                        var message = actualType.IsNull
                            ? $"Null can be passed only to a Variant-compatible parameter. Parameter '{parameterName}' of '{name}' expects {expectedName}."
                            : $"Parameter '{parameterName}' of '{name}' expects {expectedName} but received {actualName}.";
                        return Error(syntax.Arguments[index], CompilerDiagnosticCodes.ArgumentTypeMismatch, message,
                            [
                                new() { Name = "symbol", Value = name },
                                new() { Name = "parameter", Value = parameterName },
                                new() { Name = "parameterIndex", Value = index.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                                new() { Name = "expectedType", Value = expectedName },
                                new() { Name = "actualType", Value = actualName }
                            ]);
                    }
                }
            }

            for (var i = 0; i < arguments.Length; i++)
                if (!ReferenceEquals(syntax, listByRefStatementCall) &&
                    arguments[i] is BoundIndexExpression { Expression.SemanticType.IsList: true } &&
                    functions.Any(function => function.ParameterTypes.Count == arguments.Length && function.ByRefParameters?[i] == true))
                    return Error(syntax.Arguments[i], CompilerDiagnosticCodes.InvalidSyntax,
                        "AST List element ByRef arguments are not implemented; pass a scalar local or use an explicit copy-back pattern.");
            // This set contains declared signatures. Dynamic receivers are
            // handled before overload selection; fabricating a signature here
            // would suppress arity, argument-type and ByRef diagnostics.
            return Error(syntax, CompilerDiagnosticCodes.NoMatchingOverload, $"No matching overload for function '{name}'.");
        }
        if (candidates.Length > 1)
        {
            var explicitCandidates = candidates.Where(candidate => !candidate.IsOptionalForwarding).ToArray();
            if (explicitCandidates.Length == 1)
                candidates = explicitCandidates;
        }
        if (candidates.Length > 1)
        {
            var best = candidates.Where(candidate => candidates.All(other => ReferenceEquals(candidate, other) ||
                IsBetterOverload(candidate, other, arguments))).ToArray();
            if (best.Length == 1)
                candidates = best;
        }
        if (candidates.Length > 1)
            return Error(syntax, CompilerDiagnosticCodes.AmbiguousOverload, $"Call to function '{name}' is ambiguous.");

        var function = candidates[0];
        if (target is BoundMemberAccessExpression member && function.EmittedMemberName is { } emittedName)
            target = new BoundMemberAccessExpression(member.Receiver, emittedName, function.ReturnType, function.SemanticReturnType);
        return new BoundCallExpression(target, function, ConvertArguments(function, arguments));
    }

    private bool IsBetterOverload(FunctionSymbol left, FunctionSymbol right, IReadOnlyList<BoundExpression> arguments)
    {
        var better = false;
        for (var i = 0; i < arguments.Count; i++)
        {
            var leftIndex = ParameterIndex(left, i);
            var rightIndex = ParameterIndex(right, i);
            var leftType = left.SemanticParameterTypes?[leftIndex] ?? XpTypeSymbol.FromClr(left.ParameterTypes[leftIndex]);
            var rightType = right.SemanticParameterTypes?[rightIndex] ?? XpTypeSymbol.FromClr(right.ParameterTypes[rightIndex]);
            var leftConversion = _symbols.ClassifyConversion(arguments[i].SemanticType, leftType);
            var rightConversion = _symbols.ClassifyConversion(arguments[i].SemanticType, rightType);
            if (leftConversion.IsIdentity != rightConversion.IsIdentity)
            {
                if (!leftConversion.IsIdentity)
                    return false;
                better = true;
                continue;
            }

            var leftToRight = _symbols.ClassifyConversion(leftType, rightType).IsImplicit;
            var rightToLeft = _symbols.ClassifyConversion(rightType, leftType).IsImplicit;
            if (rightToLeft && !leftToRight)
                return false;
            if (leftToRight && !rightToLeft)
                better = true;
        }
        return better;
    }

    private BoundExpression[] ConvertArguments(FunctionSymbol function, IReadOnlyList<BoundExpression> arguments)
    {
        var converted = new BoundExpression[arguments.Count];
        for (var i = 0; i < arguments.Count; i++)
        {
            var parameterIndex = ParameterIndex(function, i);
            var targetType = function.SemanticParameterTypes is not null
                ? function.SemanticParameterTypes[parameterIndex]
                : XpTypeSymbol.FromClr(function.ParameterTypes[parameterIndex]);
            var conversion = _symbols.ClassifyConversion(arguments[i].SemanticType, targetType);
            converted[i] = conversion.IsIdentity
                ? arguments[i]
                : new BoundConversionExpression(arguments[i], targetType, conversion) { Span = arguments[i].Span };
        }
        return converted;
    }

    private static string FormatArgumentType(XpTypeSymbol type) => type.Shape switch
    {
        XpTypeShape.Array => type.ElementType?.Name + "()",
        XpTypeShape.List => "List",
        XpTypeShape.Enumerable => "Enumerable",
        _ => type.Name
    };

    private static int ParameterIndex(FunctionSymbol function, int argumentIndex) =>
        function.IsParamArray ? Math.Min(argumentIndex, function.ParameterTypes.Count - 1) : argumentIndex;

    private bool ParameterModesMatch(FunctionSymbol function, IReadOnlyList<BoundExpression> arguments, ExpressionSyntax syntax)
    {
        if (function.ByRefParameters is null)
            return true;
        if (function.IsParamArray || function.ByRefParameters.Count != arguments.Count)
            return false;

        for (var i = 0; i < arguments.Count; i++)
        {
            if (!function.ByRefParameters[i])
                continue;
            if ((ReferenceEquals(syntax, listByRefStatementCall) || function.ReturnType != typeof(void)) &&
                (arguments[i] is BoundIndexExpression { Expression.SemanticType.IsList: true } ||
                 arguments[i] is BoundNameExpression { Symbol: LocalSymbol { IsListAlias: true } }) &&
                _symbols.ClassifyConversion(arguments[i].SemanticType,
                    function.SemanticParameterTypes?[i] ?? XpTypeSymbol.FromClr(function.ParameterTypes[i])).IsIdentity)
                continue;
            // Variant locals are runtime-typed storage. Keep them in the
            // overload candidate set so equally valid ByRef signatures report
            // ambiguity instead of being misclassified as no-match.
            if (arguments[i].SemanticType.IsVariant && arguments[i] is BoundNameExpression)
                continue;
            if (arguments[i] is BoundMemberAccessExpression { IsWritableAccessor: true })
                continue;
            if (arguments[i] is BoundIndexedPropertyExpression indexedProperty &&
                indexedProperty.Property.CanRead && indexedProperty.Property.CanWrite &&
                indexedProperty.Property.SetterName is not null)
                continue;
            if (function.IsUserDefined && !IsWritableByRefArgument(arguments[i]))
            {
                if (!IsTemporaryByRefArgument(arguments[i]))
                    return false;
                continue;
            }
            if (arguments[i] is not BoundNameExpression name ||
                name.Symbol is not (VariableSymbol or LocalSymbol or ParameterSymbol or FieldSymbol))
                return false;
            if (name.Symbol is LocalSymbol { IsListAlias: true } &&
                !((ReferenceEquals(syntax, listByRefStatementCall) || function.ReturnType != typeof(void)) &&
                  _symbols.ClassifyConversion(arguments[i].SemanticType,
                      function.SemanticParameterTypes?[i] ?? XpTypeSymbol.FromClr(function.ParameterTypes[i])).IsIdentity))
                return false;
        }

        return true;
    }

    private static bool IsWritableByRefArgument(BoundExpression argument) => argument switch
    {
        BoundNameExpression { Symbol: VariableSymbol or LocalSymbol or ParameterSymbol or FieldSymbol } => true,
        BoundMemberAccessExpression { IsFieldStorage: true } => true,
        BoundIndexExpression { Expression.SemanticType.IsArray: true } => true,
        BoundIndexExpression { Expression.SemanticType.IsList: true } => true,
        BoundMemberAccessExpression { IsWritableAccessor: true } => true,
        BoundIndexedPropertyExpression { Property.CanWrite: true, Property.SetterName: not null } => true,
        _ => false
    };

    private static bool IsTemporaryByRefArgument(BoundExpression argument) => argument switch
    {
        BoundLiteralExpression => true,
        BoundCallExpression => true,
        BoundBinaryExpression => true,
        BoundUnaryExpression => true,
        BoundConversionExpression conversion => IsTemporaryByRefArgument(conversion.Expression),
        BoundNewExpression => true,
        BoundNameExpression { Symbol: ConstantSymbol } => true,
        _ => false
    };

    private bool ParametersMatch(FunctionSymbol function, IReadOnlyList<BoundExpression> arguments)
    {
        if (function.IsParamArray
            ? arguments.Count < function.ParameterTypes.Count - 1
            : function.ParameterTypes.Count != arguments.Count)
            return false;

        for (var i = 0; i < arguments.Count; i++)
        {
            var parameterIndex = ParameterIndex(function, i);
            var targetType = function.SemanticParameterTypes is not null
                ? function.SemanticParameterTypes[parameterIndex]
                : XpTypeSymbol.FromClr(function.ParameterTypes[parameterIndex]);
            var conversion = _symbols.ClassifyConversion(arguments[i].SemanticType, targetType);
            var isByRef = function.ByRefParameters is not null && function.ByRefParameters[parameterIndex];
            if (targetType.IsVariant)
                continue;
            if (!conversion.IsImplicit || isByRef && !conversion.IsIdentity && !arguments[i].SemanticType.IsVariant)
                return false;
        }

        return true;
    }

    private BoundExpression BindIndexedProperty(CallExpressionSyntax syntax, BoundExpression receiver, IndexedPropertySymbol property)
    {
        var writing = ReferenceEquals(syntax, assignmentTarget);
        if (writing ? !property.CanWrite : !property.CanRead)
            return Error(syntax, CompilerDiagnosticCodes.TypeMismatch,
                $"Property '{property.Name.Split('.').Last()}' is {(writing ? "read-only" : "write-only")}.");
        var arguments = syntax.Arguments.Select(Bind).ToArray();
        if (arguments.Length < property.RequiredArgumentCount || arguments.Length > property.ParameterTypes.Count)
        {
            var expected = property.RequiredArgumentCount == property.ParameterTypes.Count
                ? property.ParameterTypes.Count.ToString()
                : $"{property.RequiredArgumentCount} to {property.ParameterTypes.Count}";
            return Error(syntax, CompilerDiagnosticCodes.ArgumentCountMismatch, $"Indexed property '{property.Name}' expects {expected} argument(s), but received {arguments.Length}.");
        }
        for (var i = 0; i < arguments.Length; i++)
        {
            var targetType = property.SemanticParameterTypes is not null
                ? property.SemanticParameterTypes[i]
                : XpTypeSymbol.FromClr(property.ParameterTypes[i]);
            if (syntax.Arguments[i] is EmptyArgumentExpressionSyntax)
            {
                if (i < property.RequiredArgumentCount)
                    return Error(syntax.Arguments[i], CompilerDiagnosticCodes.ArgumentCountMismatch, $"Indexed property '{property.Name}' requires argument {i + 1}.");
                arguments[i] = targetType.RuntimeType == typeof(string)
                    ? new BoundLiteralExpression(string.Empty, typeof(string), targetType)
                    : targetType.RuntimeType == typeof(bool)
                        ? new BoundLiteralExpression(false, typeof(bool), targetType)
                        : !targetType.RuntimeType.IsValueType
                            ? new BoundLiteralExpression(null, typeof(object), targetType)
                            : new BoundLiteralExpression(Activator.CreateInstance(targetType.RuntimeType), targetType.RuntimeType, targetType);
                continue;
            }
            var conversion = _symbols.ClassifyConversion(arguments[i].SemanticType, targetType);
            if (property.ByRefIndexes?[i] == true)
            {
                if (ValidateScalarReference(syntax.Arguments[i], arguments[i], property.ParameterTypes[i], targetType,
                    $"index {i + 1} to '{property.Name}'") is { } failure) return failure;
            }
            if (!conversion.IsImplicit)
                return Error(syntax.Arguments[i], CompilerDiagnosticCodes.ArgumentTypeMismatch, $"Argument {i + 1} to '{property.Name}' must be {targetType.Name}, not {arguments[i].SemanticType.Name}.");
            if (!conversion.IsIdentity)
                arguments[i] = new BoundConversionExpression(arguments[i], targetType, conversion);
        }
        return new BoundIndexedPropertyExpression(receiver, property, arguments);
    }

    // Indexed accessor indexes and constructor arguments still require direct storage;
    // procedure-call scalar properties use the separate temporary/copy-back path.
    private BoundExpression? ValidateScalarReference(ExpressionSyntax syntax, BoundExpression argument, Type runtimeType,
        XpTypeSymbol targetType, string description)
    {
        if (argument is BoundNameExpression { Symbol: VariableSymbol { HasTypedStorage: false } })
            return Error(syntax, CompilerDiagnosticCodes.TargetApiUnavailable,
                "ByRef arguments require typed writable storage; this module variable does not have a typed storage carrier.");
        if (!_symbols.ClassifyConversion(argument.SemanticType, targetType).IsIdentity || argument.Type != runtimeType)
            return Error(syntax, CompilerDiagnosticCodes.ArgumentTypeMismatch, $"ByRef {description} requires exactly {targetType.Name}.");
        if (argument is BoundIndexExpression location && !location.Expression.SemanticType.IsArray && !location.Expression.SemanticType.IsList
            || argument is BoundMemberAccessExpression { IsFieldStorage: false } or BoundIndexedPropertyExpression)
            return Error(syntax, CompilerDiagnosticCodes.TargetApiUnavailable,
                "Accessor-backed ByRef arguments are not supported here; use writable storage.");
        if (argument is not BoundNameExpression { Symbol: LocalSymbol or ParameterSymbol or FieldSymbol }
            and not BoundNameExpression { Symbol: VariableSymbol { HasTypedStorage: true } }
            and not BoundMemberAccessExpression { IsFieldStorage: true }
            and not BoundIndexExpression)
            return Error(syntax, CompilerDiagnosticCodes.TypeMismatch,
                "A ByRef argument requires a writable local, parameter, class field or typed module variable.");
        return null;
    }

    private BoundExpression BindCallTarget(CallExpressionSyntax syntax, BoundExpression? target, FunctionSymbol function)
    {
        var arguments = syntax.Arguments.Select(Bind).ToArray();
        if (arguments.Length != function.ParameterTypes.Count)
            return Error(syntax, CompilerDiagnosticCodes.ArgumentCountMismatch, $"Function '{function.Name}' expects {function.ParameterTypes.Count} argument(s), but received {arguments.Length}.");

        for (var i = 0; i < arguments.Length; i++)
        {
            var targetType = function.SemanticParameterTypes is not null
                ? function.SemanticParameterTypes[i]
                : XpTypeSymbol.FromClr(function.ParameterTypes[i]);
            var conversion = _symbols.ClassifyConversion(arguments[i].SemanticType, targetType);
            if (!conversion.IsImplicit)
                return Error(syntax.Arguments[i], CompilerDiagnosticCodes.ArgumentTypeMismatch, $"Argument {i + 1} to '{function.Name}' must be {targetType.Name}, not {arguments[i].SemanticType.Name}.");
            if (!conversion.IsIdentity)
                arguments[i] = new BoundConversionExpression(arguments[i], targetType, conversion);
        }

        return new BoundCallExpression(target, function, arguments);
    }

    private BoundExpression BindUnary(UnaryExpressionSyntax syntax)
    {
        var operand = Bind(syntax.Operand);
        if (syntax.OperatorToken.Kind == SyntaxKind.NotKeyword && operand.Type == typeof(bool))
            return new BoundUnaryExpression(syntax.OperatorToken.Kind, operand, typeof(bool));
        if (syntax.OperatorToken.Kind == SyntaxKind.NotKeyword && operand.Type == typeof(long))
            return new BoundUnaryExpression(syntax.OperatorToken.Kind, operand, typeof(long));
        if (syntax.OperatorToken.Kind is SyntaxKind.PlusToken or SyntaxKind.MinusToken &&
            (operand.Type == typeof(long) || operand.Type == typeof(double)))
            return new BoundUnaryExpression(syntax.OperatorToken.Kind, operand, operand.Type);
        if (syntax.OperatorToken.Kind == SyntaxKind.NotKeyword &&
            (operand.Type == typeof(object) || operand.SemanticType.IsNothing || operand.SemanticType.IsNull || operand.SemanticType.IsEmpty))
            return new BoundUnaryExpression(syntax.OperatorToken.Kind, operand, typeof(object));
        if (_allowDynamicMembers && operand.SemanticType.IsVariant)
            return new BoundUnaryExpression(syntax.OperatorToken.Kind, operand, typeof(object));
        return Error(syntax, CompilerDiagnosticCodes.TypeMismatch, $"Unary operator {syntax.OperatorToken.Text} is not defined for {operand.SemanticType.Name}.");
    }

    private BoundExpression BindBinary(BinaryExpressionSyntax syntax)
    {
        var left = Bind(syntax.Left);
        var right = Bind(syntax.Right);
        var op = syntax.OperatorToken.Kind;

        if (op is SyntaxKind.EqualsToken or SyntaxKind.LessGreaterToken or SyntaxKind.LessToken or
            SyntaxKind.LessOrEqualsToken or SyntaxKind.GreaterToken or SyntaxKind.GreaterOrEqualsToken &&
            (IsDateComparisonType(left) || IsDateComparisonType(right)) &&
            (!IsSupportedDateComparisonOperand(left) || !IsSupportedDateComparisonOperand(right)))
        {
            var offending = IsSupportedDateComparisonOperand(left) ? right : left;
            var displayType = offending.Type.IsArray ? offending.SemanticType.Name + "()" : offending.SemanticType.Name;
            return Error(syntax.OperatorToken, CompilerDiagnosticCodes.InvalidDateComparison,
                $"Date cannot be compared with {displayType} using '{syntax.OperatorToken.Text}'. Convert the value explicitly to Date or a supported scalar type first.",
                [
                    new() { Name = "foundOperator", Value = syntax.OperatorToken.Text },
                    new() { Name = "expectedType", Value = "Date or supported scalar type" },
                    new() { Name = "actualType", Value = displayType }
                ]);
        }

        if (op is SyntaxKind.AndKeyword or SyntaxKind.OrKeyword or SyntaxKind.XorKeyword or SyntaxKind.EqvKeyword or SyntaxKind.ImpKeyword && left.Type == typeof(bool) && right.Type == typeof(bool))
            return new BoundBinaryExpression(left, op, right, typeof(bool));
        if (op is SyntaxKind.AndKeyword or SyntaxKind.OrKeyword or SyntaxKind.XorKeyword or SyntaxKind.EqvKeyword or SyntaxKind.ImpKeyword && left.Type == typeof(long) && right.Type == typeof(long))
            return new BoundBinaryExpression(left, op, right, typeof(long));
        if (op is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.StarToken or SyntaxKind.SlashToken or SyntaxKind.ModKeyword &&
            left.SemanticType.RuntimeType == typeof(long) && right.SemanticType.RuntimeType == typeof(long) &&
            (left.Type == typeof(long) || left.Type == typeof(int)) && (right.Type == typeof(long) || right.Type == typeof(int)))
            return new BoundBinaryExpression(left, op, right, typeof(long));
        if (op is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.StarToken or SyntaxKind.SlashToken or SyntaxKind.ModKeyword &&
            (left.Type == typeof(float) || left.Type == typeof(double) || left.Type == typeof(long) || left.Type == typeof(int) || left.Type == typeof(byte)) &&
            (right.Type == typeof(float) || right.Type == typeof(double) || right.Type == typeof(long) || right.Type == typeof(int) || right.Type == typeof(byte)) &&
            (left.Type == typeof(float) || left.Type == typeof(double) || right.Type == typeof(float) || right.Type == typeof(double)))
            return new BoundBinaryExpression(left, op, right, typeof(double));
        if (op is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.StarToken or SyntaxKind.SlashToken or SyntaxKind.ModKeyword &&
            (left.Type == typeof(decimal) || right.Type == typeof(decimal)) &&
            (left.Type == typeof(decimal) || left.Type == typeof(byte) || left.Type == typeof(int) || left.Type == typeof(long)) &&
            (right.Type == typeof(decimal) || right.Type == typeof(byte) || right.Type == typeof(int) || right.Type == typeof(long)))
            return new BoundBinaryExpression(left, op, right, typeof(decimal));
        if (op == SyntaxKind.BackslashToken && left.Type == right.Type && (left.Type == typeof(long) || left.Type == typeof(double)))
            return new BoundBinaryExpression(left, op, right, typeof(long));
        if (op == SyntaxKind.CaretToken && (left.Type == typeof(long) || left.Type == typeof(float) || left.Type == typeof(double)) &&
            (right.Type == typeof(long) || right.Type == typeof(float) || right.Type == typeof(double)))
            return new BoundBinaryExpression(left, op, right, typeof(double));
        if (op == SyntaxKind.AmpersandToken && (left.Type == typeof(string) || right.Type == typeof(string)))
            return new BoundBinaryExpression(left, op, right, typeof(string));
        if (op == SyntaxKind.LikeKeyword && left.Type == typeof(string) && right.Type == typeof(string))
            return new BoundBinaryExpression(left, op, right, typeof(bool));
        if (op == SyntaxKind.PlusToken && (left.Type == typeof(string) || right.Type == typeof(string)))
            return new BoundBinaryExpression(left, op, right, typeof(string));
        if (op is SyntaxKind.EqualsToken or SyntaxKind.LessGreaterToken or SyntaxKind.LessToken or SyntaxKind.LessOrEqualsToken or SyntaxKind.GreaterToken or SyntaxKind.GreaterOrEqualsToken &&
            (left.Type == typeof(byte) || left.Type == typeof(int) || left.Type == typeof(long) || left.Type == typeof(float) || left.Type == typeof(double) || left.Type == typeof(decimal)) &&
            (right.Type == typeof(byte) || right.Type == typeof(int) || right.Type == typeof(long) || right.Type == typeof(float) || right.Type == typeof(double) || right.Type == typeof(decimal)) &&
            !(left.Type == typeof(decimal) && right.Type == typeof(double)) &&
            !(left.Type == typeof(double) && right.Type == typeof(decimal)) &&
            !(left.Type == typeof(decimal) && right.Type == typeof(float)) &&
            !(left.Type == typeof(float) && right.Type == typeof(decimal)))
            return new BoundBinaryExpression(left, op, right, typeof(bool));
        if (op is SyntaxKind.LessToken or SyntaxKind.LessOrEqualsToken or SyntaxKind.GreaterToken or SyntaxKind.GreaterOrEqualsToken &&
            left.Type == right.Type && (left.Type == typeof(long) || left.Type == typeof(float) || left.Type == typeof(double)))
            return new BoundBinaryExpression(left, op, right, typeof(bool));
        if (op is SyntaxKind.EqualsToken or SyntaxKind.LessGreaterToken or SyntaxKind.LessToken or SyntaxKind.LessOrEqualsToken or SyntaxKind.GreaterToken or SyntaxKind.GreaterOrEqualsToken &&
            left.SemanticType.Name.Equals("Date", StringComparison.OrdinalIgnoreCase) &&
            right.SemanticType.Name.Equals("Date", StringComparison.OrdinalIgnoreCase))
            return new BoundBinaryExpression(left, op, right, typeof(bool));
        // XPscript equality is value-oriented across Variant/native boundaries.
        // Keep mixed typed operands dynamic so native values (for example JSON
        // element metadata) can be compared with string/number literals without
        // forcing an invalid CLR operator during generated-code compilation.
        if (op is SyntaxKind.EqualsToken or SyntaxKind.LessGreaterToken && left.Type != right.Type &&
            (_allowDynamicMembers || left.SemanticType.IsVariant || right.SemanticType.IsVariant))
            return new BoundBinaryExpression(left, op, right, typeof(bool));
        if (op is SyntaxKind.EqualsToken or SyntaxKind.LessGreaterToken && left.Type == right.Type)
            return new BoundBinaryExpression(left, op, right, typeof(bool));
        if (op == SyntaxKind.IsKeyword && (left.Type == typeof(object) || right.Type == typeof(object)))
            return new BoundBinaryExpression(left, op, right, typeof(bool));
        if (_allowDynamicMembers && (left.SemanticType.IsVariant || right.SemanticType.IsVariant || left.Type == typeof(object) || right.Type == typeof(object)))
            return new BoundBinaryExpression(left, op, right, typeof(object));
        if (_allowDynamicMembers && (left.Type == typeof(long) || left.Type == typeof(double)) && (right.Type == typeof(long) || right.Type == typeof(double)))
            return new BoundBinaryExpression(left, op, right, typeof(object));

        return Error(syntax, CompilerDiagnosticCodes.TypeMismatch, $"Binary operator {syntax.OperatorToken.Text} is not defined for {left.SemanticType.Name} and {right.SemanticType.Name}.");
    }

    private static bool IsDateComparisonType(BoundExpression expression) =>
        expression.SemanticType.Name.Equals("Date", StringComparison.OrdinalIgnoreCase);

    private static bool IsSupportedDateComparisonOperand(BoundExpression expression)
    {
        if (expression.Type.IsArray) return false;
        return expression.SemanticType.Name.ToUpperInvariant() is
            "DATE" or "DATETIME" or "STRING" or "VARIANT" or "BYTE" or "INTEGER" or "LONG" or "SINGLE" or "DOUBLE" or "CURRENCY";
    }

    private BoundExpression Error(SyntaxNode syntax, string message) =>
        Error(syntax.Span, CompilerDiagnosticCodes.InvalidSyntax, message);

    private BoundExpression Error(SyntaxNode syntax, string code, string message) =>
        Error(syntax.Span, code, message);

    private BoundExpression Error(SyntaxNode syntax, string code, string message, IReadOnlyList<CompileDiagnosticProperty> properties)
    {
        _diagnostics.Add(new SyntaxDiagnostic(code, message, syntax.Span, properties));
        return new BoundLiteralExpression(null, typeof(object));
    }

    private BoundExpression Error(SyntaxToken token, string code, string message, IReadOnlyList<CompileDiagnosticProperty> properties)
    {
        _diagnostics.Add(new SyntaxDiagnostic(code, message, token.Span, properties));
        return new BoundLiteralExpression(null, typeof(object));
    }

    private static IReadOnlyList<CompileDiagnosticProperty> NativeArgumentProperties(string symbol, string expected, int actual) =>
    [
        new() { Name = "symbol", Value = symbol },
        new() { Name = "expectedArgumentCount", Value = expected },
        new() { Name = "actualArgumentCount", Value = actual.ToString(System.Globalization.CultureInfo.InvariantCulture) },
        new() { Name = "expectedConstruct", Value = "valid native argument list" }
    ];

    private BoundExpression Error(SyntaxToken token, string code, string message) =>
        Error(token.Span, code, message);

    private BoundExpression Error(TextSpan span, string code, string message)
    {
        IReadOnlyList<CompileDiagnosticProperty>? properties = null;
        if (code == CompilerDiagnosticCodes.UnknownSymbol)
        {
            var start = message.IndexOf('\'');
            var end = start < 0 ? -1 : message.IndexOf('\'', start + 1);
            if (start >= 0 && end > start + 1)
                properties = [new() { Name = "symbol", Value = message[(start + 1)..end] }];
        }
        else if (code == CompilerDiagnosticCodes.UnknownMember)
        {
            var quoted = new List<string>();
            var index = 0;
            while ((index = message.IndexOf('\'', index)) >= 0)
            {
                var end = message.IndexOf('\'', index + 1);
                if (end < 0) break;
                quoted.Add(message[(index + 1)..end]);
                index = end + 1;
            }
            if (quoted.Count > 0)
                properties =
                [
                    new() { Name = "member", Value = quoted[0] },
                    new() { Name = "symbol", Value = quoted[0] },
                    .. quoted.Skip(1).Select(value => new CompileDiagnosticProperty { Name = "receiverType", Value = value })
                ];
        }
        _diagnostics.Add(new SyntaxDiagnostic(code, message, span, properties));
        return new BoundLiteralExpression(null, typeof(object));
    }
}
