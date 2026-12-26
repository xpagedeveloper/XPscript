using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

var repo = Path.GetFullPath(args.Length == 0 ? "." : args[0]);
var output = Path.Combine(repo, "out", "http-ast-probe", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(output);
using var cancellation = new CancellationTokenSource();
using var valid = Certificate(false);
using var expired = Certificate(true);
using var plain = new TcpListener(IPAddress.Loopback, 0);
using var tls = new TcpListener(IPAddress.Loopback, 0);
using var oldTls = new TcpListener(IPAddress.Loopback, 0);
plain.Start(); tls.Start(); oldTls.Start();
var handlers = new System.Collections.Concurrent.ConcurrentBag<Task>();
var tasks = new[] { Serve(plain, null), Serve(tls, valid), Serve(oldTls, expired) };
var arguments = new[] { $"http://127.0.0.1:{Port(plain)}", $"https://localhost:{Port(tls)}/get",
    $"https://127.0.0.1:{Port(tls)}/get", $"https://localhost:{Port(oldTls)}/get" };
try
{
    if (args.Contains("--uifile-web-only"))
    {
        var boundary = "xps-ui-file-probe";
        var body = Encoding.UTF8.GetBytes(
            $"--{boundary}\r\nContent-Disposition: form-data; name=\"validUpload\"; filename=\"note.txt\"\r\nContent-Type: text/plain\r\n\r\nabc\r\n" +
            $"--{boundary}\r\nContent-Disposition: form-data; name=\"upload\"; filename=\"second.txt\"\r\nContent-Type: text/plain\r\n\r\ndef\r\n" +
            $"--{boundary}\r\nContent-Disposition: form-data; name=\"upload\"; filename=\"third.txt\"\r\nContent-Type: text/plain\r\n\r\nghi\r\n--{boundary}--\r\n");
        var request = new XPScript.Web.Runtime.XpsWebRequest(
            "POST", "/", "", "", new Dictionary<string, IReadOnlyList<string>>(),
            $"multipart/form-data; boundary={boundary}", body.Length, body, "localhost", "http", null, "HTTP/1.1", new Dictionary<string, string>());
        var context = new XPScript.Web.Runtime.XpsWebContext(
            request, new XPScript.Web.Runtime.XpsWebResponse(),
            new XPScript.Web.Runtime.XpsServerInfo("probe", ".", XPScript.Web.Runtime.XpsWebHostingMode.Kestrel, DateTimeOffset.UtcNow, "probe"),
            new XPScript.Web.Runtime.XpsWebPrincipal(false), new XPScript.Web.Runtime.XpsApplicationState());
        using (XPScript.Web.Runtime.XpsWebContextAccessor.Push(context))
        {
            var bridge = typeof(XPScript.Web.Runtime.XpsUIWebRuntimeBridge);
            var fileJson = bridge.GetMethod("FileJson")!;
            var validJson = (string)fileJson.Invoke(null, ["validUpload", 3L, false, "text/plain"])!;
            using (var document = System.Text.Json.JsonDocument.Parse(validJson))
            {
                var file = document.RootElement;
                if (file.GetProperty("fileName").GetString() != "note.txt" || file.GetProperty("contentType").GetString() != "text/plain" ||
                    file.GetProperty("length").GetInt64() != 3 || file.GetProperty("base64").GetString() != "YWJj")
                    throw new Exception("UIFile web bridge did not return the canonical Base64 metadata object.");
            }
            var wildcardJson = (string)fileJson.Invoke(null, ["validUpload", 3L, false, "text/*"])!;
            if (string.IsNullOrWhiteSpace(wildcardJson)) throw new Exception("UIFile web bridge rejected a matching MIME wildcard.");
            var oversized = false;
            try { _ = fileJson.Invoke(null, ["validUpload", 2L, false, "text/plain"]); }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { oversized = true; }
            if (!oversized) throw new Exception("UIFile web bridge ignored the configured byte limit.");
            var single = false;
            try { _ = fileJson.Invoke(null, ["upload", 10L, false, "text/plain"]); }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { single = true; }
            if (!single) throw new Exception("UIFile web bridge allowed multiple uploads for a single-file field.");
            var filtered = false;
            try { _ = fileJson.Invoke(null, ["upload", 10L, true, ".png"]); }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { filtered = true; }
            if (!filtered) throw new Exception("UIFile web bridge ignored the configured Accept filter.");
        }
        Console.WriteLine("AST_UIFILE_WEB_UPLOAD_VALIDATION_OK");
        return;
    }
    var compiler = Environment.GetEnvironmentVariable("XPSCRIPT_COMPILER_PATH")
        ?? Path.Combine(repo, "src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll");
    if (args.Contains("--stream-only"))
    {
        var streamOutput = Path.Combine(output, "ai-stream");
        await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-stream-next.xps"), "-o", streamOutput]);
        if ((await Run("dotnet", [Path.Combine(streamOutput, "Generated.dll")])).Trim() != "XPAI_STREAM_OK")
            throw new Exception("XPAi streaming regression failed.");
        Console.WriteLine("AST_XPAI_STREAM_OK");
        return;
    }
    if (args.Contains("--xpai-overloads-only"))
    {
        var overloadOutput = Path.Combine(output, "xpai-overloads-only");
        await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-overloads-next.xps"), "-o", overloadOutput, "--debug"]);
        if ((await Run("dotnet", [Path.Combine(overloadOutput, "Generated.dll")],
            new Dictionary<string, string> { ["XPSCRIPT_AI_OVERLOAD_TEST_AI"] = arguments[0] + "/ai-overloads", ["XPSCRIPT_AI_STREAM_OVERLOAD_TEST_AI"] = arguments[0] + "/ai-stream-overloads" })).Trim() != "XPAI_OVERLOADS_OK")
            throw new Exception("XPAi request/callback overload runtime regression failed.");
        Console.WriteLine("AST_XPAI_OVERLOADS_OK");
        return;
    }
    if (args.Contains("--xpai-api-surface-only"))
    {
        var apiSurfaceOutput = Path.Combine(output, "xpai-api-surface");
        await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/ai-api-surface-missing-next.xps"), "-o", apiSurfaceOutput, "--debug"]);
        if ((await Run("dotnet", [Path.Combine(apiSurfaceOutput, "Generated.dll")])).Trim() != "AST_AI_API_SURFACE_OK")
            throw new Exception("XPAi API boundary and tool-function regression failed.");
        Console.WriteLine("AST_XPAI_API_SURFACE_OK");
        return;
    }
    if (args.Contains("--ai-only"))
    {
        var isolatedAiOutput = Path.Combine(output, "ai");
        await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-request-success-next.xps"), "-o", isolatedAiOutput]);
        if ((await Run("dotnet", [Path.Combine(isolatedAiOutput, "Generated.dll")])).Trim() != "XPAI_REQUEST_SUCCESS_OK")
            throw new Exception("XPAi provider-success regression failed.");
        var isolatedAiToolOutput = Path.Combine(output, "ai-tool-loop");
        await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-tool-loop-next.xps"), "-o", isolatedAiToolOutput]);
        if ((await Run("dotnet", [Path.Combine(isolatedAiToolOutput, "Generated.dll")])).Trim() != "XPAI_TOOL_LOOP_OK")
            throw new Exception("XPAi tool-loop regression failed.");
        var isolatedAiTimeoutOutput = Path.Combine(output, "ai-tool-timeout");
        await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-tool-timeout-next.xps"), "-o", isolatedAiTimeoutOutput]);
        if ((await Run("dotnet", [Path.Combine(isolatedAiTimeoutOutput, "Generated.dll")])).Trim() != "XPAI_TOOL_TIMEOUT_OK")
            throw new Exception("XPAi timeout regression failed.");
        Console.WriteLine("AST_XPAI_PROVIDER_TOOL_OK");
        return;
    }
    if (args.Contains("--xpai-sample-only"))
    {
        var sessionOnlyOutput = Path.Combine(output, "xpai-sample-only");
        await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "samples/xpai.xps"), "-o", sessionOnlyOutput, "--debug"]);
        var sessionOnlySample = await Run("dotnet", [Path.Combine(sessionOnlyOutput, "Generated.dll")],
            new Dictionary<string, string> { ["XPSCRIPT_AI_ENDPOINT"] = arguments[0] + "/ai" });
        foreach (var expected in new[] { "TOOL-CONTEXT-HELPERS=OK", "TOOL-FUNCTION-MUTATION=OK", "SESSION-RESET=OK", "TOOL-CALL=call-session-weather:session-tool-response-2", "SESSION-TOOL-CALL=OK", "XPAI=OK" })
            if (!sessionOnlySample.Contains(expected, StringComparison.Ordinal))
                throw new Exception($"Focused XPAi sample omitted '{expected}'. Output:{Environment.NewLine}{sessionOnlySample}");
        Console.WriteLine("AST_XPAI_SAMPLE_SESSION_OK");
        return;
    }
    if (args.Contains("--notes-only"))
    {
        var notesOutput = Path.Combine(output, "notes-http-request");
        await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/notes-http-request-next.xps"), "-o", notesOutput]);
        if ((await Run("dotnet", [Path.Combine(notesOutput, "Generated.dll")])).Trim() != "NOTES_HTTP_REQUEST_OK")
            throw new Exception("NotesHTTPRequest regression failed.");
        Console.WriteLine("AST_NOTES_HTTP_REQUEST_OK");
        return;
    }
    if (!args.Contains("--accessors-only"))
    {
        var streamProbeOutput = Path.Combine(output, "ai-stream");
        await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-stream-next.xps"), "-o", streamProbeOutput]);
        if ((await Run("dotnet", [Path.Combine(streamProbeOutput, "Generated.dll")])).Trim() != "XPAI_STREAM_OK")
            throw new Exception("XPAi streaming regression failed.");
        Console.WriteLine("AST_XPAI_STREAM_OK");
    }
    var accessors = Path.Combine(output, "accessors");
    await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/http-reference-properties.xps"), "-o", accessors]);
    if ((await Run("dotnet", [Path.Combine(accessors, "Generated.dll"), ..arguments])).Trim() != "HTTP_REFERENCE_PROPERTIES_OK")
        throw new Exception("HTTP accessor reference/security regression failed.");
    Console.WriteLine("AST_HTTP_ACCESSORS_OK");
    if (args.Contains("--accessors-only")) return;
    var source = Path.Combine(repo, "tests/ast-compile-probe/http-runtime.xps");
    Console.WriteLine("AST_HTTP_TLS_COMPILE_START source=tests/ast-compile-probe/http-runtime.xps");
    await Run("dotnet", [compiler, "ast-compile", source, "-o", Path.Combine(output, "ast"), "--debug"]);
    Console.WriteLine("AST_HTTP_TLS_COMPILE_COMPLETE");
    var assembly = System.Reflection.Assembly.LoadFile(Path.Combine(output, "ast", "Generated.dll"));
    if (assembly.GetType("XPScriptHttpClient") is null || assembly.GetType("XPScriptTlsValidationState") is null)
        throw new Exception("Native HTTP/TLS runtime missing.");
    var result = await Run("dotnet", [Path.Combine(output, "ast", "Generated.dll"), ..arguments]);
    if (result.Trim() != "HTTP_AST_OK") throw new Exception("HTTP/TLS fixture output mismatch: " + result);
    var normal = Path.Combine(output, OperatingSystem.IsWindows() ? "normal.exe" : "normal");
    await Run("dotnet", [compiler, "compile", source, "-o", normal, "--single-file=false", "--runtime=false"]);
    if ((await RunNormalArtifact(normal, arguments)).Trim() != result.Trim()) throw new Exception("Normal/AST HTTP/TLS execution differs.");
    var unused = Path.Combine(output, "unused");
    await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/http-unused.xps"), "-o", unused]);
    var unusedAssembly = System.Reflection.Assembly.LoadFile(Path.Combine(unused, "Generated.dll"));
    if (unusedAssembly.GetType("XPScriptNativeHttp") is not null || unusedAssembly.GetType("XPScriptTlsValidationState") is not null)
        throw new Exception("Unused HTTP/TLS runtime leaked into output.");
    if (assembly.GetReferencedAssemblies().Any(a => a.Name!.StartsWith("ClosedXML") || a.Name.StartsWith("Magick.NET") || a.Name.StartsWith("Microsoft.Data.Sqlite")))
        throw new Exception("HTTP acquired unrelated addon dependencies.");
    if ((await Run("dotnet", [Path.Combine(unused, "Generated.dll")])).Trim() != "XPHttpClient XPHttpRequest XPHttpResponse")
        throw new Exception("Ordinary http variable was replaced by a stub.");
    Console.WriteLine("AST_HTTP_TLS_RUNTIME_OK");
    var aiOutput = Path.Combine(output, "ai");
    await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-request-success-next.xps"), "-o", aiOutput]);
    if ((await Run("dotnet", [Path.Combine(aiOutput, "Generated.dll")])).Trim() != "XPAI_REQUEST_SUCCESS_OK")
        throw new Exception("XPAi request success regression failed.");
    Console.WriteLine("AST_XPAI_REQUEST_SUCCESS_OK");
    var aiOverloadsOutput = Path.Combine(output, "ai-overloads");
    await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-overloads-next.xps"), "-o", aiOverloadsOutput, "--debug"]);
    if ((await Run("dotnet", [Path.Combine(aiOverloadsOutput, "Generated.dll")])).Trim() != "XPAI_OVERLOADS_OK")
        throw new Exception("XPAi request and callback overload runtime regression failed.");
    Console.WriteLine("AST_XPAI_OVERLOADS_OK");
    var aiToolOutput = Path.Combine(output, "ai-tool-loop");
    await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-tool-loop-next.xps"), "-o", aiToolOutput]);
    if ((await Run("dotnet", [Path.Combine(aiToolOutput, "Generated.dll")])).Trim() != "XPAI_TOOL_LOOP_OK")
        throw new Exception("XPAi tool-loop regression failed.");
    Console.WriteLine("AST_XPAI_TOOL_LOOP_OK");
    var aiTimeoutOutput = Path.Combine(output, "ai-tool-timeout");
    await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-tool-timeout-next.xps"), "-o", aiTimeoutOutput]);
    if ((await Run("dotnet", [Path.Combine(aiTimeoutOutput, "Generated.dll")] )).Trim() != "XPAI_TOOL_TIMEOUT_OK")
        throw new Exception("XPAi tool-timeout regression failed.");
    Console.WriteLine("AST_XPAI_TOOL_TIMEOUT_OK");
    Console.WriteLine("AST_XPAI_PROVIDER_TOOL_OK");
    var xpaiSampleOutput = Path.Combine(output, "xpai-sample");
    await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "samples/xpai.xps"), "-o", xpaiSampleOutput]);
    var xpaiSample = await Run("dotnet", [Path.Combine(xpaiSampleOutput, "Generated.dll")],
        new Dictionary<string, string> { ["XPSCRIPT_AI_ENDPOINT"] = arguments[0] + "/ai" });
    foreach (var expected in new[]
    {
        "PRESET-OPENAI=https://api.openai.com/v1/chat/completions",
        "PRESET-CLAUDE=https://api.anthropic.com/v1/chat/completions",
        "PRESET-OPENROUTER=https://openrouter.ai/api/v1/chat/completions",
        "PRESET-AZURE=https://xpscript-test.openai.azure.com/openai/v1/chat/completions",
        "PRESET-AZURE-PROVIDER=Azure",
        "OPENAI-COMPAT=OK", "OPENROUTER-COMPAT=OK", "AZURE-COMPAT=OK",
        "PROMPT-CLEARED=True", "MESSAGE-SNAPSHOT=1", "MESSAGES-AFTER-CLEAR=0", "MESSAGE-SNAPSHOT-AFTER-CLEAR=1",
        "STATUS=200", "TEXT=hello from provider", "RESULTJSON=Ada", "STREAM=hello world", "STREAM-NOCOLLECT=OK", "STREAM-CONTEXT=hello world", "STREAM-NO-CONTEXT=hello world",
        "CALLBACK=request-42:7:hello ", "CALLBACK=request-42:7:world",
        "TOOL-CONTEXT-HELPERS=OK", "TOOL-FUNCTIONS=1", "TOOL-HAS-FUNCTION=True", "TOOL-FUNCTION-ACCESSORS=OK",
        "TOOL-HANDLER=weather:get_weather:Stockholm:metric:tenant-42", "TOOL-CALL=call-weather-1:",
        "TOOL-FUNCTION-MUTATION=OK",
        "TOOL-FINAL=Stockholm weather fetched",
        "SESSION-FIRST=SESSION-FIRST", "SESSION-ID-1=session-response-1", "SESSION-HAS-1=True",
        "SESSION-CONTINUE=SESSION-CONTINUE", "SESSION-ID-2=session-response-2",
        "SESSION-AFTER-NEW=False", "SESSION-TOOLS=1", "SESSION-NEW=SESSION-FIRST",
        "SESSION-ID-NEW=session-response-1", "SESSION-RESET=OK", "TOOL-CALL=call-session-weather:session-tool-response-2", "SESSION-TOOL-CALL=OK",
        "HTTP-ASYNC-DONE=True", "HTTP-ERROR-RESPONSE=400:False", "PROVIDER-ERROR=", "XPAI=OK"
    })
        if (!xpaiSample.Contains(expected, StringComparison.Ordinal))
            throw new Exception($"XPAi documented API sample omitted '{expected}'. Output:{Environment.NewLine}{xpaiSample}");
    Console.WriteLine("AST_XPAI_DOCUMENTED_API_SAMPLE_OK");
    var aiCancelOutput = Path.Combine(output, "ai-cancel");
    await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/xpai-cancel-next.xps"), "-o", aiCancelOutput]);
    if ((await Run("dotnet", [Path.Combine(aiCancelOutput, "Generated.dll")],
        new Dictionary<string, string> { ["XPSCRIPT_AI_CANCEL_TEST_AI"] = arguments[0] + "/ai-cancel" })).Trim() != "XPAI_CANCEL_OK")
        throw new Exception("XPAi active-stream cancellation regression failed.");
    Console.WriteLine("AST_XPAI_CANCEL_OK");
    var notesHttpOutput = Path.Combine(output, "notes-http-request");
    await Run("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe/notes-http-request-next.xps"), "-o", notesHttpOutput]);
    if ((await Run("dotnet", [Path.Combine(notesHttpOutput, "Generated.dll")] )).Trim() != "NOTES_HTTP_REQUEST_OK")
        throw new Exception("NotesHTTPRequest request regression failed.");
    Console.WriteLine("AST_NOTES_HTTP_REQUEST_OK");
}
finally
{
    cancellation.Cancel(); plain.Stop(); tls.Stop(); oldTls.Stop();
    try { await Task.WhenAll(tasks); } catch (OperationCanceledException) { }
    await Task.WhenAll(handlers);
}

int Port(TcpListener listener) => ((IPEndPoint)listener.LocalEndpoint).Port;
X509Certificate2 Certificate(bool old)
{
    using var rsa = RSA.Create(2048);
    var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var san = new SubjectAlternativeNameBuilder(); san.AddDnsName("localhost"); request.CertificateExtensions.Add(san.Build());
    request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
    using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTime.UtcNow.AddDays(old ? -1 : 1));
    return X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), (string?)null,
        X509KeyStorageFlags.Exportable | X509KeyStorageFlags.PersistKeySet);
}
async Task Serve(TcpListener listener, X509Certificate2? certificate)
{
    while (!cancellation.IsCancellationRequested)
    {
        TcpClient connection;
        try { connection = await listener.AcceptTcpClientAsync(cancellation.Token); }
        catch (OperationCanceledException) { break; }
        handlers.Add(Handle(connection, certificate));
    }
}
async Task Handle(TcpClient connection, X509Certificate2? certificate)
{
    using (connection)
    {
        try
        {
            using Stream stream = certificate is null ? connection.GetStream() : new SslStream(connection.GetStream());
            if (stream is SslStream ssl) await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, cancellation.Token);
            var headerBytes = new List<byte>();
            var single = new byte[1];
            while (true)
            {
                await stream.ReadExactlyAsync(single, cancellation.Token); headerBytes.Add(single[0]);
                if (headerBytes.Count > 8192) throw new Exception("Test header limit exceeded.");
                if (headerBytes.Count >= 4 && headerBytes.TakeLast(4).SequenceEqual(new byte[] { 13, 10, 13, 10 })) break;
            }
            var lines = Encoding.ASCII.GetString(headerBytes.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            var request = lines[0].Split(' ');
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines.Skip(1))
            {
                var colon = line.IndexOf(':'); headers[line[..colon]] = line[(colon + 1)..].Trim();
            }
            var body = "";
            if (headers.TryGetValue("Content-Length", out var length))
            {
                // Requests above the native limit must never reach this listener.
                if (int.Parse(length) > 8 * 1024 * 1024) throw new Exception("Oversized request reached test server.");
                var buffer = new byte[int.Parse(length)];
                await stream.ReadExactlyAsync(buffer, cancellation.Token); body = Encoding.UTF8.GetString(buffer);
            }
            if (request[1] == "/ai-cancel")
            {
                var streamHeaders = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n");
                var firstChunk = Encoding.UTF8.GetBytes("data: {\"model\":\"cancel-model\",\"choices\":[{\"delta\":{\"content\":\"first\"}}]}\r\n\r\n");
                var nextChunk = Encoding.UTF8.GetBytes("data: {\"model\":\"cancel-model\",\"choices\":[{\"delta\":{\"content\":\"second\"}}]}\r\n\r\n");
                await stream.WriteAsync(streamHeaders, cancellation.Token);
                await stream.WriteAsync(firstChunk, cancellation.Token);
                await Task.Delay(250, cancellation.Token);
                await stream.WriteAsync(nextChunk, cancellation.Token);
                return;
            }
            if (request[1] == "/slow") await Task.Delay(600, cancellation.Token);
            var status = request[1] == "/fail" ? "418 Teapot" : request[1] == "/redirect" ? "302 Found" : "200 OK";
            var payload = request[1] == "/notes" ? "notes-http-ok" : request[1] == "/notes-json" ? "{\"name\":\"Fredrik\"}" : request[1] == "/ai-timeout" ? "{\"model\":\"test-model\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"tool_calls\":[{\"id\":\"call-timeout\",\"type\":\"function\",\"function\":{\"name\":\"slow_call\",\"arguments\":\"{}\"}}]}}]}" : request[1] == "/ai-stream" ? "data: {\"model\":\"test-model\",\"choices\":[{\"delta\":{\"content\":\"hello \"}}]}\r\n\r\ndata: {\"model\":\"test-model\",\"choices\":[{\"delta\":{\"content\":\"world\"}}]}\r\n\r\ndata: [DONE]\r\n\r\n" : request[1] == "/ai-overloads" ? "{\"model\":\"complete-overload-model\",\"choices\":[{\"message\":{\"content\":\"complete overload\"}}]}" : request[1] == "/ai-stream-overloads" ? "data: {\"model\":\"stream-overload-model\",\"choices\":[{\"delta\":{\"content\":\"hello \"}}]}\r\n\r\ndata: {\"model\":\"stream-overload-model\",\"choices\":[{\"delta\":{\"content\":\"world\"}}]}\r\n\r\ndata: [DONE]\r\n\r\n" : request[1] == "/ai" ? AiPayload(body) : request[1] == "/compat/openai" ? CompatResponse("openai-compat-model", "OPENAI-COMPAT=OK") : request[1] == "/compat/openrouter" ? CompatResponse("openrouter-compat-model", "OPENROUTER-COMPAT=OK") : request[1] == "/compat/azure" ? CompatResponse("azure-compat-model", "AZURE-COMPAT=OK") : request[1] == "/tool/chat" ? ToolPayload(body) : request[1] == "/session/chat" ? SessionPayload(body) : request[1] == "/json" ? body : request[1] == "/redirect" ? "redirect-not-followed" :
                request[0] + "|" + headers.GetValueOrDefault("X-XPScript-Test", "") + (body.Length > 0 ? "|" + body : "");
            var sampleStream = request[1] == "/ai" && body.Contains("\"stream\":true", StringComparison.Ordinal);
            if (sampleStream)
                payload = "data: {\"model\":\"test-model\",\"choices\":[{\"delta\":{\"content\":\"hello \"}}]}\r\n\r\ndata: {\"model\":\"test-model\",\"choices\":[{\"delta\":{\"content\":\"world\"}}]}\r\n\r\ndata: [DONE]\r\n\r\n";
            var overloadStream = request[1] == "/ai-stream-overloads";
            if (overloadStream)
                payload = "data: {\"model\":\"stream-overload-model\",\"choices\":[{\"delta\":{\"content\":\"hello \"}}]}\r\n\r\ndata: {\"model\":\"stream-overload-model\",\"choices\":[{\"delta\":{\"content\":\"world\"}}]}\r\n\r\ndata: [DONE]\r\n\r\n";
            if (request[1] == "/ai-overloads" && body.Contains("\"stream\":false", StringComparison.Ordinal) && !ValidAiOverloadRequest(body, stream: false))
            {
                status = "400 Bad Request";
                payload = "{\"error\":{\"message\":\"XPAi Complete overload request mismatch\"}}";
            }
            if (request[1] == "/ai-overloads" && body.Contains("\"stream\":true", StringComparison.Ordinal) && !ValidAiOverloadRequest(body, stream: true))
            {
                status = "400 Bad Request";
                payload = "{\"error\":{\"message\":\"XPAi stream overload request mismatch\"}}";
            }
            if (request[1] is "/ai" or "/ai-overloads" && body.Contains("\"error-model\"", StringComparison.Ordinal))
                status = "400 Bad Request";
            if (request[1] == "/ai" && body.Contains("\"mock-model\"", StringComparison.Ordinal) && !ValidMainAiRequest(body, headers))
            {
                status = "400 Bad Request";
                payload = "{\"error\":{\"message\":\"XPAi state lifecycle request mismatch\"}}";
            }
            if (request[1].StartsWith("/compat/", StringComparison.Ordinal) && !ValidCompatRequest(request[1], body, headers))
            {
                status = "400 Bad Request";
                payload = "{\"error\":{\"message\":\"provider compatibility request mismatch\"}}";
            }
            var contentType = request[1] == "/ai-stream" || sampleStream || overloadStream ? "text/event-stream" : request[1] is "/json" or "/ai" or "/ai-overloads" or "/notes-json" or "/compat/openai" or "/compat/openrouter" or "/compat/azure" or "/tool/chat" or "/session/chat" ? "application/json" : "text/plain; charset=utf-8";
            if (request[1] == "/multipart")
            {
                contentType = "multipart/mixed; boundary=xps-accessor-boundary";
                payload = "--xps-accessor-boundary\r\nContent-Disposition: form-data; name=\"note\"\r\nContent-Type: text/plain\r\n\r\nshared\r\n" +
                    "--xps-accessor-boundary\r\nContent-Disposition: attachment; name=\"upload\"; filename=\"report.txt\"\r\nContent-Type: text/plain\r\n\r\nfile-body\r\n--xps-accessor-boundary--\r\n";
            }
            var data = Encoding.UTF8.GetBytes(payload);
            var size = request[1] == "/declared-oversized" ? 64 * 1024 * 1024 + 1 : data.Length;
            var response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nX-Regression: native-http\r\nLocation: /get\r\nContent-Length: {size}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(response, cancellation.Token); await stream.WriteAsync(data, cancellation.Token);
        }
        catch (Exception ex) when (ex is IOException or AuthenticationException or OperationCanceledException) { }
    }
}

string AiPayload(string requestBody)
{
    if (requestBody.Contains("\"error-model\"", StringComparison.Ordinal))
        return "{\"error\":{\"message\":\"provider error fixture\"}}";
    if (requestBody.Contains("\"mock-model\"", StringComparison.Ordinal))
        return "{\"model\":\"mock-model\",\"choices\":[{\"message\":{\"content\":\"hello from provider\"}}],\"usage\":{\"total_tokens\":3},\"provider_extra\":{\"preserved\":\"sample-value\"}}";
    if (requestBody.Contains("\"json-model\"", StringComparison.Ordinal))
        return JsonSerializer.Serialize(new
        {
            model = "json-model",
            choices = new[] { new { message = new { content = "{\"name\":\"Ada\"}" } } },
            usage = new { total_tokens = 2 }
        });
    if (requestBody.Contains("get_weather", StringComparison.Ordinal))
    {
        using var document = JsonDocument.Parse(requestBody);
        var hasToolMessage = document.RootElement.GetProperty("messages").EnumerateArray()
            .Any(message => message.TryGetProperty("role", out var role) && role.GetString() == "tool");
        if (!hasToolMessage)
            return "{\"model\":\"test-model\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"tool_calls\":[{\"id\":\"call-1\",\"type\":\"function\",\"function\":{\"name\":\"get_weather\",\"arguments\":\"{\\\"city\\\":\\\"Linkoping\\\"}\"}}]}}]}";
        return "{\"model\":\"test-model\",\"choices\":[{\"message\":{\"content\":\"tool complete\"}}],\"usage\":{\"total_tokens\":3}}";
    }
    return "{\"model\":\"test-model\",\"choices\":[{\"message\":{\"content\":\"hello from provider\"}}],\"usage\":{\"total_tokens\":3}}";
}
bool ValidAiOverloadRequest(string requestBody, bool stream)
{
    using var document = JsonDocument.Parse(requestBody);
    var root = document.RootElement;
    if (root.GetProperty("stream").GetBoolean() != stream)
        return false;
    var model = root.GetProperty("model").GetString();
    if ((!stream && model != "model") || (stream && model is not ("model" or "test-model")))
        return false;
    var messages = root.GetProperty("messages").EnumerateArray().ToArray();
    return messages.Length == 1 && messages[0].GetProperty("role").GetString() == "user" &&
        messages[0].GetProperty("content").GetString() == (model == "model" ? "supplied message" : "stream prompt");
}
string CompatResponse(string model, string text) => JsonSerializer.Serialize(new
{
    model,
    choices = new[] { new { message = new { role = "assistant", content = text } } },
    usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 }
});
bool ValidCompatRequest(string path, string requestBody, Dictionary<string, string> headers)
{
    using var document = JsonDocument.Parse(requestBody);
    var root = document.RootElement;
    if (!root.TryGetProperty("messages", out var messages) || messages.GetArrayLength() != 1)
        return false;
    var model = root.GetProperty("model").GetString();
    return path switch
    {
        "/compat/openai" => model == "openai-compat-model" && headers.GetValueOrDefault("Authorization") == "Bearer OPENAI_COMPAT_KEY",
        "/compat/openrouter" => model == "openrouter-compat-model" && headers.GetValueOrDefault("Authorization") == "Bearer OPENROUTER_COMPAT_KEY" && headers.GetValueOrDefault("HTTP-Referer") == "https://xpscript.test/compat" && headers.GetValueOrDefault("X-OpenRouter-Title") == "XPScript CI",
        "/compat/azure" => model == "azure-compat-model" && headers.GetValueOrDefault("api-key") == "AZURE_COMPAT_KEY" && !headers.ContainsKey("Authorization"),
        _ => false
    };
}
bool ValidMainAiRequest(string requestBody, Dictionary<string, string> headers)
{
    using var document = JsonDocument.Parse(requestBody);
    var root = document.RootElement;
    if (!root.TryGetProperty("messages", out var messages) || messages.GetArrayLength() != 3)
        return false;
    var expectedMessages = new[]
    {
        ("system", "Answer briefly."),
        ("assistant", "middle"),
        ("user", "Hello")
    };
    for (var index = 0; index < expectedMessages.Length; index++)
    {
        var message = messages[index];
        if (message.GetProperty("role").GetString() != expectedMessages[index].Item1 ||
            message.GetProperty("content").GetString() != expectedMessages[index].Item2)
            return false;
    }
    if (root.GetProperty("top_p").GetDouble() != 0.9 || root.TryGetProperty("discard_option", out _) ||
        root.GetProperty("temperature").GetDouble() != 0.2 || root.GetProperty("max_tokens").GetInt32() != 64)
        return false;
    return headers.GetValueOrDefault("X-Provider") == "xpscript-test" && !headers.ContainsKey("X-Removed");
}
string ToolPayload(string requestBody)
{
    using var document = JsonDocument.Parse(requestBody);
    var root = document.RootElement;
    if (root.GetProperty("model").GetString() != "tool-model" || !requestBody.Contains("get_weather", StringComparison.Ordinal))
        return "{\"error\":{\"message\":\"tool request mismatch\"}}";
    var messages = root.GetProperty("messages").EnumerateArray();
    if (messages.Any(message => message.TryGetProperty("role", out var role) && role.GetString() == "tool"))
        return CompatResponse("tool-model", "Stockholm weather fetched");
    return "{\"model\":\"tool-model\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":null,\"tool_calls\":[{\"id\":\"call-weather-1\",\"type\":\"function\",\"function\":{\"name\":\"get_weather\",\"arguments\":\"{\\\"city\\\":\\\"Stockholm\\\",\\\"units\\\":\\\"metric\\\"}\"}}]}}]}";
}
string SessionPayload(string requestBody)
{
    using var document = JsonDocument.Parse(requestBody);
    var root = document.RootElement;
    if (root.GetProperty("model").GetString() == "session-tool-model")
    {
        var messages = root.GetProperty("messages").EnumerateArray();
        if (messages.Any(message => message.TryGetProperty("role", out var role) && role.GetString() == "tool"))
            return """{"id":"session-tool-response-3","model":"session-tool-model","choices":[{"message":{"role":"assistant","content":"SESSION-TOOL-DONE"}}]}""";
        var previousSession = root.TryGetProperty("previous_response_id", out var toolPreviousValue) ? toolPreviousValue.GetString() : null;
        return previousSession switch
        {
            null => """{"id":"session-tool-response-1","model":"session-tool-model","choices":[{"message":{"role":"assistant","content":"SESSION-TOOL-FIRST"}}]}""",
            "session-tool-response-1" => """{"id":"session-tool-response-2","model":"session-tool-model","choices":[{"message":{"role":"assistant","content":null,"tool_calls":[{"id":"call-session-weather","type":"function","function":{"name":"get_weather","arguments":"{\"city\":\"Oslo\",\"units\":\"metric\"}"}}]}}]}""",
            _ => "{\"error\":{\"message\":\"session tool continuation mismatch\"}}"
        };
    }
    if (root.GetProperty("model").GetString() != "session-model")
        return "{\"error\":{\"message\":\"session request mismatch\"}}";
    var previous = root.TryGetProperty("previous_response_id", out var previousValue) ? previousValue.GetString() : null;
    return previous switch
    {
        null => "{\"id\":\"session-response-1\",\"model\":\"session-model\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"SESSION-FIRST\"}}]}",
        "session-response-1" => "{\"id\":\"session-response-2\",\"model\":\"session-model\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"SESSION-CONTINUE\"}}]}",
        _ => "{\"error\":{\"message\":\"session continuation mismatch\"}}"
    };
}
async Task<string> RunNormalArtifact(string program, string[] programArguments)
{
    var assembly = Directory.Exists(program) ? Path.Combine(program, "Generated.dll") : Path.ChangeExtension(program, ".dll");
    var command = File.Exists(assembly) ? "dotnet" : program;
    var commandArguments = File.Exists(assembly) ? new[] { assembly }.Concat(programArguments).ToArray() : programArguments;
    return await Run(command, commandArguments);
}
async Task<string> Run(string file, string[] commandArguments, IReadOnlyDictionary<string, string>? environment = null)
{
    var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = repo };
    foreach (var (name, value) in new[] { ("XPSCRIPT_HTTP_TEST_HTTP", arguments[0]), ("XPSCRIPT_HTTP_TEST_TLS", arguments[1]), ("XPSCRIPT_AI_STREAM_TEST_AI", arguments[0] + "/ai-stream"),
        ("XPSCRIPT_HTTP_TEST_MISMATCH", arguments[2]), ("XPSCRIPT_HTTP_TEST_EXPIRED", arguments[3]),
        ("XPSCRIPT_AI_TEST_AI", arguments[0] + "/ai"), ("XPSCRIPT_AI_OVERLOAD_TEST_AI", arguments[0] + "/ai-overloads"), ("XPSCRIPT_AI_STREAM_OVERLOAD_TEST_AI", arguments[0] + "/ai-stream-overloads"), ("XPSCRIPT_AI_TIMEOUT_TEST_AI", arguments[0] + "/ai-timeout"), ("XPSCRIPT_NOTES_HTTP_TEST_URL", arguments[0] + "/notes"), ("XPSCRIPT_NOTES_JSON_TEST_URL", arguments[0] + "/notes-json"), ("XPSCRIPT_NOTES_REDIRECT_TEST_URL", arguments[0] + "/redirect") }) start.Environment[name] = value;
    start.Environment["XPSCRIPT_AI_COMPAT_BASE"] = arguments[0];
    if (environment is not null)
        foreach (var (name, value) in environment)
            start.Environment[name] = value;
    foreach (var value in commandArguments) start.ArgumentList.Add(value);
    using var process = Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
    try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(90)); }
    catch { process.Kill(true); throw; }
    var text = await stdout;
    var error = await stderr;
    if (process.ExitCode != 0) throw new Exception($"Process failed ({process.ExitCode}) running '{file} {string.Join(' ', commandArguments)}'. stdout:{Environment.NewLine}{text}{Environment.NewLine}stderr:{Environment.NewLine}{error}");
    return text;
}
