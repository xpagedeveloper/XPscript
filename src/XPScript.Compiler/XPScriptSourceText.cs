using System.Text;
using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal static class XPScriptSourceText
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static Encoding ResolveEncoding(string? name)
    {
        var value = (name ?? "utf-8").Trim();
        var normalized = value.Replace('_', '-').ToLowerInvariant();
        if (normalized is "utf8" or "utf-8") return StrictUtf8;
        if (normalized is "latin1" or "latin-1" or "iso-8859-1" or "iso8859-1" or "iso-ir-100" or "ibm819" or "cp819") return Encoding.Latin1;
        if (normalized is "windows-1252" or "cp1252" or "x-cp1252" or "ansi") value = "windows-1252";
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { return Encoding.GetEncoding(value, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback); }
        catch (ArgumentException) { throw new ArgumentException("Unsupported source charset '" + name + "'."); }
    }

    public static string ReadFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var (encoding, offset) = DetectBom(bytes);
        if (encoding is not null) return encoding.GetString(bytes, offset, bytes.Length - offset);

        string? charset = null;
        try
        {
            charset = ParseCharset(ReadOptionHeader(bytes));
            return ResolveEncoding(charset).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            var selected = string.IsNullOrWhiteSpace(charset) ? "utf-8" : charset;
            throw new CompilerException($"Source file contains invalid bytes for charset '{selected}'.", CompilerDiagnosticCodes.InvalidSyntax, "syntax");
        }
        catch (ArgumentException ex) { throw new CompilerException(ex.Message, CompilerDiagnosticCodes.InvalidSyntax, "syntax"); }
    }

    public static string? DetectBomCharset(ReadOnlySpan<byte> bytes)
    {
        var (encoding, _) = DetectBom(bytes.ToArray());
        return encoding?.WebName;
    }

    private static string ReadOptionHeader(byte[] bytes)
    {
        var lines = new List<string>();
        var offset = 0;
        while (offset < bytes.Length && offset < 4096)
        {
            var end = Array.IndexOf(bytes, (byte)'\n', offset);
            if (end < 0) end = Math.Min(bytes.Length, 4096);
            var line = Encoding.Latin1.GetString(bytes, offset, end - offset).TrimEnd('\r');
            var trimmed = line.Trim();
            if (trimmed.Length > 0 && !trimmed.StartsWith("Option ", StringComparison.OrdinalIgnoreCase)
                && !trimmed.StartsWith("'", StringComparison.Ordinal)
                && !trimmed.StartsWith("Rem ", StringComparison.OrdinalIgnoreCase)) break;
            lines.Add(line);
            offset = end + 1;
        }
        return string.Join("\n", lines);
    }

    private static string? ParseCharset(string header)
    {
        var parsed = new DeclarationParser(header + "\n").ParseCompilationUnit();
        return parsed.Declarations.OfType<OptionCharsetDeclarationSyntax>().FirstOrDefault()?.Name;
    }

    private static (Encoding? Encoding, int Offset) DetectBom(byte[] bytes)
    {
        if (HasPrefix(bytes, 0xEF, 0xBB, 0xBF)) return (new UTF8Encoding(false, true), 3);
        if (HasPrefix(bytes, 0xFF, 0xFE, 0x00, 0x00)) return (new UTF32Encoding(false, true, true), 4);
        if (HasPrefix(bytes, 0x00, 0x00, 0xFE, 0xFF)) return (new UTF32Encoding(true, true, true), 4);
        if (HasPrefix(bytes, 0xFF, 0xFE)) return (new UnicodeEncoding(false, true, true), 2);
        if (HasPrefix(bytes, 0xFE, 0xFF)) return (new UnicodeEncoding(true, true, true), 2);
        return (null, 0);
    }

    private static bool HasPrefix(byte[] bytes, params byte[] prefix) =>
        bytes.Length >= prefix.Length && bytes.AsSpan(0, prefix.Length).SequenceEqual(prefix);
}
