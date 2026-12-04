using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

public readonly record struct RuntimeFeatures(
    bool Http,
    bool Json,
    bool JsonSchema,
    bool Xml,
    bool Csv,
    bool Database,
    bool HttpDatabase,
    bool Sqlite,
    bool MsSql,
    bool Attachments,
    bool Ui,
    bool Ai,
    bool Archive = false,
    bool Spreadsheet = false,
    bool NetworkTools = false,
    bool Image = false)
{
    public bool UsesApplicationCrypto { get; init; }

    public bool RequiresHttp => Http || HttpDatabase || Attachments || Ui;
    public bool RequiresJson => Json || JsonSchema || RequiresHttp || Database || Attachments || Ui || Image || Csv;
    public bool RequiresHttpDatabaseTypes => HttpDatabase || Attachments;

    public IEnumerable<(string Symbol, string AllowedTargets, string? Detail)> UnavailableFor(string runtimeIdentifier)
    {
        if (!runtimeIdentifier.Equals("browser-wasm", StringComparison.OrdinalIgnoreCase))
            yield break;
        if (Ai) yield return ("XPAi", "server target", "Keep AI credentials and requests on the server.");
        if (Sqlite) yield return ("XPDBSQLite", "server or desktop target", null);
        if (MsSql) yield return ("XPDbMsSql", "server or desktop target", null);
        if (NetworkTools) yield return ("NetworkTools", "server or desktop target", "Browser sandboxes do not expose native ICMP, sockets, TLS streams, or local network interface APIs.");
    }

    public static RuntimeFeatures Detect(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var code = PreprocessorFeatureGate.CodeOnly(source);

        var httpDatabase = PreprocessorFeatureGate.ContainsTypePrefixReference(code, "XPHttpDb") ||
                           PreprocessorFeatureGate.ContainsTypeReference(code, "XPDbSupabase");
        // XPDB is the common, case-insensitive prefix for every database backend.
        // Keep detection open-ended so new backends do not silently miss the shared
        // database runtime when they are added.
        var database = httpDatabase || PreprocessorFeatureGate.ContainsTypePrefixReference(code, "XPDB");
        var attachments = database && PreprocessorFeatureGate.ContainsCall(code, "Attachments");
        var jsonSchema = PreprocessorFeatureGate.ContainsTypeReference(code, "XPJsonSchema", "XPJsonValidationResult") ||
                         PreprocessorFeatureGate.ContainsCall(code, "XPJsonSchema.Parse", "XPJsonSchema.FromJson");

        return new RuntimeFeatures(
            Http: PreprocessorFeatureGate.ContainsTypeReference(code, "XPHttpClient", "XPHttpResponse", "NotesHTTPRequest", "XPNotesHTTPRequest"),
            Json: PreprocessorFeatureGate.ContainsTypeReference(
                  code, "XPJsonDocument", "XPJsonObject", "XPJsonArray", "XPJsonElement", "XPJSONNavigator") ||
                  PreprocessorFeatureGate.ContainsCall(
                      code, "XPJsonDocument.Parse", "JsonParse", "JsonStringify", "JsonEncode", "JsonDecode"),
            JsonSchema: jsonSchema,
            Xml: PreprocessorFeatureGate.ContainsTypePrefixReference(code, "XPXml") ||
                 PreprocessorFeatureGate.ContainsCall(code, "XPXmlDocument.Parse", "XmlParse", "XmlStringify", "XmlEscape"),
            Csv: AstSpreadsheetSupport.UsesWorksheetCsv(source) || PreprocessorFeatureGate.ContainsTypePrefixReference(code, "XPCsv") ||
                 PreprocessorFeatureGate.ContainsCall(
                     code, "XPCsvDocument.Parse", "XPCsvDocument.ParseBytes", "XPCsvDocument.Load", "CsvParse", "CsvParseBytes",
                     "CsvStringify", "CsvEscape", "ToCsv"),
            Database: database,
            HttpDatabase: httpDatabase,
            Sqlite: PreprocessorFeatureGate.ContainsTypeReference(code, "XPDBSQLite"),
            MsSql: PreprocessorFeatureGate.ContainsTypeReference(code, "XPDbMsSql"),
            Attachments: attachments,
            Ui: PreprocessorFeatureGate.ContainsTypeReference(code, "UIForm", "UIListView"),
            Ai: PreprocessorFeatureGate.ContainsAny(code, "XPAi", "XPAiResponse", "XPAITool"),
            Archive: PreprocessorFeatureGate.ContainsTypeReference(code, "Archive", "ArchiveEntry"),
            Spreadsheet: AstSpreadsheetSupport.UsesSpreadsheet(source),
            NetworkTools: PreprocessorFeatureGate.ContainsTypeReference(code, "NetworkTools", "NetworkPingResult", "NetworkTraceHop", "NetworkDnsResult", "NetworkPortResult", "NetworkUdpResult", "NetworkHttpResult", "NetworkTlsResult", "NetworkInterfaceInfo", "NetworkEndpointInfo"),
            Image: PreprocessorFeatureGate.ContainsTypeReference(code, "XPImage") || PreprocessorFeatureGate.ContainsCall(code, "XPImage.Load", "XPImage.FromBytes", "XPImage.FromBase64"));
    }

    public static RuntimeFeatures DetectAst(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var syntax = AstRuntimeFeatureSupport.ParseForRuntimeFeatureDetection(source);
        return Detect(syntax) with { UsesApplicationCrypto = AstRuntimeFeatureSupport.UsesApplicationCrypto(syntax) };
    }

    internal static RuntimeFeatures Detect(CompilationUnitSyntax syntax)
    {
        ArgumentNullException.ThrowIfNull(syntax);

        var httpDatabase = AstRuntimeFeatureSupport.HasTypePrefixReference(syntax, "XPHttpDb") ||
                           AstRuntimeFeatureSupport.HasTypeReference(syntax, "XPDbSupabase");
        // XPDB is the common, case-insensitive prefix for every database backend.
        var database = httpDatabase || AstRuntimeFeatureSupport.HasTypePrefixReference(syntax, "XPDB");
        var jsonSchema = AstRuntimeFeatureSupport.HasTypeReference(syntax, "XPJsonSchema", "XPJsonValidationResult") ||
                         AstRuntimeFeatureSupport.HasCall(syntax, "XPJsonSchema.Parse", "XPJsonSchema.FromJson");

        return new RuntimeFeatures(
            Http: AstRuntimeFeatureSupport.HasTypeReference(syntax, "XPHttpClient", "XPHttpResponse", "NotesHTTPRequest", "XPNotesHTTPRequest"),
            Json: AstRuntimeFeatureSupport.HasTypeReference(
                  syntax, "XPJsonDocument", "XPJsonObject", "XPJsonArray", "XPJsonElement", "XPJSONNavigator") ||
                  AstRuntimeFeatureSupport.HasCall(
                      syntax, "XPJsonDocument.Parse", "JsonParse", "JsonStringify", "JsonEncode", "JsonDecode"),
            JsonSchema: jsonSchema,
            Xml: AstRuntimeFeatureSupport.HasTypePrefixReference(syntax, "XPXml") ||
                 AstRuntimeFeatureSupport.HasCall(syntax, "XPXmlDocument.Parse", "XmlParse", "XmlStringify", "XmlEscape"),
            Csv: AstSpreadsheetSupport.UsesWorksheetCsv(syntax) || AstRuntimeFeatureSupport.HasTypePrefixReference(syntax, "XPCsv") ||
                 AstRuntimeFeatureSupport.HasCall(
                     syntax, "XPCsvDocument.Parse", "XPCsvDocument.ParseBytes", "XPCsvDocument.Load", "CsvParse", "CsvParseBytes",
                     "CsvStringify", "CsvEscape"),
            Database: database,
            HttpDatabase: httpDatabase,
            Sqlite: AstRuntimeFeatureSupport.HasTypeReference(syntax, "XPDBSQLite"),
            MsSql: AstRuntimeFeatureSupport.HasTypeReference(syntax, "XPDbMsSql"),
            Attachments: database && AstRuntimeFeatureSupport.HasCall(syntax, "Attachments"),
            Ui: AstRuntimeFeatureSupport.HasTypeReference(syntax, "UIForm", "UIListView"),
            Ai: AstRuntimeFeatureSupport.HasIdentifier(syntax, "XPAi", "XPAiResponse", "XPAITool"),
            Archive: AstRuntimeFeatureSupport.HasTypeReference(syntax, "Archive", "ArchiveEntry"),
            Spreadsheet: AstSpreadsheetSupport.UsesSpreadsheet(syntax),
            NetworkTools: AstRuntimeFeatureSupport.HasTypeReference(syntax,
                "NetworkTools", "NetworkPingResult", "NetworkTraceHop", "NetworkDnsResult", "NetworkPortResult",
                "NetworkUdpResult", "NetworkHttpResult", "NetworkTlsResult", "NetworkInterfaceInfo", "NetworkEndpointInfo"),
            Image: AstRuntimeFeatureSupport.HasTypeReference(syntax, "XPImage") ||
                   AstRuntimeFeatureSupport.HasCall(syntax, "XPImage.Load", "XPImage.FromBytes", "XPImage.FromBase64"))
        {
            UsesApplicationCrypto = AstRuntimeFeatureSupport.UsesApplicationCrypto(syntax)
        };
    }
}
