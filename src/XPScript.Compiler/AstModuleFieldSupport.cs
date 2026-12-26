using XPScript.Compiler.Binding;
using XPScript.Compiler.Emission;
using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

/// <summary>One storage description shared by module symbol registration and emission.</summary>
internal static class AstModuleFieldSupport
{
    internal sealed record Field(VariableSymbol Symbol, ExpressionSyntax? Initializer)
    {
        internal string Declaration
        {
            get
            {
                var initializer = Initializer is not null
                    ? Symbol.HasTypedStorage ? Symbol.Type == typeof(string) ? "string.Empty" : "default!" : "null"
                    : Symbol.TypedInitializerLiteral ?? (Symbol.Type == typeof(string) ? "string.Empty" : Symbol.HasTypedStorage ? "default" : "null");
                return Symbol.HasTypedStorage
                    ? $"    public static {BoundMethodEmitter.SemanticStorageType(new LocalSymbol(Symbol.Name, Symbol.Type, Symbol.SemanticType), BoundMethodEmitter.CSharpType(Symbol.SemanticType ?? XpTypeSymbol.FromClr(Symbol.Type)))} {Symbol.Name} = {initializer};"
                    : $"    public static dynamic {Symbol.Name} = {initializer};";
            }
        }
    }

    internal static IReadOnlyList<Field> Find(IEnumerable<ModuleFieldDeclaratorSyntax> declarations, SymbolTable symbols)
    {
        return declarations.Where(field => !field.IsArray && field.TypeIdentifier is not null &&
                (!field.IsNewInitializer || field.TypeIdentifier.Text.Equals("NotesSession", StringComparison.OrdinalIgnoreCase)))
            .Select(field =>
            {
                var typeName = field.TypeIdentifier!.Text;
                var type = AstCompiler.ResolveRuntimeType(typeName);
                var declaredType = symbols.LookupAll(typeName).OfType<TypeSymbol>().FirstOrDefault();
                var semantic = typeName.Equals("Object", StringComparison.OrdinalIgnoreCase)
                    ? XpTypeSymbol.Object
                : AstNotesRuntimeSurfaceSupport.IsTypedLocalType(typeName)
                    ? XpTypeSymbol.User(typeName)
                : declaredType?.SemanticType
                        ?? (typeName.Equals("Date", StringComparison.OrdinalIgnoreCase) || typeName.Equals("DateTime", StringComparison.OrdinalIgnoreCase) ? XpTypeSymbol.User("Date") : null);
                var initializer = field.Initializer;
                var isNumeric = TryGetNumericValue(initializer, out var numericValue);
                var stringValue = initializer is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.StringToken, Value: string text }
                    ? text : null;
                var isBoolean = initializer is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword };
                var isNothing = initializer is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.NothingKeyword or SyntaxKind.NullKeyword or SyntaxKind.EmptyKeyword };
                var newInitializer = initializer as NewExpressionSyntax;
                var supportedNewInitializer = newInitializer is not null && newInitializer.Arguments.All(IsSupportedConstructorArgument);
                var notesSessionInitializer = field.IsNewInitializer &&
                    typeName.Equals("NotesSession", StringComparison.OrdinalIgnoreCase) &&
                    supportedNewInitializer && newInitializer!.Arguments.Count == 0;
                var dateInitializer = IsSupportedDateInitializer(initializer);
                var isStringInitializer = stringValue is not null;
                // Numeric literal initializers have the same direct typed storage contract as
                // uninitialized scalar fields. Other initialized/reference forms retain the
                // compatibility path until their expression/lifetime lowering is migrated.
                var hasNotesTypedInitializer = AstNotesRuntimeSurfaceSupport.IsTypedLocalType(typeName) &&
                    initializer is CallExpressionSyntax or MemberAccessExpressionSyntax;
                var scalarExpressionInitializer = initializer is CallExpressionSyntax or NameExpressionSyntax or BinaryExpressionSyntax or UnaryExpressionSyntax;
                var hasSupportedInitializer = initializer is null || isNumeric || isBoolean || isStringInitializer || isNothing || supportedNewInitializer || dateInitializer || hasNotesTypedInitializer || scalarExpressionInitializer;
                // Parameterless NotesSession creation may return the Notes Nothing sentinel when no runtime is found.
                // Keep that no-argument case on its compatibility storage path; explicit constructors return sessions.
                var typed = !notesSessionInitializer && (type != typeof(object) || semantic is not null && !semantic.IsVariant) && hasSupportedInitializer &&
                    (hasNotesTypedInitializer ? type == typeof(object) && semantic is { Shape: XpTypeShape.Scalar, IsVariant: false } :
                        isNumeric || isBoolean ? type == typeof(long) || type == typeof(double) || type == typeof(bool) :
                        isStringInitializer ? type == typeof(string) :
                        dateInitializer ? type == typeof(object) && semantic is { Shape: XpTypeShape.Scalar, IsVariant: false } && semantic.Name.Equals("Date", StringComparison.OrdinalIgnoreCase) :
                        scalarExpressionInitializer ? type == typeof(long) || type == typeof(double) || type == typeof(bool) || type == typeof(string) :
                        supportedNewInitializer ? type == typeof(object) && semantic is { Shape: XpTypeShape.Scalar, IsVariant: false } && semantic.Name.Equals(newInitializer!.TypeName.Text, StringComparison.OrdinalIgnoreCase) :
                        true);
                return new Field(new VariableSymbol(field.Identifier.Text, type,
                    typed ? semantic ?? XpTypeSymbol.FromClr(type)
                        : notesSessionInitializer ? semantic ?? XpTypeSymbol.User("NotesSession")
                        : XpTypeSymbol.Variant)
                {
                    HasTypedStorage = typed,
                    TypedInitializerLiteral = typed && (isNumeric || isBoolean)
                        ? isBoolean ? ((LiteralExpressionSyntax)initializer!).LiteralToken.Text.ToLowerInvariant() : numericValue
                        : typed && isStringInitializer ? CSharpStringLiteral(stringValue!)
                        : typed && isNothing ? "null"
                        : isNothing && AstObjectSupportRegistry.NotesRuntimeType(typeName) is not null
                            ? "XPScriptNotes.NothingValue"
                        : typed && supportedNewInitializer ? InitializerExpression(newInitializer!)
                        : notesSessionInitializer ? InitializerExpression(newInitializer!)
                        : typed && declaredType is { IsUserDefinedValueType: true } ? $"new {BoundMethodEmitter.CSharpType(semantic!)}()"
                        : typed && dateInitializer ? EmitConstructorArgument(initializer!)
                        : null
                }, initializer);
            }).ToArray();
    }

    private static bool TryGetNumericValue(ExpressionSyntax? expression, out string value)
    {
        var negative = expression is UnaryExpressionSyntax { OperatorToken.Kind: SyntaxKind.MinusToken } unary;
        var literal = negative ? ((UnaryExpressionSyntax)expression!).Operand as LiteralExpressionSyntax : expression as LiteralExpressionSyntax;
        value = string.Empty;
        if (literal?.LiteralToken.Kind != SyntaxKind.NumberToken || literal.LiteralToken.Value is not (long or double)) return false;
        if (literal.LiteralToken.Text.Length == 0 || literal.LiteralToken.Text.Any(character => !char.IsDigit(character) && character != '.')) return false;
        value = (negative ? "-" : string.Empty) + literal.LiteralToken.Text;
        return true;
    }

    private static bool IsUnsignedIntegerLiteral(ExpressionSyntax expression) =>
        expression is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.NumberToken, LiteralToken.Value: long } literal &&
        literal.LiteralToken.Text.Length > 0 && literal.LiteralToken.Text.All(char.IsDigit);

    private static bool IsNamedCall(CallExpressionSyntax call, string name) =>
        call.Target is NameExpressionSyntax target && target.IdentifierToken.Text.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static bool IsSupportedDateInitializer(ExpressionSyntax? expression) => expression is CallExpressionSyntax call &&
        (IsNamedCall(call, "DateNumber") || IsNamedCall(call, "TimeNumber")) && call.Arguments.Count == 3 && call.Arguments.All(IsUnsignedIntegerLiteral) ||
        expression is CallExpressionSyntax dateValue &&
        (IsNamedCall(dateValue, "DateValue") || IsNamedCall(dateValue, "TimeValue")) && dateValue.Arguments.Count == 1 &&
        dateValue.Arguments[0] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.StringToken } ||
        expression is CallExpressionSyntax date && IsNamedCall(date, "Date") && date.Arguments.Count == 0;

    private static bool IsSupportedConstructorArgument(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax literal when literal.LiteralToken.Kind == SyntaxKind.NumberToken => TryGetNumericValue(literal, out _),
        LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.StringToken or SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword or SyntaxKind.NothingKeyword } => true,
        NameExpressionSyntax => true,
        CallExpressionSyntax call when IsNamedCall(call, "Date") => call.Arguments.Count == 0,
        CallExpressionSyntax call when IsNamedCall(call, "DateNumber") || IsNamedCall(call, "TimeNumber") => call.Arguments.Count == 3 && call.Arguments.All(IsUnsignedIntegerLiteral),
        CallExpressionSyntax call when IsNamedCall(call, "DateValue") || IsNamedCall(call, "TimeValue") => call.Arguments.Count == 1 && call.Arguments[0] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.StringToken },
        _ => false
    };

    private static string InitializerExpression(NewExpressionSyntax initializer)
    {
        var typeName = initializer.TypeName.Text;
        var arguments = string.Join(", ", initializer.Arguments.Select(EmitConstructorArgument));
        if (typeName.Equals("NotesSession", StringComparison.OrdinalIgnoreCase))
            return arguments.Length == 0 ? "XPScriptNotes.CreateSession()" : $"XPScriptNotes.CreateSession({arguments})";
        var runtimeType = BoundExpressionEmitter.RuntimeObjectType(typeName);
        return typeName.Equals("XPXmlDocument", StringComparison.OrdinalIgnoreCase) && arguments.Length == 0
            ? "XPScriptNativeXml.CreateDocument()"
            : typeName.Equals("XPCsvDocument", StringComparison.OrdinalIgnoreCase) && arguments.Length == 0
                ? "XPScriptNativeCsv.CreateDocument()"
            : typeName.Equals("XPSpreadsheet", StringComparison.OrdinalIgnoreCase) && arguments.Length == 0
                ? "XPScriptSpreadsheetFactory.Create()"
            : typeName.Equals("XPHttpClient", StringComparison.OrdinalIgnoreCase) && arguments.Length == 0
                ? "XPScriptNativeHttp.CreateClient()"
            : typeName.Equals("XPHttpRequest", StringComparison.OrdinalIgnoreCase) && arguments.Length == 0
                ? "XPScriptNativeHttp.CreateRequest()"
            : AstImageSupport.IsImage(typeName)
            ? $"new XPImage({arguments})"
            : runtimeType is not null
                ? $"new {runtimeType}({arguments})"
                : $"new Xp{typeName}({arguments})";
    }

    private static string EmitConstructorArgument(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax literal when literal.LiteralToken.Kind == SyntaxKind.StringToken => CSharpStringLiteral(literal.Value?.ToString() ?? string.Empty),
        LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.TrueKeyword } => "true",
        LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.FalseKeyword } => "false",
        LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.NothingKeyword } => "null",
        LiteralExpressionSyntax literal when literal.LiteralToken.Kind == SyntaxKind.NumberToken => literal.LiteralToken.Text,
        NameExpressionSyntax name => name.IdentifierToken.Text,
        UnaryExpressionSyntax { OperatorToken.Kind: SyntaxKind.MinusToken, Operand: LiteralExpressionSyntax literal } => "-" + literal.LiteralToken.Text,
        CallExpressionSyntax call when IsNamedCall(call, "DateNumber") => $"new XpDate(XPScriptRuntime.DateNumber({string.Join(", ", call.Arguments.Select(argument => ((LiteralExpressionSyntax)argument).LiteralToken.Text))}))",
        CallExpressionSyntax call when IsNamedCall(call, "TimeNumber") => $"new XpDate(XPScriptRuntime.TimeNumber({string.Join(", ", call.Arguments.Select(argument => ((LiteralExpressionSyntax)argument).LiteralToken.Text))}))",
        CallExpressionSyntax call when IsNamedCall(call, "DateValue") => $"new XpDate(XPScriptRuntime.DateValue({EmitConstructorArgument(call.Arguments[0])}))",
        CallExpressionSyntax call when IsNamedCall(call, "TimeValue") => $"new XpDate(XPScriptRuntime.TimeValue({EmitConstructorArgument(call.Arguments[0])}))",
        CallExpressionSyntax call when IsNamedCall(call, "Date") => "(XpDate)Program.Date()",
        _ => throw new InvalidOperationException($"Unsupported module initializer argument syntax: {expression.Kind}.")
    };

    private static string CSharpStringLiteral(string value) =>
        "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}
