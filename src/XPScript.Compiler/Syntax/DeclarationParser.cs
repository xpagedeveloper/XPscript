using System.Text.RegularExpressions;

namespace XPScript.Compiler.Syntax;

public sealed class DeclarationParser
{
    private static readonly HashSet<string> ParameterBindingAttributeNames = new(StringComparer.OrdinalIgnoreCase)
        { "FromBody", "FromQuery", "FromRoute", "FromHeader", "FromCookie" };
    private readonly string _text;
    private readonly int _baseOffset;
    private readonly List<SyntaxDiagnostic> _diagnostics = [];
    private readonly bool _classMemberContext;
    private readonly bool _classHasBase;
    private readonly int _optionBase;
    private int _headerBodyStartOffset;
    private int _headerBodyStartLineIndex = 1;

    public DeclarationParser(string text, int baseOffset = 0, bool classMemberContext = false, bool classHasBase = false, int? optionBase = null)
    {
        _text = text;
        _baseOffset = baseOffset;
        _classMemberContext = classMemberContext;
        _classHasBase = classHasBase;
        _optionBase = optionBase ?? OptionBaseDeclarationSyntax.ParseFirst(text, baseOffset);
    }

    public IReadOnlyList<SyntaxDiagnostic> Diagnostics => _diagnostics;

    public CompilationUnitSyntax ParseCompilationUnit()
    {
        var lines = GetLines();
        var declarations = new List<SyntaxNode>();
        var topLevelStatements = new List<StatementSyntax>();
        for (var i = 0; i < lines.Count;)
        {
            if (string.IsNullOrWhiteSpace(lines[i].Text) || lines[i].Text.TrimStart().StartsWith("'", StringComparison.Ordinal)) { i++; continue; }
            var applicationLine = lines[i].Text.Trim();
            var commentStart = applicationLine.IndexOf('\'');
            if (commentStart >= 0) applicationLine = applicationLine[..commentStart].TrimEnd();
            var applicationSpan = new TextSpan(_baseOffset + lines[i].Start, lines[i].Text.Length);
            if (applicationLine.StartsWith("[", StringComparison.Ordinal) &&
                applicationLine.Contains("JsonName", StringComparison.OrdinalIgnoreCase))
            {
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "[JsonName] is only valid on class fields.", applicationSpan));
                i++;
                continue;
            }
            var defType = Regex.Match(applicationLine,
                @"^(?<keyword>Def(?:Bool|Byte|Cur|Dbl|Int|Lng|Sng|Str|Var))\s+(?<ranges>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (defType.Success)
            {
                var ranges = defType.Groups["ranges"].Value.Split(',').Select(part => part.Trim()).ToArray();
                var invalidRange = ranges.FirstOrDefault(range =>
                    !Regex.IsMatch(range, @"^[A-Za-z]$", RegexOptions.CultureInvariant) &&
                    !Regex.IsMatch(range, @"^[A-Za-z]\s*-\s*[A-Za-z]$", RegexOptions.CultureInvariant));
                if (invalidRange is not null)
                {
                    var position = lines[i].Text.IndexOf(invalidRange, StringComparison.Ordinal);
                    var start = _baseOffset + lines[i].Start + Math.Max(0, position);
                    _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidSyntax,
                        "Invalid Deftype range: " + invalidRange,
                        new TextSpan(start, invalidRange.Length),
                        [new() { Name = "foundToken", Value = invalidRange },
                         new() { Name = "expectedConstruct", Value = "letter or letter range" }]));
                }
                else
                    declarations.Add(new DefTypeDeclarationSyntax(defType.Groups["keyword"].Value, ranges, applicationSpan));
                i++;
                continue;
            }
            if (Regex.IsMatch(applicationLine, @"^(?:Option)\b", RegexOptions.IgnoreCase))
            {
                declarations.Add(OptionBaseDeclarationSyntax.TryParseLine(lines[i].Text, _baseOffset + lines[i].Start, out var optionBase)
                    ? optionBase!
                    : OptionCompareDeclarationSyntax.TryParseLine(lines[i].Text, _baseOffset + lines[i].Start, out var optionCompare)
                        ? optionCompare!
                        : new ApplicationOptionDeclarationSyntax(applicationLine, applicationSpan));
                i++;
                continue;
            }
            if (Regex.IsMatch(applicationLine, @"^(?:Const)\b", RegexOptions.IgnoreCase))
            {
                var constLexer = new Lexer(lines[i].Text + "\n", _baseOffset + lines[i].Start);
                var constTokens = constLexer.Lex().Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
                AddLexerDiagnostics(constLexer.Diagnostics);
                var identifier = constTokens.Length > 1 && constTokens[1].Kind == SyntaxKind.IdentifierToken
                    ? constTokens[1] : (SyntaxToken?)null;
                SyntaxToken? typeIdentifier = null;
                SyntaxToken? equalsToken = null;
                if (identifier is not null)
                {
                    for (var tokenIndex = 2; tokenIndex < constTokens.Length; tokenIndex++)
                    {
                        if (constTokens[tokenIndex].Kind == SyntaxKind.AsKeyword && tokenIndex + 1 < constTokens.Length &&
                            constTokens[tokenIndex + 1].Kind == SyntaxKind.IdentifierToken)
                            typeIdentifier = constTokens[tokenIndex + 1];
                        if (constTokens[tokenIndex].Kind == SyntaxKind.EqualsToken)
                        {
                            equalsToken = constTokens[tokenIndex];
                            break;
                        }
                    }
                }
                string? value = null;
                if (equalsToken is { } equals && constTokens.Length > 0 && constTokens[^1].Span.End >= equals.Span.End)
                {
                    var valueStart = equals.Span.End - _baseOffset - lines[i].Start;
                    var valueEnd = constTokens[^1].Span.End - _baseOffset - lines[i].Start;
                    value = lines[i].Text[valueStart..valueEnd].Trim();
                }
                declarations.Add(new ApplicationConstDeclarationSyntax(applicationLine, applicationSpan, identifier, typeIdentifier, value));
                i++;
                continue;
            }
            if (Regex.IsMatch(applicationLine, @"^(?:(?:Public|Private)\s+)?Declare\b", RegexOptions.IgnoreCase))
            {
                var endLine = i;
                while (endLine + 1 < lines.Count && EndsWithNativeContinuation(lines[endLine].Text)) endLine++;
                var nativeStartOffset = lines[i].Start;
                var nativeEndOffset = lines[endLine].Start + lines[endLine].Text.Length;
                var (declaration, diagnostics) = NativeDeclareParser.Parse(
                    _text[nativeStartOffset..nativeEndOffset], _baseOffset + nativeStartOffset);
                declarations.Add(declaration);
                _diagnostics.AddRange(diagnostics);
                i = endLine + 1;
                continue;
            }
            if (Regex.IsMatch(applicationLine, @"^(?:(?:Public|Private)\s+)?Enum\b", RegexOptions.IgnoreCase))
            {
                var enumLexer = new Lexer(lines[i].Text + "\n", _baseOffset + lines[i].Start);
                var enumTokens = enumLexer.Lex().Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
                var nameIndex = enumTokens.Length > 0 && (enumTokens[0].Kind is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword) ? 2 : 1;
                if (enumTokens.Length > nameIndex && enumTokens[nameIndex].Kind == SyntaxKind.IdentifierToken)
                {
                    var enumEnd = i + 1;
                    while (enumEnd < lines.Count && !lines[enumEnd].Text.Trim().StartsWith("End Enum", StringComparison.OrdinalIgnoreCase)) enumEnd++;
                    var members = new List<EnumMemberDeclarationSyntax>();
                    for (var memberLine = i + 1; memberLine < enumEnd; memberLine++)
                    {
                        var memberLexer = new Lexer(lines[memberLine].Text + "\n", _baseOffset + lines[memberLine].Start);
                        var memberTokens = memberLexer.Lex().Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
                        AddLexerDiagnostics(memberLexer.Diagnostics);
                        if (memberTokens.Length == 0 || memberTokens[0].Kind != SyntaxKind.IdentifierToken) continue;
                        string? explicitValue = null;
                        if (memberTokens.Length == 1)
                        {
                            members.Add(new EnumMemberDeclarationSyntax(memberTokens[0], null,
                                TextSpan.FromBounds(memberTokens[0].Span.Start, memberTokens[^1].Span.End)));
                            continue;
                        }
                        if (memberTokens.Length >= 3 && memberTokens[1].Kind == SyntaxKind.EqualsToken)
                        {
                            var valueIndex = 2;
                            var negative = memberTokens[valueIndex].Kind == SyntaxKind.MinusToken;
                            if (negative) valueIndex++;
                            if (valueIndex == memberTokens.Length - 1 && memberTokens[valueIndex].Kind == SyntaxKind.NumberToken &&
                                memberTokens[valueIndex].Value is long)
                                explicitValue = (negative ? "-" : string.Empty) + memberTokens[valueIndex].Text;
                        }
                        if (explicitValue is null) continue;
                        members.Add(new EnumMemberDeclarationSyntax(memberTokens[0], explicitValue,
                            TextSpan.FromBounds(memberTokens[0].Span.Start, memberTokens[^1].Span.End)));
                    }
                    var enumEndOffset = enumEnd < lines.Count ? lines[enumEnd].Start + lines[enumEnd].Text.Length : lines[i].Start + lines[i].Text.Length;
                    declarations.Add(new EnumDeclarationSyntax(enumTokens[nameIndex], members,
                        TextSpan.FromBounds(_baseOffset + lines[i].Start, _baseOffset + enumEndOffset)));
                    i = enumEnd < lines.Count ? enumEnd + 1 : enumEnd;
                }
                else i++;
                continue;
            }
            if (TryParseModuleField(line: lines[i], applicationSpan, out var moduleField))
            {
                declarations.Add(moduleField);
                i++;
                continue;
            }
            var match = System.Text.RegularExpressions.Regex.Match(lines[i].Text, @"^\s*(?:Public\s+|Private\s+|Static\s+)*(Sub|Function|Class|Type)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!match.Success)
            {
                var statementEndLine = i;
                while (statementEndLine + 1 < lines.Count && EndsWithNativeContinuation(lines[statementEndLine].Text))
                    statementEndLine++;
                statementEndLine = FindMultilineStatementEndLine(lines, i, statementEndLine);
                var statementStart = lines[i].Start;
                var statementEnd = lines[statementEndLine].Start + lines[statementEndLine].Text.Length;
                var statementParser = new StatementParser(
                    _text[statementStart..statementEnd], _baseOffset + statementStart, _optionBase);
                topLevelStatements.AddRange(statementParser.ParseStatements());
                _diagnostics.AddRange(statementParser.Diagnostics);
                i = statementEndLine + 1;
                continue;
            }
            var end = i + 1;
            var declarationKind = match.Groups[1].Value;
            var terminator = declarationKind.Equals("Class", StringComparison.OrdinalIgnoreCase) ? "End Class"
                : declarationKind.Equals("Type", StringComparison.OrdinalIgnoreCase) ? "End Type"
                : declarationKind.Equals("Function", StringComparison.OrdinalIgnoreCase) ? "End Function" : "End Sub";
            while (end < lines.Count && !lines[end].Text.Trim().StartsWith(terminator, StringComparison.OrdinalIgnoreCase)) end++;
            if (end < lines.Count) end++;
            var startOffset = lines[i].Start;
            // Include the terminator line itself when slicing a declaration.
            // Using the next line's start can omit the final `End Class` when
            // the declaration is followed by a blank line or ends at EOF.
            var endOffset = end > i && end - 1 < lines.Count
                ? lines[end - 1].Start + lines[end - 1].Text.Length
                : _text.Length;
            if (declarationKind.Equals("Class", StringComparison.OrdinalIgnoreCase))
            {
                var classParser = new DeclarationParser(_text[startOffset..endOffset].TrimStart(), _baseOffset + startOffset, optionBase: _optionBase);
                try
                {
                    declarations.Add(classParser.ParseDeclaration());
                    _diagnostics.AddRange(classParser.Diagnostics);
                }
                catch (InvalidOperationException exception)
                {
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", exception.Message, new TextSpan(_baseOffset + startOffset, lines[i].Text.Length)));
                }
                i = Math.Max(end, i + 1);
                continue;
            }
            var parser = new DeclarationParser(_text[startOffset..endOffset].TrimStart(), _baseOffset + startOffset, optionBase: _optionBase);
            try
            {
                declarations.Add(parser.ParseDeclaration());
                _diagnostics.AddRange(parser.Diagnostics);
            }
            catch (InvalidOperationException exception)
            {
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", exception.Message, new TextSpan(_baseOffset + startOffset, lines[i].Text.Length)));
            }
            i = Math.Max(end, i + 1);
        }
        return new CompilationUnitSyntax(declarations, topLevelStatements);
    }

    private int FindMultilineStatementEndLine(IReadOnlyList<SourceLine> lines, int startLine, int initialEndLine)
    {
        var firstLineLexer = new Lexer(lines[startLine].Text, _baseOffset + lines[startLine].Start);
        var firstLineTokens = firstLineLexer.Lex()
            .Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken)
            .ToArray();
        if (!TryGetMultilineBlockStart(firstLineTokens, out var initialBlock))
            return initialEndLine;

        var blocks = new Stack<string>();
        blocks.Push(initialBlock);
        for (var lineIndex = startLine + 1; lineIndex < lines.Count; lineIndex++)
        {
            var lexer = new Lexer(lines[lineIndex].Text, _baseOffset + lines[lineIndex].Start);
            var tokens = lexer.Lex()
                .Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken)
                .ToArray();
            if (TryGetMultilineBlockEnd(tokens, out var ending) && blocks.Peek().Equals(ending, StringComparison.Ordinal))
            {
                blocks.Pop();
                if (blocks.Count == 0)
                    return Math.Max(initialEndLine, lineIndex);
                continue;
            }

            if (TryGetMultilineBlockStart(tokens, out var nestedBlock))
                blocks.Push(nestedBlock);
        }

        return lines.Count - 1;
    }

    private static bool TryGetMultilineBlockStart(IReadOnlyList<SyntaxToken> tokens, out string terminator)
    {
        terminator = string.Empty;
        if (tokens.Count == 0) return false;
        switch (tokens[0].Kind)
        {
            case SyntaxKind.IfKeyword:
                var thenIndex = -1;
                for (var index = 1; index < tokens.Count; index++)
                    if (tokens[index].Kind == SyntaxKind.ThenKeyword) { thenIndex = index; break; }
                if (thenIndex < 0 || tokens.Skip(thenIndex + 1).Any(token => token.Kind != SyntaxKind.ColonToken))
                    return false;
                terminator = "End If";
                return true;
            case SyntaxKind.SelectKeyword when tokens.Count > 1 && tokens[1].Kind == SyntaxKind.CaseKeyword:
                terminator = "End Select";
                return true;
            case SyntaxKind.ForAllKeyword:
                terminator = "End ForAll";
                return true;
            case SyntaxKind.ForKeyword:
                terminator = "Next";
                return true;
            case SyntaxKind.DoKeyword:
                terminator = "Loop";
                return true;
            case SyntaxKind.WhileKeyword:
                terminator = "Wend";
                return true;
            case SyntaxKind.IdentifierToken when tokens[0].Text.Equals("With", StringComparison.OrdinalIgnoreCase):
                terminator = "End With";
                return true;
            default:
                return false;
        }
    }

    private static bool TryGetMultilineBlockEnd(IReadOnlyList<SyntaxToken> tokens, out string terminator)
    {
        terminator = string.Empty;
        if (tokens.Count == 0) return false;
        if (tokens[0].Kind == SyntaxKind.NextKeyword) terminator = "Next";
        else if (tokens[0].Kind == SyntaxKind.LoopKeyword) terminator = "Loop";
        else if (tokens[0].Kind == SyntaxKind.WendKeyword) terminator = "Wend";
        else if (tokens[0].Kind == SyntaxKind.EndKeyword && tokens.Count > 1)
        {
            terminator = tokens[1].Kind switch
            {
                SyntaxKind.IfKeyword => "End If",
                SyntaxKind.SelectKeyword => "End Select",
                SyntaxKind.ForAllKeyword => "End ForAll",
                SyntaxKind.IdentifierToken when tokens[1].Text.Equals("With", StringComparison.OrdinalIgnoreCase) => "End With",
                _ => string.Empty
            };
        }
        return terminator.Length > 0;
    }

    private bool TryParseModuleField(SourceLine line, TextSpan span, out ModuleFieldDeclarationSyntax declaration)
    {
        declaration = null!;
        var lexer = new Lexer(line.Text + "\n", _baseOffset + line.Start);
        var tokens = lexer.Lex().Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
        if (tokens.Length < 2 || tokens[0].Kind is not (SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.DimKeyword) ||
            tokens[1].Kind != SyntaxKind.IdentifierToken ||
            tokens[1].Text.Equals("Sub", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Text.Equals("Function", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Text.Equals("Class", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Text.Equals("Type", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Text.Equals("Enum", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Text.Equals("Property", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Text.Equals("Declare", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Text.Equals("Const", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Text.Equals("Static", StringComparison.OrdinalIgnoreCase))
            return false;

        var fields = new List<ModuleFieldDeclaratorSyntax>();
        var segmentStart = 1;
        var depth = 0;
        for (var index = segmentStart + 1; index <= tokens.Length; index++)
        {
            var atEnd = index == tokens.Length;
            if (!atEnd && (tokens[index].Kind is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken)) depth++;
            else if (!atEnd && (tokens[index].Kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken)) depth = Math.Max(0, depth - 1);
            else if (atEnd || tokens[index].Kind == SyntaxKind.CommaToken && depth == 0)
            {
                if (segmentStart < index && tokens[segmentStart].Kind == SyntaxKind.IdentifierToken)
                {
                    var typeIndex = -1;
                    var isNewInitializer = false;
                    for (var part = segmentStart + 1; part + 1 < index; part++)
                        if (tokens[part].Kind == SyntaxKind.AsKeyword)
                        {
                            var candidate = part + 1;
                            if (tokens[candidate].Kind == SyntaxKind.NewKeyword)
                            {
                                isNewInitializer = true;
                                candidate++;
                            }
                            if (candidate < index && tokens[candidate].Kind == SyntaxKind.IdentifierToken)
                            {
                                typeIndex = candidate;
                                break;
                            }
                        }
                    var arrayOpen = segmentStart + 1 < index && tokens[segmentStart + 1].Kind == SyntaxKind.OpenParenToken
                        ? segmentStart + 1 : -1;
                    var arrayBounds = new List<IReadOnlyList<SyntaxToken>>();
                    var arrayClose = -1;
                    if (arrayOpen >= 0)
                    {
                        var depthInArray = 0;
                        var boundStart = arrayOpen + 1;
                        for (var part = arrayOpen + 1; part < index; part++)
                        {
                            if (tokens[part].Kind == SyntaxKind.OpenParenToken) depthInArray++;
                            else if (tokens[part].Kind == SyntaxKind.CloseParenToken)
                            {
                                if (depthInArray == 0)
                                {
                                    if (boundStart < part) arrayBounds.Add(tokens[boundStart..part]);
                                    arrayClose = part;
                                    break;
                                }
                                depthInArray--;
                            }
                            else if (tokens[part].Kind == SyntaxKind.CommaToken && depthInArray == 0)
                            {
                                arrayBounds.Add(tokens[boundStart..part]);
                                boundStart = part + 1;
                            }
                        }
                    }
                    var initializerTokens = Array.Empty<SyntaxToken>();
                    if (isNewInitializer && typeIndex >= 0)
                        initializerTokens = tokens[(typeIndex + 1)..index];
                    else
                    {
                        var initializerSearchStart = typeIndex >= 0 ? typeIndex + 1 : arrayClose >= 0 ? arrayClose + 1 : segmentStart + 1;
                        var initializerDepth = 0;
                        for (var part = initializerSearchStart; part < index; part++)
                        {
                            if (tokens[part].Kind is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken) initializerDepth++;
                            else if (tokens[part].Kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken) initializerDepth--;
                            else if (tokens[part].Kind == SyntaxKind.EqualsToken && initializerDepth == 0)
                            {
                                initializerTokens = tokens[(part + 1)..index];
                                break;
                            }
                        }
                    }
                    ExpressionSyntax? initializer = null;
                    if (isNewInitializer && typeIndex > 0)
                    {
                        var newExpressionTokens = tokens[(typeIndex - 1)..index];
                        var end = newExpressionTokens[^1].Span.End;
                        var expressionParser = new ExpressionParser([
                            .. newExpressionTokens,
                            new SyntaxToken(SyntaxKind.EndOfFileToken, string.Empty, null, new TextSpan(end, 0))
                        ]);
                        initializer = expressionParser.ParseExpression();
                        _diagnostics.AddRange(expressionParser.Diagnostics);
                    }
                    else if (initializerTokens.Length > 0)
                    {
                        var expressionStart = initializerTokens[0].Span.Start;
                        var expressionEnd = initializerTokens[^1].Span.End;
                        var expressionText = _text[(expressionStart - _baseOffset)..(expressionEnd - _baseOffset)];
                        var expressionParser = new ExpressionParser(expressionText, expressionStart);
                        initializer = expressionParser.ParseExpression();
                        _diagnostics.AddRange(expressionParser.Diagnostics);
                    }
                    var endToken = typeIndex >= 0 ? tokens[typeIndex] : arrayClose >= 0 ? tokens[arrayClose] : tokens[index - 1];
                    if (initializerTokens.Length > 0 || isNewInitializer) endToken = tokens[index - 1];
                    fields.Add(new ModuleFieldDeclaratorSyntax(tokens[segmentStart], typeIndex >= 0 ? tokens[typeIndex] : null,
                        isNewInitializer, arrayOpen >= 0, arrayBounds, initializerTokens, initializer,
                        TextSpan.FromBounds(tokens[segmentStart].Span.Start, endToken.Span.End)));
                }
                segmentStart = index + 1;
            }
        }
        declaration = new ModuleFieldDeclarationSyntax(fields, span);
        return true;
    }

    public SyntaxNode ParseDeclaration()
    {
        var lines = GetLines();
        if (lines.Count == 0)
            throw new InvalidOperationException("Declaration source is empty.");

        var header = ReadLogicalHeader(lines);
        var position = 0;

        SyntaxToken? visibility = null;
        if (Peek(header, position).Kind is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword)
            visibility = header[position++];

        // Module-level Static procedures have the same emitted method shape as
        // ordinary module procedures; consume the declaration modifier here so
        // it does not desynchronize parsing of the following procedure body.
        if (!_classMemberContext && Peek(header, position).Text.Equals("Static", StringComparison.OrdinalIgnoreCase))
            position++;

        return Peek(header, position).Kind switch
        {
            SyntaxKind.SubKeyword => ParseSub(lines, header, ref position, visibility),
            SyntaxKind.FunctionKeyword => ParseFunction(lines, header, ref position, visibility),
            SyntaxKind.ClassKeyword => ParseClass(lines, header, ref position, visibility),
            SyntaxKind.IdentifierToken when Peek(header, position).Text.Equals("Type", StringComparison.OrdinalIgnoreCase) => ParseType(lines, header, ref position, visibility),
            _ => throw new InvalidOperationException("Expected Sub, Function, Class or Type declaration.")
        };
    }

    private TypeDeclarationSyntax ParseType(IReadOnlyList<SourceLine> lines, SyntaxToken[] header, ref int position, SyntaxToken? visibility)
    {
        var typeKeyword = Take(header, ref position, SyntaxKind.IdentifierToken);
        var identifier = Take(header, ref position, SyntaxKind.IdentifierToken);
        var fields = new List<TypeFieldDeclarationSyntax>();
        for (var lineIndex = _headerBodyStartLineIndex; lineIndex < lines.Count; lineIndex++)
        {
            var line = lines[lineIndex];
            if (string.IsNullOrWhiteSpace(line.Text)) continue;
            var lexer = new Lexer(line.Text + "\n", _baseOffset + line.Start);
            var tokens = lexer.Lex().Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
            AddLexerDiagnostics(lexer.Diagnostics);
            if (tokens.Length == 0) continue;
            if (tokens.Length >= 2 && tokens[0].Kind == SyntaxKind.EndKeyword &&
                tokens[1].Kind == SyntaxKind.IdentifierToken && tokens[1].Text.Equals("Type", StringComparison.OrdinalIgnoreCase))
                return new TypeDeclarationSyntax(visibility, typeKeyword, identifier, fields, tokens[0], tokens[1]);

            var fieldPosition = 0;
            SyntaxToken? fieldVisibility = null;
            if (Peek(tokens, fieldPosition).Kind is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword)
                fieldVisibility = tokens[fieldPosition++];
            var fieldName = TakeMemberIdentifier(tokens, ref fieldPosition);
            SyntaxToken? arrayOpenParen = null;
            var bounds = new List<IReadOnlyList<SyntaxToken>>();
            if (Peek(tokens, fieldPosition).Kind == SyntaxKind.OpenParenToken)
            {
                arrayOpenParen = tokens[fieldPosition++];
                var currentBound = new List<SyntaxToken>();
                var depth = 0;
                while (Peek(tokens, fieldPosition).Kind != SyntaxKind.EndOfFileToken)
                {
                    var token = tokens[fieldPosition++];
                    if (token.Kind == SyntaxKind.CloseParenToken && depth == 0)
                    {
                        if (currentBound.Count > 0) bounds.Add(currentBound);
                        break;
                    }
                    if (token.Kind == SyntaxKind.OpenParenToken) depth++;
                    if (token.Kind == SyntaxKind.CloseParenToken) depth--;
                    if (token.Kind == SyntaxKind.CommaToken && depth == 0)
                    {
                        bounds.Add(currentBound);
                        currentBound = [];
                    }
                    else currentBound.Add(token);
                }
            }
            var asKeyword = Take(tokens, ref fieldPosition, SyntaxKind.AsKeyword);
            var fieldType = TakeMemberIdentifier(tokens, ref fieldPosition);
            if (fieldPosition != tokens.Length)
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Unexpected tokens after Type field declaration.", Peek(tokens, fieldPosition).Span));
            fields.Add(new TypeFieldDeclarationSyntax(fieldVisibility, fieldName, arrayOpenParen, bounds, asKeyword, fieldType));
        }

        var eof = new SyntaxToken(SyntaxKind.EndOfFileToken, string.Empty, null, new TextSpan(_baseOffset + _text.Length, 0));
        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", $"Missing End Type for '{identifier.Text}'.", eof.Span,
            [new() { Name = "foundToken", Value = "end-of-file" }, new() { Name = "expectedConstruct", Value = "End Type" }]));
        return new TypeDeclarationSyntax(visibility, typeKeyword, identifier, fields,
            new SyntaxToken(SyntaxKind.EndKeyword, string.Empty, null, eof.Span), eof);
    }

    private ClassDeclarationSyntax ParseClass(IReadOnlyList<SourceLine> lines, SyntaxToken[] header, ref int position, SyntaxToken? visibility)
    {
        var classKeyword = Take(header, ref position, SyntaxKind.ClassKeyword);
        var identifier = Take(header, ref position, SyntaxKind.IdentifierToken);
        SyntaxToken? extendKeyword = null;
        TypeSyntax? baseType = null;
        if (Peek(header, position).Kind == SyntaxKind.ExtendKeyword)
        {
            extendKeyword = header[position++];
            if (Peek(header, position).Kind == SyntaxKind.IdentifierToken)
                baseType = new TypeSyntax(header[position++]);
            else
                Take(header, ref position, SyntaxKind.IdentifierToken);
        }
        var members = new List<SyntaxNode>();
        JsonNameAttributeSyntax? pendingJsonName = null;

        for (var i = _headerBodyStartLineIndex; i < lines.Count; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line.Text))
                continue;

            var lexer = new Lexer(line.Text + "\n", _baseOffset + line.Start);
            var tokens = lexer.Lex().Where(t => t.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
            AddLexerDiagnostics(lexer.Diagnostics);
            if (tokens.Length == 0)
                continue;

            if (tokens.Length >= 2 && tokens[0].Kind == SyntaxKind.EndKeyword && tokens[1].Kind == SyntaxKind.ClassKeyword)
            {
                if (pendingJsonName is not null)
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "[JsonName] must be followed by a class field declaration.", pendingJsonName.Span));
                ValidateIndexedPropertySignatures(members);
                return new ClassDeclarationSyntax(visibility, classKeyword, identifier, extendKeyword, baseType, members, tokens[0], tokens[1]);
            }

            if (tokens[0].Kind == SyntaxKind.OpenBracketToken)
            {
                var isJsonName = tokens.Length > 1 && tokens[1].Kind == SyntaxKind.IdentifierToken &&
                    tokens[1].Text.Equals("JsonName", StringComparison.OrdinalIgnoreCase);
                if (!isJsonName)
                {
                    if (pendingJsonName is not null)
                        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "[JsonName] must be followed by a class field declaration.", pendingJsonName.Span));
                    pendingJsonName = null;
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Unsupported class field attribute.", tokens[0].Span));
                    continue;
                }
                if (TryParseJsonNameAttribute(tokens, out var attribute, out var message))
                {
                    pendingJsonName = attribute;
                    if (attribute.Name.Value is not string name || string.IsNullOrWhiteSpace(name))
                        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "[JsonName] requires a non-empty JSON property name.", attribute.Name.Span));
                }
                else
                {
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", message ?? "Invalid class field attribute.", tokens[0].Span));
                    pendingJsonName = null;
                }
                continue;
            }

            if (pendingJsonName is not null &&
                !(tokens[0].Kind is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword) &&
                tokens[0].Kind is SyntaxKind.IdentifierToken &&
                tokens[0].Text.Equals("Static", StringComparison.OrdinalIgnoreCase))
            {
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "[JsonName] must be followed by a class field declaration.", pendingJsonName.Span));
                pendingJsonName = null;
            }

            var memberPosition = 0;
            if (Peek(tokens, memberPosition).Kind == SyntaxKind.IdentifierToken &&
                Peek(tokens, memberPosition).Text.Equals("Const", StringComparison.OrdinalIgnoreCase))
            {
                if (pendingJsonName is not null)
                {
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "[JsonName] must be followed by a class field declaration.", pendingJsonName.Span));
                    pendingJsonName = null;
                }
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Constants are not supported as class members.", Peek(tokens, memberPosition).Span));
                continue;
            }

            if (Peek(tokens, memberPosition).Kind == SyntaxKind.IdentifierToken &&
                Peek(tokens, memberPosition).Text.Equals("Static", StringComparison.OrdinalIgnoreCase))
            {
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Static class members are not supported.", Peek(tokens, memberPosition).Span));
                var staticTarget = Peek(tokens, memberPosition + 1).Kind;
                if (staticTarget is SyntaxKind.SubKeyword or SyntaxKind.FunctionKeyword or SyntaxKind.PropertyKeyword)
                {
                    var staticEnd = FindDeclarationEnd(lines, i + 1, staticTarget);
                    i = staticEnd;
                }
                continue;
            }

            SyntaxToken? memberVisibility = null;
            if (Peek(tokens, memberPosition).Kind is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword)
                memberVisibility = tokens[memberPosition++];

            if (Peek(tokens, memberPosition).Kind == SyntaxKind.ClassKeyword)
            {
                if (pendingJsonName is not null)
                {
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "[JsonName] must be followed by a class field declaration.", pendingJsonName.Span));
                    pendingJsonName = null;
                }
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Nested class declarations are not allowed.", Peek(tokens, memberPosition).Span));
                var nestedEnd = FindDeclarationEnd(lines, i + 1, SyntaxKind.ClassKeyword);
                i = nestedEnd;
                continue;
            }

            if (Peek(tokens, memberPosition).Kind is SyntaxKind.SubKeyword or SyntaxKind.FunctionKeyword or SyntaxKind.PropertyKeyword)
            {
                if (pendingJsonName is not null)
                {
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "[JsonName] must be followed by a class field declaration.", pendingJsonName.Span));
                    pendingJsonName = null;
                }
                var memberStart = line.Start;
                var targetKind = Peek(tokens, memberPosition).Kind;
                var endLine = FindDeclarationEnd(lines, i + 1, targetKind);
                var memberEnd = endLine < lines.Count
                    ? lines[endLine].Start + lines[endLine].Text.Length
                    : _text.Length;
                var memberText = _text.Substring(memberStart, memberEnd - memberStart);
                var parser = new DeclarationParser(memberText, _baseOffset + memberStart, classMemberContext: true, classHasBase: baseType is not null, optionBase: _optionBase);
                members.Add(targetKind == SyntaxKind.PropertyKeyword
                    ? parser.ParseProperty(lines: parser.GetLines())
                    : parser.ParseDeclaration());
                _diagnostics.AddRange(parser.Diagnostics);
                i = endLine;
                continue;
            }

            var fieldIdentifier = Take(tokens, ref memberPosition, SyntaxKind.IdentifierToken);
            SyntaxToken? fieldArrayOpenParen = null;
            var fieldArrayRank = 0;
            if (Peek(tokens, memberPosition).Kind == SyntaxKind.OpenParenToken)
            {
                fieldArrayOpenParen = tokens[memberPosition++];
                fieldArrayRank = 1;
                while (Peek(tokens, memberPosition).Kind == SyntaxKind.CommaToken)
                {
                    memberPosition++;
                    fieldArrayRank++;
                }
                Take(tokens, ref memberPosition, SyntaxKind.CloseParenToken);
            }
            var asKeyword = Take(tokens, ref memberPosition, SyntaxKind.AsKeyword);
            var type = new TypeSyntax(Take(tokens, ref memberPosition, SyntaxKind.IdentifierToken));
            members.Add(new FieldDeclarationSyntax(memberVisibility, fieldIdentifier, fieldArrayOpenParen, fieldArrayRank, asKeyword, type, pendingJsonName));
            pendingJsonName = null;

            if (Peek(tokens, memberPosition).Kind != SyntaxKind.EndOfFileToken)
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Class fields must use one declaration per line and cannot have an initializer.", Peek(tokens, memberPosition).Span));
        }

        var end = _baseOffset + _text.Length;
        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Expected 'End Class' to close declaration.", new TextSpan(end, 0)));
        return new ClassDeclarationSyntax(visibility, classKeyword, identifier, extendKeyword, baseType, members,
            new SyntaxToken(SyntaxKind.EndKeyword, string.Empty, null, new TextSpan(end, 0)),
            new SyntaxToken(SyntaxKind.ClassKeyword, string.Empty, null, new TextSpan(end, 0)));
    }

    private static bool TryParseJsonNameAttribute(SyntaxToken[] tokens, out JsonNameAttributeSyntax attribute, out string? message)
    {
        attribute = null!;
        message = null;
        if (tokens.Length != 6 || tokens[1].Kind != SyntaxKind.IdentifierToken ||
            !tokens[1].Text.Equals("JsonName", StringComparison.OrdinalIgnoreCase) ||
            tokens[2].Kind != SyntaxKind.OpenParenToken || tokens[3].Kind != SyntaxKind.StringToken ||
            tokens[4].Kind != SyntaxKind.CloseParenToken || tokens[5].Kind != SyntaxKind.CloseBracketToken)
        {
            message = "Expected [JsonName(\"property-name\")] before a class field.";
            return false;
        }
        attribute = new JsonNameAttributeSyntax(tokens[0], tokens[1], tokens[2], tokens[3], tokens[4], tokens[5]);
        return true;
    }

    private void ValidateIndexedPropertySignatures(IReadOnlyList<SyntaxNode> members)
    {
        foreach (var group in members.OfType<PropertyDeclarationSyntax>().GroupBy(p => p.Identifier.Text, StringComparer.OrdinalIgnoreCase))
        {
            var getter = group.FirstOrDefault(p => p.IsGetter);
            if (getter is null || getter.Parameters.Count == 0)
                continue;

            foreach (var setter in group.Where(p => p.IsSetter))
            {
                var setterIndexCount = Math.Max(0, setter.Parameters.Count - 1);
                var compatible = setter.Parameters.Count > 0 && setterIndexCount == getter.Parameters.Count;
                if (compatible)
                {
                    for (var i = 0; i < getter.Parameters.Count; i++)
                    {
                        var getterType = getter.Parameters[i].Type?.Identifier.Text ?? "Variant";
                        var setterType = setter.Parameters[i].Type?.Identifier.Text ?? "Variant";
                        if (!getterType.Equals(setterType, StringComparison.OrdinalIgnoreCase) || getter.Parameters[i].IsByRef != setter.Parameters[i].IsByRef)
                        {
                            compatible = false;
                            break;
                        }
                    }
                }

                if (!compatible)
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", $"Indexed property '{group.Key}' accessors must use compatible index parameter signatures.", setter.Identifier.Span));
            }
        }
    }

    private PropertyDeclarationSyntax ParseProperty(IReadOnlyList<SourceLine> lines)
    {
        var header = ReadLogicalHeader(lines);
        var position = 0;
        SyntaxToken? visibility = null;
        if (Peek(header, position).Kind is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword)
            visibility = header[position++];
        var propertyKeyword = Take(header, ref position, SyntaxKind.PropertyKeyword);
        var accessor = Peek(header, position).Kind is SyntaxKind.GetKeyword or SyntaxKind.LetKeyword or SyntaxKind.SetKeyword
            ? header[position++]
            : Take(header, ref position, SyntaxKind.GetKeyword);
        var identifier = Take(header, ref position, SyntaxKind.IdentifierToken);
        SyntaxToken? openParen = null;
        SyntaxToken? closeParen = null;
        var parameters = new List<ParameterSyntax>();
        var commas = new List<SyntaxToken>();
        if (Peek(header, position).Kind == SyntaxKind.OpenParenToken)
        {
            var parsed = ParseParameters(header, ref position);
            openParen = parsed.OpenParen;
            parameters = parsed.Parameters;
            commas = parsed.Commas;
            closeParen = parsed.CloseParen;
        }
        SyntaxToken? asKeyword = null;
        TypeSyntax? type = null;
        if (Peek(header, position).Kind == SyntaxKind.AsKeyword)
        {
            asKeyword = header[position++];
            type = new TypeSyntax(Take(header, ref position, SyntaxKind.IdentifierToken));
        }
        var (statements, endKeyword, endTarget) = ParseBody(lines, SyntaxKind.PropertyKeyword, "Property");
        return new PropertyDeclarationSyntax(visibility, propertyKeyword, accessor, identifier, openParen, parameters, commas, closeParen, asKeyword, type, statements, endKeyword, endTarget);
    }

    private static int FindDeclarationEnd(IReadOnlyList<SourceLine> lines, int start, SyntaxKind targetKind)
    {
        for (var i = start; i < lines.Count; i++)
        {
            var lexer = new Lexer(lines[i].Text);
            var tokens = lexer.Lex().Where(t => t.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
            if (tokens.Length >= 2 && tokens[0].Kind == SyntaxKind.EndKeyword && tokens[1].Kind == targetKind)
                return i;
        }
        return lines.Count;
    }

    private SyntaxNode ParseSub(IReadOnlyList<SourceLine> lines, SyntaxToken[] header, ref int position, SyntaxToken? visibility)
    {
        var subKeyword = Take(header, ref position, SyntaxKind.SubKeyword);
        var hasNewName = Peek(header, position).Kind == SyntaxKind.NewKeyword;
        var isConstructor = _classMemberContext && hasNewName;
        var identifier = hasNewName
            ? header[position++]
            : TakeMemberIdentifier(header, ref position);
        var (openParen, parameters, commas, closeParen) = ParseParameters(header, ref position);
        var (statements, endKeyword, endTarget) = ParseBody(lines, SyntaxKind.SubKeyword, "Sub");

        if (isConstructor)
            return new ConstructorDeclarationSyntax(visibility, subKeyword, identifier, openParen, parameters, commas, closeParen, statements, endKeyword, endTarget);

        if (_classMemberContext && identifier.Text.Equals("Delete", StringComparison.OrdinalIgnoreCase))
        {
            if (parameters.Count != 0)
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Sub Delete cannot have parameters.", parameters[0].Span));
            return new DestructorDeclarationSyntax(visibility, subKeyword, identifier, openParen, closeParen, statements, endKeyword, endTarget);
        }

        return new SubDeclarationSyntax(visibility, subKeyword, identifier, openParen, parameters, commas, closeParen, statements, endKeyword, endTarget);
    }

    private FunctionDeclarationSyntax ParseFunction(IReadOnlyList<SourceLine> lines, SyntaxToken[] header, ref int position, SyntaxToken? visibility)
    {
        var functionKeyword = Take(header, ref position, SyntaxKind.FunctionKeyword);
        var identifier = TakeMemberIdentifier(header, ref position);
        var (openParen, parameters, commas, closeParen) = ParseParameters(header, ref position);

        SyntaxToken? asKeyword = null;
        TypeSyntax? returnType = null;
        if (Peek(header, position).Kind == SyntaxKind.AsKeyword)
        {
            asKeyword = header[position++];
            returnType = new TypeSyntax(Take(header, ref position, SyntaxKind.IdentifierToken));
        }

        var (statements, endKeyword, endTarget) = ParseBody(lines, SyntaxKind.FunctionKeyword, "Function");
        return new FunctionDeclarationSyntax(visibility, functionKeyword, identifier, openParen, parameters, commas, closeParen, asKeyword, returnType, statements, endKeyword, endTarget);
    }

    private (SyntaxToken OpenParen, List<ParameterSyntax> Parameters, List<SyntaxToken> Commas, SyntaxToken CloseParen) ParseParameters(SyntaxToken[] tokens, ref int position)
    {
        var openParen = Take(tokens, ref position, SyntaxKind.OpenParenToken);
        var parameters = new List<ParameterSyntax>();
        var commas = new List<SyntaxToken>();

        while (Peek(tokens, position).Kind is not SyntaxKind.CloseParenToken and not SyntaxKind.EndOfFileToken)
        {
            var attributes = new List<ParameterAttributeSyntax>();
            while (Peek(tokens, position).Kind == SyntaxKind.OpenBracketToken)
            {
                var openBracket = tokens[position++];
                var name = Take(tokens, ref position, SyntaxKind.IdentifierToken);
                if (!ParameterBindingAttributeNames.Contains(name.Text))
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", $"Unsupported parameter attribute '{name.Text}'.", name.Span));
                SyntaxToken? colon = null;
                SyntaxToken? value = null;
                if (Peek(tokens, position).Kind == SyntaxKind.ColonToken)
                {
                    colon = tokens[position++];
                    value = Take(tokens, ref position, SyntaxKind.StringToken);
                }
                var closeBracket = Take(tokens, ref position, SyntaxKind.CloseBracketToken);
                attributes.Add(new ParameterAttributeSyntax(openBracket, name, colon, value, closeBracket));
            }
            SyntaxToken? optionalKeyword = null;
            if (Peek(tokens, position).Text.Equals("Optional", StringComparison.OrdinalIgnoreCase))
                optionalKeyword = tokens[position++];
            SyntaxToken? modifier = null;
            if (Peek(tokens, position).Kind is SyntaxKind.ByRefKeyword or SyntaxKind.ByValKeyword)
                modifier = tokens[position++];

            if (modifier is not null && Peek(tokens, position).Kind is SyntaxKind.ByRefKeyword or SyntaxKind.ByValKeyword)
            {
                var start = modifier.Span.Start;
                var endPosition = position;
                var nesting = 0;
                while (Peek(tokens, endPosition).Kind != SyntaxKind.EndOfFileToken)
                {
                    var kind = Peek(tokens, endPosition).Kind;
                    if (nesting == 0 && kind is SyntaxKind.CommaToken or SyntaxKind.CloseParenToken)
                        break;
                    if (kind is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken) nesting++;
                    if (kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken) nesting--;
                    endPosition++;
                }

                var end = endPosition > position ? tokens[endPosition - 1].Span.End : Peek(tokens, position).Span.End;
                var sourceStart = Math.Clamp(start - _baseOffset, 0, _text.Length);
                var sourceEnd = Math.Clamp(end - _baseOffset, sourceStart, _text.Length);
                var foundToken = _text[sourceStart..sourceEnd];
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Unsupported parameter declaration: " + foundToken,
                    TextSpan.FromBounds(start, end),
                    [new() { Name = "foundToken", Value = foundToken },
                     new() { Name = "expectedConstruct", Value = "parameter declaration" }]));
                position = endPosition;
                if (Peek(tokens, position).Kind == SyntaxKind.CommaToken)
                {
                    commas.Add(tokens[position++]);
                    continue;
                }
                break;
            }

            var identifier = TakeMemberIdentifier(tokens, ref position);
            SyntaxToken? arrayOpen = null;
            SyntaxToken? arrayClose = null;
            var arrayCommas = new List<SyntaxToken>();
            if (Peek(tokens, position).Kind == SyntaxKind.OpenParenToken)
            {
                arrayOpen = tokens[position++];
                while (Peek(tokens, position).Kind == SyntaxKind.CommaToken)
                    arrayCommas.Add(tokens[position++]);
                arrayClose = Take(tokens, ref position, SyntaxKind.CloseParenToken);
                if (arrayCommas.Count >= 8)
                    _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Array parameters support one to eight dimensions.", arrayOpen.Span));
            }
            SyntaxToken? listKeyword = null;
            if (Peek(tokens, position).Text.Equals("List", StringComparison.OrdinalIgnoreCase))
                listKeyword = tokens[position++];
            if (arrayOpen is not null && listKeyword is not null)
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "A parameter cannot be both an array and a List.", listKeyword.Span));
            SyntaxToken? asKeyword = null;
            TypeSyntax? type = null;
            if (Peek(tokens, position).Kind == SyntaxKind.AsKeyword)
            {
                asKeyword = tokens[position++];
                type = new TypeSyntax(Take(tokens, ref position, SyntaxKind.IdentifierToken));
            }

            SyntaxToken? equalsToken = null;
            ExpressionSyntax? defaultValue = null;
            if (Peek(tokens, position).Kind == SyntaxKind.EqualsToken)
            {
                equalsToken = tokens[position++];
                var start = position;
                var depth = 0;
                // A comma inside a nested expression is not a parameter separator.
                while (Peek(tokens, position).Kind != SyntaxKind.EndOfFileToken)
                {
                    var kind = Peek(tokens, position).Kind;
                    if (depth == 0 && kind is SyntaxKind.CommaToken or SyntaxKind.CloseParenToken) break;
                    if (kind is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken) depth++;
                    if (kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken) depth--;
                    position++;
                }
                var end = Peek(tokens, position).Span.Start;
                var expressionTokens = tokens[start..position].Append(new SyntaxToken(SyntaxKind.EndOfFileToken, "", null, new TextSpan(end, 0)));
                var parser = new ExpressionParser(expressionTokens);
                defaultValue = parser.ParseExpression();
                _diagnostics.AddRange(parser.Diagnostics);
            }
            parameters.Add(new ParameterSyntax(modifier, identifier, asKeyword, type, optionalKeyword, equalsToken, defaultValue, listKeyword,
                arrayOpen, arrayCommas, arrayClose) { Attributes = attributes });
            if (Peek(tokens, position).Kind != SyntaxKind.CommaToken)
                break;
            commas.Add(tokens[position++]);
        }

        var closeParen = Take(tokens, ref position, SyntaxKind.CloseParenToken);
        return (openParen, parameters, commas, closeParen);
    }

    private (List<StatementSyntax> Statements, SyntaxToken EndKeyword, SyntaxToken EndTarget) ParseBody(IReadOnlyList<SourceLine> lines, SyntaxKind targetKind, string targetName)
    {
        var bodyStart = _headerBodyStartOffset;
        var bodyText = _text[bodyStart..];
        var bodyLexer = new Lexer(bodyText, _baseOffset + bodyStart);
        var bodyTokens = bodyLexer.Lex();
        AddLexerDiagnostics(bodyLexer.Diagnostics);
        var lineTokens = new List<SyntaxToken>();
        var lineStart = bodyStart;
        foreach (var token in bodyTokens)
        {
            if (token.Kind is SyntaxKind.NewLineToken or SyntaxKind.EndOfFileToken)
            {
                if (lineTokens.Count >= 2 && lineTokens[0].Kind == SyntaxKind.EndKeyword && lineTokens[1].Kind == targetKind)
                {
                    var bodyLength = Math.Max(0, lineStart - bodyStart);
                    var parsedBody = _text.Substring(bodyStart, bodyLength);
                    var parser = new StatementParser(parsedBody, _baseOffset + bodyStart, _optionBase);
                    var statements = parser.ParseStatements().ToList();
                    _diagnostics.AddRange(parser.Diagnostics);
                    ValidateClassReferenceContext(parsedBody, _baseOffset + bodyStart);
                    return (statements, lineTokens[0], lineTokens[1]);
                }
                lineTokens.Clear();
                lineStart = token.Span.End - _baseOffset;
                if (token.Kind == SyntaxKind.EndOfFileToken) break;
                continue;
            }
            lineTokens.Add(token);
        }

        var end = _baseOffset + _text.Length;
        var header = lines.FirstOrDefault()?.Text ?? string.Empty;
        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Missing procedure terminator.",
            new TextSpan(_baseOffset, header.Length),
            [new() { Name = "foundToken", Value = "end-of-file" },
             new() { Name = "expectedConstruct", Value = targetName is "Sub" or "Function" ? "End Sub or End Function" : "End " + targetName }]));

        var bodyStartAtEof = _headerBodyStartOffset;
        var bodyParser = new StatementParser(_text.Substring(bodyStartAtEof), _baseOffset + bodyStartAtEof, _optionBase);
        var bodyStatements = bodyParser.ParseStatements().ToList();
        _diagnostics.AddRange(bodyParser.Diagnostics);
        ValidateClassReferenceContext(_text.Substring(bodyStartAtEof), _baseOffset + bodyStartAtEof);

        return (bodyStatements,
            new SyntaxToken(SyntaxKind.EndKeyword, string.Empty, null, new TextSpan(end, 0)),
            new SyntaxToken(targetKind, string.Empty, null, new TextSpan(end, 0)));
    }

    private SyntaxToken[] ReadLogicalHeader(IReadOnlyList<SourceLine> lines)
    {
        var lexer = new Lexer(_text, _baseOffset);
        var tokens = new List<SyntaxToken>();
        while (true)
        {
            var token = lexer.NextToken();
            if (token.Kind == SyntaxKind.NewLineToken)
            {
                _headerBodyStartOffset = token.Span.End - _baseOffset;
                _headerBodyStartLineIndex = Enumerable.Range(0, lines.Count)
                    .FirstOrDefault(index => lines[index].Start >= _headerBodyStartOffset, lines.Count);
                break;
            }
            if (token.Kind == SyntaxKind.EndOfFileToken)
            {
                _headerBodyStartOffset = _text.Length;
                _headerBodyStartLineIndex = lines.Count;
                break;
            }
            tokens.Add(token);
        }
        AddLexerDiagnostics(lexer.Diagnostics);
        return tokens.ToArray();
    }

    private void ValidateClassReferenceContext(string bodyText, int bodyOffset)
    {
        var lexer = new Lexer(bodyText, bodyOffset);
        SyntaxKind? previous = null;
        var tokens = lexer.Lex().ToArray();
        var localNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i + 1 < tokens.Length; i++)
        {
            if (tokens[i].Kind == SyntaxKind.DimKeyword &&
                tokens[i + 1].Kind is SyntaxKind.IdentifierToken or SyntaxKind.ParentKeyword or SyntaxKind.MeKeyword)
                localNames.Add(tokens[i + 1].Text);
        }

        foreach (var token in tokens)
        {
            // After a dot these tokens name members (for example XML Parent),
            // not the class-instance Me/Parent reference expressions.
            if (previous == SyntaxKind.DotToken)
            {
                previous = token.Kind;
                continue;
            }
            if (token.Kind == SyntaxKind.MeKeyword && !_classMemberContext)
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "'Me' is only valid inside class instance members.", token.Span));
            else if (token.Kind == SyntaxKind.ParentKeyword
                && !localNames.Contains(token.Text)
                && previous is not (SyntaxKind.DimKeyword or SyntaxKind.ForKeyword or SyntaxKind.ForAllKeyword)
                && (!_classMemberContext || !_classHasBase))
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "'Parent' requires the current class to Extend a base class.", token.Span));
            previous = token.Kind;
        }
    }

    private void AddLexerDiagnostics(IEnumerable<LexerDiagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
            _diagnostics.Add(new SyntaxDiagnostic(diagnostic.Code, diagnostic.Message, diagnostic.Span, diagnostic.Properties));
    }

    private SyntaxToken TakeMemberIdentifier(SyntaxToken[] tokens, ref int position)
    {
        var token = Peek(tokens, position);
        if (token.Kind == SyntaxKind.IdentifierToken || ExpressionParserContextual(token.Kind))
            return new SyntaxToken(SyntaxKind.IdentifierToken, tokens[position++].Text, tokens[position - 1].Value, token.Span);
        return Take(tokens, ref position, SyntaxKind.IdentifierToken);
    }

    private static bool ExpressionParserContextual(SyntaxKind kind) => kind is
        SyntaxKind.AppendKeyword or SyntaxKind.SetKeyword or SyntaxKind.GetKeyword or
        SyntaxKind.OpenKeyword or SyntaxKind.CloseKeyword or SyntaxKind.CallKeyword or
        SyntaxKind.OutputKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.PublicKeyword;

    private SyntaxToken Take(SyntaxToken[] tokens, ref int position, SyntaxKind expected)
    {
        var current = Peek(tokens, position);
        if (current.Kind == expected)
        {
            position++;
            return current;
        }

        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", $"Expected {expected} but found {current.Kind}.", current.Span));
        return new SyntaxToken(expected, string.Empty, null, new TextSpan(current.Span.Start, 0));
    }

    private SyntaxToken Peek(SyntaxToken[] tokens, int position) =>
        position < tokens.Length
            ? tokens[position]
            : new SyntaxToken(SyntaxKind.EndOfFileToken, string.Empty, null, new TextSpan(_baseOffset + _text.Length, 0));

    private List<SourceLine> GetLines()
    {
        var result = new List<SourceLine>();
        var start = 0;
        for (var i = 0; i <= _text.Length; i++)
        {
            if (i != _text.Length && _text[i] != '\n')
                continue;

            var length = i - start;
            if (length > 0 && _text[start + length - 1] == '\r')
                length--;
            result.Add(new SourceLine(start, _text.Substring(start, length)));
            start = i + 1;
        }
        return result;
    }

    private static bool EndsWithNativeContinuation(string line)
    {
        var inString = false;
        var codeEnd = line.Length;
        for (var index = 0; index < line.Length; index++)
        {
            if (line[index] == '"')
            {
                if (inString && index + 1 < line.Length && line[index + 1] == '"') { index++; continue; }
                inString = !inString;
            }
            else if (!inString && line[index] == '\'')
            {
                codeEnd = index;
                break;
            }
        }
        return line[..codeEnd].TrimEnd().EndsWith("_", StringComparison.Ordinal);
    }

    private sealed record SourceLine(int Start, string Text);
}
