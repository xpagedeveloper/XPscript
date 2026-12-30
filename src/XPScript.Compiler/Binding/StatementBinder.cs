using XPScript.Compiler.Syntax;

namespace XPScript.Compiler.Binding;

public sealed class StatementBinder(SymbolTable? symbols = null, XpTypeSymbol? returnType = null, bool allowsReturnValue = false,
    bool allowDynamicMembers = false, string? functionName = null, LocalSymbol? functionResult = null,
    string? procedureIdentity = null, int forAllDepth = 0, bool allowDynamicConversions = true,
    bool allowGoSubReturn = false, BoundExpression? implicitReceiver = null, int optionBase = 0,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>>? typeArrayFields = null,
    IReadOnlySet<string>? userDefinedValueTypes = null,
    IReadOnlyList<int>? doLoopIds = null,
    IReadOnlyList<int>? forLoopIds = null,
    IReadOnlyList<int>? forAllLoopIds = null)
{
    private static int _nextDoLoopId;
    private static int _nextForLoopId;
    private static int _nextForAllLoopId;
    private readonly SymbolTable _symbols = symbols ?? new SymbolTable();
    private readonly XpTypeSymbol? _returnType = returnType;
    private readonly bool _allowsReturnValue = allowsReturnValue;
    private readonly bool _allowDynamicMembers = allowDynamicMembers;
    private readonly bool _allowDynamicConversions = allowDynamicConversions;
    private readonly bool _allowGoSubReturn = allowGoSubReturn;
    private readonly List<SyntaxDiagnostic> _diagnostics = [];
    private readonly int _forAllDepth = forAllDepth;
    private readonly List<int> _doLoopIds = doLoopIds?.ToList() ?? [];
    private readonly List<int> _forLoopIds = forLoopIds?.ToList() ?? [];
    private readonly List<int> _forAllLoopIds = forAllLoopIds?.ToList() ?? [];
    private readonly int _optionBase = optionBase;
    private readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>> _typeArrayFields = typeArrayFields ??
        new Dictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>>(StringComparer.OrdinalIgnoreCase);
    private readonly IReadOnlySet<string> _userDefinedValueTypes = userDefinedValueTypes ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private BoundExpression? _withReceiver = implicitReceiver;
    public IReadOnlyList<SyntaxDiagnostic> Diagnostics => _diagnostics;

    public BoundStatement? Bind(StatementSyntax syntax)
    {
        BoundStatement? bound = syntax switch
        {
            ConstStatementSyntax constant => BindConst(constant),
            AssignmentStatementSyntax assignment => BindAssignmentStatement(assignment),
            IncrementStatementSyntax increment => BindIncrement(increment),
            DimStatementSyntax dim => BindDim(dim),
            ReDimStatementSyntax redim => BindReDim(redim),
            SetStatementSyntax set => BindAssignment(set.Target, set.Expression, isSet: true),
            ExpressionStatementSyntax expression => BindExpressionStatement(expression),
            CallStatementSyntax call => BindCallStatement(call),
            RuntimeFileStatementSyntax runtime => BindRuntimeStatement(runtime),
            SeekStatementSyntax seek => BindSeek(seek),
            OpenStatementSyntax open => BindOpen(open),
            CloseStatementSyntax close => BindClose(close),
            FileOutputStatementSyntax fileOutput => BindFileOutput(fileOutput),
            FileInputStatementSyntax fileInput => BindLineInput(fileInput),
            RenameFileStatementSyntax rename => BindRenameFile(rename),
            ReturnStatementSyntax @return => BindReturn(@return),
            LabelStatementSyntax label => new BoundLabelStatement(label.Identifier.Text),
            GoToStatementSyntax transfer => BindTransfer(transfer),
            ExitStatementSyntax exit => BindExit(exit),
            ErrorStatementSyntax error => BindError(error),
            OnErrorStatementSyntax onError => BindOnError(onError),
            ResumeStatementSyntax resume => BindResume(resume),
            IfStatementSyntax @if => BindIf(@if),
            ForStatementSyntax @for => BindFor(@for),
            ForAllStatementSyntax forAll => BindForAll(forAll),
            WhileStatementSyntax whileStatement => BindWhile(whileStatement),
            DoStatementSyntax @do => BindDo(@do),
            SelectStatementSyntax selectStatement => BindSelect(selectStatement),
            WithStatementSyntax withStatement => BindWith(withStatement),
            _ => BindUnsupported(syntax)
        };
        if (bound is not null)
            bound.Span = syntax.Span;
        return bound;
    }

    private static ExpressionSyntax CompoundExpression(ExpressionSyntax target, SyntaxToken compoundOperator, ExpressionSyntax value)
    {
        var kind = compoundOperator.Kind switch
        {
            SyntaxKind.PlusToken => SyntaxKind.PlusToken,
            SyntaxKind.MinusToken => SyntaxKind.MinusToken,
            SyntaxKind.StarToken => SyntaxKind.StarToken,
            SyntaxKind.SlashToken => SyntaxKind.SlashToken,
            SyntaxKind.BackslashToken => SyntaxKind.BackslashToken,
            SyntaxKind.AmpersandToken => SyntaxKind.AmpersandToken,
            _ => throw new InvalidOperationException($"Unsupported compound assignment token '{compoundOperator.Text}'.")
        };
        return new BinaryExpressionSyntax(target,
            new SyntaxToken(kind, compoundOperator.Text, compoundOperator.Value, compoundOperator.Span), value);
    }

    private BoundStatement? BindAssignmentStatement(AssignmentStatementSyntax syntax)
    {
        if (syntax.CompoundOperatorToken is not { } compoundOperator)
            return BindAssignment(syntax.Target, syntax.Expression);

        var target = BindExpression(syntax.Target, assignmentTarget: true);
        if (target is null)
            return null;
        var operatorText = compoundOperator.Text + syntax.EqualsToken.Text;
        var targetType = target.SemanticType.Name;
        var targetName = syntax.Target is NameExpressionSyntax identifier ? identifier.IdentifierToken.Text : syntax.Target.Kind.ToString();
        var requiresNumeric = operatorText is "-=" or "*=" or "/=" or "\\=";
        if (requiresNumeric && !target.SemanticType.IsVariant && !IsCompoundNumericType(targetType))
        {
            _diagnostics.Add(CompoundAssignmentDiagnostic(syntax, operatorText,
                $"Operator '{operatorText}' requires a numeric assignable target; '{targetName}' is {targetType}.",
                ("symbol", targetName), ("expectedType", "numeric"), ("actualType", targetType)));
            return null;
        }
        if (operatorText == "&=" && !target.SemanticType.IsVariant &&
            !targetType.Equals("String", StringComparison.OrdinalIgnoreCase))
        {
            _diagnostics.Add(CompoundAssignmentDiagnostic(syntax, operatorText,
                $"Operator '&=' requires a String or Variant-compatible assignable target; '{targetName}' is {targetType}.",
                ("symbol", targetName), ("expectedType", "String or Variant"), ("actualType", targetType)));
            return null;
        }

        return BindBoundAssignment(target, CompoundExpression(syntax.Target, compoundOperator, syntax.Expression),
            false, syntax.Target);
    }

    private static bool IsCompoundNumericType(string type) => type.Equals("Byte", StringComparison.OrdinalIgnoreCase) ||
        type.Equals("Integer", StringComparison.OrdinalIgnoreCase) || type.Equals("Long", StringComparison.OrdinalIgnoreCase) ||
        type.Equals("Single", StringComparison.OrdinalIgnoreCase) || type.Equals("Double", StringComparison.OrdinalIgnoreCase) ||
        type.Equals("Currency", StringComparison.OrdinalIgnoreCase) || type.Equals("Int64", StringComparison.OrdinalIgnoreCase);

    private static SyntaxDiagnostic CompoundAssignmentDiagnostic(AssignmentStatementSyntax syntax, string operatorText,
        string message, params (string Name, string Value)[] additionalProperties)
    {
        var properties = new List<CompileDiagnosticProperty>
        {
            new() { Name = "foundOperator", Value = operatorText }
        };
        properties.AddRange(additionalProperties.Select(item => new CompileDiagnosticProperty { Name = item.Name, Value = item.Value }));
        return new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidCompoundAssignmentSyntax, message,
            TextSpan.FromBounds(syntax.CompoundOperatorToken!.Span.Start, syntax.EqualsToken.Span.End), properties);
    }

    private BoundStatement? BindIncrement(IncrementStatementSyntax syntax)
    {
        var target = BindExpression(syntax.Target, assignmentTarget: true);
        if (target is null)
            return null;
        if (!IsWritable(target))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidIncrementSyntax,
                "Increment/decrement requires an assignable variable.", syntax.Target.Span));
            return null;
        }

        var method = syntax.IsDecrement ? "Decrement" : "Increment";
        var function = _symbols.LookupAll($"XPScriptIncrementRuntime.{method}")
            .OfType<FunctionSymbol>()
            .First(candidate => candidate.ParameterTypes.Count == 1 && candidate.ParameterTypes[0] == typeof(object));
        BoundExpression argument = target;
        if (target.SemanticType.Name.Equals("Byte", StringComparison.OrdinalIgnoreCase))
        {
            // Byte locals use the compiler's integral storage type. Box an
            // explicit Byte conversion so the runtime helper retains Byte
            // overflow behavior without adding an ambiguous overload.
            var byteConversion = _symbols.LookupAll("CByte").OfType<FunctionSymbol>().First();
            argument = new BoundCallExpression(null,
                byteConversion with { SemanticParameterTypes = null }, [target]);
        }
        var call = new BoundCallExpression(null, function, [argument]);
        return new BoundAssignmentStatement(target, call, false);
    }

    private BoundStatement BindConst(ConstStatementSyntax syntax)
    {
        var value = syntax.ValueToken.Value ?? syntax.ValueToken.Kind switch
        {
            SyntaxKind.TrueKeyword => true,
            SyntaxKind.FalseKeyword => false,
            _ => null
        };
        var type = value switch
        {
            bool => typeof(bool),
            long => typeof(long),
            double => typeof(double),
            string => typeof(string),
            _ => typeof(object)
        };
        if (syntax.TypeName is { } constTypeName && (constTypeName.Equals("Currency", StringComparison.OrdinalIgnoreCase) || constTypeName.Equals("Decimal", StringComparison.OrdinalIgnoreCase)))
        {
            value = decimal.Round(Convert.ToDecimal(value, System.Globalization.CultureInfo.CurrentCulture), 4, MidpointRounding.ToEven);
            type = typeof(decimal);
        }
        var semanticType = syntax.TypeName is null ? XpTypeSymbol.FromClr(type) : syntax.TypeName.Trim().ToUpperInvariant() switch
        {
            "BOOLEAN" => XpTypeSymbol.FromClr(typeof(bool)),
            "STRING" => XpTypeSymbol.FromClr(typeof(string)),
            "INTEGER" or "LONG" => XpTypeSymbol.FromClr(typeof(long)),
            "SINGLE" or "DOUBLE" => XpTypeSymbol.FromClr(typeof(double)),
            "CURRENCY" or "DECIMAL" => XpTypeSymbol.FromClr(typeof(decimal)),
            _ => XpTypeSymbol.Variant
        };
        if (!_symbols.TryDeclare(new ConstantSymbol(syntax.Name, value, type, semanticType), out var code, out var message))
            _diagnostics.Add(new SyntaxDiagnostic(code!, message!, syntax.Span));
        return new BoundNoOpStatement();
    }

    private BoundStatement? BindTransfer(GoToStatementSyntax syntax)
    {
        if (!syntax.IsGoSub)
            return new BoundGoToStatement(syntax.Target.Text);
        return new BoundGoSubStatement(syntax.Target.Text);
    }

    private BoundStatement? BindUnsupported(StatementSyntax syntax)
    {
        if (_allowDynamicMembers)
            return new BoundNoOpStatement();
        _diagnostics.Add(new SyntaxDiagnostic(
            CompilerDiagnosticCodes.InvalidSyntax,
            $"Statement binding is not implemented for {syntax.Kind}.",
            syntax.Span));
        return null;
    }

    private BoundExpression? BindExpression(ExpressionSyntax syntax, bool assignmentTarget = false)
    {
        var binder = new ExpressionBinder(_symbols, _allowDynamicMembers, functionName, functionResult, implicitReceiver: _withReceiver,
            assignmentTarget: assignmentTarget ? syntax : null, typeArrayFields: _typeArrayFields);
        var expression = binder.Bind(syntax);
        _diagnostics.AddRange(binder.Diagnostics);
        return binder.Diagnostics.Count == 0 ? expression : null;
    }

    private BoundStatement? BindWith(WithStatementSyntax syntax)
    {
        var receiver = BindExpression(syntax.Receiver);
        if (receiver is null) return null;
        var previous = _withReceiver;
        _withReceiver = receiver;
        try
        {
            return new BoundWithStatement(receiver, BindStatements(syntax.Statements));
        }
        finally { _withReceiver = previous; }
    }

    private IReadOnlyList<BoundStatement> BindStatements(IReadOnlyList<StatementSyntax> statements)
    {
        var result = new List<BoundStatement>(statements.Count);
        foreach (var statement in statements)
        {
            var bound = Bind(statement);
            if (bound is not null)
                result.Add(bound);
        }
        return result;
    }

    private BoundStatement? BindExpressionStatement(ExpressionStatementSyntax syntax)
    {
        var expression = BindExpression(syntax.Expression);
        if (_allowDynamicMembers && expression is BoundNameExpression or BoundLiteralExpression or BoundMemberAccessExpression or BoundIndexedPropertyExpression)
            return new BoundNoOpStatement();
        return expression is null ? null : LowerCallStatement(expression);
    }

    private BoundStatement LowerCallStatement(BoundExpression expression)
    {
        if (expression is BoundCallExpression
            {
                Target: BoundMemberAccessExpression { Receiver: BoundNameExpression recycleReceiver, Name: var memberName },
                Arguments.Count: 0
            } && memberName.Equals("Recycle", StringComparison.OrdinalIgnoreCase) &&
            AstNotesRuntimeSurfaceSupport.IsTypedLocalType(recycleReceiver.SemanticType.Name))
            return new BoundExpressionStatement(expression);
        if (expression is BoundCallExpression { Function.Name: "XPCsvDocument.FromBytes", Target: BoundMemberAccessExpression csvCall } fromBytes)
        {
            // Preserve the legacy assignment and evaluation order: evaluate
            // bytes/override first, then read the current document settings.
            var receiver = csvCall.Receiver;
            var encoding = fromBytes.Arguments.Count == 2 ? fromBytes.Arguments[1]
                : new BoundMemberAccessExpression(receiver, "Encoding", typeof(string));
            BoundExpression[] arguments = [fromBytes.Arguments[0], encoding,
                new BoundMemberAccessExpression(receiver, "Delimiter", typeof(string)),
                new BoundMemberAccessExpression(receiver, "HasHeaders", typeof(bool))];
            var parser = _symbols.LookupAll("XPCsvDocument.ParseBytes").OfType<FunctionSymbol>().Single(f => f.ParameterTypes.Count == 4);
            var type = new BoundNameExpression(new TypeSymbol("XPCsvDocument", typeof(object), XpTypeSymbol.User("XPCsvDocument")));
            var target = new BoundMemberAccessExpression(type, "ParseBytes", typeof(object), XpTypeSymbol.User("XPCsvDocument"));
            return new BoundAssignmentStatement(receiver, new BoundCallExpression(target, parser, arguments), true);
        }
        return new BoundExpressionStatement(expression);
    }

    private BoundStatement? BindDim(DimStatementSyntax syntax)
    {
        if (functionName is not null && syntax.IdentifierToken.Text.Equals(functionName, StringComparison.OrdinalIgnoreCase))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.FunctionResultNameConflict,
                $"Local variable '{syntax.IdentifierToken.Text}' conflicts with the function result name. Assign to '{functionName}' to return a value, or use a different local variable name.",
                syntax.IdentifierToken.Span,
                [new() { Name = "symbol", Value = syntax.IdentifierToken.Text }]));
            return null;
        }

        var declaredLocalType = syntax.TypeNameToken?.Text;
        if (declaredLocalType?.Equals("UIFormField", StringComparison.OrdinalIgnoreCase) == true)
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.UnknownSymbol,
                "'UIFormField' is retired. Declare a UIComponent or a concrete UI component type instead.",
                syntax.TypeNameToken!.Span));
            return null;
        }
        var (type, semanticType) = ResolveDimType(
            declaredLocalType ?? _symbols.ResolveDefaultType(syntax.IdentifierToken.Text),
            syntax.IsArray, syntax.ArrayLength, syntax.IsList, syntax.ArrayRank);
        if (syntax.IsArray && (syntax.ArrayLength is not null || syntax.ArrayBounds.Count > 0 || syntax.ArrayLowerBound != 0 || syntax.ArrayRank > 1))
            type = typeof(Array);
        var userConstructor = !syntax.IsArray && !syntax.IsList
            ? AstClassConstructorSupport.Find(_symbols, syntax.TypeNameToken?.Text ?? "") : null;
        if (userConstructor is not null) semanticType = userConstructor.SemanticReturnType!;
        var local = new LocalSymbol(syntax.IdentifierToken.Text, type, semanticType)
        {
            ArrayLowerBound = syntax.ArrayLowerBound,
            ArrayLength = syntax.ArrayLength,
            ArrayBounds = syntax.ArrayBounds.Select(bound => (bound.Lower, bound.Upper)).ToArray(),
            ArrayStorage = syntax.IsArray && syntax.ArrayLength is null ? AstArrayStorageKind.ClrDynamic : AstArrayStorageKind.ClrFixed,
            ArrayRank = syntax.ArrayRank,
            IsDynamicArray = syntax.IsArray && syntax.ArrayLength is null
        };
        if (syntax.IsStatic)
        {
            if (procedureIdentity is null)
            {
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidSyntax,
                    "AST Static requires a declaration in a named procedure.", syntax.Span));
                return null;
            }
            // Include the complete procedure signature so overloads cannot share
            // storage. Hashing keeps generated names valid and deterministic.
            var identity = System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(procedureIdentity)));
            local = local with { StaticStorageName = $"__xpsStatic_{identity}_{local.Name}" };
        }
        if (!_symbols.TryDeclare(local, out var code, out var message))
        {
            if (_allowDynamicMembers && _symbols.TryLookup(local.Name, out _))
                return new BoundNoOpStatement();
            _diagnostics.Add(new SyntaxDiagnostic(code ?? CompilerDiagnosticCodes.DuplicateOverload,
                message ?? $"Symbol '{local.Name}' is already declared.", syntax.IdentifierToken.Span));
            return null;
        }

        BoundExpression? initializer = null;
        if (syntax.Initializer is not null)
        {
            initializer = BindExpression(syntax.Initializer);
            if (initializer is null)
                return null;
            var conversion = _symbols.ClassifyConversion(initializer.SemanticType, semanticType);
            if (!conversion.IsImplicit)
            {
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                    $"Cannot assign {initializer.SemanticType.Name} to {semanticType.Name}.", syntax.Initializer.Span));
                return null;
            }
            if (!conversion.IsIdentity)
                initializer = new BoundConversionExpression(initializer, semanticType, conversion) { Span = initializer.Span };
        }
        // A declared class reference without New starts as Nothing, not an
        // implicit parameterless construction (which may not even exist).
        if (initializer is null && userConstructor is not null)
        {
            var isValueType = syntax.TypeNameToken is { } declaredType &&
                (_userDefinedValueTypes.Contains(declaredType.Text) ||
                 _symbols.LookupAll(declaredType.Text).OfType<TypeSymbol>().Any(symbol => symbol.IsUserDefinedValueType));
            initializer = isValueType
                ? BindExpression(new NewExpressionSyntax(
                    new SyntaxToken(SyntaxKind.NewKeyword, "New", null, syntax.TypeNameToken!.Span),
                    syntax.TypeNameToken!, null, [], [], null))
                : new BoundLiteralExpression(null, typeof(object), semanticType);
        }
        return new BoundVariableDeclarationStatement(local, initializer, syntax.IsArray && syntax.ArrayLength is null, syntax.ArrayLength);
    }

    private (Type RuntimeType, XpTypeSymbol SemanticType) ResolveDimType(string? name, bool isArray = false, int? arrayLength = null, bool isList = false, int arrayRank = 1)
    {
        var compatibilityType = name?.Equals("Path", StringComparison.OrdinalIgnoreCase) == true
                ? XpTypeSymbol.User("XPPathValue")
            : name?.Equals("XPNotesHTTPRequest", StringComparison.OrdinalIgnoreCase) == true
                ? XpTypeSymbol.User("NotesHTTPRequest")
            : null;
        var result = name?.Trim().ToUpperInvariant() switch
        {
            "BOOLEAN" => (typeof(bool), XpTypeSymbol.FromClr(typeof(bool))),
            "BYTE" => (typeof(byte), XpTypeSymbol.FromClr(typeof(byte))),
            "STRING" => (typeof(string), XpTypeSymbol.FromClr(typeof(string))),
            "INTEGER" or "LONG" => (typeof(long), XpTypeSymbol.FromClr(typeof(long))),
            "SINGLE" or "DOUBLE" => (typeof(double), XpTypeSymbol.FromClr(typeof(double))),
            "CURRENCY" or "DECIMAL" => (typeof(decimal), XpTypeSymbol.FromClr(typeof(decimal))),
            "VARIANT" => (typeof(object), XpTypeSymbol.Variant),
            _ => (typeof(object), compatibilityType ?? (string.IsNullOrWhiteSpace(name) ? XpTypeSymbol.Variant :
                AstClassConstructorSupport.Find(_symbols, name.Trim())?.SemanticReturnType ??
                _symbols.LookupAll(name.Trim()).OfType<TypeSymbol>().FirstOrDefault()?.SemanticType ?? XpTypeSymbol.User(name.Trim())))
        };
        if (isList) return (typeof(object), XpTypeSymbol.ListOf(result.Item2));
        if (!isArray) return result;
        // A dynamic array can change rank at ReDim time. Keep its declared
        // semantic rank for binding, but use System.Array for generated C#.
        if (arrayLength is null)
            return (typeof(Array), XpTypeSymbol.ArrayOf(result.Item2, arrayRank));
        var arrayType = arrayRank == 1 ? result.Item1.MakeArrayType() : result.Item1.MakeArrayType(arrayRank);
        return (arrayType, XpTypeSymbol.ArrayOf(result.Item2, arrayRank));
    }

    private BoundStatement? BindCallStatement(CallStatementSyntax syntax)
    {
        var binder = new ExpressionBinder(_symbols, _allowDynamicMembers, functionName, functionResult,
            listByRefStatementCall: syntax.Expression, implicitReceiver: _withReceiver, typeArrayFields: _typeArrayFields);
        var expression = binder.Bind(syntax.Expression);
        _diagnostics.AddRange(binder.Diagnostics);
        return binder.Diagnostics.Count == 0 ? LowerCallStatement(expression) : null;
    }

    private BoundStatement? BindRuntimeStatement(RuntimeFileStatementSyntax syntax)
    {
        if (syntax.Command.Text.Equals("Put", StringComparison.OrdinalIgnoreCase))
        {
            if (syntax.Arguments.Count != 3)
                return BindUnsupported(syntax);
            var arguments = syntax.Arguments.Select(argument => BindExpression(argument)).ToArray();
            if (arguments.Any(argument => argument is null))
                return null;
            var function = new FunctionSymbol("AstPut", typeof(void), [typeof(object), typeof(object), typeof(object)], null,
                [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]);
            return new BoundExpressionStatement(new BoundCallExpression(null, function, arguments.Select(argument => argument!).ToArray()));
        }
        if (syntax.Command.Text.Equals("Get", StringComparison.OrdinalIgnoreCase))
            return BindBinaryGet(syntax);
        if (syntax.Command.Text.Equals("Lock", StringComparison.OrdinalIgnoreCase) ||
            syntax.Command.Text.Equals("Unlock", StringComparison.OrdinalIgnoreCase))
            return BindFileLock(syntax);
        if (!syntax.Command.Text.Equals("Print", StringComparison.OrdinalIgnoreCase))
        {
            var argumentResults = syntax.Arguments.Select(argument => BindExpression(argument)).ToArray();
            if (argumentResults.Any(argument => argument is null))
                return null;
            var arguments = argumentResults.Select(argument => argument!).ToArray();
            if (syntax.Command.Text.Equals("Erase", StringComparison.OrdinalIgnoreCase) && arguments.Length == 1)
            {
                BoundExpression? list = null;
                BoundExpression[] callArguments = [];
                var method = "Clear";
                if (arguments[0] is BoundIndexExpression index && index.Expression.SemanticType.IsList)
                {
                    // Erasing a tag must not read its value: a missing tag is
                    // harmless, and removing an active alias preserves its Tag.
                    list = index.Expression;
                    callArguments = [index.Index];
                    method = "Erase";
                }
                else if (arguments[0].SemanticType.IsList) list = arguments[0];
                else if (arguments[0].SemanticType.IsArray)
                {
                    var dynamic = arguments[0] is BoundNameExpression { Symbol: LocalSymbol { IsDynamicArray: true } };
                    return new BoundExpressionStatement(new BoundCallExpression(null,
                        new FunctionSymbol(dynamic ? "EraseDynamicArray" : "EraseArray", typeof(void), [arguments[0].Type]), arguments));
                }
                if (list is not null)
                    return new BoundExpressionStatement(new BoundCallExpression(
                        new BoundMemberAccessExpression(list, method, typeof(void)),
                        new FunctionSymbol(method, typeof(void), callArguments.Select(argument => argument.Type).ToArray()), callArguments));
            }
            var functionName = syntax.Command.Text.ToUpperInvariant() switch
            {
                "RESET" => "AstReset",
                "STOP" => "AstStop",
                "CHDRIVE" => "AstChDrive",
                "CHDIR" => "AstChDir",
                "KILL" => "AstKill",
                "FILECOPY" => "AstFileCopy",
                _ => syntax.Command.Text
            };
            var function = new FunctionSymbol(functionName, typeof(object), arguments.Select(argument => argument.Type).ToArray(), XpTypeSymbol.Variant, arguments.Select(_ => XpTypeSymbol.Variant).ToArray());
            return new BoundExpressionStatement(new BoundCallExpression(null, function, arguments));
        }
        if (syntax.Command.Text.Equals("Print", StringComparison.OrdinalIgnoreCase))
        {
            var printArguments = syntax.Arguments.Select(argument => BindExpression(argument)).ToArray();
            return printArguments.Any(item => item is null) ? null : new BoundPrintStatement(printArguments!);
        }
        if (syntax.Arguments.Count != 1)
            return BindUnsupported(syntax);
        var expression = BindExpression(syntax.Arguments[0]);
        return expression is null ? null : new BoundPrintStatement([expression]);
    }

    private BoundStatement? BindSeek(SeekStatementSyntax syntax)
    {
        var fileNumber = BindExpression(syntax.FileNumber);
        var position = BindExpression(syntax.Position);
        if (fileNumber is null || position is null)
            return null;
        var function = new FunctionSymbol("AstSeek", typeof(void), [typeof(object), typeof(object)], null,
            [XpTypeSymbol.Variant, XpTypeSymbol.Variant]);
        return new BoundExpressionStatement(new BoundCallExpression(null, function, [fileNumber, position]));
    }

    private BoundStatement? BindBinaryGet(RuntimeFileStatementSyntax syntax)
    {
        if (syntax.Arguments.Count != 3 || syntax.Arguments[2] is not NameExpressionSyntax)
            return BindUnsupported(syntax);
        var helperPosition = new TextSpan(syntax.Arguments[0].Span.Start, 0);
        var helper = new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, "AstGet", null, helperPosition));
        var call = new CallExpressionSyntax(helper,
            new SyntaxToken(SyntaxKind.OpenParenToken, "(", null, helperPosition), syntax.Arguments, [],
            new SyntaxToken(SyntaxKind.CloseParenToken, ")", null, new TextSpan(syntax.Arguments[^1].Span.End, 0)));
        return BindAssignment(syntax.Arguments[2], call);
    }

    private BoundStatement? BindFileLock(RuntimeFileStatementSyntax syntax)
    {
        if (syntax.Arguments.Count != 3)
            return BindUnsupported(syntax);
        var arguments = syntax.Arguments.Select(argument => BindExpression(argument)).ToArray();
        if (arguments.Any(argument => argument is null))
            return null;
        var helper = syntax.Command.Text.Equals("Lock", StringComparison.OrdinalIgnoreCase) ? "AstLockBytes" : "AstUnlockBytes";
        var function = new FunctionSymbol(helper, typeof(void), [typeof(object), typeof(object), typeof(object)], null,
            [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]);
        return new BoundExpressionStatement(new BoundCallExpression(null, function, arguments.Select(argument => argument!).ToArray()));
    }

    private BoundStatement? BindRenameFile(RenameFileStatementSyntax syntax)
    {
        var oldPath = BindExpression(syntax.OldPath);
        var newPath = BindExpression(syntax.NewPath);
        if (oldPath is null || newPath is null)
            return null;
        var function = new FunctionSymbol("AstNameFile", typeof(void), [typeof(object), typeof(object)], null,
            [XpTypeSymbol.Variant, XpTypeSymbol.Variant]);
        return new BoundExpressionStatement(new BoundCallExpression(null, function, [oldPath, newPath]));
    }

    private BoundStatement? BindOpen(OpenStatementSyntax syntax)
    {
        var path = BindExpression(syntax.PathExpression);
        var fileNumber = BindExpression(syntax.FileNumberExpression);
        if (path is null || fileNumber is null)
            return null;
        var mode = new BoundLiteralExpression(syntax.ModeKeyword.Text, typeof(string));
        if (syntax.CharsetExpression is not null || syntax.TransferEncodingExpression is not null)
        {
            var charset = syntax.CharsetExpression is null
                ? new BoundLiteralExpression("default", typeof(string))
                : BindExpression(syntax.CharsetExpression);
            var transferEncoding = syntax.TransferEncodingExpression is null
                ? new BoundLiteralExpression("none", typeof(string))
                : BindExpression(syntax.TransferEncodingExpression);
            if (charset is null || transferEncoding is null) return null;
            var textFunction = new FunctionSymbol("AstOpenText", typeof(void), [typeof(object), typeof(object), typeof(object), typeof(object), typeof(object)], null,
                [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]);
            return new BoundExpressionStatement(new BoundCallExpression(null, textFunction, [path, mode, fileNumber, charset, transferEncoding]));
        }
        var function = new FunctionSymbol("AstOpen", typeof(void), [typeof(object), typeof(object), typeof(object)], null,
            [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]);
        return new BoundExpressionStatement(new BoundCallExpression(null, function, [path, mode, fileNumber]));
    }

    private BoundStatement? BindClose(CloseStatementSyntax syntax)
    {
        if (syntax.FileNumbers.Count > 1)
            return BindUnsupported(syntax);
        var arguments = syntax.FileNumbers.Select(expression => BindExpression(expression)).ToArray();
        if (arguments.Any(argument => argument is null))
            return null;
        var boundArguments = arguments.Select(argument => argument!).ToArray();
        var function = new FunctionSymbol("AstClose", typeof(void), boundArguments.Length == 0 ? [] : [typeof(object)], null,
            boundArguments.Length == 0 ? [] : [XpTypeSymbol.Variant]);
        return new BoundExpressionStatement(new BoundCallExpression(null, function, boundArguments));
    }

    private BoundStatement? BindFileOutput(FileOutputStatementSyntax syntax)
    {
        if (!syntax.Keyword.Text.Equals("Print", StringComparison.OrdinalIgnoreCase) || syntax.Values.Count != 1)
            return BindUnsupported(syntax);
        var fileNumber = BindExpression(syntax.FileNumber);
        var value = BindExpression(syntax.Values[0]);
        if (fileNumber is null || value is null)
            return null;
        var function = new FunctionSymbol("AstPrintFile", typeof(void), [typeof(object), typeof(object)], null,
            [XpTypeSymbol.Variant, XpTypeSymbol.Variant]);
        return new BoundExpressionStatement(new BoundCallExpression(null, function, [fileNumber, value]));
    }

    private BoundStatement? BindLineInput(FileInputStatementSyntax syntax)
    {
        if (syntax.LineKeyword is null || syntax.Targets.Count != 1 || syntax.Targets[0] is not NameExpressionSyntax)
            return BindUnsupported(syntax);
        var helperPosition = new TextSpan(syntax.FileNumber.Span.Start, 0);
        var helper = new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, "AstLineInput", null, helperPosition));
        var call = new CallExpressionSyntax(helper,
            new SyntaxToken(SyntaxKind.OpenParenToken, "(", null, helperPosition), [syntax.FileNumber], [],
            new SyntaxToken(SyntaxKind.CloseParenToken, ")", null, new TextSpan(syntax.FileNumber.Span.End, 0)));
        return BindAssignment(syntax.Targets[0], call);
    }

    private BoundStatement? BindIf(IfStatementSyntax syntax)
    {
        var condition = BindBooleanCondition(syntax.Condition, "If");
        var thenStatements = BindStatements(syntax.ThenStatements);
        var elseIfClauses = new List<BoundElseIfClause>(syntax.ElseIfClauses.Count);
        foreach (var clause in syntax.ElseIfClauses)
        {
            var elseIfCondition = BindBooleanCondition(clause.Condition, "ElseIf");
            var statements = BindStatements(clause.Statements);
            if (elseIfCondition is not null)
                elseIfClauses.Add(new BoundElseIfClause(elseIfCondition, statements) { Span = clause.Span });
        }
        var elseStatements = BindStatements(syntax.ElseStatements);
        return condition is null ? null : new BoundIfStatement(condition, thenStatements, elseIfClauses, elseStatements);
    }

    private BoundStatement? BindWhile(WhileStatementSyntax syntax)
    {
        var condition = BindBooleanCondition(syntax.Condition, "While");
        var statements = BindStatements(syntax.Statements);
        return condition is null ? null : new BoundWhileStatement(condition, statements);
    }

    private BoundStatement? BindDo(DoStatementSyntax syntax)
    {
        BoundExpression? condition = null;
        if (syntax.Condition is not null)
            condition = BindBooleanCondition(syntax.Condition, "Do/Loop");

        var loopId = Interlocked.Increment(ref _nextDoLoopId);
        _doLoopIds.Add(loopId);
        IReadOnlyList<BoundStatement> statements;
        try { statements = BindStatements(syntax.Statements); }
        finally { _doLoopIds.RemoveAt(_doLoopIds.Count - 1); }
        if (syntax.Condition is not null && condition is null)
            return null;

        return new BoundDoStatement(loopId, condition, syntax.ConditionKeyword?.Kind, syntax.IsPostTest, statements);
    }

    private BoundStatement? BindFor(ForStatementSyntax syntax)
    {
        var variableExpression = BindExpression(new NameExpressionSyntax(syntax.IdentifierToken));
        var from = BindExpression(syntax.FromExpression);
        var to = BindExpression(syntax.ToExpression);
        var step = syntax.StepExpression is null ? null : BindExpression(syntax.StepExpression);

        if (variableExpression is not BoundNameExpression variable || from is null || to is null ||
            (syntax.StepExpression is not null && step is null))
            return null;

        if (!IsWritable(variable) || !IsNumeric(variable.Type))
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                "For loop variable must be a writable numeric variable.", syntax.IdentifierToken.Span));

        ValidateSameNumericType(variable, from, syntax.FromExpression.Span, "For start value");
        ValidateSameNumericType(variable, to, syntax.ToExpression.Span, "For end value");
        if (step is not null)
            ValidateSameNumericType(variable, step, syntax.StepExpression!.Span, "For step value");

        var loopId = Interlocked.Increment(ref _nextForLoopId);
        _forLoopIds.Add(loopId);
        IReadOnlyList<BoundStatement> statements;
        try { statements = BindStatements(syntax.Statements); }
        finally { _forLoopIds.RemoveAt(_forLoopIds.Count - 1); }
        return new BoundForStatement(loopId, variable, from, to, step, statements);
    }

    private BoundStatement? BindForAll(ForAllStatementSyntax syntax)
    {
        var collection = BindExpression(syntax.CollectionExpression);
        if (collection is null) return null;
        var loopId = Interlocked.Increment(ref _nextForAllLoopId);
        var nestedForAllLoopIds = _forAllLoopIds.Append(loopId).ToArray();
        if (AstArchiveSupport.IsEntryCollection(collection) && !_symbols.TryLookup(syntax.IdentifierToken.Text, out _))
        {
            var archiveScope = _symbols.CreateChildScope();
            var entryType = XpTypeSymbol.User("ArchiveEntry");
            var alias = new VariableSymbol(syntax.IdentifierToken.Text, entryType.RuntimeType, entryType) { IsForAllAlias = true };
            archiveScope.Declare(alias);
            var archiveBinder = new StatementBinder(archiveScope, _returnType, _allowsReturnValue, _allowDynamicMembers,
                functionName, functionResult, procedureIdentity, _forAllDepth + 1, _allowDynamicConversions,
                optionBase: _optionBase, typeArrayFields: _typeArrayFields, userDefinedValueTypes: _userDefinedValueTypes, doLoopIds: _doLoopIds, forLoopIds: _forLoopIds, forAllLoopIds: nestedForAllLoopIds);
            var archiveBody = syntax.Statements.Select(archiveBinder.Bind).OfType<BoundStatement>().ToArray();
            _diagnostics.AddRange(archiveBinder.Diagnostics);
            return new BoundForAllStatement(loopId, new BoundNameExpression(alias), collection, archiveBody);
        }
        if (AstCsvSupport.IsCsv(collection.SemanticType.Name) || AstXmlSupport.IsXml(collection.SemanticType.Name))
        {
            var family = AstXmlSupport.IsXml(collection.SemanticType.Name) ? "XML" : "CSV";
            if ((AstCsvSupport.IterationType(collection.SemanticType.Name) ?? AstXmlSupport.IterationType(collection.SemanticType.Name)) is not { } csvElement)
            {
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                    $"{family} ForAll requires a supported collection.", syntax.CollectionExpression.Span));
                return null;
            }
            if (_symbols.TryLookup(syntax.IdentifierToken.Text, out var existing))
            {
                var previous = new BoundNameExpression(existing);
                if (!previous.SemanticType.IsVariant && !_symbols.ClassifyConversion(csvElement, previous.SemanticType).IsImplicit)
                {
                    _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                        $"ForAll variable {previous.SemanticType.Name} is incompatible with {family} element type {csvElement.Name}.", syntax.IdentifierToken.Span));
                    return null;
                }
            }
            var scope = _symbols.CreateChildScope();
            var hasExistingVariable = _symbols.TryLookup(syntax.IdentifierToken.Text, out _);
            var alias = new VariableSymbol(syntax.IdentifierToken.Text, csvElement.RuntimeType, csvElement)
            {
                IsForAllAlias = !hasExistingVariable
            };
            scope.Declare(alias);
            var binder = new StatementBinder(scope, _returnType, _allowsReturnValue, _allowDynamicMembers,
                functionName, functionResult, procedureIdentity, _forAllDepth + 1, _allowDynamicConversions,
                optionBase: _optionBase, typeArrayFields: _typeArrayFields, userDefinedValueTypes: _userDefinedValueTypes, doLoopIds: _doLoopIds, forLoopIds: _forLoopIds, forAllLoopIds: nestedForAllLoopIds);
            var body = syntax.Statements.Select(binder.Bind).OfType<BoundStatement>().ToArray();
            _diagnostics.AddRange(binder.Diagnostics);
            return new BoundForAllStatement(loopId, new BoundNameExpression(alias), collection, body);
        }
        if (collection.SemanticType is { IsList: true, ElementType: { } element })
        {
            // A List alias is a typed view of its entry, not a copied Variant.
            // Bind it in a child scope so nested aliases restore outer names.
            var scope = _symbols.CreateChildScope();
            var alias = new LocalSymbol(syntax.IdentifierToken.Text, element.RuntimeType, element) { IsListAlias = true };
            scope.Declare(alias);
            var binder = new StatementBinder(scope, _returnType, _allowsReturnValue, _allowDynamicMembers,
                functionName, functionResult, procedureIdentity, _forAllDepth + 1, _allowDynamicConversions,
                optionBase: _optionBase, typeArrayFields: _typeArrayFields, userDefinedValueTypes: _userDefinedValueTypes, doLoopIds: _doLoopIds, forLoopIds: _forLoopIds, forAllLoopIds: nestedForAllLoopIds);
            var body = syntax.Statements.Select(binder.Bind).OfType<BoundStatement>().ToArray();
            _diagnostics.AddRange(binder.Diagnostics);
            return new BoundForAllStatement(loopId, new BoundNameExpression(alias), collection, body);
        }
        if (!collection.SemanticType.IsList && !collection.SemanticType.IsArray && !collection.SemanticType.IsEnumerable && !collection.Type.IsArray && collection.Type != typeof(string)
            && !string.Equals(collection.SemanticType.Name, "XPJsonArray", StringComparison.OrdinalIgnoreCase)
            && !collection.SemanticType.IsVariant && !(_allowDynamicMembers && collection.Type == typeof(object)))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                $"ForAll requires an array collection, not {collection.SemanticType.Name}.", syntax.CollectionExpression.Span));
            return null;
        }

        var bodyScope = _symbols.CreateChildScope();
        var multiDimensionalArray = collection.SemanticType.IsArray && collection.SemanticType.ArrayRank > 1
            || collection.Type.IsArray && collection.Type.GetArrayRank() > 1;
        BoundNameExpression variable;
        if (_symbols.TryLookup(syntax.IdentifierToken.Text, out var loopSymbol))
        {
            variable = new BoundNameExpression(loopSymbol);
            if (!IsWritable(variable))
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                    "ForAll loop variable must be writable.", syntax.IdentifierToken.Span));
        }
        else
        {
            var aliasType = multiDimensionalArray
                ? XpTypeSymbol.Variant
                : collection.SemanticType.IsEnumerable
                ? collection.SemanticType.ElementType ?? XpTypeSymbol.Variant
                : collection.Type.IsArray
                ? collection.SemanticType.ElementType ?? XpTypeSymbol.FromClr(collection.Type.GetElementType()!)
                : collection.Type == typeof(string)
                    ? XpTypeSymbol.FromClr(typeof(string))
                    : XpTypeSymbol.Variant;
            var alias = new VariableSymbol(syntax.IdentifierToken.Text, aliasType.RuntimeType, aliasType) { IsForAllAlias = true };
            bodyScope.Declare(alias);
            variable = new BoundNameExpression(alias);
        }

        if (multiDimensionalArray && !variable.SemanticType.IsVariant)
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                "ForAll variable must be Variant when iterating rows of a multidimensional array.", syntax.IdentifierToken.Span));

        if (!multiDimensionalArray && collection.Type.IsArray)
        {
            var elementType = collection.SemanticType.ElementType ?? XpTypeSymbol.FromClr(collection.Type.GetElementType()!);
            if (!variable.SemanticType.IsVariant && (variable.Type != elementType.RuntimeType ||
                !string.Equals(variable.SemanticType.Name, elementType.Name, StringComparison.OrdinalIgnoreCase))
                )
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                    $"ForAll variable {variable.SemanticType.Name} is incompatible with collection element type {elementType.Name}.",
                    syntax.IdentifierToken.Span));
        }

        var bodyBinder = new StatementBinder(bodyScope, _returnType, _allowsReturnValue, _allowDynamicMembers,
            functionName, functionResult, procedureIdentity, _forAllDepth + 1, _allowDynamicConversions,
            optionBase: _optionBase, typeArrayFields: _typeArrayFields, userDefinedValueTypes: _userDefinedValueTypes, doLoopIds: _doLoopIds, forLoopIds: _forLoopIds, forAllLoopIds: nestedForAllLoopIds);
        var statements = syntax.Statements.Select(bodyBinder.Bind).OfType<BoundStatement>().ToArray();
        _diagnostics.AddRange(bodyBinder.Diagnostics);
        return new BoundForAllStatement(loopId, variable, collection, statements);
    }

    private BoundStatement? BindSelect(SelectStatementSyntax syntax)
    {
        var selector = BindExpression(syntax.Expression);
        if (selector is null)
            return null;

        var cases = new List<BoundCaseClause>(syntax.Cases.Count);
        foreach (var clause in syntax.Cases)
        {
            var lower = clause.LowerExpression is null ? null : BindExpression(clause.LowerExpression);
            var upper = clause.UpperExpression is null ? null : BindExpression(clause.UpperExpression);

            if (lower is not null)
                ValidateComparable(selector, lower, clause.LowerExpression!.Span, "Case value");
            if (upper is not null)
                ValidateComparable(selector, upper, clause.UpperExpression!.Span, "Case range value");

            cases.Add(new BoundCaseClause(
                clause.CaseKind,
                clause.OperatorToken?.Kind,
                lower,
                upper,
                BindStatements(clause.Statements)) { Span = clause.Span });
        }

        return new BoundSelectStatement(selector, cases);
    }

    private BoundExpression? BindBooleanCondition(ExpressionSyntax syntax, string construct)
    {
        var condition = BindExpression(syntax);
        if (condition is null)
            return null;
        if (condition.Type != typeof(bool) && !_allowDynamicMembers)
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                $"{construct} condition must be Boolean, not {condition.SemanticType.Name}.", syntax.Span));
            return null;
        }
        return condition;
    }

    private void ValidateSameNumericType(BoundExpression variable, BoundExpression value, TextSpan span, string description)
    {
        if (_allowDynamicMembers && value.Type == typeof(object))
            return;
        if (!IsNumeric(value.Type) || variable.Type != value.Type ||
            !string.Equals(variable.SemanticType.Name, value.SemanticType.Name, StringComparison.OrdinalIgnoreCase))
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                $"{description} must match loop variable type {variable.SemanticType.Name}.", span));
    }

    private void ValidateComparable(BoundExpression selector, BoundExpression value, TextSpan span, string description)
    {
        if (selector.Type != value.Type ||
            !string.Equals(selector.SemanticType.Name, value.SemanticType.Name, StringComparison.OrdinalIgnoreCase))
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                $"{description} type {value.SemanticType.Name} does not match Select expression type {selector.SemanticType.Name}.", span));
    }

    private BoundStatement BindReturn(ReturnStatementSyntax syntax)
    {
        if (_allowGoSubReturn)
            return new BoundGoSubReturnStatement();
        if (!_allowsReturnValue)
        {
            BoundExpression? expression = null;
            if (syntax.Expression is not null)
            {
                expression = BindExpression(syntax.Expression);
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch, "A Sub cannot return a value.", syntax.Expression.Span));
            }
            return new BoundReturnStatement(expression);
        }

        if (syntax.Expression is null || _returnType is null)
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch, "A Function return requires a value.", syntax.Span));
            return new BoundReturnStatement(null);
        }

        var value = BindExpression(syntax.Expression);
        if (value is null)
            return new BoundReturnStatement(null);

        var conversion = _symbols.ClassifyConversion(value.SemanticType, _returnType);
        if (!conversion.IsImplicit)
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                $"Cannot return {value.SemanticType.Name} from a Function returning {_returnType.Name}.", syntax.Expression.Span));
        else if (!conversion.IsIdentity)
            value = new BoundConversionExpression(value, _returnType, conversion) { Span = value.Span };

        return new BoundReturnStatement(value);
    }

    private BoundStatement? BindExit(ExitStatementSyntax syntax)
    {
        if (syntax.TargetKeyword.Kind == SyntaxKind.DoKeyword)
        {
            if (_doLoopIds.Count == 0)
            {
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidSyntax,
                    "Exit Do is valid only inside Do/Loop.", syntax.Span));
                return null;
            }
            return new BoundExitDoStatement(_doLoopIds[^1]);
        }
        if (syntax.TargetKeyword.Kind == SyntaxKind.ForKeyword)
        {
            if (_forLoopIds.Count == 0)
            {
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidSyntax,
                    "Exit For is valid only inside a For loop.", syntax.Span));
                return null;
            }
            return new BoundExitForStatement(_forLoopIds[^1]);
        }
        if (syntax.TargetKeyword.Kind == SyntaxKind.ForAllKeyword)
        {
            if (_forAllDepth == 0)
            {
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidSyntax,
                    "Exit ForAll is valid only inside ForAll.", syntax.Span));
                return null;
            }
            return new BoundExitForAllStatement(_forAllLoopIds[^1]);
        }
        if (syntax.TargetKeyword.Kind is not (SyntaxKind.SubKeyword or SyntaxKind.FunctionKeyword))
            return BindUnsupported(syntax);
        // Exit Function returns the current slot, including its default value.
        return new BoundReturnStatement(syntax.TargetKeyword.Kind == SyntaxKind.FunctionKeyword && functionResult is not null
            ? new BoundNameExpression(functionResult) : null);
    }

    private BoundStatement? BindError(ErrorStatementSyntax syntax)
    {
        var number = BindExpression(syntax.NumberExpression);
        var description = syntax.DescriptionExpression is null ? null : BindExpression(syntax.DescriptionExpression);
        return number is null || (syntax.DescriptionExpression is not null && description is null)
            ? null : new BoundErrorStatement(number, description);
    }

    private BoundStatement BindOnError(OnErrorStatementSyntax syntax)
    {
        if (syntax.ActionKeyword.Kind == SyntaxKind.ResumeKeyword)
            return new BoundOnErrorStatement(BoundErrorHandlerMode.ResumeNext, null);
        if (syntax.TargetToken is { Text: "0" })
            return new BoundOnErrorStatement(BoundErrorHandlerMode.Disable, null);
        return new BoundOnErrorStatement(BoundErrorHandlerMode.GoToLabel, syntax.TargetToken?.Text,
            syntax.ErrorNumberToken is null ? null : int.Parse(syntax.ErrorNumberToken.Text, System.Globalization.CultureInfo.InvariantCulture));
    }

    private BoundStatement BindResume(ResumeStatementSyntax syntax) => syntax.TargetToken?.Kind switch
    {
        null => new BoundResumeStatement(BoundResumeMode.Current, null),
        { } kind when kind == SyntaxKind.NextKeyword => new BoundResumeStatement(BoundResumeMode.Next, null),
        _ => new BoundResumeStatement(BoundResumeMode.Label, syntax.TargetToken.Text)
    };

    private BoundStatement? BindReDim(ReDimStatementSyntax syntax)
    {
        var target = BindExpression(syntax.Target, assignmentTarget: true);
        if (target is null)
            return null;

        TypeArrayFieldMetadata? typeArrayField = null;
        if (syntax.Target is MemberAccessExpressionSyntax memberSyntax)
        {
            var receiver = BindExpression(memberSyntax.Expression);
            if (receiver is not null && _typeArrayFields.TryGetValue(receiver.SemanticType.Name, out var fields))
                fields.TryGetValue(memberSyntax.NameToken.Text, out typeArrayField);
        }

        var isDeclaredArray = target is BoundNameExpression { Symbol: LocalSymbol local } &&
            (local.IsDynamicArray || local.Type == typeof(Array) || local.Type.IsArray || local.SemanticType?.IsArray == true) ||
            target is BoundNameExpression { Symbol: VariableSymbol variable } &&
            (variable.IsDynamicArray || variable.Type == typeof(Array) || variable.Type.IsArray || variable.SemanticType?.IsArray == true) ||
            target is BoundNameExpression { Symbol: FieldSymbol field } &&
            (field.FieldType == typeof(Array) || field.FieldType.IsArray || field.SemanticType?.IsArray == true);
        if (!isDeclaredArray && typeArrayField is null)
        {
            var targetName = syntax.Target switch
            {
                NameExpressionSyntax name => name.IdentifierToken.Text,
                MemberAccessExpressionSyntax member => $"{member.Expression}.{member.NameToken.Text}",
                _ => syntax.Target.Kind.ToString()
            };
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                $"ReDim requires a previously declared array '{targetName}'.", syntax.Target.Span));
            return null;
        }

        var arguments = typeArrayField is null
            ? new List<BoundExpression> { target }
            : new List<BoundExpression>
            {
                target,
                new BoundLiteralExpression(typeArrayField.ElementType, typeof(string), XpTypeSymbol.FromClr(typeof(string))),
                new BoundLiteralExpression(syntax.PreserveKeyword is not null, typeof(bool), XpTypeSymbol.FromClr(typeof(bool)))
            };
        foreach (var bound in syntax.Bounds)
        {
            var upper = BindExpression(bound.Upper);
            var lower = bound.Lower is null
                ? new BoundLiteralExpression((long)_optionBase, typeof(long), XpTypeSymbol.FromClr(typeof(long)))
                : BindExpression(bound.Lower);
            if (upper is null || lower is null) return null;
            arguments.Add(upper);
            arguments.Add(lower);
        }
        if (typeArrayField is null)
            arguments.Insert(2, new BoundLiteralExpression(syntax.PreserveKeyword is not null, typeof(bool), XpTypeSymbol.FromClr(typeof(bool))));
        var functionName = typeArrayField is null ? "ArrayResize" : "XPTypeArrayRuntime.ReDim";
        var function = new FunctionSymbol(functionName, typeof(object), Enumerable.Repeat(typeof(object), arguments.Count).ToArray(),
            XpTypeSymbol.Variant, Enumerable.Repeat(XpTypeSymbol.Variant, arguments.Count).ToArray());
        return new BoundAssignmentStatement(target, new BoundCallExpression(null, function, arguments), false);
    }

    private BoundStatement? BindAssignment(ExpressionSyntax targetSyntax, ExpressionSyntax valueSyntax, bool isSet = false)
    {
        if (_allowDynamicMembers && targetSyntax is CallExpressionSyntax dynamicIndex
            && dynamicIndex.Target is MemberAccessExpressionSyntax dynamicMember
            && dynamicIndex.Arguments.Count == 1)
        {
            var receiver = BindExpression(dynamicMember.Expression);
            var index = BindExpression(dynamicIndex.Arguments[0]);
            if (receiver is not null && index is not null && receiver.SemanticType.IsVariant)
                return BindBoundAssignment(new BoundIndexExpression(new BoundMemberAccessExpression(receiver, dynamicMember.NameToken.Text, typeof(object), XpTypeSymbol.Variant), index, typeof(object), XpTypeSymbol.Variant), valueSyntax, isSet, targetSyntax);
        }
        var target = BindExpression(targetSyntax, assignmentTarget: true);
        if (target is null)
            return null;

        if (target is BoundCallExpression indexedCall && indexedCall.Target is null && indexedCall.Function.Name is var indexedName && indexedCall.Arguments.Count == 1 &&
            _symbols.TryLookup(indexedName, out var indexedSymbol) && indexedSymbol is LocalSymbol local && local.Type.IsArray)
        {
            target = new BoundIndexExpression(new BoundNameExpression(local), indexedCall.Arguments[0], local.Type.GetElementType()!, XpTypeSymbol.FromClr(local.Type.GetElementType()!));
        }

        return BindBoundAssignment(target, valueSyntax, isSet, targetSyntax);
    }

    private BoundStatement? BindBoundAssignment(BoundExpression target, ExpressionSyntax valueSyntax, bool isSet, ExpressionSyntax targetSyntax)
    {
        var propertyMode = target switch
        {
            BoundMemberAccessExpression member => member.AssignmentKind,
            BoundIndexedPropertyExpression indexed => indexed.Property.AssignmentKind,
            _ => PropertyAssignmentKind.Unspecified
        };
        if (propertyMode != PropertyAssignmentKind.Unspecified && (propertyMode == PropertyAssignmentKind.Set) != isSet)
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                propertyMode == PropertyAssignmentKind.Set ? "Property Set assignment requires Set." : "Property Let assignment cannot use Set.", targetSyntax.Span));
            return null;
        }
        if (target is BoundIndexExpression { Expression: BoundMemberAccessExpression argsProperty } && argsProperty.Receiver.SemanticType.Name == "Application" && argsProperty.Name.Equals("Args", StringComparison.OrdinalIgnoreCase))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch, "Application is read-only runtime state.", targetSyntax.Span));
            return null;
        }
        if (target is BoundCallExpression { Target: BoundMemberAccessExpression argsMember } && argsMember.Receiver.SemanticType.Name == "Application" && argsMember.Name.Equals("Args", StringComparison.OrdinalIgnoreCase))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch, "Application is read-only runtime state.", targetSyntax.Span));
            return null;
        }
        if (target is BoundMemberAccessExpression appMember && AstApplicationSupport.IsReadOnly(appMember.Receiver.SemanticType.Name, appMember.Name))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch, "Application is read-only runtime state.", targetSyntax.Span));
            return null;
        }
        if (target is BoundMemberAccessExpression sheetMember && AstSpreadsheetSupport.IsReadOnly(sheetMember.Receiver.SemanticType.Name, sheetMember.Name))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch, "Spreadsheet property is read-only.", targetSyntax.Span));
            return null;
        }
        if (target is BoundMemberAccessExpression httpMember && AstHttpSupport.IsReadOnly(httpMember.Receiver.SemanticType.Name, httpMember.Name))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch, "HTTP response or property is read-only.", targetSyntax.Span));
            return null;
        }
        if (target is BoundMemberAccessExpression xmlMember && AstXmlSupport.IsReadOnly(xmlMember.Receiver.SemanticType.Name, xmlMember.Name) ||
            target is BoundIndexExpression xmlIndex && AstXmlSupport.IterationType(xmlIndex.Expression.SemanticType.Name) is not null)
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch, "XML collection or property is read-only.", targetSyntax.Span));
            return null;
        }
        if (target is BoundMemberAccessExpression csvMember && AstCsvSupport.IsReadOnly(csvMember.Receiver.SemanticType.Name, csvMember.Name) ||
            target is BoundIndexExpression csvIndex && AstCsvSupport.IndexType(csvIndex.Expression.SemanticType.Name) is not null &&
                !csvIndex.Expression.SemanticType.Name.Equals("XPCsvRow", StringComparison.OrdinalIgnoreCase))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch, "CSV collection or property is read-only.", targetSyntax.Span));
            return null;
        }
        if (target is BoundMemberAccessExpression imageMember && AstImageSupport.IsImage(imageMember.Receiver.SemanticType.Name) &&
            !imageMember.IsWritableAccessor)
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                $"XPImage property '{AstImageSupport.MemberName(imageMember.Name)}' is read-only.", targetSyntax.Span));
            return null;
        }
        if (!IsWritable(target) && target is not BoundIndexedPropertyExpression { Property.CanWrite: true, Property.SetterName: not null })
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                CompilerDiagnosticCodes.TypeMismatch,
                $"Assignment target is not writable ({target.Kind}).",
                targetSyntax.Span));
            return null;
        }

        var isUiHandler = target is BoundMemberAccessExpression uiEventTarget &&
            AstUiFormSupport.IsEventProperty(uiEventTarget.Receiver.SemanticType.Name, uiEventTarget.Name);
        var isUiSearchHandler = target is BoundMemberAccessExpression uiSearchTarget &&
            uiSearchTarget.Name.Equals("OnSearch", StringComparison.OrdinalIgnoreCase) &&
            (uiSearchTarget.Receiver.SemanticType.Name.Equals("UIAutoComplete", StringComparison.OrdinalIgnoreCase) ||
             uiSearchTarget.Receiver.SemanticType.Name.Equals("UILookup", StringComparison.OrdinalIgnoreCase));
        BoundExpression? value;
        if (isUiHandler && valueSyntax is NameExpressionSyntax handlerName)
        {
            var matches = _symbols.LookupAll(handlerName.IdentifierToken.Text).OfType<FunctionSymbol>()
                .Where(function => function.IsUserDefined &&
                    (isUiSearchHandler
                        ? function.ParameterTypes.Count == 1 && function.ParameterTypeNames is { Count: 1 } searchParameterTypes && searchParameterTypes[0].Equals("String", StringComparison.OrdinalIgnoreCase)
                        : function.ParameterTypes.Count == 0 || function.ParameterTypeNames is { Count: 1 } parameterTypes && parameterTypes[0].Equals("UIEventObject", StringComparison.OrdinalIgnoreCase))).ToArray();
            if (matches.Length != 1)
            {
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.UnknownSymbol,
                    isUiSearchHandler
                        ? $"UI search handler '{handlerName.IdentifierToken.Text}' must name one Sub or Function with one String parameter."
                        : $"UI event handler '{handlerName.IdentifierToken.Text}' must name one Sub or Function with no parameters or one UIEventObject parameter.", handlerName.Span));
                return null;
            }
            value = new BoundLiteralExpression(matches[0].Name, typeof(string));
        }
        else
        {
            value = BindExpression(valueSyntax);
        }
        if (value is null)
            return null;

        if (!isSet && target.SemanticType.Name.Equals(value.SemanticType.Name, StringComparison.OrdinalIgnoreCase) &&
            _symbols.TryLookup(target.SemanticType.Name, out var assignedType) &&
            assignedType is TypeSymbol { IsUserDefinedValueType: true })
        {
            var clone = new FunctionSymbol("XPTypeArrayRuntime.CloneValue", typeof(object), [typeof(object)],
                target.SemanticType, [XpTypeSymbol.Variant])
            { NativeTargetName = "XPTypeArrayRuntime.CloneValue" };
            value = new BoundCallExpression(null, clone, [value]) { Span = value.Span };
        }

        if (propertyMode == PropertyAssignmentKind.Set && !IsReferenceType(value))
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                "Property Set requires an object/reference value.", valueSyntax.Span));
            return null;
        }

        if (isSet && !IsReferenceType(target))
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                CompilerDiagnosticCodes.TypeMismatch,
                $"Set requires an object/reference target, not {target.SemanticType.Name}.",
                targetSyntax.Span));
            return new BoundAssignmentStatement(target, value, true);
        }

        var conversion = _symbols.ClassifyConversion(value.SemanticType, target.SemanticType);
        var sameListElementType = value.SemanticType is { IsList: true, ElementType: { } valueElement } &&
            target.SemanticType is { IsList: true, ElementType: { } targetElement } &&
            valueElement.RuntimeType == targetElement.RuntimeType &&
            valueElement.Name.Equals(targetElement.Name, StringComparison.OrdinalIgnoreCase);
        if ((value.SemanticType.IsList || target.SemanticType.IsList) && !conversion.IsImplicit && !sameListElementType)
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.TypeMismatch,
                $"Cannot assign {value.SemanticType.Name} to {target.SemanticType.Name}.", valueSyntax.Span));
            return null;
        }
        if (sameListElementType)
            conversion = new Conversion(ConversionKind.Identity);
        else if (!conversion.IsImplicit && _allowDynamicMembers && propertyMode != PropertyAssignmentKind.Set &&
                 (_allowDynamicConversions || value.SemanticType.IsVariant || target.SemanticType.IsVariant))
            value = new BoundConversionExpression(value, target.SemanticType, new Conversion(ConversionKind.FromVariant)) { Span = value.Span };
        else if (!conversion.IsImplicit)
            _diagnostics.Add(new SyntaxDiagnostic(
                CompilerDiagnosticCodes.TypeMismatch,
                $"Cannot assign {value.SemanticType.Name} to {target.SemanticType.Name}.",
                valueSyntax.Span));
        else if (!conversion.IsIdentity)
            value = new BoundConversionExpression(value, target.SemanticType, conversion) { Span = value.Span };

        return new BoundAssignmentStatement(target, value, isSet);
    }

    private static bool IsNumeric(Type type) => type == typeof(long) || type == typeof(double);

    private static bool IsWritable(BoundExpression target) =>
        target is BoundNameExpression name &&
        name.Symbol is VariableSymbol or LocalSymbol or ParameterSymbol or FieldSymbol
        || target is BoundMemberAccessExpression
        || target is BoundIndexExpression;

    private static bool IsReferenceType(BoundExpression expression) =>
        expression.Type == typeof(object) || !expression.Type.IsValueType && expression.Type != typeof(string);

}
