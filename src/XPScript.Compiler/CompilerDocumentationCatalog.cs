namespace XPScript.Compiler;

public sealed record CompilerDocumentationDefinition(
    string Id,
    string Kind,
    string Symbol);

public static class CompilerDocumentationCatalog
{
    private static readonly IReadOnlyDictionary<string, CompilerDocumentationDefinition> Definitions =
        new[]
        {
            Define("language.If", "language", "If"),
            Define("language.ForAll", "language", "ForAll"),
            Define("api.XPJsonSchema", "api", "XPJsonSchema"),
            Define("api.XPJsonSchema.Parse", "api", "XPJsonSchema.Parse"),
            Define("api.XPJsonSchema.FromJson", "api", "XPJsonSchema.FromJson"),
            Define("api.XPJsonSchema.Type", "api", "XPJsonSchema.Type"),
            Define("api.XPJsonSchema.AdditionalProperties", "api", "XPJsonSchema.AdditionalProperties"),
            Define("api.XPJsonSchema.AddString", "api", "XPJsonSchema.AddString"),
            Define("api.XPJsonSchema.Validate", "api", "XPJsonSchema.Validate"),
            Define("api.XPJsonSchema.IsValid", "api", "XPJsonSchema.IsValid"),
            Define("api.UIForm.SetValidationSchema", "api", "UIForm.SetValidationSchema"),
            Define("api.UIForm.ValidateData", "api", "UIForm.ValidateData"),
            Define("api.UIFile", "api", "UIFile"),
            Define("api.UIFile.Accept", "api", "UIFile.Accept"),
            Define("api.UIFile.MaxFileBytes", "api", "UIFile.MaxFileBytes"),
            Define("api.UIFile.Multiple", "api", "UIFile.Multiple"),
            Define("api.UIFile.SetFileOptions", "api", "UIFile.SetFileOptions"),
            Define("api.UIFile.SetFiles", "api", "UIFile.SetFiles"),
            Define("api.XPAi", "api", "XPAi"),
            Define("api.XPAi.AddTool", "api", "XPAi.AddTool"),
            Define("api.XPAi.HasTool", "api", "XPAi.HasTool"),
            Define("api.XPAi.GetTool", "api", "XPAi.GetTool"),
            Define("api.XPAi.GetToolNames", "api", "XPAi.GetToolNames"),
            Define("api.XPAi.ToolCount", "api", "XPAi.ToolCount"),
            Define("api.XPAi.RemoveTool", "api", "XPAi.RemoveTool"),
            Define("api.XPAi.ClearTools", "api", "XPAi.ClearTools"),
            Define("api.XPAi.AutoExecuteTools", "api", "XPAi.AutoExecuteTools"),
            Define("api.XPAi.MaxToolIterations", "api", "XPAi.MaxToolIterations"),
            Define("api.XPAi.SessionId", "api", "XPAi.SessionId"),
            Define("api.XPAi.HasSession", "api", "XPAi.HasSession"),
            Define("api.XPAi.SessionRequestProperty", "api", "XPAi.SessionRequestProperty"),
            Define("api.XPAi.ResetSession", "api", "XPAi.ResetSession"),
            Define("api.XPAi.NewRequest", "api", "XPAi.NewRequest"),
            Define("api.XPDBSQLite", "api", "XPDBSQLite"),
            Define("api.XPDBSQLite.Open", "api", "XPDBSQLite.Open"),
            Define("api.XPDBSQLite.Close", "api", "XPDBSQLite.Close"),
            Define("api.XPDBSQLite.Execute", "api", "XPDBSQLite.Execute"),
            Define("api.XPDBSQLite.Query", "api", "XPDBSQLite.Query"),
            Define("api.XPDBSQLite.Scalar", "api", "XPDBSQLite.Scalar"),
            Define("api.XPDBSQLite.BeginTransaction", "api", "XPDBSQLite.BeginTransaction"),
            Define("api.XPDBSQLite.Commit", "api", "XPDBSQLite.Commit"),
            Define("api.XPDBSQLite.Rollback", "api", "XPDBSQLite.Rollback"),
            Define("api.XPDBSQLite.Dispose", "api", "XPDBSQLite.Dispose"),
            Define("api.XPDBSQLite.QueryArray", "api", "XPDBSQLite.QueryArray"),
            Define("api.XPDBSQLite.GetRow", "api", "XPDBSQLite.GetRow"),
            Define("api.XPDBSQLite.SaveRow", "api", "XPDBSQLite.SaveRow"),
            Define("api.XPDBSQLite.LastInsertRowId", "api", "XPDBSQLite.LastInsertRowId"),
            Define("api.XPDBSQLite.DatabasePath", "api", "XPDBSQLite.DatabasePath"),
            Define("api.XPDBSQLite.ReadOnly", "api", "XPDBSQLite.ReadOnly"),
            Define("api.XPDBSQLite.IsOpen", "api", "XPDBSQLite.IsOpen"),
            Define("api.XPDBSQLite.InTransaction", "api", "XPDBSQLite.InTransaction"),
            Define("api.XPHttpClient", "api", "XPHttpClient"),
            Define("api.XPHttpClient.ClearHeaders", "api", "XPHttpClient.ClearHeaders"),
            Define("api.XPHttpClient.Dispose", "api", "XPHttpClient.Dispose"),
            Define("api.XPHttpClient.Timeout", "api", "XPHttpClient.Timeout"),
            Define("api.XPHttpRequest", "api", "XPHttpRequest"),
            Define("api.XPHttpRequest.Method", "api", "XPHttpRequest.Method"),
            Define("api.XPHttpRequest.Url", "api", "XPHttpRequest.Url"),
            Define("api.XPHttpRequest.Body", "api", "XPHttpRequest.Body"),
            Define("api.XPHttpResponse", "api", "XPHttpResponse"),
            Define("api.XPHttpResponse.StatusCode", "api", "XPHttpResponse.StatusCode"),
            Define("api.XPHttpResponse.StatusText", "api", "XPHttpResponse.StatusText"),
            Define("api.XPHttpResponse.Body", "api", "XPHttpResponse.Body"),
            Define("api.XPHttpResponse.BodyLength", "api", "XPHttpResponse.BodyLength"),
            Define("api.XPHttpResponse.ContentType", "api", "XPHttpResponse.ContentType"),
            Define("api.XPHttpResponse.IsSuccess", "api", "XPHttpResponse.IsSuccess"),
            Define("api.XPHttpResponse.Json", "api", "XPHttpResponse.Json"),
            Define("api.XPImage", "api", "XPImage"),
            Define("api.XPJsonArray", "api", "XPJsonArray"),
            Define("api.XPJsonArray.Add", "api", "XPJsonArray.Add"),
            Define("api.XPJsonArray.Get", "api", "XPJsonArray.Get"),
            Define("api.XPJsonArray.Set", "api", "XPJsonArray.Set"),
            Define("api.XPJsonArray.RemoveAt", "api", "XPJsonArray.RemoveAt"),
            Define("api.XPJsonArray.Count", "api", "XPJsonArray.Count"),
            Define("api.XPJsonDocument", "api", "XPJsonDocument"),
            Define("api.XPJsonDocument.Parse", "api", "XPJsonDocument.Parse"),
            Define("api.XPJsonDocument.Stringify", "api", "XPJsonDocument.Stringify"),
            Define("api.XPJsonDocument.Root", "api", "XPJsonDocument.Root"),
            Define("api.XPJsonDocument.ToObject", "api", "XPJsonDocument.ToObject"),
            Define("api.XPJsonObject.Stringify", "api", "XPJsonObject.Stringify"),
            Define("api.XPJsonObject.ToObject", "api", "XPJsonObject.ToObject"),
            Define("api.XPJsonArray.Stringify", "api", "XPJsonArray.Stringify"),
            Define("api.XPJsonArray.ToObject", "api", "XPJsonArray.ToObject"),
            Define("api.XPJsonElement.AsObject", "api", "XPJsonElement.AsObject"),
            Define("api.XPJsonElement.AsArray", "api", "XPJsonElement.AsArray"),
            Define("api.XPJsonElement.ToObject", "api", "XPJsonElement.ToObject"),
            Define("api.XPJsonElement", "api", "XPJsonElement"),
            Define("api.XPJsonElement.Type", "api", "XPJsonElement.Type"),
            Define("api.XPJsonElement.Value", "api", "XPJsonElement.Value"),
            Define("api.XPJsonObject", "api", "XPJsonObject"),
            Define("api.XPJsonObject.Get", "api", "XPJsonObject.Get"),
            Define("api.XPJsonObject.Set", "api", "XPJsonObject.Set"),
            Define("api.XPHttpClient.BasicAuthorization", "api", "XPHttpClient.BasicAuthorization"),
            Define("api.XPHttpClient.Delete", "api", "XPHttpClient.Delete"),
            Define("api.XPHttpClient.EncodePath", "api", "XPHttpClient.EncodePath"),
            Define("api.XPHttpClient.Get", "api", "XPHttpClient.Get"),
            Define("api.XPHttpClient.Patch", "api", "XPHttpClient.Patch"),
            Define("api.XPHttpClient.Post", "api", "XPHttpClient.Post"),
            Define("api.XPHttpClient.Put", "api", "XPHttpClient.Put"),
            Define("api.XPHttpClient.RemoveHeader", "api", "XPHttpClient.RemoveHeader"),
            Define("api.XPHttpClient.SetHeader", "api", "XPHttpClient.SetHeader"),
            Define("api.XPHttpResponse.SaveBodyToFile", "api", "XPHttpResponse.SaveBodyToFile"),
            Define("api.XPJsonObject.Remove", "api", "XPJsonObject.Remove"),
            Define("api.XPJsonObject.Contains", "api", "XPJsonObject.Contains"),
            Define("api.XPJsonObject.Count", "api", "XPJsonObject.Count"),
            Define("target.BrowserWasm", "target", "browser-wasm"),
            Define("target.ServerSide", "target", "ServerSide"),
            Define("security.Shell", "security", "Shell"),
            Define("security.DependencyAudit", "security", "dependency-audit")
        }.Concat(new[]
        {
            "XPAi", "XPAi.Model", "XPAi.Endpoint", "XPAi.Provider", "XPAi.CertificateValidation", "XPAi.EndpointPath", "XPAi.Timeout", "XPAi.Temperature", "XPAi.MaxOutputTokens", "XPAi.CollectStreamedResponse", "XPAi.ThrowOnHttpError", "XPAi.SystemPrompt", "XPAi.UserPrompt", "XPAi.JsonSchemaName", "XPAi.JsonSchemaStrict", "XPAi.HasJsonSchema", "XPAi.ResponseJsonSchema", "XPAi.AddMessage", "XPAi.ClearMessages", "XPAi.GetMessages", "XPAi.SetOption", "XPAi.RemoveOption", "XPAi.ClearOptions", "XPAi.SetHeader", "XPAi.RemoveHeader", "XPAi.ClearHeaders", "XPAi.SetPrompt", "XPAi.ClearPrompt", "XPAi.SetResultClass", "XPAi.SetJsonSchema", "XPAi.ClearJsonSchema", "XPAi.Cancel", "XPAi.Complete", "XPAi.Stream", "XPAi.StreamCallback", "XPAi.NewRequest", "XPAi.Dispose", "XPAi.AddTool", "XPAi.HasTool", "XPAi.GetTool", "XPAi.GetToolNames", "XPAi.ToolCount", "XPAi.RemoveTool", "XPAi.ClearTools", "XPAi.AutoExecuteTools", "XPAi.MaxToolIterations", "XPAi.SessionId", "XPAi.HasSession", "XPAi.SessionRequestProperty", "XPAi.ResetSession", "XPAiResponse", "XPAiResponse.StatusCode", "XPAiResponse.IsSuccess", "XPAiResponse.Model", "XPAiResponse.Text", "XPAiResponse.Content", "XPAiResponse.RawJson", "XPAiResponse.Usage", "XPAiResponse.HasJsonResult", "XPAiResponse.ResultJson", "XPAITool", "XPAITool.Name", "XPAITool.Description", "XPAITool.Timeout", "XPAITool.AddFunction", "XPAITool.AddParameter", "XPAITool.HasFunction", "XPAITool.FunctionCount", "XPAITool.RemoveFunction", "XPAITool.GetFunction", "XPAITool.GetFunctionNames", "XPAITool.SetRequestProperty", "XPAITool.RemoveRequestProperty", "XPAITool.ClearRequestProperties", "XPAITool.GetRequestContext", "XPAITool.ToJsonObject", "XPAITool.ToJson", "XPAIToolFunction", "XPAIToolFunction.ToolName", "XPAIToolFunction.Name", "XPAIToolFunction.Description", "XPAIToolFunction.CallbackName", "XPAIToolFunction.AddParameter", "XPAIToolFunction.RemoveParameter", "XPAIToolFunction.HasParameter", "XPAIToolFunction.ParameterCount", "XPAIToolCall", "XPAIToolCall.ToolName", "XPAIToolCall.FunctionName", "XPAIToolCall.CallId", "XPAIToolCall.Arguments", "XPAIToolCall.SessionId"
        }.Select(name => Define("api." + name, "api", name)))
        .Concat(new[]
        {
            "Request.Method", "Request.Path", "Request.PathInfo", "Request.QueryString",
            "Request.Query_String", "Request.Query_String_Decoded", "Request.ContentType",
            "Request.ContentLength", "Request.Host", "Request.Scheme", "Request.RemoteAddress",
            "Request.Protocol", "Request.Authorization", "Request.BearerToken", "Request.Headers",
            "Request.Cookies", "Request.CgiVariables", "Request.Body", "Request.Query",
            "Request.QueryFirst", "Request.QueryAll", "Request.Header", "Request.HeaderFirst",
            "Request.HeaderAll", "Request.Cookie", "Request.Cgi", "Request.BodyText",
            "Request.BodyBytes", "Request.Form", "Request.FormFirst", "Request.FormAll",
            "Request.FileFirst", "Request.Files",
            "Response.AppendHeader", "Response.BadRequest", "Response.Clear", "Response.Conflict",
            "Response.ContentType", "Response.Created", "Response.DeleteCookie", "Response.Forbidden",
            "Response.Json", "Response.NoContent", "Response.NotFound", "Response.OK",
            "Response.Problem", "Response.RemoveHeader", "Response.SetCookie", "Response.SetHeader",
            "Response.Unauthorized", "Response.Write", "Response.WriteBinary", "Server.HostingMode"
        }.Select(name => Define("api.web." + name, "api", name)))
        .Concat(AstApplicationSupport.Catalog.Concat(AstImageSupport.Catalog).Concat(AstCsvSupport.Catalog).Concat(AstXmlSupport.Catalog).Concat(AstHttpSupport.Catalog).Concat(AstSpreadsheetSupport.Catalog).Concat(AstSystemInventorySupport.Catalog).Concat(AstSqliteSupport.Catalog).Concat(AstMySqlSupport.Catalog).Concat(AstMsSqlSupport.Catalog).Concat(AstSupabaseSupport.Catalog).Select(x => Define(x.DocumentationId, "api", x.Name)))
        // Keep the documentation catalog total as new symbol families are
        // added. Explicit entries above retain stable human-facing names;
        // this closes the machine-interface invariant for every public symbol.
        .Concat(CompilerSymbolCatalog.All.Select(x => Define(x.DocumentationId, "api", x.Name)))
        .DistinctBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);

    public static CompilerDocumentationDefinition? Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return Definitions.TryGetValue(id.Trim(), out var definition) ? definition : null;
    }

    public static IReadOnlyCollection<CompilerDocumentationDefinition> All =>
        Definitions.Values.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();

    private static CompilerDocumentationDefinition Define(string id, string kind, string symbol) =>
        new(id, kind, symbol);
}
