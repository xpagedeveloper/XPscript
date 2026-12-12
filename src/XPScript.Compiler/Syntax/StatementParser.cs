namespace XPScript.Compiler.Syntax;

public sealed class StatementParser
{
    private readonly SyntaxToken[] _tokens;
    private readonly int _optionBase;
    private readonly List<SyntaxDiagnostic> _diagnostics = [];
    private int _position;

    public StatementParser(string text, int baseOffset = 0, int optionBase = 0)
    {
        _optionBase = optionBase;
        var lexer = new Lexer(text, baseOffset);
        _tokens = lexer.Lex().ToArray();
        foreach (var diagnostic in lexer.Diagnostics)
            _diagnostics.Add(new SyntaxDiagnostic(diagnostic.Code, diagnostic.Message, diagnostic.Span));
    }

    public IReadOnlyList<SyntaxDiagnostic> Diagnostics => _diagnostics;

    public StatementSyntax ParseStatement()
    {
        var statement = ParseCurrentStatement();

        if (Current.Kind is SyntaxKind.NewLineToken or SyntaxKind.ColonToken)
            NextToken();

        if (Current.Kind != SyntaxKind.EndOfFileToken)
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                $"Unexpected token {Current.Kind} after statement.",
                Current.Span));

        return statement;
    }

    internal IReadOnlyList<StatementSyntax> ParseStatements()
    {
        var statements = new List<StatementSyntax>();
        while (Current.Kind != SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind is SyntaxKind.NewLineToken or SyntaxKind.ColonToken)
            {
                var separator = NextToken();
                if (separator.Kind == SyntaxKind.ColonToken)
                    ReportEmptyColonStatement(separator);
                continue;
            }

            var parsedStatements = ParseCurrentStatements();
            statements.AddRange(parsedStatements);
            if (parsedStatements.LastOrDefault() is not LabelStatementSyntax)
                RecoverToStatementBoundary();
        }

        return statements;
    }

    private StatementSyntax ParseCurrentStatement()
    {
        if (TryParseIncrementStatement(out var increment))
            return increment;

        if (Current.Kind == SyntaxKind.EndKeyword && PeekKind(1) == SyntaxKind.SelectKeyword)
        {
            var end = NextToken();
            var select = NextToken();
            var span = TextSpan.FromBounds(end.Span.Start, select.Span.End);
            _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Unexpected End Select.", span,
                [new() { Name = "foundToken", Value = "End Select" },
                 new() { Name = "expectedConstruct", Value = "Select Case statement" }]));
            return new ExpressionStatementSyntax(new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, "EndSelect", null, span)));
        }
        if (Current.Kind == SyntaxKind.EndKeyword && PeekKind(1) == SyntaxKind.IdentifierToken &&
            _tokens[Math.Min(_position + 1, _tokens.Length - 1)].Text.Equals("With", StringComparison.OrdinalIgnoreCase))
        {
            var end = NextToken();
            var with = NextToken();
            var span = TextSpan.FromBounds(end.Span.Start, with.Span.End);
            _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Unexpected End With.", span,
                [new() { Name = "foundToken", Value = "End With" },
                 new() { Name = "expectedConstruct", Value = "With statement" }]));
            return new ExpressionStatementSyntax(new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, "EndWith", null, span)));
        }

        if (IsIdentifier("Const"))
        {
            var start = Current.Span.Start;
            NextToken();
            var name = Match(SyntaxKind.IdentifierToken);
            string? typeName = null;
            if (Current.Kind == SyntaxKind.AsKeyword)
            {
                NextToken();
                typeName = Match(SyntaxKind.IdentifierToken).Text;
            }
            Match(SyntaxKind.EqualsToken);
            var value = Current;
            NextToken();
            while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken)
                NextToken();
            var end = Current.Span.Start;
            return new ConstStatementSyntax(name.Text, typeName, value, new TextSpan(start, end - start));
        }
        if (Current.Kind is SyntaxKind.GoToKeyword or SyntaxKind.GoSubKeyword)
        {
            var keyword = NextToken();
            var target = Match(SyntaxKind.IdentifierToken);
            return new GoToStatementSyntax(keyword, target);
        }
        if (Current.Kind == SyntaxKind.IdentifierToken && PeekKind(1) == SyntaxKind.ColonToken)
        {
            var identifier = NextToken();
            var colon = Match(SyntaxKind.ColonToken);
            return new LabelStatementSyntax(identifier, colon);
        }
        if (Current.Kind == SyntaxKind.ClassKeyword)
        {
            var classKeyword = NextToken();
            _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Class declarations are not allowed inside procedures.", classKeyword.Span));
            return new ExpressionStatementSyntax(new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, classKeyword.Text, classKeyword.Value, classKeyword.Span)));
        }
        if (IsIdentifier("With"))
            return ParseWithStatement();
        if (Current.Kind == SyntaxKind.IfKeyword)
            return ParseIfStatement();
        if (Current.Kind == SyntaxKind.SetKeyword)
            return ParseSetStatement();
        if (Current.Kind == SyntaxKind.DimKeyword ||
            Current.Kind == SyntaxKind.IdentifierToken && Current.Text.Equals("Static", StringComparison.OrdinalIgnoreCase))
            return ParseDimStatement();
        if (IsIdentifier("ReDim"))
            return ParseReDimStatement();
        if (Current.Kind == SyntaxKind.WhileKeyword)
            return ParseWhileStatement();
        if (Current.Kind == SyntaxKind.ForKeyword)
            return ParseForStatement();
        if (Current.Kind == SyntaxKind.ForAllKeyword)
            return ParseForAllStatement();
        if (Current.Kind == SyntaxKind.DoKeyword)
            return ParseDoStatement();
        if (Current.Kind == SyntaxKind.SelectKeyword)
            return ParseSelectStatement();
        if (Current.Kind == SyntaxKind.CallKeyword)
            return ParseCallStatement();
        if (Current.Kind == SyntaxKind.OpenKeyword)
            return ParseOpenStatement();
        if (Current.Kind == SyntaxKind.CloseKeyword)
            return ParseCloseStatement();
        if ((IsIdentifier("Print") || IsIdentifier("Write")) && PeekKind(1) == SyntaxKind.HashToken)
            return ParseFileOutputStatement();
        if (IsIdentifier("Print"))
            return ParseRuntimeFileStatement();
        if (IsIdentifier("Randomize") || IsIdentifier("Beep"))
            return ParseRuntimeFileStatement();
        if (IsIdentifier("Reset"))
            return ParseRuntimeFileStatement();
        if (IsIdentifier("WriteFile") || IsIdentifier("AppendFile") || IsIdentifier("WriteLines") || IsIdentifier("WriteBytes"))
            return ParseRuntimeFileStatement();
        if (Current.Kind == SyntaxKind.InputKeyword && PeekKind(1) == SyntaxKind.HashToken)
            return ParseFileInputStatement();
        if (IsIdentifier("Line") && PeekKind(1) == SyntaxKind.InputKeyword && PeekKind(2) == SyntaxKind.HashToken)
            return ParseFileInputStatement();
        if (IsIdentifier("Seek") && PeekKind(1) == SyntaxKind.HashToken)
            return ParseSeekStatement();
        if (IsIdentifier("Put") || Current.Kind == SyntaxKind.GetKeyword)
            return ParseBinaryFileStatement();
        if (IsIdentifier("Lock") || IsIdentifier("Unlock"))
            return ParseFileLockStatement();
        if (IsRuntimeFileCommand(Current))
            return ParseRuntimeFileStatement();
        if (IsIdentifier("Name") && FindTopLevelEqualsIndex(_position) < 0)
            return ParseRenameFileStatement();
        if (Current.Kind == SyntaxKind.OnKeyword && PeekKind(1) == SyntaxKind.EventKeyword)
            return ParseOnEventStatement();
        if (Current.Kind == SyntaxKind.OnKeyword)
            return ParseOnErrorStatement();
        if (Current.Kind == SyntaxKind.ResumeKeyword)
            return ParseResumeStatement();
        if (Current.Kind == SyntaxKind.ErrorKeyword)
            return ParseErrorStatement();
        if (Current.Kind == SyntaxKind.ReturnKeyword)
            return ParseReturnStatement();
        if (Current.Kind == SyntaxKind.ExitKeyword)
            return ParseExitStatement();
        if (IsIdentifier("Delete"))
        {
            var deleteKeyword = NextToken();
            var argument = ParseExpressionUntilLineEnd();
            var open = new SyntaxToken(SyntaxKind.OpenParenToken, "(", null, new TextSpan(deleteKeyword.Span.End, 0));
            var close = new SyntaxToken(SyntaxKind.CloseParenToken, ")", null, new TextSpan(argument.Span.End, 0));
            var target = new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, "Delete", null, deleteKeyword.Span));
            return new ExpressionStatementSyntax(new CallExpressionSyntax(target, open, [argument], [], close));
        }

        // LotusScript/VB-compatible statement calls may omit parentheses for
        // single-argument statement calls (for example `MsgBox "message"`
        // and `Sleep 1`). Keep this in the syntax parser so the AST path does
        // not need a text-rewrite compatibility pass.
        if (IsIdentifier("MsgBox") || IsIdentifier("InputBox") || IsIdentifier("Sleep"))
        {
            var nameToken = NextToken();
            var argument = ParseExpressionUntilLineEnd();
            var open = new SyntaxToken(SyntaxKind.OpenParenToken, "(", null, new TextSpan(nameToken.Span.End, 0));
            var close = new SyntaxToken(SyntaxKind.CloseParenToken, ")", null, new TextSpan(argument.Span.End, 0));
            var target = new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, nameToken.Text, null, nameToken.Span));
            return new ExpressionStatementSyntax(new CallExpressionSyntax(target, open, [argument], [], close));
        }

        var equalsIndex = FindTopLevelEqualsIndex(_position);
        return equalsIndex >= 0
            ? ParseAssignmentStatement(equalsIndex)
            : ParseExpressionStatement();
    }

    private IReadOnlyList<StatementSyntax> ParseCurrentStatements() =>
        Current.Kind == SyntaxKind.DimKeyword ||
        Current.Kind == SyntaxKind.IdentifierToken && Current.Text.Equals("Static", StringComparison.OrdinalIgnoreCase)
            ? ParseDimStatements()
            : [ParseCurrentStatement()];

    private IReadOnlyList<StatementSyntax> ParseDimStatements()
    {
        var keyword = NextToken();
        var statements = new List<StatementSyntax> { ParseDimDeclarator(keyword) };
        while (Current.Kind == SyntaxKind.CommaToken)
        {
            var comma = NextToken();
            if (Current.Kind is SyntaxKind.CommaToken or SyntaxKind.NewLineToken or SyntaxKind.ColonToken or SyntaxKind.EndOfFileToken)
            {
                var span = Current.Kind == SyntaxKind.CommaToken ? Current.Span : comma.Span;
                _diagnostics.Add(new SyntaxDiagnostic(
                    CompilerDiagnosticCodes.EmptyDimDeclaration,
                    "Dim contains an empty declaration between commas.",
                    span,
                    [new() { Name = "foundConstruct", Value = "empty Dim declaration" },
                     new() { Name = "expectedConstruct", Value = "variable declaration" }]));
                while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken)
                    NextToken();
                break;
            }

            var continuationKeyword = new SyntaxToken(keyword.Kind, keyword.Text, keyword.Value, new TextSpan(Current.Span.Start, 0));
            statements.Add(ParseDimDeclarator(continuationKeyword));
        }

        return statements;
    }

    private bool TryParseIncrementStatement(out StatementSyntax statement)
    {
        statement = null!;
        var end = _position;
        while (_tokens[end].Kind is not (SyntaxKind.NewLineToken or SyntaxKind.ColonToken or SyntaxKind.EndOfFileToken))
            end++;
        var operatorIndex = -1;
        for (var i = _position; i + 1 < end; i++)
            if ((_tokens[i].Kind is SyntaxKind.PlusToken or SyntaxKind.MinusToken) &&
                _tokens[i].Kind == _tokens[i + 1].Kind && _tokens[i].Span.End == _tokens[i + 1].Span.Start)
            {
                operatorIndex = i;
                break;
            }
        if (operatorIndex < 0)
            return false;

        var firstOperator = _tokens[operatorIndex];
        var secondOperator = _tokens[operatorIndex + 1];
        var identifier = Current;
        var valid = operatorIndex == _position + 1 && Current.Kind == SyntaxKind.IdentifierToken && operatorIndex + 2 == end;
        var operatorSpan = TextSpan.FromBounds(firstOperator.Span.Start, secondOperator.Span.End);
        if (!valid)
        {
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidIncrementSyntax,
                "Invalid increment/decrement syntax. ++ and -- are standalone postfix operators on assignable variables.",
                operatorSpan,
                [new() { Name = "foundOperator", Value = firstOperator.Kind == SyntaxKind.PlusToken ? "++" : "--" },
                 new() { Name = "expectedConstruct", Value = "standalone postfix operator on assignable variable" }]));
            while (Current.Kind is not (SyntaxKind.NewLineToken or SyntaxKind.ColonToken or SyntaxKind.EndOfFileToken))
                NextToken();
            statement = new ExpressionStatementSyntax(new NameExpressionSyntax(new SyntaxToken(
                SyntaxKind.IdentifierToken, firstOperator.Text, null, operatorSpan)));
            return true;
        }

        NextToken();
        NextToken();
        NextToken();
        var target = new NameExpressionSyntax(identifier);
        statement = new IncrementStatementSyntax(target, new SyntaxToken(firstOperator.Kind, firstOperator.Text + secondOperator.Text,
            null, operatorSpan));
        return true;
    }

    private StatementSyntax ParseIfStatement()
    {
        var ifKeyword = NextToken();
        var thenIndex = FindThenIndex();
        if (thenIndex < 0)
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                "Expected ThenKeyword in If statement.",
                new TextSpan(Current.Span.Start, 0)));
            return new ExpressionStatementSyntax(ParseExpressionUntilLineEnd());
        }

        var condition = ParseExpressionRange(_position, thenIndex, _tokens[thenIndex].Span.Start);
        _position = thenIndex;
        var thenKeyword = NextToken();

        // A colon before a line break or an explicit same-line End If starts a
        // block body; otherwise the branch is inline.
        var colonBlock = Current.Kind == SyntaxKind.ColonToken &&
            (PeekKind(1) == SyntaxKind.NewLineToken || HasEndIfOnCurrentLine());
        var colonInline = Current.Kind == SyntaxKind.ColonToken && !colonBlock;
        if (colonBlock)
        {
            NextToken();
            if (Current.Kind == SyntaxKind.NewLineToken)
                NextToken();
        }
        else if (colonInline)
        {
            NextToken();
        }

        if (!colonBlock && Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken)
        {
            var inlineStatements = ParseInlineBranch();
            var inlineElseStatements = new List<StatementSyntax>();
            if (Current.Kind == SyntaxKind.ElseKeyword)
            {
                NextToken();
                inlineElseStatements.AddRange(ParseInlineBranch());
            }
            return new IfStatementSyntax(ifKeyword, condition, thenKeyword, inlineStatements, [], inlineElseStatements, null, null);
        }

        if (!colonBlock)
            NextToken();

        var thenStatements = ParseBranchStatements();
        var elseIfClauses = new List<ElseIfClauseSyntax>();
        while (Current.Kind == SyntaxKind.ElseIfKeyword)
            elseIfClauses.Add(ParseElseIfClause());

        var elseStatements = new List<StatementSyntax>();
        if (Current.Kind == SyntaxKind.ElseKeyword)
        {
            NextToken();
            ConsumeRequiredNewLine("Else");
            elseStatements.AddRange(ParseBranchStatements());
        }

        SyntaxToken? endKeyword = null;
        SyntaxToken? endIfKeyword = null;
        if (Current.Kind == SyntaxKind.EndKeyword)
        {
            endKeyword = NextToken();
            endIfKeyword = Match(SyntaxKind.IfKeyword);
        }
        else
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                "Expected 'End If' to close block If statement.",
                new TextSpan(Current.Span.Start, 0)));
        }

        return new IfStatementSyntax(
            ifKeyword,
            condition,
            thenKeyword,
            thenStatements,
            elseIfClauses,
            elseStatements,
            endKeyword,
            endIfKeyword);
    }

    private List<StatementSyntax> ParseInlineBranch()
    {
        var statements = new List<StatementSyntax>();
        while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken and not SyntaxKind.ElseKeyword)
        {
            if (Current.Kind == SyntaxKind.ColonToken)
            {
                NextToken();
                continue;
            }

            var parsedStatements = ParseCurrentStatements();
            statements.AddRange(parsedStatements);
            if (parsedStatements.LastOrDefault() is LabelStatementSyntax)
                continue;
            if (Current.Kind == SyntaxKind.ColonToken)
            {
                var separator = NextToken();
                if (Current.Kind is SyntaxKind.ColonToken or SyntaxKind.NewLineToken or SyntaxKind.EndOfFileToken)
                    ReportEmptyColonStatement(separator);
            }
            else if (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken and not SyntaxKind.ElseKeyword)
                break;
        }
        return statements;
    }

    private bool HasEndIfOnCurrentLine()
    {
        for (var i = _position + 1; i + 1 < _tokens.Length; i++)
        {
            if (_tokens[i].Kind == SyntaxKind.NewLineToken || _tokens[i].Kind == SyntaxKind.EndOfFileToken)
                return false;
            if (_tokens[i].Kind == SyntaxKind.EndKeyword && _tokens[i + 1].Kind == SyntaxKind.IfKeyword)
                return true;
        }
        return false;
    }

    private ElseIfClauseSyntax ParseElseIfClause()
    {
        var elseIfKeyword = NextToken();
        var thenIndex = FindThenIndex();
        if (thenIndex < 0)
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                "Expected ThenKeyword in ElseIf clause.",
                new TextSpan(Current.Span.Start, 0)));
            var missingThen = new SyntaxToken(
                SyntaxKind.ThenKeyword,
                string.Empty,
                null,
                new TextSpan(Current.Span.Start, 0));
            return new ElseIfClauseSyntax(
                elseIfKeyword,
                ParseExpressionUntilLineEnd(),
                missingThen,
                []);
        }

        var condition = ParseExpressionRange(_position, thenIndex, _tokens[thenIndex].Span.Start);
        _position = thenIndex;
        var thenKeyword = NextToken();
        if (Current.Kind == SyntaxKind.ColonToken)
        {
            NextToken();
            if (Current.Kind == SyntaxKind.NewLineToken)
            {
                ConsumeRequiredNewLine("ElseIf");
                return new ElseIfClauseSyntax(elseIfKeyword, condition, thenKeyword, ParseBranchStatements());
            }
            var colonInlineStatements = ParseInlineBranch();
            if (Current.Kind == SyntaxKind.NewLineToken)
                NextToken();
            return new ElseIfClauseSyntax(elseIfKeyword, condition, thenKeyword, colonInlineStatements);
        }
        if (Current.Kind != SyntaxKind.NewLineToken && Current.Kind != SyntaxKind.EndOfFileToken)
        {
            var inlineStatements = ParseInlineBranch();
            if (Current.Kind == SyntaxKind.NewLineToken)
                NextToken();
            return new ElseIfClauseSyntax(elseIfKeyword, condition, thenKeyword, inlineStatements);
        }
        ConsumeRequiredNewLine("ElseIf");
        var statements = ParseBranchStatements();

        return new ElseIfClauseSyntax(elseIfKeyword, condition, thenKeyword, statements);
    }

    private List<StatementSyntax> ParseBranchStatements()
    {
        var statements = new List<StatementSyntax>();
        while (Current.Kind is not SyntaxKind.ElseIfKeyword
               and not SyntaxKind.ElseKeyword
               and not SyntaxKind.EndKeyword
               and not SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.NewLineToken)
            {
                NextToken();
                continue;
            }

            var parsedStatements = ParseCurrentStatements();
            statements.AddRange(parsedStatements);
            if (parsedStatements.LastOrDefault() is not LabelStatementSyntax)
                RecoverToStatementBoundary();
        }

        return statements;
    }

    private StatementSyntax ParseSelectStatement()
    {
        var selectKeyword = NextToken();
        var caseKeyword = Match(SyntaxKind.CaseKeyword);
        var expression = ParseExpressionUntilLineEnd();
        ConsumeRequiredNewLine("Select Case");

        var cases = new List<CaseClauseSyntax>();
        while (Current.Kind != SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.EndKeyword
                && PeekKind(1) == SyntaxKind.SelectKeyword)
                break;

            if (Current.Kind == SyntaxKind.NewLineToken)
            {
                NextToken();
                continue;
            }

            if (Current.Kind != SyntaxKind.CaseKeyword)
            {
                _diagnostics.Add(new SyntaxDiagnostic(
                    "XPS1012",
                    $"Expected CaseKeyword in Select statement but found {Current.Kind}.",
                    Current.Span));
                ParseExpressionUntilLineEnd();
                if (Current.Kind == SyntaxKind.NewLineToken)
                    NextToken();
                continue;
            }

            cases.Add(ParseCaseClause());
        }

        var endKeyword = Match(SyntaxKind.EndKeyword);
        var endSelectKeyword = Match(SyntaxKind.SelectKeyword);
        return new SelectStatementSyntax(
            selectKeyword,
            caseKeyword,
            expression,
            cases,
            endKeyword,
            endSelectKeyword);
    }

    private CaseClauseSyntax ParseCaseClause()
    {
        var caseKeyword = NextToken();

        SelectCaseKind caseKind;
        SyntaxToken? isKeyword = null;
        SyntaxToken? operatorToken = null;
        ExpressionSyntax? lowerExpression = null;
        SyntaxToken? toKeyword = null;
        ExpressionSyntax? upperExpression = null;
        SyntaxToken? elseKeyword = null;

        if (Current.Kind == SyntaxKind.ElseKeyword)
        {
            caseKind = SelectCaseKind.Else;
            elseKeyword = NextToken();
        }
        else if (Current.Kind == SyntaxKind.IsKeyword)
        {
            caseKind = SelectCaseKind.Relational;
            isKeyword = NextToken();
            operatorToken = Current.Kind is SyntaxKind.EqualsToken
                or SyntaxKind.LessToken
                or SyntaxKind.LessOrEqualsToken
                or SyntaxKind.GreaterToken
                or SyntaxKind.GreaterOrEqualsToken
                or SyntaxKind.LessGreaterToken
                    ? NextToken()
                    : Match(SyntaxKind.EqualsToken);

            var lineEnd = FindLineEndIndex(_position);
            lowerExpression = ParseExpressionRange(_position, lineEnd, _tokens[lineEnd].Span.Start);
            _position = lineEnd;
        }
        else
        {
            var toIndex = FindTokenOnCurrentLine(SyntaxKind.ToKeyword);
            var lineEnd = FindLineEndIndex(_position);
            if (toIndex >= 0)
            {
                caseKind = SelectCaseKind.Range;
                lowerExpression = ParseExpressionRange(_position, toIndex, _tokens[toIndex].Span.Start);
                _position = toIndex;
                toKeyword = NextToken();
                lineEnd = FindLineEndIndex(_position);
                upperExpression = ParseExpressionRange(_position, lineEnd, _tokens[lineEnd].Span.Start);
                _position = lineEnd;
            }
            else
            {
                caseKind = SelectCaseKind.Value;
                lowerExpression = ParseExpressionRange(_position, lineEnd, _tokens[lineEnd].Span.Start);
                _position = lineEnd;
            }
        }

        ConsumeRequiredNewLine("Case");

        var statements = new List<StatementSyntax>();
        while (Current.Kind != SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.CaseKeyword)
                break;
            if (Current.Kind == SyntaxKind.EndKeyword
                && PeekKind(1) == SyntaxKind.SelectKeyword)
                break;

            if (Current.Kind == SyntaxKind.NewLineToken)
            {
                NextToken();
                continue;
            }

            statements.AddRange(ParseCurrentStatements());
            RecoverToStatementBoundary();
        }

        return new CaseClauseSyntax(
            caseKeyword,
            caseKind,
            isKeyword,
            operatorToken,
            lowerExpression,
            toKeyword,
            upperExpression,
            elseKeyword,
            statements);
    }

    private StatementSyntax ParseOnEventStatement()
    {
        var onKeyword = NextToken();
        var eventKeyword = Match(SyntaxKind.EventKeyword);
        var eventName = Match(SyntaxKind.IdentifierToken);
        var fromKeyword = Match(SyntaxKind.FromKeyword);

        var actionIndex = FindTokenOnCurrentLine(SyntaxKind.CallKeyword);
        var removeIndex = FindTokenOnCurrentLine(SyntaxKind.RemoveKeyword);
        if (actionIndex < 0 || (removeIndex >= 0 && removeIndex < actionIndex))
            actionIndex = removeIndex;

        if (actionIndex < 0)
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                "Expected CallKeyword or RemoveKeyword in On Event statement.",
                new TextSpan(Current.Span.Start, 0)));
            var source = ParseExpressionUntilLineEnd();
            var missingAction = new SyntaxToken(
                SyntaxKind.CallKeyword, string.Empty, null, new TextSpan(source.Span.End, 0));
            return new OnEventStatementSyntax(
                onKeyword, eventKeyword, eventName, fromKeyword, source, missingAction, null);
        }

        var sourceExpression = ParseExpressionRange(
            _position, actionIndex, _tokens[actionIndex].Span.Start);
        _position = actionIndex;
        var actionKeyword = NextToken();

        SyntaxToken? handlerToken = null;
        if (actionKeyword.Kind == SyntaxKind.CallKeyword)
            handlerToken = Match(SyntaxKind.IdentifierToken);
        else if (Current.Kind == SyntaxKind.IdentifierToken)
            handlerToken = NextToken();

        return new OnEventStatementSyntax(
            onKeyword, eventKeyword, eventName, fromKeyword,
            sourceExpression, actionKeyword, handlerToken);
    }

    private StatementSyntax ParseDoStatement()
    {
        var doKeyword = NextToken();

        SyntaxToken? conditionKeyword = null;
        ExpressionSyntax? condition = null;
        var isPostTest = false;

        if (Current.Kind is SyntaxKind.WhileKeyword or SyntaxKind.UntilKeyword)
        {
            conditionKeyword = NextToken();
            condition = ParseExpressionUntilLineEnd();
        }

        ConsumeRequiredNewLine("Do");

        var statements = new List<StatementSyntax>();
        while (Current.Kind is not SyntaxKind.LoopKeyword and not SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.NewLineToken)
            {
                NextToken();
                continue;
            }

            statements.AddRange(ParseCurrentStatements());
            RecoverToStatementBoundary();
        }

        var loopKeyword = Match(SyntaxKind.LoopKeyword);

        if (conditionKeyword is null
            && Current.Kind is SyntaxKind.WhileKeyword or SyntaxKind.UntilKeyword)
        {
            conditionKeyword = NextToken();
            condition = ParseExpressionUntilLineEnd();
            isPostTest = true;
        }

        return new DoStatementSyntax(
            doKeyword,
            conditionKeyword,
            condition,
            isPostTest,
            statements,
            loopKeyword);
    }

    private StatementSyntax ParseForAllStatement()
    {
        var forAllKeyword = NextToken();
        var identifier = Match(SyntaxKind.IdentifierToken);
        var inKeyword = Match(SyntaxKind.InKeyword);

        var lineEnd = FindLineEndIndex(_position);
        var collectionExpression = ParseExpressionRange(
            _position,
            lineEnd,
            _tokens[lineEnd].Span.Start);
        _position = lineEnd;
        ConsumeRequiredNewLine("ForAll");

        var statements = new List<StatementSyntax>();
        while (Current.Kind != SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.EndKeyword
                && PeekKind(1) == SyntaxKind.ForAllKeyword)
                break;

            if (Current.Kind == SyntaxKind.NewLineToken)
            {
                NextToken();
                continue;
            }

            statements.AddRange(ParseCurrentStatements());
            RecoverToStatementBoundary();
        }

        var endKeyword = Match(SyntaxKind.EndKeyword);
        var endForAllKeyword = Match(SyntaxKind.ForAllKeyword);
        return new ForAllStatementSyntax(
            forAllKeyword,
            identifier,
            inKeyword,
            collectionExpression,
            statements,
            endKeyword,
            endForAllKeyword);
    }

    private StatementSyntax ParseForStatement()
    {
        var forKeyword = NextToken();
        var identifier = Match(SyntaxKind.IdentifierToken);
        var equalsToken = Match(SyntaxKind.EqualsToken);

        var toIndex = FindTokenOnCurrentLine(SyntaxKind.ToKeyword);
        ExpressionSyntax fromExpression;
        if (toIndex < 0)
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                "Expected ToKeyword in For statement.",
                new TextSpan(Current.Span.Start, 0)));
            fromExpression = ParseExpressionUntilLineEnd();
            var missingTo = new SyntaxToken(SyntaxKind.ToKeyword, string.Empty, null, new TextSpan(fromExpression.Span.End, 0));
            return new ForStatementSyntax(
                forKeyword, identifier, equalsToken, fromExpression, missingTo,
                new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, string.Empty, null, new TextSpan(fromExpression.Span.End, 0))),
                null, null, [], Match(SyntaxKind.NextKeyword), null);
        }

        fromExpression = ParseExpressionRange(_position, toIndex, _tokens[toIndex].Span.Start);
        _position = toIndex;
        var toKeyword = NextToken();

        var stepIndex = FindTokenOnCurrentLine(SyntaxKind.StepKeyword);
        var lineEnd = FindLineEndIndex(_position);
        ExpressionSyntax toExpression;
        SyntaxToken? stepKeyword = null;
        ExpressionSyntax? stepExpression = null;

        if (stepIndex >= 0)
        {
            toExpression = ParseExpressionRange(_position, stepIndex, _tokens[stepIndex].Span.Start);
            _position = stepIndex;
            stepKeyword = NextToken();
            lineEnd = FindLineEndIndex(_position);
            stepExpression = ParseExpressionRange(_position, lineEnd, _tokens[lineEnd].Span.Start);
            _position = lineEnd;
        }
        else
        {
            toExpression = ParseExpressionRange(_position, lineEnd, _tokens[lineEnd].Span.Start);
            _position = lineEnd;
        }

        ConsumeRequiredNewLine("For");

        var statements = new List<StatementSyntax>();
        while (Current.Kind is not SyntaxKind.NextKeyword and not SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.NewLineToken)
            {
                NextToken();
                continue;
            }

            statements.AddRange(ParseCurrentStatements());
            RecoverToStatementBoundary();
        }

        var nextKeyword = Match(SyntaxKind.NextKeyword);
        SyntaxToken? nextIdentifier = null;
        if (Current.Kind == SyntaxKind.IdentifierToken)
            nextIdentifier = NextToken();

        if (nextIdentifier is not null
            && !string.Equals(nextIdentifier.Text, identifier.Text, StringComparison.OrdinalIgnoreCase))
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                $"Next identifier '{nextIdentifier.Text}' does not match For identifier '{identifier.Text}'.",
                nextIdentifier.Span));
        }

        return new ForStatementSyntax(
            forKeyword,
            identifier,
            equalsToken,
            fromExpression,
            toKeyword,
            toExpression,
            stepKeyword,
            stepExpression,
            statements,
            nextKeyword,
            nextIdentifier);
    }

    private StatementSyntax ParseWhileStatement()
    {
        var whileKeyword = NextToken();
        var condition = ParseExpressionUntilLineEnd();
        ConsumeRequiredNewLine("While");

        var statements = new List<StatementSyntax>();
        while (Current.Kind is not SyntaxKind.WendKeyword and not SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.NewLineToken)
            {
                NextToken();
                continue;
            }

            statements.AddRange(ParseCurrentStatements());
            RecoverToStatementBoundary();
        }

        var wendKeyword = Match(SyntaxKind.WendKeyword);
        return new WhileStatementSyntax(whileKeyword, condition, statements, wendKeyword);
    }

    private StatementSyntax ParseWithStatement()
    {
        var withKeyword = NextToken();
        var receiver = ParseExpressionUntilLineEnd();
        ConsumeRequiredNewLine("With");
        var statements = new List<StatementSyntax>();
        while (!(Current.Kind == SyntaxKind.EndKeyword && PeekKind(1) == SyntaxKind.IdentifierToken &&
                 Current.Text.Equals("End", StringComparison.OrdinalIgnoreCase) &&
                 _tokens[Math.Min(_position + 1, _tokens.Length - 1)].Text.Equals("With", StringComparison.OrdinalIgnoreCase)) &&
               Current.Kind != SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.NewLineToken) { NextToken(); continue; }
            statements.AddRange(ParseCurrentStatements());
            RecoverToStatementBoundary();
        }
        var endKeyword = Match(SyntaxKind.EndKeyword);
        var endWithKeyword = Match(SyntaxKind.IdentifierToken);
        return new WithStatementSyntax(withKeyword, receiver, statements, endKeyword, endWithKeyword);
    }

    private StatementSyntax ParseDimStatement() => ParseDimDeclarator(NextToken());

    private StatementSyntax ParseDimDeclarator(SyntaxToken dimKeyword)
    {
        var identifier = MatchIdentifier();
        // XPscript permits collection qualifiers such as `Dim values List As Variant`.
        var isList = false;
        if (Current.Kind == SyntaxKind.IdentifierToken && Current.Text.Equals("List", StringComparison.OrdinalIgnoreCase))
        {
            isList = true;
            NextToken();
        }
        var isArray = false;
        int? arrayLength = null;
        var arrayLowerBound = 0;
        var arrayRank = 1;
        IReadOnlyList<ArrayBound> parsedArrayBounds = [];
        if (Current.Kind == SyntaxKind.OpenParenToken)
        {
            isArray = true;
            NextToken();
            var boundsStart = _position;
            while (Current.Kind is not SyntaxKind.CloseParenToken and not SyntaxKind.EndOfFileToken and not SyntaxKind.NewLineToken)
            {
                if (Current.Kind == SyntaxKind.CommaToken)
                {
                    arrayRank++;
                }
                NextToken();
            }
            var arrayBounds = ParseArrayBounds(boundsStart, _position);
            Match(SyntaxKind.CloseParenToken);

            // Preserve constant shape metadata for each dimension.
            parsedArrayBounds = arrayBounds;
            if (arrayBounds.Count > 0 && arrayBounds.Count != arrayRank)
                _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidSyntax,
                    "Every fixed array dimension requires a constant bound.", identifier.Span));
            if (arrayBounds.Count > 0)
            {
                arrayLowerBound = arrayBounds[0].Lower;
                arrayLength = checked(arrayBounds[0].Upper - arrayLowerBound + 1);
            }
        }

        SyntaxToken? asKeyword = null;
        SyntaxToken? typeName = null;
        ExpressionSyntax? construction = null;
        if (Current.Kind == SyntaxKind.AsKeyword)
        {
            asKeyword = NextToken();
            // `As New TypeName` is a declaration form where New is part of
            // the type construction syntax rather than the type name.
            var constructionStart = Current.Kind == SyntaxKind.NewKeyword ? _position : -1;
            if (Current.Kind == SyntaxKind.NewKeyword)
                NextToken();
            typeName = Match(SyntaxKind.IdentifierToken);
            if (Current.Kind == SyntaxKind.OpenBracketToken)
            {
                isArray = true;
                NextToken();
                Match(SyntaxKind.CloseBracketToken);
            }
            // Keep constructor tokens in the declaration initializer so binding
            // and emission retain the construction and its argument spans.
            if (Current.Kind == SyntaxKind.OpenParenToken)
            {
                var depth = 0;
                do
                {
                    if (Current.Kind == SyntaxKind.OpenParenToken) depth++;
                    else if (Current.Kind == SyntaxKind.CloseParenToken) depth--;
                    NextToken();
                } while (depth > 0 && Current.Kind != SyntaxKind.EndOfFileToken);
            }
            if (constructionStart >= 0)
                construction = ParseExpressionRange(constructionStart, _position, Current.Span.Start);
        }

        SyntaxToken? equalsToken = null;
        ExpressionSyntax? initializer = construction;
        if (Current.Kind == SyntaxKind.EqualsToken)
        {
            equalsToken = NextToken();
            initializer = ParseExpressionUntilDeclarationSeparator();
        }

        if (Current.Kind is not SyntaxKind.CommaToken and not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken)
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                $"Unexpected token {Current.Kind} in Dim statement.",
                Current.Span));
        }

        return new DimStatementSyntax(
            dimKeyword,
            identifier,
            asKeyword,
            typeName,
            equalsToken,
            initializer,
            isArray,
            isList,
            arrayLength,
            arrayLowerBound,
            arrayRank)
        {
            ArrayBounds = parsedArrayBounds
        };
    }

    private ExpressionSyntax ParseExpressionUntilDeclarationSeparator()
    {
        var end = _position;
        var depth = 0;
        while (_tokens[end].Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.ElseKeyword and not SyntaxKind.EndOfFileToken)
        {
            var kind = _tokens[end].Kind;
            if (depth == 0 && kind == SyntaxKind.CommaToken)
                break;
            if (kind is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken)
                depth++;
            else if (kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken)
                depth--;
            end++;
        }

        var expression = ParseExpressionRange(_position, end, _tokens[end].Span.Start);
        _position = end;
        return expression;
    }

    private StatementSyntax ParseReDimStatement()
    {
        var keyword = NextToken();
        SyntaxToken? preserve = null;
        if (IsIdentifier("Preserve"))
            preserve = NextToken();
        var targetStart = _position;
        var openIndex = FindOpeningParenOnCurrentLine(targetStart);
        if (openIndex < 0)
        {
            var invalidTarget = ParseExpressionUntilLineEnd();
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidSyntax, "Expected array bounds in ReDim statement.", Current.Span));
            return new ReDimStatementSyntax(keyword, preserve, invalidTarget, [], TextSpan.FromBounds(keyword.Span.Start, invalidTarget.Span.End));
        }
        var target = ParseExpressionRange(targetStart, openIndex, _tokens[openIndex].Span.Start);
        _position = openIndex + 1;
        var bounds = new List<ReDimBoundSyntax>();
        while (Current.Kind is not SyntaxKind.CloseParenToken and not SyntaxKind.EndOfFileToken and not SyntaxKind.NewLineToken)
        {
            var segmentStart = _position;
            var segmentEnd = FindTopLevelCommaOrCloseParen(_position);
            var toIndex = FindTopLevelToken(segmentStart, segmentEnd, SyntaxKind.ToKeyword);
            var lower = toIndex >= 0 ? ParseExpressionRange(segmentStart, toIndex, _tokens[toIndex].Span.Start) : null;
            var upperStart = toIndex >= 0 ? toIndex + 1 : segmentStart;
            var upper = ParseExpressionRange(upperStart, segmentEnd, _tokens[segmentEnd].Span.Start);
            bounds.Add(new ReDimBoundSyntax(lower, upper));
            _position = segmentEnd;
            if (Current.Kind != SyntaxKind.CommaToken)
                break;
            NextToken();
        }
        var close = Match(SyntaxKind.CloseParenToken);
        if (bounds.Count is < 1 or > 8)
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidSyntax,
                "AST dynamic arrays support between one and eight dimensions.", target.Span));
        if (Current.Kind == SyntaxKind.AsKeyword)
        {
            NextToken();
            if (Current.Kind == SyntaxKind.IdentifierToken)
                NextToken();
        }
        if (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken)
            _diagnostics.Add(new SyntaxDiagnostic("XPS1012", $"Unexpected token {Current.Kind} in ReDim statement.", Current.Span));
        var end = Current.Kind is SyntaxKind.NewLineToken or SyntaxKind.ColonToken or SyntaxKind.EndOfFileToken ? close.Span.End : Current.Span.Start;
        return new ReDimStatementSyntax(keyword, preserve, target, bounds, TextSpan.FromBounds(keyword.Span.Start, end));
    }

    private int FindOpeningParenOnCurrentLine(int start)
    {
        for (var i = start; i < _tokens.Length; i++)
        {
            if (_tokens[i].Kind is SyntaxKind.NewLineToken or SyntaxKind.ColonToken or SyntaxKind.EndOfFileToken)
                return -1;
            if (_tokens[i].Kind == SyntaxKind.OpenParenToken)
                return i;
        }
        return -1;
    }

    private int FindTopLevelCommaOrCloseParen(int start)
    {
        var depth = 0;
        for (var i = start; i < _tokens.Length; i++)
        {
            switch (_tokens[i].Kind)
            {
                case SyntaxKind.OpenParenToken: depth++; break;
                case SyntaxKind.CloseParenToken:
                    if (depth == 0) return i;
                    depth--;
                    break;
                case SyntaxKind.CommaToken when depth == 0: return i;
                case SyntaxKind.NewLineToken or SyntaxKind.ColonToken or SyntaxKind.EndOfFileToken: return i;
            }
        }
        return _tokens.Length - 1;
    }

    private int FindTopLevelToken(int start, int end, SyntaxKind kind)
    {
        var depth = 0;
        for (var i = start; i < end; i++)
        {
            if (_tokens[i].Kind == SyntaxKind.OpenParenToken) depth++;
            else if (_tokens[i].Kind == SyntaxKind.CloseParenToken) depth--;
            else if (_tokens[i].Kind == kind && depth == 0) return i;
        }
        return -1;
    }

    private IReadOnlyList<ArrayBound> ParseArrayBounds(int start, int end)
    {
        var result = new List<ArrayBound>();
        var segmentStart = start;
        for (var i = start; i <= end; i++)
        {
            if (i != end && _tokens[i].Kind != SyntaxKind.CommaToken)
                continue;
            var segmentEnd = i;
            if (segmentEnd > segmentStart)
            {
                var position = segmentStart;
                var valid = ReadBound(ref position, segmentEnd, out var first);
                var lower = _optionBase;
                var upper = first;
                if (position < segmentEnd && _tokens[position].Kind == SyntaxKind.ToKeyword)
                {
                    lower = first;
                    position++;
                    valid &= ReadBound(ref position, segmentEnd, out upper);
                }
                if (!valid || position != segmentEnd || upper < lower || upper == int.MaxValue || (long)upper - lower + 1 > int.MaxValue)
                    _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidSyntax,
                        "AST arrays require valid constant bounds.", _tokens[segmentStart].Span));
                else
                    result.Add(new ArrayBound(lower, upper));
            }
            segmentStart = i + 1;
        }
        return result;

        bool ReadBound(ref int position, int limit, out int bound)
        {
            bound = 0;
            var sign = 1L;
            if (position < limit && _tokens[position].Kind is SyntaxKind.PlusToken or SyntaxKind.MinusToken)
                sign = _tokens[position++].Kind == SyntaxKind.MinusToken ? -1 : 1;
            if (position >= limit || _tokens[position].Kind != SyntaxKind.NumberToken ||
                !long.TryParse(_tokens[position++].Text, out var value) || value < 0 || value > (sign < 0 ? 2147483648L : int.MaxValue))
                return false;
            bound = (int)(sign * value);
            return true;
        }
    }

    private StatementSyntax ParseAssignmentStatement(int equalsIndex)
    {
        SyntaxToken? compoundOperator = null;
        var targetEnd = equalsIndex;
        if (equalsIndex > _position)
        {
            var candidate = _tokens[equalsIndex - 1];
            if ((candidate.Kind is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.StarToken
                 or SyntaxKind.SlashToken or SyntaxKind.BackslashToken or SyntaxKind.AmpersandToken) &&
                candidate.Span.End == _tokens[equalsIndex].Span.Start)
            {
                compoundOperator = candidate;
                targetEnd--;
            }
        }
        var target = ParseExpressionRange(_position, targetEnd, _tokens[targetEnd].Span.Start);
        _position = equalsIndex;
        var equalsToken = NextToken();
        var hasValue = Current.Kind is not (SyntaxKind.NewLineToken or SyntaxKind.ColonToken or SyntaxKind.EndOfFileToken);
        var expression = ParseExpressionUntilLineEnd();

        if (compoundOperator is not null && (target is not NameExpressionSyntax || !hasValue))
        {
            var compoundText = compoundOperator.Text + equalsToken.Text;
            _diagnostics.Add(new SyntaxDiagnostic(CompilerDiagnosticCodes.InvalidCompoundAssignmentSyntax,
                "Invalid compound-assignment syntax. The left-hand side must be an assignable variable and a right-hand expression is required.",
                TextSpan.FromBounds(compoundOperator.Span.Start, equalsToken.Span.End),
                [new() { Name = "foundOperator", Value = compoundText },
                 new() { Name = "expectedConstruct", Value = "assignable variable operator expression" }]));
        }

        if (target.Kind is not SyntaxKind.NameExpression
            and not SyntaxKind.MemberAccessExpression
            and not SyntaxKind.IndexExpression
            and not SyntaxKind.CallExpression)
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                "Invalid assignment target.",
                target.Span));
        }

        return new AssignmentStatementSyntax(target, equalsToken, expression, compoundOperator);
    }

    private StatementSyntax ParseSetStatement(int? inlineEnd = null)
    {
        var setKeyword = NextToken();
        var equalsIndex = inlineEnd is { } limit ? FindTopLevelEqualsIndex(_position, limit) : FindTopLevelEqualsIndex(_position);
        if (equalsIndex < 0)
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                "Expected '=' in Set statement.",
                new TextSpan(Current.Span.Start, 0)));
            var target = ParseExpressionUntilLineEnd();
            var missingEquals = new SyntaxToken(
                SyntaxKind.EqualsToken,
                string.Empty,
                null,
                new TextSpan(target.Span.End, 0));
            var missingExpression = new NameExpressionSyntax(new SyntaxToken(
                SyntaxKind.IdentifierToken,
                string.Empty,
                null,
                new TextSpan(target.Span.End, 0)));
            return new SetStatementSyntax(setKeyword, target, missingEquals, missingExpression);
        }

        var targetExpression = ParseExpressionRange(_position, equalsIndex, _tokens[equalsIndex].Span.Start);
        _position = equalsIndex;
        var equalsToken = NextToken();
        var expression = inlineEnd is { } end
            ? ParseExpressionRange(_position, end, _tokens[end].Span.Start)
            : ParseExpressionUntilLineEnd();
        if (inlineEnd is { } inlinePosition)
            _position = inlinePosition;

        if (targetExpression.Kind is not SyntaxKind.NameExpression
            and not SyntaxKind.MemberAccessExpression
            and not SyntaxKind.IndexExpression
            and not SyntaxKind.CallExpression)
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                "Invalid Set target.",
                targetExpression.Span));
        }

        return new SetStatementSyntax(setKeyword, targetExpression, equalsToken, expression);
    }

    private int FindTopLevelEqualsIndex(int start)
    {
        var parenDepth = 0;
        var bracketDepth = 0;

        for (var i = start; i < _tokens.Length; i++)
        {
            switch (_tokens[i].Kind)
            {
                case SyntaxKind.NewLineToken:
                case SyntaxKind.EndOfFileToken:
                    return -1;
                case SyntaxKind.OpenParenToken:
                    parenDepth++;
                    break;
                case SyntaxKind.CloseParenToken:
                    if (parenDepth > 0)
                        parenDepth--;
                    break;
                case SyntaxKind.OpenBracketToken:
                    bracketDepth++;
                    break;
                case SyntaxKind.CloseBracketToken:
                    if (bracketDepth > 0)
                        bracketDepth--;
                    break;
                case SyntaxKind.EqualsToken when parenDepth == 0 && bracketDepth == 0:
                    return i;
            }
        }

        return -1;
    }

    private void RecoverToStatementBoundary()
    {
        if (Current.Kind == SyntaxKind.NewLineToken)
        {
            NextToken();
            return;
        }

        if (Current.Kind == SyntaxKind.ColonToken)
        {
            var separator = NextToken();
            if (Current.Kind is SyntaxKind.NewLineToken or SyntaxKind.EndOfFileToken)
                ReportEmptyColonStatement(separator);
            return;
        }

        if (Current.Kind == SyntaxKind.EndOfFileToken)
            return;

        _diagnostics.Add(new SyntaxDiagnostic(
            "XPS1012",
            $"Unexpected token {Current.Kind} after statement.",
            Current.Span));

        while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken)
            NextToken();

        if (Current.Kind is SyntaxKind.NewLineToken or SyntaxKind.ColonToken)
            NextToken();
    }

    private void ReportEmptyColonStatement(SyntaxToken separator) => _diagnostics.Add(new SyntaxDiagnostic(
        CompilerDiagnosticCodes.InvalidSyntax,
        "Empty statement between ':' separators.",
        separator.Span,
        [new() { Name = "foundToken", Value = ":" },
         new() { Name = "expectedConstruct", Value = "statement" }]));

    private void ConsumeRequiredNewLine(string context)
    {
        if (Current.Kind == SyntaxKind.ColonToken)
        {
            NextToken();
            if (Current.Kind == SyntaxKind.NewLineToken)
            {
                NextToken();
                return;
            }
            return;
        }

        if (Current.Kind == SyntaxKind.NewLineToken)
        {
            NextToken();
            return;
        }

        _diagnostics.Add(new SyntaxDiagnostic(
            "XPS1012",
            $"Expected newline after {context}.",
            new TextSpan(Current.Span.Start, 0)));
    }

    private StatementSyntax ParseOnErrorStatement()
    {
        var onKeyword = NextToken();
        var errorKeyword = Match(SyntaxKind.ErrorKeyword);
        SyntaxToken? errorNumber = null;
        if (Current.Kind == SyntaxKind.NumberToken)
            errorNumber = NextToken();
        if (Current.Kind == SyntaxKind.GoToKeyword)
        {
            var goToKeyword = NextToken();
            SyntaxToken target;
            if (Current.Kind is SyntaxKind.IdentifierToken or SyntaxKind.NumberToken)
                target = NextToken();
            else
                target = Match(SyntaxKind.IdentifierToken);
            return new OnErrorStatementSyntax(onKeyword, errorKeyword, goToKeyword, target, errorNumber);
        }

        var resumeKeyword = Match(SyntaxKind.ResumeKeyword);
        var nextKeyword = Match(SyntaxKind.NextKeyword);
        return new OnErrorStatementSyntax(onKeyword, errorKeyword, resumeKeyword, nextKeyword, errorNumber);
    }

    private StatementSyntax ParseResumeStatement()
    {
        var resumeKeyword = NextToken();
        SyntaxToken? target = null;
        if (Current.Kind is SyntaxKind.NextKeyword or SyntaxKind.IdentifierToken)
            target = NextToken();
        return new ResumeStatementSyntax(resumeKeyword, target);
    }

    private StatementSyntax ParseErrorStatement()
    {
        var errorKeyword = NextToken();
        var commaIndex = FindTokenOnCurrentLine(SyntaxKind.CommaToken);
        if (commaIndex < 0)
            return new ErrorStatementSyntax(errorKeyword, ParseExpressionUntilLineEnd(), null, null);

        var numberExpression = ParseExpressionRange(_position, commaIndex, _tokens[commaIndex].Span.Start);
        _position = commaIndex;
        var commaToken = NextToken();
        var descriptionExpression = ParseExpressionUntilLineEnd();
        return new ErrorStatementSyntax(errorKeyword, numberExpression, commaToken, descriptionExpression);
    }

    private StatementSyntax ParseExitStatement()
    {
        var exitKeyword = NextToken();
        if (Current.Kind is SyntaxKind.SubKeyword or SyntaxKind.FunctionKeyword
            or SyntaxKind.ForKeyword or SyntaxKind.ForAllKeyword
            or SyntaxKind.DoKeyword or SyntaxKind.WhileKeyword)
            return new ExitStatementSyntax(exitKeyword, NextToken());

        var target = Match(SyntaxKind.SubKeyword);
        return new ExitStatementSyntax(exitKeyword, target);
    }

    private StatementSyntax ParseReturnStatement()
    {
        var returnKeyword = NextToken();
        ExpressionSyntax? expression = Current.Kind is SyntaxKind.NewLineToken or SyntaxKind.EndOfFileToken
            ? null
            : ParseExpressionUntilLineEnd();
        return new ReturnStatementSyntax(returnKeyword, expression);
    }

    private StatementSyntax ParseOpenStatement()
    {
        var openKeyword = NextToken();
        var forIndex = FindTokenOnCurrentLine(SyntaxKind.ForKeyword);
        if (forIndex < 0)
        {
            var path = ParseExpressionUntilLineEnd();
            return new OpenStatementSyntax(openKeyword, path, Match(SyntaxKind.ForKeyword),
                Match(SyntaxKind.InputKeyword), Match(SyntaxKind.AsKeyword), null, MissingExpression());
        }

        var pathExpression = ParseExpressionRange(_position, forIndex, _tokens[forIndex].Span.Start);
        _position = forIndex;
        var forKeyword = NextToken();
        var modeKeyword = Current.Kind is SyntaxKind.InputKeyword or SyntaxKind.OutputKeyword
            or SyntaxKind.AppendKeyword or SyntaxKind.BinaryKeyword or SyntaxKind.RandomKeyword
            ? NextToken()
            : Match(SyntaxKind.InputKeyword);
        var asKeyword = Match(SyntaxKind.AsKeyword);
        SyntaxToken? hashToken = Current.Kind == SyntaxKind.HashToken ? NextToken() : null;

        var lineEnd = FindLineEndIndex(_position);
        var firstOptionIndex = FindOpenOptionIndex(_position);
        var fileEnd = firstOptionIndex >= 0 ? firstOptionIndex : lineEnd;
        var fileNumber = ParseExpressionRange(_position, fileEnd, _tokens[fileEnd].Span.Start);
        _position = fileEnd;

        SyntaxToken? lenKeyword = null;
        SyntaxToken? equalsToken = null;
        ExpressionSyntax? recordLength = null;
        ExpressionSyntax? charset = null;
        ExpressionSyntax? transferEncoding = null;
        while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.LenKeyword)
            {
                lenKeyword = NextToken();
                equalsToken = Match(SyntaxKind.EqualsToken);
                var optionEnd = FindOpenOptionIndex(_position);
                if (optionEnd < 0) optionEnd = FindLineEndIndex(_position);
                recordLength = ParseExpressionRange(_position, optionEnd, _tokens[optionEnd].Span.Start);
                _position = optionEnd;
                continue;
            }

            if (!IsIdentifier("Charset") && !IsIdentifier("Encoding")) break;
            var isCharset = IsIdentifier("Charset");
            NextToken();
            var valueEnd = FindOpenOptionIndex(_position);
            if (valueEnd < 0) valueEnd = FindLineEndIndex(_position);
            var value = ParseExpressionRange(_position, valueEnd, _tokens[valueEnd].Span.Start);
            if (isCharset) charset = value;
            else transferEncoding = value;
            _position = valueEnd;
        }

        return new OpenStatementSyntax(openKeyword, pathExpression, forKeyword, modeKeyword,
            asKeyword, hashToken, fileNumber, lenKeyword, equalsToken, recordLength, charset, transferEncoding);
    }

    private int FindOpenOptionIndex(int start)
    {
        for (var i = start; i < _tokens.Length; i++)
        {
            var token = _tokens[i];
            if (token.Kind is SyntaxKind.NewLineToken or SyntaxKind.ColonToken or SyntaxKind.EndOfFileToken)
                return -1;
            if (token.Kind == SyntaxKind.LenKeyword ||
                token.Kind == SyntaxKind.IdentifierToken && (token.Text.Equals("Charset", StringComparison.OrdinalIgnoreCase) || token.Text.Equals("Encoding", StringComparison.OrdinalIgnoreCase)))
                return i;
        }
        return -1;
    }

    private StatementSyntax ParseCloseStatement()
    {
        var closeKeyword = NextToken();
        var fileNumbers = new List<ExpressionSyntax>();
        while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken)
        {
            if (Current.Kind == SyntaxKind.HashToken)
                NextToken();
            var commaIndex = FindTopLevelTokenOnCurrentLine(SyntaxKind.CommaToken);
            var end = commaIndex >= 0 ? commaIndex : FindLineEndIndex(_position);
            fileNumbers.Add(ParseExpressionRange(_position, end, _tokens[end].Span.Start));
            _position = end;
            if (Current.Kind == SyntaxKind.CommaToken)
                NextToken();
        }
        return new CloseStatementSyntax(closeKeyword, fileNumbers);
    }

    private StatementSyntax ParseFileOutputStatement()
    {
        var rawKeyword = NextToken();
        if (Current.Kind == SyntaxKind.HashToken)
            NextToken();
        var keyword = PromoteIdentifier(rawKeyword, string.Equals(rawKeyword.Text, "Write", StringComparison.OrdinalIgnoreCase) ? SyntaxKind.WriteKeyword : SyntaxKind.PrintKeyword);
        var commaIndex = FindTokenOnCurrentLine(SyntaxKind.CommaToken);
        var lineEnd = FindLineEndIndex(_position);
        var fileEnd = commaIndex >= 0 ? commaIndex : lineEnd;
        var fileNumber = ParseExpressionRange(_position, fileEnd, _tokens[fileEnd].Span.Start);
        _position = fileEnd;
        var values = new List<ExpressionSyntax>();
        if (Current.Kind == SyntaxKind.CommaToken)
            NextToken();
        while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken)
        {
            commaIndex = FindTokenOnCurrentLine(SyntaxKind.CommaToken);
            var end = commaIndex >= 0 ? commaIndex : FindLineEndIndex(_position);
            values.Add(ParseExpressionRange(_position, end, _tokens[end].Span.Start));
            _position = end;
            if (Current.Kind == SyntaxKind.CommaToken)
                NextToken();
        }
        return new FileOutputStatementSyntax(keyword, fileNumber, values);
    }

    private StatementSyntax ParseFileInputStatement()
    {
        SyntaxToken? lineKeyword = null;
        if (IsIdentifier("Line"))
            lineKeyword = PromoteIdentifier(NextToken(), SyntaxKind.LineKeyword);
        var inputKeyword = Match(SyntaxKind.InputKeyword);
        if (Current.Kind == SyntaxKind.HashToken)
            NextToken();
        var commaIndex = FindTokenOnCurrentLine(SyntaxKind.CommaToken);
        var lineEnd = FindLineEndIndex(_position);
        var fileEnd = commaIndex >= 0 ? commaIndex : lineEnd;
        var fileNumber = ParseExpressionRange(_position, fileEnd, _tokens[fileEnd].Span.Start);
        _position = fileEnd;
        var targets = new List<ExpressionSyntax>();
        if (Current.Kind == SyntaxKind.CommaToken)
            NextToken();
        while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken)
        {
            commaIndex = FindTokenOnCurrentLine(SyntaxKind.CommaToken);
            var end = commaIndex >= 0 ? commaIndex : FindLineEndIndex(_position);
            targets.Add(ParseExpressionRange(_position, end, _tokens[end].Span.Start));
            _position = end;
            if (Current.Kind == SyntaxKind.CommaToken)
                NextToken();
        }
        return new FileInputStatementSyntax(inputKeyword, fileNumber, targets, lineKeyword);
    }

    private StatementSyntax ParseSeekStatement()
    {
        var seekKeyword = PromoteIdentifier(NextToken(), SyntaxKind.SeekKeyword);
        if (Current.Kind == SyntaxKind.HashToken)
            NextToken();
        var commaIndex = FindTokenOnCurrentLine(SyntaxKind.CommaToken);
        if (commaIndex < 0)
        {
            var missing = new TextSpan(Current.Span.Start, 0);
            _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Expected comma and position in Seek statement.", missing));
            var fileNumber = ParseExpressionUntilLineEnd();
            var position = new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, string.Empty, null, missing));
            return new SeekStatementSyntax(seekKeyword, fileNumber, position);
        }
        var file = ParseExpressionRange(_position, commaIndex, _tokens[commaIndex].Span.Start);
        _position = commaIndex + 1;
        var positionExpression = ParseExpressionUntilLineEnd();
        return new SeekStatementSyntax(seekKeyword, file, positionExpression);
    }

    private StatementSyntax ParseBinaryFileStatement()
    {
        var command = NextToken();
        if (Current.Kind == SyntaxKind.HashToken)
            NextToken();

        var arguments = new List<ExpressionSyntax>();
        while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken)
        {
            var commaIndex = FindTopLevelTokenOnCurrentLine(SyntaxKind.CommaToken);
            var end = commaIndex >= 0 ? commaIndex : FindLineEndIndex(_position);
            arguments.Add(ParseExpressionRange(_position, end, _tokens[end].Span.Start));
            _position = end;
            if (Current.Kind == SyntaxKind.CommaToken)
                NextToken();
        }

        if (arguments.Count < 3)
            _diagnostics.Add(new SyntaxDiagnostic("XPS1012", $"{command.Text} expects file number, position and value/target.", command.Span));
        return new RuntimeFileStatementSyntax(command, arguments);
    }

    private StatementSyntax ParseFileLockStatement()
    {
        var command = NextToken();
        if (Current.Kind == SyntaxKind.HashToken)
            NextToken();
        var arguments = new List<ExpressionSyntax>();
        var commaIndex = FindTokenOnCurrentLine(SyntaxKind.CommaToken);
        var lineEnd = FindLineEndIndex(_position);
        var fileEnd = commaIndex >= 0 ? commaIndex : lineEnd;
        arguments.Add(ParseExpressionRange(_position, fileEnd, _tokens[fileEnd].Span.Start));
        _position = fileEnd;
        if (Current.Kind == SyntaxKind.CommaToken)
        {
            NextToken();
            var toIndex = FindTokenOnCurrentLine(SyntaxKind.ToKeyword);
            lineEnd = FindLineEndIndex(_position);
            var startEnd = toIndex >= 0 ? toIndex : lineEnd;
            arguments.Add(ParseExpressionRange(_position, startEnd, _tokens[startEnd].Span.Start));
            _position = startEnd;
            if (Current.Kind == SyntaxKind.ToKeyword)
            {
                NextToken();
                arguments.Add(ParseExpressionUntilLineEnd());
            }
        }
        return new RuntimeFileStatementSyntax(command, arguments);
    }

    private StatementSyntax ParseRuntimeFileStatement()
    {
        var command = NextToken();
        var arguments = new List<ExpressionSyntax>();
        while (Current.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.EndOfFileToken and not SyntaxKind.ElseKeyword)
        {
            var commaIndex = FindTopLevelTokenOnCurrentLine(SyntaxKind.CommaToken);
            var elseIndex = FindTopLevelTokenOnCurrentLine(SyntaxKind.ElseKeyword);
            var lineEnd = FindLineEndIndex(_position);
            var end = new[] { commaIndex, elseIndex, lineEnd }.Where(index => index >= 0).Min();
            arguments.Add(ParseExpressionRange(_position, end, _tokens[end].Span.Start));
            _position = end;
            if (Current.Kind == SyntaxKind.CommaToken)
                NextToken();
        }
        return new RuntimeFileStatementSyntax(command, arguments);
    }

    private StatementSyntax ParseRenameFileStatement()
    {
        var nameToken = NextToken();
        var asIndex = FindTokenOnCurrentLine(SyntaxKind.AsKeyword);
        if (asIndex < 0)
        {
            var oldPath = ParseExpressionUntilLineEnd();
            var missingAs = Match(SyntaxKind.AsKeyword);
            var missingPath = new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, string.Empty, null, missingAs.Span));
            return new RenameFileStatementSyntax(nameToken, oldPath, missingAs, missingPath);
        }
        var oldPathExpression = ParseExpressionRange(_position, asIndex, _tokens[asIndex].Span.Start);
        _position = asIndex;
        var asKeyword = NextToken();
        var newPath = ParseExpressionUntilLineEnd();
        return new RenameFileStatementSyntax(nameToken, oldPathExpression, asKeyword, newPath);
    }

    private StatementSyntax ParseCallStatement()
    {
        var callKeyword = NextToken();
        var expression = ParseExpressionUntilLineEnd();
        return new CallStatementSyntax(callKeyword, expression);
    }

    private StatementSyntax ParseExpressionStatement()
    {
        var expression = ParseExpressionUntilLineEnd();
        if (expression is NameExpressionSyntax name)
            _diagnostics.Add(new SyntaxDiagnostic("XPS1012", $"Unsupported statement: {name.IdentifierToken.Text}.", name.Span,
                [new() { Name = "foundToken", Value = name.IdentifierToken.Text },
                 new() { Name = "expectedConstruct", Value = "supported XPScript statement" }]));
        return new ExpressionStatementSyntax(expression);
    }

    private StatementSyntax ParseInlineStatement(int end)
    {
        var equalsIndex = FindTopLevelEqualsIndex(_position, end);
        if (equalsIndex >= 0)
        {
            var target = ParseExpressionRange(_position, equalsIndex, _tokens[equalsIndex].Span.Start);
            _position = equalsIndex;
            var equalsToken = NextToken();
            var expression = ParseExpressionRange(_position, end, _tokens[end].Span.Start);
            _position = end;
            return new AssignmentStatementSyntax(target, equalsToken, expression);
        }

        var result = new ExpressionStatementSyntax(ParseExpressionRange(_position, end, _tokens[end].Span.Start));
        _position = end;
        return result;
    }

    private ExpressionSyntax ParseExpressionUntilLineEnd()
    {
        var end = _position;
        while (_tokens[end].Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.ElseKeyword and not SyntaxKind.EndOfFileToken)
            end++;

        var eofPosition = _tokens[end].Span.Start;
        var expression = ParseExpressionRange(_position, end, eofPosition);
        _position = end;
        return expression;
    }

    private ExpressionSyntax ParseExpressionRange(int start, int end, int eofPosition)
    {
        if (start == end)
        {
            _diagnostics.Add(new SyntaxDiagnostic(
                "XPS1012",
                "Expected expression.",
                new TextSpan(eofPosition, 0)));
            return new NameExpressionSyntax(new SyntaxToken(
                SyntaxKind.IdentifierToken,
                string.Empty,
                null,
                new TextSpan(eofPosition, 0)));
        }

        var expressionTokens = _tokens[start..end]
            .Append(new SyntaxToken(
                SyntaxKind.EndOfFileToken,
                string.Empty,
                null,
                new TextSpan(eofPosition, 0)));

        var parser = new ExpressionParser(expressionTokens);
        var expression = parser.ParseExpression();
        _diagnostics.AddRange(parser.Diagnostics);
        return expression;
    }

    private int FindTokenOnCurrentLine(SyntaxKind kind)
    {
        for (var i = _position; i < _tokens.Length; i++)
        {
            if (_tokens[i].Kind is SyntaxKind.NewLineToken or SyntaxKind.ColonToken or SyntaxKind.EndOfFileToken)
                return -1;
            if (_tokens[i].Kind == kind)
                return i;
        }

        return -1;
    }

    private int FindTopLevelTokenOnCurrentLine(SyntaxKind kind)
    {
        var parenDepth = 0;
        var bracketDepth = 0;
        for (var i = _position; i < _tokens.Length; i++)
        {
            var token = _tokens[i];
            if (token.Kind is SyntaxKind.NewLineToken or SyntaxKind.EndOfFileToken || (kind != SyntaxKind.ElseKeyword && token.Kind == SyntaxKind.ColonToken))
                return -1;
            if (token.Kind == SyntaxKind.OpenParenToken) parenDepth++;
            else if (token.Kind == SyntaxKind.CloseParenToken) parenDepth--;
            else if (token.Kind == SyntaxKind.OpenBracketToken) bracketDepth++;
            else if (token.Kind == SyntaxKind.CloseBracketToken) bracketDepth--;
            else if (token.Kind == kind && parenDepth == 0 && bracketDepth == 0) return i;
        }
        return -1;
    }

    private int FindTopLevelEqualsIndex(int start, int end)
    {
        var parenDepth = 0;
        var bracketDepth = 0;
        for (var i = start; i < end; i++)
        {
            var token = _tokens[i];
            if (token.Kind == SyntaxKind.OpenParenToken) parenDepth++;
            else if (token.Kind == SyntaxKind.CloseParenToken) parenDepth--;
            else if (token.Kind == SyntaxKind.OpenBracketToken) bracketDepth++;
            else if (token.Kind == SyntaxKind.CloseBracketToken) bracketDepth--;
            else if (token.Kind == SyntaxKind.EqualsToken && parenDepth == 0 && bracketDepth == 0) return i;
        }
        return -1;
    }

    private int FindLineEndIndex(int start)
    {
        var i = start;
        while (_tokens[i].Kind is not SyntaxKind.NewLineToken and not SyntaxKind.ColonToken and not SyntaxKind.ElseKeyword and not SyntaxKind.EndOfFileToken)
            i++;
        return i;
    }

    private int FindThenIndex()
    {
        for (var i = _position; i < _tokens.Length; i++)
        {
            if (_tokens[i].Kind == SyntaxKind.NewLineToken)
            {
                while (i + 1 < _tokens.Length && _tokens[i + 1].Kind == SyntaxKind.NewLineToken)
                    i++;
                return i + 1 < _tokens.Length && _tokens[i + 1].Kind == SyntaxKind.ThenKeyword ? i + 1 : -1;
            }
            if (_tokens[i].Kind == SyntaxKind.EndOfFileToken)
                return -1;
            if (_tokens[i].Kind == SyntaxKind.ThenKeyword)
                return i;
        }

        return -1;
    }

    private static bool IsRuntimeFileCommand(SyntaxToken token) =>
        token.Kind == SyntaxKind.PrintKeyword
        || token.Kind == SyntaxKind.IdentifierToken && token.Text.Equals("Print", StringComparison.OrdinalIgnoreCase)
        || token.Kind == SyntaxKind.IdentifierToken
        && token.Text.Equals("FileCopy", StringComparison.OrdinalIgnoreCase)
            || token.Kind == SyntaxKind.IdentifierToken && token.Text.Equals("Kill", StringComparison.OrdinalIgnoreCase)
            || token.Kind == SyntaxKind.IdentifierToken && token.Text.Equals("MkDir", StringComparison.OrdinalIgnoreCase)
            || token.Kind == SyntaxKind.IdentifierToken && token.Text.Equals("RmDir", StringComparison.OrdinalIgnoreCase)
            || token.Kind == SyntaxKind.IdentifierToken && token.Text.Equals("ChDir", StringComparison.OrdinalIgnoreCase)
            || token.Kind == SyntaxKind.IdentifierToken && token.Text.Equals("SetFileAttr", StringComparison.OrdinalIgnoreCase)
            || token.Kind == SyntaxKind.IdentifierToken && token.Text.Equals("Erase", StringComparison.OrdinalIgnoreCase)
        || token.Kind == SyntaxKind.IdentifierToken && token.Text.Equals("ChDrive", StringComparison.OrdinalIgnoreCase)
        || token.Kind == SyntaxKind.IdentifierToken && token.Text.Equals("Stop", StringComparison.OrdinalIgnoreCase);

    private ExpressionSyntax MissingExpression()
    {
        var span = new TextSpan(Current.Span.Start, 0);
        return new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, string.Empty, null, span));
    }

    private bool IsIdentifier(string text) =>
        Current.Kind == SyntaxKind.IdentifierToken
        && string.Equals(Current.Text, text, StringComparison.OrdinalIgnoreCase);

    private static SyntaxToken PromoteIdentifier(SyntaxToken token, SyntaxKind kind) =>
        new(kind, token.Text, token.Value, token.Span);

    private SyntaxToken Match(SyntaxKind kind)
    {
        if (Current.Kind == kind)
            return NextToken();

        var span = new TextSpan(Current.Span.Start, 0);
        _diagnostics.Add(new SyntaxDiagnostic(
            "XPS1012",
            $"Expected {kind} but found {Current.Kind}.",
            span));
        return new SyntaxToken(kind, string.Empty, null, span);
    }

    private SyntaxToken MatchIdentifier()
    {
        if (Current.Kind == SyntaxKind.IdentifierToken)
            return NextToken();

        if (Current.Kind is SyntaxKind.CallKeyword
            or SyntaxKind.OutputKeyword
            or SyntaxKind.ParentKeyword
            or SyntaxKind.MeKeyword)
        {
            var token = NextToken();
            return new SyntaxToken(SyntaxKind.IdentifierToken, token.Text, token.Value, token.Span);
        }

        return Match(SyntaxKind.IdentifierToken);
    }

    private SyntaxToken Current => _tokens[Math.Min(_position, _tokens.Length - 1)];

    private SyntaxKind PeekKind(int offset)
    {
        var index = Math.Min(_position + offset, _tokens.Length - 1);
        return _tokens[index].Kind;
    }

    private SyntaxToken NextToken()
    {
        var current = Current;
        _position++;
        return current;
    }
}
