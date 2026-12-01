using System.Text.RegularExpressions;
using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class NotesRuntimePreprocessor
{
    private const string NotesTypePattern = "NotesSession|NotesMail|NotesDatabase|NotesDatabaseAccess|NotesView|NotesDocumentCollection|NotesNoteCollection|NotesDocument|NotesItem|NotesRichTextItem|NotesRichTextNavigator|NotesRichTextParagraphStyle|NotesRichTextRange|NotesRichTextSection|NotesRichTextStyle|NotesRichTextTab|NotesRichTextTable|NotesRichTextDocLink|NotesName|NotesDateTime|NotesAgentResult|NotesAgent|NotesStream|NotesDXLImporter|NotesDXLExporter";

    private static readonly Dictionary<string, string[]> NothingReturningMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NotesDatabase"] = ["OpenView", "GetDocumentByNoteId", "OpenDocumentByNoteId", "GetDocumentByUNID", "OpenDocumentByUNID", "Search", "FTSearch", "RunAgent", "GetAgent"],
        ["NotesView"] = ["GetDocumentByKey", "GetFirstDocument", "GetNextDocument"],
        ["NotesDocumentCollection"] = ["GetFirstDocument", "GetNextDocument", "GetDocument"],
        ["NotesDocument"] = ["GetFirstItem"]
    };

    private static readonly Dictionary<string, string[]> NothingReturningProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NotesItem"] = ["DateTimeValue"],
        ["NotesRichTextItem"] = ["DateTimeValue"]
    };

    public string Transform(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.Contains("Notes", StringComparison.OrdinalIgnoreCase)) return source;

        var normalizedSource = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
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
        var output = new List<string>(lines.Length + 32);
        var notesVariables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notesVariableTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var notesDocuments = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notesItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var replacementIndex = 0;

        for (var index = 0; index < lines.Length; index++)
        {
            var raw = lines[index];
            var lineStart = lineStarts[index];
            var lineEnd = lineStart + raw.Length;
            if (multilineStringSpans.Any(span => span.Start < lineStart && span.End >= lineEnd))
            {
                output.Add(raw);
                continue;
            }

            var maskedRaw = raw;
            var literalReplacements = new Dictionary<string, string>(StringComparer.Ordinal);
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

            var dimNew = Regex.Match(line, $@"^Dim\s+([A-Za-z_]\w*)\s+As\s+New\s+({NotesTypePattern})\s*(?:\((.*)\))?\s*$", RegexOptions.IgnoreCase);
            if (dimNew.Success)
            {
                var name = dimNew.Groups[1].Value;
                var type = dimNew.Groups[2].Value;
                RegisterNotesVariable(name, type, notesVariables, notesVariableTypes, notesDocuments, notesItems);
                if (type.Equals("NotesSession", StringComparison.OrdinalIgnoreCase))
                {
                    AddLine(raw);
                    continue;
                }
                AddLine(indent + $"Dim {name} As Variant");
                AddLine(indent + $"{name} = {CreateExpression(type, dimNew.Groups[3].Value)}");
                continue;
            }

            var dim = Regex.Match(line, $@"^Dim\s+([A-Za-z_]\w*)\s+As\s+({NotesTypePattern})\s*$", RegexOptions.IgnoreCase);
            if (dim.Success)
            {
                var name = dim.Groups[1].Value;
                var type = dim.Groups[2].Value;
                RegisterNotesVariable(name, type, notesVariables, notesVariableTypes, notesDocuments, notesItems);
                AddLine(indent + $"Dim {name} As Variant");
                AddLine(indent + $"{name} = XPScriptNotes.NothingValue");
                continue;
            }

            var rewritten = line;
            var convertMimeAssignment = Regex.Match(rewritten, @"^([A-Za-z_]\w*)\.ConvertMIME\s*=\s*(.+)$", RegexOptions.IgnoreCase);
            if (convertMimeAssignment.Success && notesVariables.Contains(convertMimeAssignment.Groups[1].Value) &&
                notesVariableTypes.TryGetValue(convertMimeAssignment.Groups[1].Value, out var convertMimeType) &&
                convertMimeType.Equals("NotesSession", StringComparison.OrdinalIgnoreCase))
            {
                AddLine(indent + $"Call XPScriptNotes.SetConvertMIME({convertMimeAssignment.Groups[1].Value}, {convertMimeAssignment.Groups[2].Value})");
                continue;
            }

            var recycle = Regex.Match(rewritten, @"^(?:Call\s+)?([A-Za-z_]\w*)\.Recycle\s*\(\s*\)\s*$", RegexOptions.IgnoreCase);
            if (recycle.Success && notesVariables.Contains(recycle.Groups[1].Value))
            {
                var name = recycle.Groups[1].Value;
                AddLine(indent + $"Call XPScriptNotes.RecycleValue({name})");
                if (!notesVariableTypes.TryGetValue(name, out var recycledType) ||
                    !recycledType.Equals("NotesSession", StringComparison.OrdinalIgnoreCase))
                    AddLine(indent + $"{name} = XPScriptNotes.NothingValue");
                continue;
            }

            var set = Regex.Match(rewritten, @"^Set\s+([A-Za-z_]\w*)\s*=\s*(.+)$", RegexOptions.IgnoreCase);
            if (set.Success && notesVariables.Contains(set.Groups[1].Value))
            {
                var name = set.Groups[1].Value;
                var rhs = set.Groups[2].Value.Trim();
                foreach (var documentName in notesDocuments.OrderByDescending(value => value.Length)) rhs = RewriteDocumentItemValues(rhs, documentName);
                foreach (var itemName in notesItems.OrderByDescending(value => value.Length)) rhs = RewriteNotesItemValues(rhs, itemName);
                rhs = RewriteNothingReturningMembers(rhs, notesVariableTypes);
                rhs = rhs.Equals("Nothing", StringComparison.OrdinalIgnoreCase) ? "XPScriptNotes.NothingValue" : $"XPScriptNotes.NormalizeObjectResult({rhs})";
                var temp = "__notesReplacement" + (++replacementIndex).ToString(System.Globalization.CultureInfo.InvariantCulture);
                AddLine(indent + $"Dim {temp} As Variant");
                AddLine(indent + $"{temp} = {rhs}");
                AddLine(indent + $"Call XPScriptNotes.RecycleForReplacement({name}, {temp})");
                AddLine(indent + $"{name} = {temp}");
                continue;
            }

            foreach (var documentName in notesDocuments.OrderByDescending(value => value.Length)) rewritten = RewriteDocumentItemValues(rewritten, documentName);
            foreach (var itemName in notesItems.OrderByDescending(value => value.Length)) rewritten = RewriteNotesItemValues(rewritten, itemName);
            rewritten = RewriteNothingReturningMembers(rewritten, notesVariableTypes);
            AddLine(indent + rewritten);
        }
        return string.Join(Environment.NewLine, output);
    }

    private static void RegisterNotesVariable(string name, string type, ISet<string> notesVariables, IDictionary<string, string> notesVariableTypes, ISet<string> documents, ISet<string> items)
    {
        notesVariables.Add(name); notesVariableTypes[name] = type;
        if (type.Equals("NotesDocument", StringComparison.OrdinalIgnoreCase)) documents.Add(name);
        if (type.Equals("NotesItem", StringComparison.OrdinalIgnoreCase) || type.Equals("NotesRichTextItem", StringComparison.OrdinalIgnoreCase)) items.Add(name);
    }

    private static string RewriteNothingReturningMembers(string line, IReadOnlyDictionary<string, string> notesVariableTypes)
    {
        foreach (var pair in notesVariableTypes.OrderByDescending(value => value.Key.Length))
        {
            if (NothingReturningMethods.TryGetValue(pair.Value, out var methods)) foreach (var method in methods) line = WrapMethodCalls(line, pair.Key, method);
            if (NothingReturningProperties.TryGetValue(pair.Value, out var properties)) foreach (var property in properties) line = WrapPropertyRead(line, pair.Key, property);
        }
        return line;
    }

    private static string WrapMethodCalls(string line, string variableName, string methodName)
    {
        var pattern = new Regex($@"\b{Regex.Escape(variableName)}\.{Regex.Escape(methodName)}\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var offset = 0;
        while (offset < line.Length)
        {
            var match = pattern.Match(line, offset); if (!match.Success) break;
            if (IsInsideNothingNormalizer(line, match.Index)) { offset = match.Index + match.Length; continue; }
            var open = line.IndexOf('(', match.Index); var close = FindMatchingParen(line, open); if (close < 0) break;
            var call = line[match.Index..(close + 1)]; var replacement = "XPScriptNotes.NormalizeObjectResult(" + call + ")";
            line = line[..match.Index] + replacement + line[(close + 1)..]; offset = match.Index + replacement.Length;
        }
        return line;
    }

    private static string WrapPropertyRead(string line, string variableName, string propertyName)
    {
        var pattern = new Regex($@"\b{Regex.Escape(variableName)}\.{Regex.Escape(propertyName)}\b(?!\s*=)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return pattern.Replace(line, match => IsInsideNothingNormalizer(line, match.Index) ? match.Value : "XPScriptNotes.NormalizeObjectResult(" + match.Value + ")");
    }

    private static bool IsInsideNothingNormalizer(string line, int memberIndex)
    {
        const string prefix = "XPScriptNotes.NormalizeObjectResult("; var start = Math.Max(0, memberIndex - prefix.Length);
        return line.AsSpan(start, memberIndex - start).EndsWith(prefix, StringComparison.Ordinal);
    }

    private static string RewriteDocumentItemValues(string line, string documentName)
    {
        var pattern = new Regex($@"\b{Regex.Escape(documentName)}\.GetItemValue\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); var offset = 0;
        while (offset < line.Length)
        {
            var match = pattern.Match(line, offset); if (!match.Success) break; var open = line.IndexOf('(', match.Index); var close = FindMatchingParen(line, open); if (close < 0) break;
            var args = line[(open + 1)..close].Trim(); var next = close + 1; while (next < line.Length && char.IsWhiteSpace(line[next])) next++;
            string replacement; int consumedThrough;
            if (next < line.Length && line[next] == '(') { var indexClose = FindMatchingParen(line, next); if (indexClose < 0) break; var index = line[(next + 1)..indexClose].Trim(); replacement = $"XPScriptNotesValueApi.GetDocumentItemValueAt({documentName}, {args}, {index})"; consumedThrough = indexClose; }
            else { replacement = $"XPScriptNotesValueApi.GetDocumentItemValues({documentName}, {args})"; consumedThrough = close; }
            line = line[..match.Index] + replacement + line[(consumedThrough + 1)..]; offset = match.Index + replacement.Length;
        }
        return line;
    }

    private static string RewriteNotesItemValues(string line, string itemName)
    {
        var pattern = new Regex($@"\b{Regex.Escape(itemName)}\.Values\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); var offset = 0;
        while (offset < line.Length)
        {
            var match = pattern.Match(line, offset); if (!match.Success) break; var next = match.Index + match.Length; while (next < line.Length && char.IsWhiteSpace(line[next])) next++;
            if (next < line.Length && line[next] == '=') { offset = next + 1; continue; }
            string replacement; int consumedThrough = match.Index + match.Length - 1;
            if (next < line.Length && line[next] == '(') { var close = FindMatchingParen(line, next); if (close < 0) break; var index = line[(next + 1)..close].Trim(); replacement = $"XPScriptNotesValueApi.GetItemValueAt({itemName}, {index})"; consumedThrough = close; }
            else replacement = $"XPScriptNotesValueApi.GetItemValues({itemName})";
            line = line[..match.Index] + replacement + line[(consumedThrough + 1)..]; offset = match.Index + replacement.Length;
        }
        return line;
    }

    private static int FindMatchingParen(string text, int open)
    {
        var depth = 0; var inString = false;
        for (var i = open; i < text.Length; i++) { var c = text[i]; if (c == '"') { if (inString && i + 1 < text.Length && text[i + 1] == '"') { i++; continue; } inString = !inString; continue; } if (inString) continue; if (c == '(') depth++; else if (c == ')' && --depth == 0) return i; }
        return -1;
    }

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
