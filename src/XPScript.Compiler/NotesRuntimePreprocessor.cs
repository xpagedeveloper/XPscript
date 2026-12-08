using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class NotesRuntimePreprocessor
{
    private const string NotesTypePattern = "NotesSession|NotesMail|NotesDatabase|NotesDBDirectory|NotesDatabaseAccess|NotesView|NotesViewColumn|NotesDocumentCollection|NotesNoteCollection|NotesDocument|NotesItem|NotesRichTextItem|NotesRichTextNavigator|NotesRichTextParagraphStyle|NotesRichTextRange|NotesRichTextSection|NotesRichTextStyle|NotesColorObject|NotesRichTextTab|NotesRichTextTable|NotesRichTextDocLink|NotesName|NotesDateTime|NotesAgentResult|NotesAgent|NotesStream|NotesDXLImporter|NotesDXLExporter";
    private static readonly HashSet<string> NotesTypes = NotesTypePattern.Split('|').ToHashSet(StringComparer.OrdinalIgnoreCase);

    public string Transform(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var normalizedSource = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var parsedDeclarations = new DeclarationParser(normalizedSource).ParseCompilationUnit();
        if (!AstRuntimeFeatureSupport.IdentifierTokensIncludingTopLevel(parsedDeclarations)
                .Any(token => NotesTypes.Contains(token.Text)))
            return source;

        var lines = normalizedSource.Split('\n');
        var stringTokens = new Lexer(normalizedSource).Lex()
            .Where(token => token.Kind == SyntaxKind.StringToken)
            .ToArray();
        var stringSpans = stringTokens.Select(token => token.Span).ToArray();
        var multilineStringSpans = stringTokens
            .Where(token => token.Text.Length > 0 && (token.Text[0] is '{' or '|') && token.Text.Contains('\n'))
            .Select(token => token.Span)
            .ToArray();
        var literalMarkerPrefix = "__XPS_NOTES_LITERAL_";
        while (normalizedSource.Contains(literalMarkerPrefix, StringComparison.OrdinalIgnoreCase))
            literalMarkerPrefix += "_";
        var lineStarts = new int[lines.Length];
        for (var index = 1; index < lines.Length; index++)
            lineStarts[index] = lineStarts[index - 1] + lines[index - 1].Length + 1;
        var dimDeclarations = SyntaxNodeTraversal.Descendants(parsedDeclarations)
            .OfType<DimStatementSyntax>()
            .OrderBy(statement => statement.Span.Start)
            .ToArray();
        var moduleFieldDeclarations = parsedDeclarations.Declarations.OfType<ModuleFieldDeclarationSyntax>()
            .SelectMany(declaration => declaration.Fields)
            .OrderBy(field => field.Span.Start)
            .ToArray();
        var parsedStatements = SyntaxNodeTraversal.Descendants(parsedDeclarations)
            .OfType<StatementSyntax>()
            .ToArray();
        var procedureDeclarations = SyntaxNodeTraversal.Descendants(parsedDeclarations)
            .Where(node => node is SubDeclarationSyntax or FunctionDeclarationSyntax or ConstructorDeclarationSyntax or DestructorDeclarationSyntax or PropertyDeclarationSyntax)
            .OrderBy(node => node.Span.Start)
            .ToArray();
        var output = new List<string>(lines.Length + 32);
        var notesVariables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notesVariableTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var typedNotesVariables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notesDocuments = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notesItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notesScopes = new Stack<(int End, HashSet<string> Variables, Dictionary<string, string> Types, HashSet<string> TypedVariables, HashSet<string> Documents, HashSet<string> Items)>();
        var replacementIndex = 0;

        for (var index = 0; index < lines.Length; index++)
        {
            var raw = lines[index];
            var lineStart = lineStarts[index];
            var lineEnd = lineStart + raw.Length;
            while (notesScopes.TryPeek(out var endedScope) && endedScope.End <= lineStart)
            {
                notesScopes.Pop();
                notesVariables.Clear();
                notesVariables.UnionWith(endedScope.Variables);
                notesVariableTypes.Clear();
                foreach (var (name, type) in endedScope.Types)
                    notesVariableTypes.Add(name, type);
                typedNotesVariables.Clear();
                typedNotesVariables.UnionWith(endedScope.TypedVariables);
                notesDocuments.Clear();
                notesDocuments.UnionWith(endedScope.Documents);
                notesItems.Clear();
                notesItems.UnionWith(endedScope.Items);
            }
            var startingProcedure = procedureDeclarations.FirstOrDefault(procedure =>
                procedure.Span.Start >= lineStart && procedure.Span.Start <= lineEnd);
            if (startingProcedure is not null)
                notesScopes.Push((
                    startingProcedure.Span.End,
                    new HashSet<string>(notesVariables, notesVariables.Comparer),
                    new Dictionary<string, string>(notesVariableTypes, notesVariableTypes.Comparer),
                    new HashSet<string>(typedNotesVariables, typedNotesVariables.Comparer),
                    new HashSet<string>(notesDocuments, notesDocuments.Comparer),
                    new HashSet<string>(notesItems, notesItems.Comparer)));
            if (multilineStringSpans.Any(span => span.Start < lineStart && span.End >= lineEnd))
            {
                output.Add(raw);
                continue;
            }

            var maskedRaw = raw;
            var literalReplacements = new Dictionary<string, string>(StringComparer.Ordinal);
            var literalMappings = new List<(int Start, int End, string Marker)>();
            var lineStringSpans = stringSpans
                .Select(span => (Start: Math.Max(span.Start, lineStart), End: Math.Min(span.End, lineEnd)))
                .Where(span => span.Start < span.End)
                .OrderByDescending(span => span.Start);
            foreach (var span in lineStringSpans)
            {
                var marker = literalMarkerPrefix + literalReplacements.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "__";
                var localStart = span.Start - lineStart;
                var localLength = span.End - span.Start;
                literalReplacements.Add(marker, maskedRaw.Substring(localStart, localLength));
                literalMappings.Add((span.Start, span.End, marker));
                maskedRaw = maskedRaw[..localStart] + marker + maskedRaw[(localStart + localLength)..];
            }

            void AddLine(string value)
            {
                foreach (var (marker, literal) in literalReplacements)
                    value = value.Replace(marker, literal, StringComparison.Ordinal);
                output.Add(value);
            }

            var indent = maskedRaw[..(maskedRaw.Length - maskedRaw.TrimStart().Length)];
            var line = maskedRaw.Trim();

            var dimDeclaration = dimDeclarations.FirstOrDefault(statement =>
                statement.Span.Start >= lineStart && statement.Span.End <= lineEnd);
            var moduleFieldDeclaration = dimDeclaration is null
                ? moduleFieldDeclarations.FirstOrDefault(field => field.Span.Start >= lineStart && field.Span.End <= lineEnd)
                : null;
            var typeName = dimDeclaration?.TypeNameToken?.Text ?? moduleFieldDeclaration?.TypeIdentifier?.Text;
            var declaredName = dimDeclaration?.IdentifierToken.Text ?? moduleFieldDeclaration?.Identifier.Text;
            if (declaredName is not null && (typeName is null || !IsNotesType(typeName)))
            {
                notesVariables.Remove(declaredName);
                notesVariableTypes.Remove(declaredName);
                typedNotesVariables.Remove(declaredName);
                notesDocuments.Remove(declaredName);
                notesItems.Remove(declaredName);
            }
            if (typeName is not null && IsNotesType(typeName))
            {
                var name = dimDeclaration?.IdentifierToken.Text ?? moduleFieldDeclaration!.Identifier.Text;
                var type = typeName;
                typedNotesVariables.Remove(name);
                RegisterNotesVariable(name, type, notesVariables, notesVariableTypes, notesDocuments, notesItems);
                var localConstruction = dimDeclaration?.Initializer as NewExpressionSyntax;
                var isNewInitializer = localConstruction is not null || moduleFieldDeclaration?.IsNewInitializer == true;
                if (isNewInitializer &&
                    type.Equals("NotesSession", StringComparison.OrdinalIgnoreCase))
                {
                    typedNotesVariables.Add(name);
                    AddLine(raw);
                    continue;
                }
                var hasSupportedTypedModuleFieldInitializer = moduleFieldDeclaration is not null &&
                    !moduleFieldDeclaration.IsArray && !moduleFieldDeclaration.IsNewInitializer &&
                    (moduleFieldDeclaration.Initializer is null ||
                        moduleFieldDeclaration.Initializer is LiteralExpressionSyntax
                        {
                            LiteralToken.Kind: SyntaxKind.NothingKeyword or SyntaxKind.NullKeyword or SyntaxKind.EmptyKeyword
                        } || AstNotesRuntimeSurfaceSupport.IsTypedLocalType(type) &&
                        moduleFieldDeclaration.Initializer is CallExpressionSyntax or MemberAccessExpressionSyntax);
                if (dimDeclaration is null && moduleFieldDeclaration is not null &&
                    hasSupportedTypedModuleFieldInitializer &&
                    AstNotesRuntimeSurfaceSupport.IsTypedLocalType(type))
                {
                    typedNotesVariables.Add(name);
                    notesDocuments.Remove(name);
                    notesItems.Remove(name);
                    AddLine(raw);
                    continue;
                }
                if (dimDeclaration is not null &&
                    localConstruction is null &&
                    AstNotesRuntimeSurfaceSupport.IsTypedLocalType(type))
                {
                    typedNotesVariables.Add(name);
                    notesDocuments.Remove(name);
                    notesItems.Remove(name);
                    AddLine(raw);
                    continue;
                }
                AddLine(indent + $"Dim {name} As Variant");
                if (localConstruction is not null)
                {
                    var arguments = ConstructorArguments(normalizedSource, localConstruction.OpenParenToken, localConstruction.CloseParenToken);
                    AddLine(indent + $"{name} = {CreateExpression(type, arguments)}");
                }
                else if (moduleFieldDeclaration?.IsNewInitializer == true)
                {
                    var tokens = moduleFieldDeclaration.InitializerTokens;
                    var openIndex = tokens.ToList().FindIndex(token => token.Kind == SyntaxKind.OpenParenToken);
                    var closeIndex = tokens.ToList().FindLastIndex(token => token.Kind == SyntaxKind.CloseParenToken);
                    var arguments = openIndex >= 0 && closeIndex > openIndex
                        ? ConstructorArguments(normalizedSource, tokens[openIndex], tokens[closeIndex])
                        : string.Empty;
                    AddLine(indent + $"{name} = {CreateExpression(type, arguments)}");
                }
                else if (dimDeclaration?.Initializer is not null || moduleFieldDeclaration?.Initializer is not null)
                {
                    var initializer = dimDeclaration?.Initializer ?? moduleFieldDeclaration!.Initializer!;
                    var initializerText = normalizedSource.Substring(initializer.Span.Start, initializer.Span.Length);
                    AddLine(indent + $"{name} = XPScriptNotes.NormalizeObjectResult({initializerText})");
                }
                else
                {
                    AddLine(indent + $"{name} = XPScriptNotes.NothingValue");
                }
                continue;
            }

            var lineStatement = parsedStatements.FirstOrDefault(statement =>
                statement.Span.Start >= lineStart && statement.Span.End <= lineEnd &&
                string.Equals(raw.Trim(), normalizedSource.Substring(statement.Span.Start, statement.Span.Length), StringComparison.OrdinalIgnoreCase));
            lineStatement ??= new StatementParser(raw, lineStart).ParseStatement();

            var isConvertMimeAssignment = TryGetConvertMimeAssignment(lineStatement, normalizedSource, out var convertMimeTarget, out _) &&
                notesVariables.Contains(convertMimeTarget) &&
                notesVariableTypes.TryGetValue(convertMimeTarget, out var convertMimeType) &&
                convertMimeType.Equals("NotesSession", StringComparison.OrdinalIgnoreCase);

            var rewritten = line;
            var notesValuesRewritten = TryRewriteNotesItemValueReads(
                    lineStatement, line, normalizedSource, lineStart, raw.Length - raw.TrimStart().Length,
                    notesItems, notesDocuments, literalMappings, out var astValuesRewrite);
            if (notesValuesRewritten)
                rewritten = astValuesRewrite;
            var astNothingRewrite = string.Empty;
            var nothingStatement = lineStatement;
            var nothingSource = normalizedSource;
            var nothingLineStart = lineStart;
            var nothingIndentLength = raw.Length - raw.TrimStart().Length;
            IReadOnlyList<(int Start, int End, string Marker)> nothingLiteralMappings = literalMappings;
            if (notesValuesRewritten)
            {
                nothingStatement = new StatementParser(rewritten).ParseStatement();
                nothingSource = rewritten;
                nothingLineStart = 0;
                nothingIndentLength = 0;
                nothingLiteralMappings = Array.Empty<(int Start, int End, string Marker)>();
            }
            var notesNothingRewritten = TryRewriteNothingReturningMembers(
                nothingStatement, rewritten, nothingSource, nothingLineStart, nothingIndentLength,
                notesVariableTypes, typedNotesVariables, nothingLiteralMappings, out astNothingRewrite);
            if (notesNothingRewritten)
                rewritten = astNothingRewrite;
            if (TryGetStandaloneRecycleTarget(lineStatement, out var recycleTarget) && notesVariables.Contains(recycleTarget))
            {
                if (typedNotesVariables.Contains(recycleTarget))
                {
                    AddLine(indent + rewritten);
                    continue;
                }
                var name = recycleTarget;
                AddLine(indent + $"Call XPScriptNotes.RecycleValue({name})");
                if (!notesVariableTypes.TryGetValue(name, out var recycledType) ||
                    !recycledType.Equals("NotesSession", StringComparison.OrdinalIgnoreCase))
                    AddLine(indent + $"{name} = XPScriptNotes.NothingValue");
                continue;
            }

            if (TryGetNotesSetAssignment(lineStatement, out var setTarget) &&
                notesVariables.Contains(setTarget))
            {
                if (typedNotesVariables.Contains(setTarget))
                {
                    var typedSet = new StatementParser(rewritten).ParseStatement() as SetStatementSyntax
                        ?? throw new CompilerException("Typed Notes Set preservation lost its parsed assignment.");
                    if (typedSet.Expression is NewExpressionSyntax typedConstruction &&
                        notesVariableTypes.TryGetValue(setTarget, out var typedSetType))
                    {
                        var arguments = ConstructorArguments(rewritten, typedConstruction.OpenParenToken, typedConstruction.CloseParenToken);
                        var factory = CreateExpression(typedSetType, arguments);
                        rewritten = rewritten[..typedSet.Expression.Span.Start] + factory + rewritten[typedSet.Expression.Span.End..];
                    }
                    AddLine(indent + rewritten);
                    continue;
                }
                var name = setTarget;
                var rewrittenSet = new StatementParser(rewritten).ParseStatement() as SetStatementSyntax
                    ?? throw new CompilerException("Notes Set ownership normalization lost its parsed assignment.");
                var rhs = rewritten.Substring(rewrittenSet.Expression.Span.Start, rewrittenSet.Expression.Span.Length);
                rhs = rhs.Equals("Nothing", StringComparison.OrdinalIgnoreCase) ? "XPScriptNotes.NothingValue" : $"XPScriptNotes.NormalizeObjectResult({rhs})";
                var temp = "__notesReplacement" + (++replacementIndex).ToString(System.Globalization.CultureInfo.InvariantCulture);
                AddLine(indent + $"Dim {temp} As Variant");
                AddLine(indent + $"{temp} = {rhs}");
                AddLine(indent + $"Call XPScriptNotes.RecycleForReplacement({name}, {temp})");
                AddLine(indent + $"{name} = {temp}");
                continue;
            }

            if (isConvertMimeAssignment)
            {
                if (typedNotesVariables.Contains(convertMimeTarget))
                {
                    AddLine(indent + rewritten);
                    continue;
                }
                var rewrittenAssignment = new StatementParser(rewritten).ParseStatement();
                if (TryGetConvertMimeAssignment(rewrittenAssignment, rewritten, out var rewrittenTarget, out var rewrittenValue))
                {
                    AddLine(indent + $"Call XPScriptNotes.SetConvertMIME({rewrittenTarget}, {rewrittenValue})");
                    continue;
                }
            }
            AddLine(indent + rewritten);
        }
        return string.Join(Environment.NewLine, output);
    }

    private static void RegisterNotesVariable(string name, string type, ISet<string> notesVariables, IDictionary<string, string> notesVariableTypes, ISet<string> documents, ISet<string> items)
    {
        notesVariables.Add(name); notesVariableTypes[name] = type;
        documents.Remove(name);
        items.Remove(name);
        if (type.Equals("NotesDocument", StringComparison.OrdinalIgnoreCase)) documents.Add(name);
        if (type.Equals("NotesItem", StringComparison.OrdinalIgnoreCase) || type.Equals("NotesRichTextItem", StringComparison.OrdinalIgnoreCase)) items.Add(name);
    }

    private static bool IsNotesType(string typeName) => NotesTypes.Contains(typeName);

    private static bool TryGetStandaloneRecycleTarget(StatementSyntax? statement, out string targetName)
    {
        targetName = string.Empty;
        var expression = statement switch
        {
            CallStatementSyntax call => call.Expression,
            ExpressionStatementSyntax expressionStatement => expressionStatement.Expression,
            _ => null
        };
        if (expression is not CallExpressionSyntax { Arguments.Count: 0 } callExpression ||
            callExpression.Target is not MemberAccessExpressionSyntax
            {
                Expression: NameExpressionSyntax receiver,
                NameToken.Text: var memberName
            } || !memberName.Equals("Recycle", StringComparison.OrdinalIgnoreCase))
            return false;

        targetName = receiver.IdentifierToken.Text;
        return true;
    }

    private static bool TryGetConvertMimeAssignment(StatementSyntax? statement, string source, out string targetName, out string value)
    {
        targetName = string.Empty;
        value = string.Empty;
        if (statement is not AssignmentStatementSyntax { CompoundOperatorToken: null } assignment ||
            assignment.Target is not MemberAccessExpressionSyntax
            {
                Expression: NameExpressionSyntax receiver,
                NameToken.Text: var memberName
            } || !memberName.Equals("ConvertMIME", StringComparison.OrdinalIgnoreCase))
            return false;

        targetName = receiver.IdentifierToken.Text;
        value = assignment.Expression.Span.Length == 0
            ? string.Empty
            : source.Substring(assignment.Expression.Span.Start, assignment.Expression.Span.Length);
        return value.Length > 0;
    }

    private static bool TryGetNotesSetAssignment(StatementSyntax? statement, out string targetName)
    {
        targetName = string.Empty;
        if (statement is not SetStatementSyntax setStatement ||
            setStatement.Target is not NameExpressionSyntax target ||
            setStatement.Expression.Span.Length == 0)
            return false;

        targetName = target.IdentifierToken.Text;
        return true;
    }

    private static bool TryRewriteNotesItemValueReads(
        SyntaxNode? statement,
        string maskedLine,
        string source,
        int lineStart,
        int leadingWhitespaceLength,
        ISet<string> notesItems,
        ISet<string> notesDocuments,
        IReadOnlyList<(int Start, int End, string Marker)> literalMappings,
        out string rewrittenLine)
    {
        rewrittenLine = string.Empty;
        if (statement is null || (notesItems.Count == 0 && notesDocuments.Count == 0))
            return false;

        var nodes = SyntaxNodeTraversal.Descendants(statement).ToArray();
        var allValueCalls = nodes.OfType<CallExpressionSyntax>()
            .Where(call => IsNotesValueRewriteCall(call, notesItems, notesDocuments))
            .ToArray();
        var callTargets = allValueCalls
            .Select(call => call.Target)
            .OfType<MemberAccessExpressionSyntax>()
            .ToHashSet(ReferenceEqualityComparer.Instance);
        var assignmentTargets = nodes.OfType<AssignmentStatementSyntax>().Select(assignment => assignment.Target)
            .Concat(nodes.OfType<SetStatementSyntax>().Select(assignment => assignment.Target))
            .ToHashSet(ReferenceEqualityComparer.Instance);
        var outerValueCalls = allValueCalls
            .Where(call => !allValueCalls.Any(parent => parent != call &&
                parent.Span.Start <= call.Span.Start && parent.Span.End >= call.Span.End))
            .ToArray();
        var propertyReads = nodes.OfType<MemberAccessExpressionSyntax>()
            .Where(member => IsNotesItemValuesMember(member, notesItems) &&
                !callTargets.Contains(member) && !assignmentTargets.Contains(member) &&
                !outerValueCalls.Any(call => call.Span.Start <= member.Span.Start && call.Span.End >= member.Span.End))
            .ToArray();

        if (outerValueCalls.Length + propertyReads.Length == 0)
            return false;

        var replacements = new List<(TextSpan Span, string Text)>();
        foreach (var call in outerValueCalls)
            replacements.Add((call.Span, RewriteNotesItemValueCall(call, source, notesItems, notesDocuments, literalMappings)));
        foreach (var member in propertyReads)
        {
            var itemName = ((NameExpressionSyntax)member.Expression).IdentifierToken.Text;
            replacements.Add((member.Span, $"XPScriptNotesValueApi.GetItemValues({itemName})"));
        }
        var orderedReplacements = replacements.OrderBy(replacement => replacement.Span.Start).ToArray();
        for (var index = 1; index < orderedReplacements.Length; index++)
            if (orderedReplacements[index].Span.Start < orderedReplacements[index - 1].Span.End)
                return false;

        foreach (var (span, replacement) in replacements.OrderByDescending(replacement => replacement.Span.Start))
        {
            var start = MapSourceOffsetToMaskedLine(span.Start, lineStart, leadingWhitespaceLength, literalMappings);
            var end = MapSourceOffsetToMaskedLine(span.End, lineStart, leadingWhitespaceLength, literalMappings);
            if (start < 0 || end < start || end > maskedLine.Length)
                return false;
            maskedLine = maskedLine[..start] + replacement + maskedLine[end..];
        }
        rewrittenLine = maskedLine;
        return true;
    }

    private static bool IsNotesItemValuesCall(CallExpressionSyntax call, ISet<string> notesItems) =>
        call.Target is MemberAccessExpressionSyntax member && IsNotesItemValuesMember(member, notesItems);

    private static bool IsDocumentGetItemValueCall(CallExpressionSyntax call, ISet<string> notesDocuments) =>
        call.Arguments.Count > 0 && call.Target is MemberAccessExpressionSyntax member &&
        member.NameToken.Text.Equals("GetItemValue", StringComparison.OrdinalIgnoreCase) &&
        member.Expression is NameExpressionSyntax receiver && notesDocuments.Contains(receiver.IdentifierToken.Text);

    private static bool IsDocumentIndexedItemValueCall(CallExpressionSyntax call, ISet<string> notesDocuments) =>
        call.Target is CallExpressionSyntax itemValueCall && IsDocumentGetItemValueCall(itemValueCall, notesDocuments) &&
        call.Arguments.Count > 0;

    private static bool IsNotesValueRewriteCall(
        CallExpressionSyntax call,
        ISet<string> notesItems,
        ISet<string> notesDocuments) =>
        IsNotesItemValuesCall(call, notesItems) || IsDocumentGetItemValueCall(call, notesDocuments) ||
        IsDocumentIndexedItemValueCall(call, notesDocuments);

    private static bool IsNotesItemValuesMember(MemberAccessExpressionSyntax member, ISet<string> notesItems) =>
        member.NameToken.Text.Equals("Values", StringComparison.OrdinalIgnoreCase) &&
        member.Expression is NameExpressionSyntax receiver && notesItems.Contains(receiver.IdentifierToken.Text);

    private static string RewriteNotesItemValueCall(
        CallExpressionSyntax call,
        string source,
        ISet<string> notesItems,
        ISet<string> notesDocuments,
        IReadOnlyList<(int Start, int End, string Marker)> literalMappings)
    {
        if (IsDocumentIndexedItemValueCall(call, notesDocuments))
        {
            var itemValueCall = (CallExpressionSyntax)call.Target;
            var itemValueMember = (MemberAccessExpressionSyntax)itemValueCall.Target;
            var documentName = ((NameExpressionSyntax)itemValueMember.Expression).IdentifierToken.Text;
            var itemNameArguments = itemValueCall.Arguments
                .Select(argument => RewriteNotesItemValueExpression(argument, source, notesItems, notesDocuments, literalMappings));
            var indexArguments = call.Arguments
                .Select(argument => RewriteNotesItemValueExpression(argument, source, notesItems, notesDocuments, literalMappings));
            return $"XPScriptNotesValueApi.GetDocumentItemValueAt({documentName}, {string.Join(", ", itemNameArguments)}, {string.Join(", ", indexArguments)})";
        }
        if (IsDocumentGetItemValueCall(call, notesDocuments))
        {
            var itemValueMember = (MemberAccessExpressionSyntax)call.Target;
            var documentName = ((NameExpressionSyntax)itemValueMember.Expression).IdentifierToken.Text;
            var itemNameArguments = call.Arguments
                .Select(argument => RewriteNotesItemValueExpression(argument, source, notesItems, notesDocuments, literalMappings));
            return $"XPScriptNotesValueApi.GetDocumentItemValues({documentName}, {string.Join(", ", itemNameArguments)})";
        }

        var member = (MemberAccessExpressionSyntax)call.Target;
        var itemName = ((NameExpressionSyntax)member.Expression).IdentifierToken.Text;
        if (call.Arguments.Count == 0)
            return $"XPScriptNotesValueApi.GetItemValues({itemName})";

        var arguments = call.Arguments
            .Select(argument => RewriteNotesItemValueExpression(argument, source, notesItems, notesDocuments, literalMappings));
        return $"XPScriptNotesValueApi.GetItemValueAt({itemName}, {string.Join(", ", arguments)})";
    }

    private static string RewriteNotesItemValueExpression(
        ExpressionSyntax expression,
        string source,
        ISet<string> notesItems,
        ISet<string> notesDocuments,
        IReadOnlyList<(int Start, int End, string Marker)> literalMappings)
    {
        if (expression is CallExpressionSyntax call && IsNotesValueRewriteCall(call, notesItems, notesDocuments))
            return RewriteNotesItemValueCall(call, source, notesItems, notesDocuments, literalMappings);
        if (expression is MemberAccessExpressionSyntax member && IsNotesItemValuesMember(member, notesItems))
        {
            var itemName = ((NameExpressionSyntax)member.Expression).IdentifierToken.Text;
            return $"XPScriptNotesValueApi.GetItemValues({itemName})";
        }

        var nodes = SyntaxNodeTraversal.Descendants(expression).ToArray();
        var calls = nodes.OfType<CallExpressionSyntax>()
            .Where(call => IsNotesValueRewriteCall(call, notesItems, notesDocuments)).ToArray();
        var outerCalls = calls.Where(call => !calls.Any(parent => parent != call &&
            parent.Span.Start <= call.Span.Start && parent.Span.End >= call.Span.End)).ToArray();
        var callTargets = calls.Select(call => (MemberAccessExpressionSyntax)call.Target)
            .ToHashSet(ReferenceEqualityComparer.Instance);
        var properties = nodes.OfType<MemberAccessExpressionSyntax>()
            .Where(candidate => IsNotesItemValuesMember(candidate, notesItems) && !callTargets.Contains(candidate) &&
                !outerCalls.Any(call => call.Span.Start <= candidate.Span.Start && call.Span.End >= candidate.Span.End))
            .ToArray();
        var replacements = outerCalls
            .Select(call => (call.Span, Text: RewriteNotesItemValueCall(call, source, notesItems, notesDocuments, literalMappings)))
            .Concat(properties.Select(candidate =>
            {
                var name = ((NameExpressionSyntax)candidate.Expression).IdentifierToken.Text;
                return (candidate.Span, Text: $"XPScriptNotesValueApi.GetItemValues({name})");
            }))
            .OrderByDescending(replacement => replacement.Span.Start)
            .ToArray();

        var text = MaskSourceSpan(expression.Span.Start, expression.Span.End, source, literalMappings);
        foreach (var replacement in replacements)
        {
            var start = MapSourceOffsetToMaskedLine(replacement.Span.Start, expression.Span.Start, 0, literalMappings);
            var end = MapSourceOffsetToMaskedLine(replacement.Span.End, expression.Span.Start, 0, literalMappings);
            text = text[..start] + replacement.Text + text[end..];
        }
        return text;
    }

    private static string MaskSourceSpan(
        int start,
        int end,
        string source,
        IReadOnlyList<(int Start, int End, string Marker)> literalMappings)
    {
        var text = source[start..end];
        foreach (var literal in literalMappings
                     .Where(literal => literal.Start >= start && literal.End <= end)
                     .OrderByDescending(literal => literal.Start))
        {
            var localStart = literal.Start - start;
            text = text[..localStart] + literal.Marker + text[(localStart + literal.End - literal.Start)..];
        }
        return text;
    }

    private static bool TryRewriteNothingReturningMembers(
        SyntaxNode? statement,
        string maskedLine,
        string source,
        int lineStart,
        int leadingWhitespaceLength,
        IReadOnlyDictionary<string, string> notesVariableTypes,
        ISet<string> typedNotesVariables,
        IReadOnlyList<(int Start, int End, string Marker)> literalMappings,
        out string rewrittenLine)
    {
        rewrittenLine = string.Empty;
        if (statement is null || notesVariableTypes.Count == 0)
            return false;

        var nodes = SyntaxNodeTraversal.Descendants(statement).ToArray();
        var normalizers = nodes.OfType<CallExpressionSyntax>()
            .Where(call => call.Target is MemberAccessExpressionSyntax
                {
                    Expression: NameExpressionSyntax receiver,
                    NameToken.Text: var methodName
                } && receiver.IdentifierToken.Text.Equals("XPScriptNotes", StringComparison.OrdinalIgnoreCase) &&
                methodName.Equals("NormalizeObjectResult", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        bool IsAlreadyNormalized(TextSpan span) => normalizers.Any(normalizer =>
            normalizer.Arguments.Any(argument => argument.Span.Start <= span.Start && argument.Span.End >= span.End));

        bool IsNothingReturningCall(CallExpressionSyntax call)
        {
            if (call.Target is not MemberAccessExpressionSyntax
                {
                    Expression: NameExpressionSyntax receiver,
                    NameToken.Text: var methodName
                } || !notesVariableTypes.TryGetValue(receiver.IdentifierToken.Text, out var receiverType) ||
                typedNotesVariables.Contains(receiver.IdentifierToken.Text) ||
                !AstNotesRuntimeSurfaceSupport.IsNothingReturningMethod(receiverType, methodName))
                return false;
            return !IsAlreadyNormalized(call.Span);
        }

        bool IsNothingReturningProperty(MemberAccessExpressionSyntax member)
        {
            if (member.Expression is not NameExpressionSyntax receiver ||
                !notesVariableTypes.TryGetValue(receiver.IdentifierToken.Text, out var receiverType) ||
                typedNotesVariables.Contains(receiver.IdentifierToken.Text) ||
                !AstNotesRuntimeSurfaceSupport.IsNothingReturningProperty(receiverType, member.NameToken.Text))
                return false;
            return !IsAlreadyNormalized(member.Span);
        }

        string RewriteCall(CallExpressionSyntax call)
        {
            var target = MaskSourceSpan(call.Target.Span.Start, call.Target.Span.End, source, literalMappings);
            var arguments = call.Arguments.Select(RewriteExpression);
            return $"XPScriptNotes.NormalizeObjectResult({target}({string.Join(", ", arguments)}))";
        }

        string RewriteProperty(MemberAccessExpressionSyntax member) =>
            $"XPScriptNotes.NormalizeObjectResult({MaskSourceSpan(member.Span.Start, member.Span.End, source, literalMappings)})";

        string RewriteExpression(ExpressionSyntax expression)
        {
            if (expression is CallExpressionSyntax call && IsNothingReturningCall(call))
                return RewriteCall(call);
            if (expression is MemberAccessExpressionSyntax member && IsNothingReturningProperty(member))
                return RewriteProperty(member);

            var expressionNodes = SyntaxNodeTraversal.Descendants(expression).ToArray();
            var nestedCalls = expressionNodes.OfType<CallExpressionSyntax>()
                .Where(IsNothingReturningCall).ToArray();
            var outerCalls = nestedCalls.Where(call => !nestedCalls.Any(parent => parent != call &&
                parent.Span.Start <= call.Span.Start && parent.Span.End >= call.Span.End)).ToArray();
            var nestedCallTargets = nestedCalls.Select(call => (MemberAccessExpressionSyntax)call.Target)
                .ToHashSet(ReferenceEqualityComparer.Instance);
            var nestedProperties = expressionNodes.OfType<MemberAccessExpressionSyntax>()
                .Where(IsNothingReturningProperty).Where(candidate => !nestedCallTargets.Contains(candidate) &&
                    !outerCalls.Any(call => call.Span.Start <= candidate.Span.Start && call.Span.End >= candidate.Span.End))
                .ToArray();
            var nestedReplacements = outerCalls
                .Select(call => (call.Span, Text: RewriteCall(call)))
                .Concat(nestedProperties.Select(candidate => (candidate.Span, Text: RewriteProperty(candidate))))
                .OrderByDescending(replacement => replacement.Span.Start)
                .ToArray();
            var text = MaskSourceSpan(expression.Span.Start, expression.Span.End, source, literalMappings);
            foreach (var replacement in nestedReplacements)
            {
                var start = MapSourceOffsetToMaskedLine(replacement.Span.Start, expression.Span.Start, 0, literalMappings);
                var end = MapSourceOffsetToMaskedLine(replacement.Span.End, expression.Span.Start, 0, literalMappings);
                text = text[..start] + replacement.Text + text[end..];
            }
            return text;
        }

        var calls = nodes.OfType<CallExpressionSyntax>().Where(IsNothingReturningCall).ToArray();
        var outerCalls = calls.Where(call => !calls.Any(parent => parent != call &&
            parent.Span.Start <= call.Span.Start && parent.Span.End >= call.Span.End)).ToArray();
        var callTargets = calls.Select(call => (MemberAccessExpressionSyntax)call.Target)
            .ToHashSet(ReferenceEqualityComparer.Instance);
        var assignmentTargets = nodes.OfType<AssignmentStatementSyntax>().Select(assignment => assignment.Target)
            .Concat(nodes.OfType<SetStatementSyntax>().Select(assignment => assignment.Target))
            .ToHashSet(ReferenceEqualityComparer.Instance);
        var properties = nodes.OfType<MemberAccessExpressionSyntax>()
            .Where(member => IsNothingReturningProperty(member) && !callTargets.Contains(member) &&
                !assignmentTargets.Contains(member) &&
                !outerCalls.Any(call => call.Span.Start <= member.Span.Start && call.Span.End >= member.Span.End))
            .ToArray();
        var replacements = outerCalls
            .Select(call => (call.Span, Text: RewriteCall(call)))
            .Concat(properties.Select(member =>
                (member.Span, Text: RewriteProperty(member))))
            .OrderBy(replacement => replacement.Span.Start)
            .ToArray();
        if (replacements.Length == 0)
            return false;
        foreach (var replacement in replacements.OrderByDescending(replacement => replacement.Span.Start))
        {
            var start = MapSourceOffsetToMaskedLine(replacement.Span.Start, lineStart, leadingWhitespaceLength, literalMappings);
            var end = MapSourceOffsetToMaskedLine(replacement.Span.End, lineStart, leadingWhitespaceLength, literalMappings);
            if (start < 0 || end < start || end > maskedLine.Length)
                return false;
            maskedLine = maskedLine[..start] + replacement.Text + maskedLine[end..];
        }
        rewrittenLine = maskedLine;
        return true;
    }

    private static int MapSourceOffsetToMaskedLine(
        int sourceOffset,
        int lineStart,
        int leadingWhitespaceLength,
        IReadOnlyList<(int Start, int End, string Marker)> literalMappings)
    {
        var removedLength = literalMappings
            .Where(literal => literal.Start >= lineStart && literal.End <= sourceOffset)
            .Sum(literal => literal.End - literal.Start - literal.Marker.Length);
        return sourceOffset - lineStart - leadingWhitespaceLength - removedLength;
    }

    private static string ConstructorArguments(string source, SyntaxToken? openParen, SyntaxToken? closeParen) =>
        openParen is { } open && closeParen is { } close
            ? source[open.Span.End..close.Span.Start]
            : string.Empty;

    private static string CreateExpression(string type, string rawArguments)
    {
        var args = rawArguments.Trim();
        if (!type.Equals("NotesSession", StringComparison.OrdinalIgnoreCase)) throw new CompilerException($"{type} objects must be created from NotesSession, NotesDatabase, NotesView, or NotesDocument.");
        // Keep declaration-form construction on the compatibility path until
        // Notes locals carry typed API and recycle metadata in the AST.
        return string.IsNullOrWhiteSpace(args)
            ? "XPScriptNotes.CreateSession()"
            : $"XPScriptNotes.CreateSession({args})";
    }

}
