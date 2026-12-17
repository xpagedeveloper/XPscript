using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Text;

string GetProbeRoot(string repository, string key)
{
    var configuredRoot = Environment.GetEnvironmentVariable("XPSCRIPT_TEMP_ROOT");
    var parent = string.IsNullOrWhiteSpace(configuredRoot)
        ? Path.Combine(repository, "temptest", "sessions")
        : Path.GetFullPath(configuredRoot);
    var root = key == "runtime" && !string.IsNullOrWhiteSpace(configuredRoot)
        ? parent
        : Path.Combine(parent, key[..1] + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    return root;
}

if (args.Contains("--debug-diagnostics-only", StringComparer.Ordinal))
{
    var repository = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? ".");
    var compilerPath = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } compilerOverride
        ? Path.GetFullPath(compilerOverride["--compiler=".Length..])
        : Path.Combine(repository, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    var root = GetProbeRoot(repository, "debug");
    var start = new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repository
    };
    start.Environment["XPSCRIPT_TEMP_ROOT"] = root;
    start.ArgumentList.Add(compilerPath);
    start.ArgumentList.Add("mcp");
    using var server = Process.Start(start) ?? throw new Exception("Could not start debug diagnostics MCP probe.");
    var serverError = server.StandardError.ReadToEndAsync();
    async Task<JsonElement> RequestAsync(object request)
    {
        await server.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
        await server.StandardInput.FlushAsync();
        using var response = JsonDocument.Parse(await server.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15))
            ?? throw new Exception("Debug diagnostics MCP server closed stdout."));
        return response.RootElement.Clone();
    }
    await RequestAsync(new { jsonrpc="2.0", id=1, method="initialize", @params=new { protocolVersion="2025-06-18", capabilities=new { }, clientInfo=new { name="debug-diagnostics-probe", version="1" } } });
    await server.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
    await server.StandardInput.FlushAsync();
    const string source = "Sub Main()\n    Print missingValue\nEnd Sub";
    async Task<JsonElement> ValidateAsync(bool debug) => await RequestAsync(new
    {
        jsonrpc="2.0", id=debug ? 2 : 3, method="tools/call",
        @params=new { name="xpscript_ast_validate", arguments=new { source, filename="ast-debug-diagnostics.xps", debug } }
    });
    var debugResponse = await ValidateAsync(true);
    if (!debugResponse.TryGetProperty("result", out var debugResult) ||
        !debugResult.TryGetProperty("structuredContent", out var debugStructured) ||
        !debugStructured.TryGetProperty("errors", out var debugErrors) || debugErrors.ValueKind != JsonValueKind.Array || debugErrors.GetArrayLength() == 0)
        throw new Exception("MCP debug validation did not return a structured compiler error. Response: " + debugResponse.GetRawText());
    var debugError = debugErrors[0];
    var debugProperties = debugError.TryGetProperty("properties", out var debugPropertyArray) && debugPropertyArray.ValueKind == JsonValueKind.Array
        ? debugPropertyArray.EnumerateArray()
        : Enumerable.Empty<JsonElement>();
    var details = debugProperties.Where(property => property.GetProperty("name").GetString() == "debugDetails")
        .Select(property => property.GetProperty("value").GetString()).SingleOrDefault();
    var normalResponse = await ValidateAsync(false);
    if (!normalResponse.TryGetProperty("result", out var normalResult) ||
        !normalResult.TryGetProperty("structuredContent", out var normalStructured) ||
        !normalStructured.TryGetProperty("errors", out var normalErrors) || normalErrors.ValueKind != JsonValueKind.Array || normalErrors.GetArrayLength() == 0)
        throw new Exception("MCP normal validation did not return a structured compiler error. Response: " + normalResponse.GetRawText());
    var normalError = normalErrors[0];
    var normalProperties = normalError.GetProperty("properties");
    if (debugError.GetProperty("diagnosticCode").GetString() != "XPS2008" || string.IsNullOrWhiteSpace(details) ||
        !details.Contains("CompilerException", StringComparison.Ordinal) || !details.Contains("Undefined variable 'missingValue'", StringComparison.Ordinal) ||
        normalProperties.ValueKind != JsonValueKind.Null && normalProperties.EnumerateArray().Any(property => property.GetProperty("name").GetString() == "debugDetails"))
        throw new Exception("MCP debug mode must return the actual compiler exception while normal mode omits debug details. Response: " + debugResponse.GetRawText());
    server.StandardInput.Close();
    await server.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
    if (server.ExitCode != 0) throw new Exception("Debug diagnostics MCP exited with an error: " + await serverError);
    Console.WriteLine("MCP_DEBUG_EXCEPTION_DETAILS_OK");
    return;
}

if (args.Contains("--ast-debug-details-only", StringComparer.Ordinal))
{
    var repository = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? ".");
    var compilerPath = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } compilerOverride
        ? Path.GetFullPath(compilerOverride["--compiler=".Length..])
        : Path.Combine(repository, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    var start = new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repository
    };
    start.ArgumentList.Add(compilerPath);
    start.ArgumentList.Add("mcp");
    using var server = Process.Start(start) ?? throw new Exception("Could not start AST debug details MCP probe.");
    var serverError = server.StandardError.ReadToEndAsync();
    async Task<JsonElement> RequestAsync(object request)
    {
        await server.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
        await server.StandardInput.FlushAsync();
        using var response = JsonDocument.Parse(await server.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15))
            ?? throw new Exception("AST debug details MCP server closed stdout."));
        return response.RootElement.Clone();
    }
    await RequestAsync(new { jsonrpc="2.0", id=1, method="initialize", @params=new { protocolVersion="2025-06-18", capabilities=new { }, clientInfo=new { name="ast-debug-details-probe", version="1" } } });
    await server.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
    await server.StandardInput.FlushAsync();
    const string source = "Sub Main()\n    Print missingValue\nEnd Sub";
    async Task<JsonElement> ValidateAsync(bool debug) => await RequestAsync(new
    {
        jsonrpc="2.0", id=debug ? 280 : 281, method="tools/call",
        @params=new { name="xpscript_ast_validate", arguments=new { source, filename="ast-internal-error.xps", debug } }
    });
    var debugResponse = await ValidateAsync(true);
    var debugError = debugResponse.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    var debugDetails = debugError.GetProperty("properties").EnumerateArray()
        .Single(property => property.GetProperty("name").GetString() == "debugDetails").GetProperty("value").GetString();
    var normalResponse = await ValidateAsync(false);
    var normalError = normalResponse.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    var normalProperties = normalError.GetProperty("properties");
    if (debugError.GetProperty("diagnosticCode").GetString() != "XPS2008" ||
        string.IsNullOrWhiteSpace(debugDetails) || !debugDetails.Contains("CompilerException", StringComparison.Ordinal) ||
        !debugDetails.Contains("Undefined variable 'missingValue'", StringComparison.Ordinal) ||
        normalProperties.ValueKind != JsonValueKind.Null && normalProperties.EnumerateArray().Any(property => property.GetProperty("name").GetString() == "debugDetails"))
        throw new Exception("AST MCP debug details should contain the real compiler exception while normal mode omits them: " + debugResponse.GetRawText());
    server.StandardInput.Close();
    await server.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
    if (server.ExitCode != 0) throw new Exception("AST debug details MCP exited with an error: " + await serverError);
    Console.WriteLine("MCP_AST_DEBUG_DETAILS_OK");
    return;
}

if (args.Length > 0 && args[0] != "--fixture-only" && !args.Any(arg => arg.StartsWith("--", StringComparison.Ordinal)))
{
    var repository = Path.GetFullPath(args[0]);
    var compilerPath = Path.Combine(repository, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    var preflight = new ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repository
    };
    preflight.ArgumentList.Add(Path.Combine(repository, "tests", "CompilerMcpProtocolProbe", "bin", "Release", "net10.0", "CompilerMcpProtocolProbe.dll"));
    preflight.ArgumentList.Add(repository);
    preflight.ArgumentList.Add("--ast-debug-details-only");
    preflight.ArgumentList.Add("--compiler=" + compilerPath);
    using var process = Process.Start(preflight) ?? throw new Exception("Could not start MCP AST debug preflight.");
    var outputTask = process.StandardOutput.ReadToEndAsync();
    var errorTask = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
    var output = await outputTask;
    var error = await errorTask;
    if (process.ExitCode != 0 || !output.Contains("MCP_AST_DEBUG_DETAILS_OK", StringComparison.Ordinal))
        throw new Exception("MCP AST debug details preflight failed before the protocol matrix. " + output + error);
    Console.WriteLine("MCP_AST_DEBUG_DETAILS_PREFLIGHT_OK");
}

async Task RunFocusedRuntimeProbeAsync(string repository, string compilerPath, string fixtureName, string[] expected, bool execute = true, string? expectedRuntimeFailure = null)
{
    var root = GetProbeRoot(repository, "runtime");
    using var httpListener = fixtureName == "http-mcp-runtime" ? new TcpListener(IPAddress.Loopback, 0) : null;
    using var httpCancellation = httpListener is null ? null : new CancellationTokenSource();
    var httpServers = new List<Task>();
    if (httpListener is not null)
    {
        httpListener.Start();
        httpServers.Add(ServeFocusedHttpAsync(httpListener, httpCancellation!.Token));
    }
    using var xpaiListener = fixtureName is "xpai-overloads-next" or "ai-api-surface-missing-next" ? new TcpListener(IPAddress.Loopback, 0) : null;
    CancellationTokenSource? xpaiCancellation = null;
    Task? xpaiServerTask = null;
    if (xpaiListener is not null)
    {
        xpaiListener.Start();
        xpaiCancellation = new CancellationTokenSource();
        xpaiServerTask = ServeXPAiOverloadMockAsync(xpaiListener, xpaiCancellation.Token);
    }
    var serverStart = new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repository
    };
    serverStart.Environment["XPSCRIPT_TEMP_ROOT"] = root;
    serverStart.ArgumentList.Add(compilerPath);
    serverStart.ArgumentList.Add("mcp");
    using var server = Process.Start(serverStart) ?? throw new Exception("Could not start focused MCP server.");
    var stderrTask = server.StandardError.ReadToEndAsync();
    async Task<JsonElement> CallAsync(object request)
    {
        await server.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
        await server.StandardInput.FlushAsync();
        var line = await server.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30))
            ?? throw new Exception("Focused MCP server closed stdout unexpectedly.");
        using var response = JsonDocument.Parse(line);
        return response.RootElement.Clone();
    }

    await CallAsync(new { jsonrpc="2.0", id=1, method="initialize", @params=new { protocolVersion="2025-06-18", capabilities=new { }, clientInfo=new { name="resume-next-rearm-probe", version="1" } } });
    await server.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
    await server.StandardInput.FlushAsync();
    var fixtureFileName = fixtureName switch
    {
        "date-runtime-api" => "date-runtime-api-next",
        "application-runtime-args" => "application-runtime-args-copy",
        "array-sort" => "array-sort-regression",
        "redim-array" => "redim-array",
        "redim-dynamic-nonzero-runtime" => "redim-dynamic-nonzero-runtime",
        "colon-statements-next" => "colon-statements-next",
        "multiline-string-literals" => "multiline-string-literals",
        "increment-compound-operators" => "increment-compound-operators",
        "type-array-redim-option-base" => "type-array-redim-option-base",
        "type-array-member-index" => "type-array-member-index",
        "type-array-fixed-multidimensional" => "type-array-fixed-multidimensional",
        "type-nested-value-copy" => "type-nested-value-copy",
        "type-value-copy" => "type-value-copy",
        "module-nested-type-value-copy" => "module-nested-type-value-copy",
        "type-byval-copy" => "type-byval-copy",
        "module-array-default-private" => "module-array-default-private-next",
        "reserved-identifier-member-scope" => "reserved-identifier-member-scope",
        _ => fixtureName
    };
    var fixtureRelativePath = fixtureName switch
    {
        "http-mcp-runtime" => Path.Combine("tests", "ast-compile-probe", "http-mcp-runtime.xps"),
        "comments-and-rem" => Path.Combine("tests", "ast-compat", "12-comments-and-rem.xps"),
        "application-newline" => Path.Combine("tests", "ast-compat", "14-application-newline.xps"),
        "15-goto-loop" => Path.Combine("tests", "ast-compat", "15-goto-loop.xps"),
        "gosub-resume-next" => Path.Combine("tests", "ast-compile-probe", "gosub-on-error.xps"),
        "gosub-resume-current" => Path.Combine("tests", "ast-compile-probe", "gosub-resume-current.xps"),
        "gosub-caller-resume-current" => Path.Combine("samples", "gosub-caller-resume-current.xps"),
        "resume-current-loop" => Path.Combine("samples", "resume-current-loop.xps"),
        "resume-current-do-forall" => Path.Combine("samples", "resume-current-do-forall.xps"),
        "gosub-caller-resume-next" => Path.Combine("tests", "ast-compile-probe", "gosub-caller-resume-next.xps"),
        "gosub-resume-next-loop" => Path.Combine("tests", "ast-compile-probe", "gosub-resume-next-loop.xps"),
        "archive-case-sensitivity-regression" => Path.Combine("demo", "archive", "archive-case-sensitivity-regression.xps"),
        "archive-extended-memory-write" => Path.Combine("demo", "archive", "archive-extended-memory-write.xps"),
        "archive-iterator" => Path.Combine("demo", "archive", "archive-iterator.xps"),
        "notes-session-constructor-forms" => Path.Combine("tests", "ast-compile-probe", "notes-session-constructor-forms.xps"),
        "notes-session-core-next" => Path.Combine("tests", "ast-compile-probe", "notes-session-core-next.xps"),
        "notes-session-identity" => Path.Combine("tests", "ast-compile-probe", "notes-session-identity.xps"),
        "notes-variant-document-value-read" => Path.Combine("tests", "ast-compile-probe", "notes-variant-document-value-read.xps"),
        "notes-agent-runtime-test" => Path.Combine("samples", "notes-agent-runtime-test.xps"),
        "networktools-local-safe" => Path.Combine("tests", "ast-compile-probe", "networktools-local-safe.xps"),
        "systeminventory-local-smoke" => Path.Combine("samples", "systeminventory-local-smoke.xps"),
        "xpjsonschema-runtime" => Path.Combine("samples", "xpjsonschema-runtime.xps"),
        "ui-dialog-functions" => Path.Combine("samples", "ui-dialog-functions.xps"),
        "type-array-member-index" => Path.Combine("tests", "ast-compile-probe", "type-array-member-index.xps"),
        "type-array-fixed-multidimensional" => Path.Combine("tests", "ast-compile-probe", "type-array-fixed-multidimensional.xps"),
        "type-nested-value-copy" => Path.Combine("samples", "type-nested-value-copy.xps"),
        "type-value-copy" => Path.Combine("samples", "type-value-copy.xps"),
        "module-nested-type-value-copy" => Path.Combine("samples", "module-nested-type-value-copy.xps"),
        "type-byval-copy" => Path.Combine("samples", "type-byval-copy.xps"),
        "reserved-identifier-member-scope" => Path.Combine("tests", "ast-compile-probe", "reserved-identifier-member-scope.xps"),
        "date-values" => Path.Combine("tests", "ast-compile-probe", "date-values-next.xps"),
        "date-date-comparison" => Path.Combine("tests", "ast-compat", "date-date-comparison.xps"),
        _ => Path.Combine("tests", "ast-compile-probe", fixtureFileName + ".xps")
    };
    var fixturePath = Path.Combine(repository, fixtureRelativePath);
    if (!File.Exists(fixturePath)) fixturePath = Path.Combine(repository, "samples", fixtureFileName + ".xps");
    var source = await File.ReadAllTextAsync(fixturePath);
    var validationPath = fixturePath;
    if (fixtureName is "xpai-overloads-next" or "ai-api-surface-missing-next" or "http-mcp-runtime")
    {
        var endpoint = fixtureName == "http-mcp-runtime"
            ? $"http://127.0.0.1:{((IPEndPoint)httpListener!.LocalEndpoint).Port}"
            : $"http://127.0.0.1:{((IPEndPoint)xpaiListener!.LocalEndpoint).Port}";
        if (fixtureName == "http-mcp-runtime")
            source = source.Replace("Environ(\"XPSCRIPT_HTTP_TEST_HTTP\")", $"\"{endpoint}\"", StringComparison.Ordinal);
        if (fixtureName == "xpai-overloads-next")
            source = source.Replace("Environ(\"XPSCRIPT_AI_OVERLOAD_TEST_AI\")", $"\"{endpoint}/ai-overloads\"", StringComparison.Ordinal)
                .Replace("Environ(\"XPSCRIPT_AI_STREAM_OVERLOAD_TEST_AI\")", $"\"{endpoint}/ai-stream-overloads\"", StringComparison.Ordinal);
        validationPath = Path.Combine(root, fixtureName + "-mcp.xps");
        await File.WriteAllTextAsync(validationPath, source);
    }
    var cliValidationStart = new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repository
    };
    cliValidationStart.Environment["XPSCRIPT_TEMP_ROOT"] = root;
    foreach (var argument in new[] { compilerPath, "validate", validationPath, "--result-format", "json" })
        cliValidationStart.ArgumentList.Add(argument);
    using (var cliValidation = Process.Start(cliValidationStart) ?? throw new Exception("Could not start focused CLI validation."))
    {
        var validationOutputTask = cliValidation.StandardOutput.ReadToEndAsync();
        var validationErrorTask = cliValidation.StandardError.ReadToEndAsync();
        try { await cliValidation.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
        catch (TimeoutException)
        {
            cliValidation.Kill(entireProcessTree: true);
            throw new Exception($"Focused CLI validation exceeded 30 seconds for {fixtureName}.");
        }
        await Task.WhenAll(validationOutputTask, validationErrorTask);
        var validationOutput = await validationOutputTask;
        var validationError = await validationErrorTask;
        if (cliValidation.ExitCode != 0)
            throw new Exception($"Focused CLI validation rejected {fixtureName}: {validationOutput}{Environment.NewLine}{validationError}");
        using var validationDocument = JsonDocument.Parse(validationOutput);
        var validationResult = validationDocument.RootElement;
        if (validationResult.GetProperty("result").GetString() != "ok" ||
            validationResult.GetProperty("errors").GetArrayLength() != 0)
            throw new Exception($"Focused CLI validation returned an unexpected result for {fixtureName}: {validationOutput}");
    }
    foreach (var tool in new[] { "xpscript_ast_validate", "xpscript_compile" })
    {
        var arguments = new Dictionary<string, object?> { ["source"] = source, ["filename"] = fixtureName + ".xps" };
        if (tool == "xpscript_compile") arguments["outputDirectory"] = Path.Combine(root, "mcp-artifacts", fixtureName);
        var response = await CallAsync(new { jsonrpc="2.0", id=tool, method="tools/call", @params=new { name=tool, arguments } });
        var content = response.GetProperty("result").GetProperty("structuredContent");
        if (content.GetProperty("result").GetString() != "ok") throw new Exception($"Focused MCP {tool} failed: {response}");
        if (tool == "xpscript_compile")
        {
            var artifact = content.GetProperty("output").GetString()!;
            if (!execute) continue;
            var runtimeWorkingDirectory = fixtureName switch
            {
                "file-copy-name-next" => root,
                "file-attributes-next" => Path.Combine(repository, "tests", "ast-compile-probe"),
                "inline-kill-next" => root,
                "file-delete-open-semantics" => root,
                "file-runtime-next" => root,
                "spreadsheet-mcp-file-io" => Path.GetDirectoryName(artifact)!,
                _ => repository
            };
            var runtime = new ProcessStartInfo("dotnet") { RedirectStandardOutput=true, RedirectStandardError=true, UseShellExecute=false, WorkingDirectory=runtimeWorkingDirectory };
            runtime.Environment["XPSCRIPT_TEMP_ROOT"] = root;
            if (fixtureName == "http-mcp-runtime")
                runtime.Environment["XPSCRIPT_HTTP_TEST_HTTP"] = $"http://127.0.0.1:{((IPEndPoint)httpListener!.LocalEndpoint).Port}";
            if (xpaiListener is not null)
            {
                var endpoint = $"http://127.0.0.1:{((IPEndPoint)xpaiListener.LocalEndpoint).Port}";
                if (fixtureName == "xpai-overloads-next")
                {
                    runtime.Environment["XPSCRIPT_AI_OVERLOAD_TEST_AI"] = endpoint + "/ai-overloads";
                    runtime.Environment["XPSCRIPT_AI_STREAM_OVERLOAD_TEST_AI"] = endpoint + "/ai-stream-overloads";
                }
            }
            if (fixtureName == "spreadsheet-mcp-file-io")
            {
                var spreadsheetDirectory = Path.Combine(root, "spreadsheet-files");
                Directory.CreateDirectory(spreadsheetDirectory);
                runtime.Environment["XPSCRIPT_MCP_SPREADSHEET_DIR"] = spreadsheetDirectory;
            }
            runtime.ArgumentList.Add(artifact);
            if (fixtureName == "application-runtime-args")
            {
                runtime.ArgumentList.Add("alpha");
                runtime.ArgumentList.Add("beta");
            }
            using var app = Process.Start(runtime) ?? throw new Exception("Could not start MCP-generated Resume fixture.");
            var stdoutTask = app.StandardOutput.ReadToEndAsync();
            var appStderrTask = app.StandardError.ReadToEndAsync();
            try { await app.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
            catch (TimeoutException) { app.Kill(entireProcessTree:true); throw new Exception("MCP-generated Resume fixture exceeded 30 seconds."); }
            await Task.WhenAll(stdoutTask, appStderrTask);
            var stdout = await stdoutTask;
            var stderr = await appStderrTask;
            if (expectedRuntimeFailure is not null)
            {
                if (app.ExitCode == 0 || !(stdout + stderr).Contains(expectedRuntimeFailure, StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"MCP runtime failure mismatch for {fixtureName}. Exit={app.ExitCode}; output={stdout}; stderr={stderr}");
            }
            else
            {
                var actual = stdout.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (app.ExitCode != 0 || !actual.SequenceEqual(expected)) throw new Exception($"MCP runtime Resume mismatch. Exit={app.ExitCode}; output={string.Join(" | ", actual)}; stderr={stderr}");
            }
        }
    }
    server.StandardInput.Close();
    if (!server.WaitForExit(5000)) { server.Kill(true); throw new Exception("Focused MCP server did not stop after stdin closed."); }
    if (server.ExitCode != 0) throw new Exception("Focused MCP server exit code " + server.ExitCode + ": " + await stderrTask);
    if (httpCancellation is not null)
    {
        httpCancellation.Cancel();
        httpListener!.Stop();
        try { await Task.WhenAll(httpServers).WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (OperationCanceledException) { }
        catch (SocketException) { }
        catch (TimeoutException) { throw new Exception("Focused HTTP mock server did not stop within 5 seconds."); }
    }
    if (xpaiCancellation is not null)
    {
        xpaiCancellation.Cancel();
        try { if (xpaiServerTask is not null) await xpaiServerTask.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (OperationCanceledException) { }
        catch (TimeoutException) { throw new Exception("XPAi overload mock server did not stop within 5 seconds."); }
    }
    Console.WriteLine((execute ? "MCP_FOCUSED_RUNTIME_OK fixture=" : "MCP_FOCUSED_COMPILE_OK fixture=") + fixtureName);
}

static async Task ServeFocusedHttpAsync(TcpListener listener, CancellationToken cancellationToken)
{
    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            using var client = await listener.AcceptTcpClientAsync(cancellationToken);
            var stream = client.GetStream();
            var headerBytes = new List<byte>();
            var single = new byte[1];
            while (true)
            {
                await stream.ReadExactlyAsync(single, cancellationToken);
                headerBytes.Add(single[0]);
                if (headerBytes.Count > 8192) throw new Exception("Focused HTTP request headers exceeded 8192 bytes.");
                if (headerBytes.Count >= 4 && headerBytes.TakeLast(4).SequenceEqual(new byte[] { 13, 10, 13, 10 })) break;
            }
            var lines = Encoding.ASCII.GetString(headerBytes.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            var request = lines[0].Split(' ');
            if (request.Length < 2) throw new Exception("Focused HTTP request line is malformed.");
            var headers = lines.Skip(1).Select(line => line.Split(':', 2)).Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[0], parts => parts[1].Trim(), StringComparer.OrdinalIgnoreCase);
            var body = "";
            if (headers.TryGetValue("Content-Length", out var lengthText))
            {
                var length = int.Parse(lengthText, System.Globalization.CultureInfo.InvariantCulture);
                if (length > 1024 * 1024) throw new Exception("Focused HTTP request exceeded the 1 MiB test limit.");
                var bytes = new byte[length];
                await stream.ReadExactlyAsync(bytes, cancellationToken);
                body = Encoding.UTF8.GetString(bytes);
            }
            var responseBody = request[0] switch
            {
                "GET" when request[1] == "/get" => $"GET|{headers.GetValueOrDefault("X-XPScript-Test", "")}",
                "POST" when request[1] == "/json" => body,
                "POST" when request[1] == "/post" => $"POST|{headers.GetValueOrDefault("X-XPScript-Test", "")}|{body}",
                _ => "unexpected-request"
            };
            var status = responseBody == "unexpected-request" ? "404 Not Found" : "200 OK";
            var payload = Encoding.UTF8.GetBytes(responseBody);
            var contentType = request[1] == "/json" ? "application/json" : "text/plain; charset=utf-8";
            var regressionHeader = request[1] == "/get" && headers.GetValueOrDefault("X-XPScript-Test") == "mcp" ? "mcp-http" : "native-http";
            var response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nX-Regression: {regressionHeader}\r\nLocation: /get\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(response, cancellationToken);
            await stream.WriteAsync(payload, cancellationToken);
        }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    catch (SocketException) when (cancellationToken.IsCancellationRequested) { }
}

static async Task ServeXPAiOverloadMockAsync(TcpListener listener, CancellationToken cancellationToken)
{
    while (!cancellationToken.IsCancellationRequested)
    {
        TcpClient client;
        try { client = await listener.AcceptTcpClientAsync(cancellationToken); }
        catch (OperationCanceledException) { break; }
        using (client)
        {
            var stream = client.GetStream();
            var header = new List<byte>();
            var one = new byte[1];
            while (header.Count < 8192)
            {
                await stream.ReadExactlyAsync(one, cancellationToken);
                header.Add(one[0]);
                if (header.Count >= 4 && header.TakeLast(4).SequenceEqual(new byte[] { 13, 10, 13, 10 })) break;
            }
            var lines = System.Text.Encoding.ASCII.GetString(header.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            var requestLine = lines[0].Split(' ');
            var requestHeaders = lines.Skip(1).Select(line => line.Split(':', 2)).ToDictionary(parts => parts[0], parts => parts[1].Trim(), StringComparer.OrdinalIgnoreCase);
            if (!requestHeaders.TryGetValue("Content-Length", out var lengthText)) throw new Exception("XPAi overload request omitted Content-Length.");
            var requestBody = new byte[int.Parse(lengthText, System.Globalization.CultureInfo.InvariantCulture)];
            await stream.ReadExactlyAsync(requestBody, cancellationToken);
            var request = System.Text.Encoding.UTF8.GetString(requestBody);
            string payload;
            string contentType;
            if (requestLine[1] == "/ai-overloads" && request.Contains("supplied message", StringComparison.Ordinal) && request.Contains("\"stream\":false", StringComparison.Ordinal))
            {
                payload = "{\"model\":\"complete-overload-model\",\"choices\":[{\"message\":{\"content\":\"complete overload\"}}]}";
                contentType = "application/json";
            }
            else if (requestLine[1] == "/ai-stream-overloads" && request.Contains("supplied message", StringComparison.Ordinal) && request.Contains("\"stream\":true", StringComparison.Ordinal))
            {
                payload = "data: {\"model\":\"stream-overload-model\",\"choices\":[{\"delta\":{\"content\":\"hello \"}}]}\r\n\r\ndata: {\"model\":\"stream-overload-model\",\"choices\":[{\"delta\":{\"content\":\"world\"}}]}\r\n\r\ndata: [DONE]\r\n\r\n";
                contentType = "text/event-stream";
            }
            else throw new Exception($"Unexpected XPAi overload request at {requestLine[1]}: {request}");
            var responseBody = System.Text.Encoding.UTF8.GetBytes(payload);
            var responseHeader = System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {contentType}\r\nContent-Length: {responseBody.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(responseHeader, cancellationToken);
            await stream.WriteAsync(responseBody, cancellationToken);
        }
    }
}

async Task RunFocusedDiagnosticProbeAsync(string repository, string compilerPath, string fixtureName, string expectedCode, int expectedLine, int expectedColumn,
    string? expectedConstruct = null, string? foundToken = null, string? expectedWarning = null)
{
    var root = GetProbeRoot(repository, "diagnostic");
    var serverStart = new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repository
    };
    serverStart.Environment["XPSCRIPT_TEMP_ROOT"] = root;
    serverStart.ArgumentList.Add(compilerPath);
    serverStart.ArgumentList.Add("mcp");
    using var server = Process.Start(serverStart) ?? throw new Exception("Could not start focused MCP diagnostic server.");
    var stderrTask = server.StandardError.ReadToEndAsync();
    async Task<JsonElement> CallAsync(object request)
    {
        await server.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
        await server.StandardInput.FlushAsync();
        var line = await server.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30))
            ?? throw new Exception("Focused MCP diagnostic server closed stdout unexpectedly.");
        using var response = JsonDocument.Parse(line);
        return response.RootElement.Clone();
    }

    try
    {
        await CallAsync(new { jsonrpc="2.0", id=1, method="initialize", @params=new { protocolVersion="2025-06-18", capabilities=new { }, clientInfo=new { name="colon-diagnostic-probe", version="1" } } });
        await server.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
        await server.StandardInput.FlushAsync();
        var sourcePath = Path.Combine(repository, "tests", "ast-compile-probe", fixtureName + ".xps");
        if (!File.Exists(sourcePath))
            sourcePath = Path.Combine(repository, "samples", fixtureName + ".xps");
        var source = await File.ReadAllTextAsync(sourcePath);
        var response = await CallAsync(new
        {
            jsonrpc="2.0", id=2, method="tools/call",
            @params=new { name="xpscript_ast_validate", arguments=new { source, filename=fixtureName + ".xps" } }
        });
        var structured = response.GetProperty("result").GetProperty("structuredContent");
        var mcpError = structured.GetProperty("errors")[0];
        if (expectedWarning is not null &&
            !structured.GetProperty("warnings").EnumerateArray().Any(warning => warning.GetProperty("description").GetString()!.StartsWith(expectedWarning, StringComparison.Ordinal)))
            throw new Exception($"MCP {fixtureName} warning missing: {structured}");
        if (expectedConstruct is not null)
        {
            var mcpProperties = mcpError.GetProperty("properties").EnumerateArray().ToArray();
            if (!mcpProperties.Any(property => property.GetProperty("name").GetString() == "expectedConstruct" &&
                property.GetProperty("value").GetString() == expectedConstruct))
                throw new Exception($"MCP {fixtureName} expectedConstruct mismatch: {mcpError}");
            if (foundToken is not null && !mcpProperties.Any(property => property.GetProperty("name").GetString() == "foundToken" &&
                property.GetProperty("value").GetString() == foundToken))
                throw new Exception($"MCP {fixtureName} foundToken mismatch: {mcpError}");
        }

        var cliStart = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, WorkingDirectory = repository
        };
        cliStart.Environment["XPSCRIPT_TEMP_ROOT"] = root;
        foreach (var argument in new[] { compilerPath, "validate", sourcePath, "--result-format", "json" })
            cliStart.ArgumentList.Add(argument);
        using var cli = Process.Start(cliStart) ?? throw new Exception("Could not start focused CLI diagnostic validation.");
        var stdoutTask = cli.StandardOutput.ReadToEndAsync();
        var cliStderrTask = cli.StandardError.ReadToEndAsync();
        try { await cli.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
        catch (TimeoutException)
        {
            cli.Kill(entireProcessTree: true);
            throw new Exception($"Focused CLI diagnostic validation exceeded 30 seconds for {fixtureName}.");
        }
        await Task.WhenAll(stdoutTask, cliStderrTask);
        using var cliDocument = JsonDocument.Parse(await stdoutTask);
        var cliErrors = cliDocument.RootElement.GetProperty("errors");
        var cliStderr = await cliStderrTask;
        if (cli.ExitCode == 0 || structured.GetProperty("result").GetString() == "ok" ||
            mcpError.GetProperty("diagnosticCode").GetString() != expectedCode ||
            mcpError.GetProperty("line").GetInt32() != expectedLine || mcpError.GetProperty("position").GetInt32() != expectedColumn ||
            cliErrors.GetArrayLength() != 1 || cliErrors[0].GetProperty("diagnosticCode").GetString() != expectedCode ||
            cliErrors[0].GetProperty("line").GetInt32() != expectedLine || cliErrors[0].GetProperty("position").GetInt32() != expectedColumn)
            throw new Exception($"CLI/MCP focused diagnostic mismatch. CLI={await stdoutTask}; MCP={structured}");
        if (expectedWarning is not null && !cliStderr.Contains(expectedWarning, StringComparison.Ordinal))
            throw new Exception($"CLI {fixtureName} warning missing: {cliStderr}");
        if (expectedConstruct is not null)
        {
            var cliProperties = cliErrors[0].GetProperty("properties").EnumerateArray().ToArray();
            if (!cliProperties.Any(property => property.GetProperty("name").GetString() == "expectedConstruct" &&
                property.GetProperty("value").GetString() == expectedConstruct))
                throw new Exception($"CLI {fixtureName} expectedConstruct mismatch: {cliErrors[0]}");
            if (foundToken is not null && !cliProperties.Any(property => property.GetProperty("name").GetString() == "foundToken" &&
                property.GetProperty("value").GetString() == foundToken))
                throw new Exception($"CLI {fixtureName} foundToken mismatch: {cliErrors[0]}");
        }
        Console.WriteLine("MCP_FOCUSED_DIAGNOSTIC_OK fixture=" + fixtureName);
    }
    finally
    {
        server.StandardInput.Close();
        if (!server.WaitForExit(5000)) { server.Kill(true); throw new Exception("Focused MCP diagnostic server did not stop after stdin closed."); }
        if (server.ExitCode != 0) throw new Exception("Focused MCP diagnostic server exit code " + server.ExitCode + ": " + await stderrTask);
    }
}

async Task RunFocusedDeftypeProbeAsync(string repository, string compilerPath)
{
    static ProcessStartInfo CreateArtifactStartInfo(string artifactPath, string workingDirectory)
    {
        if (Directory.Exists(artifactPath))
            artifactPath = Path.Combine(artifactPath, "Generated.dll");
        var startInfo = new ProcessStartInfo
        {
            FileName = artifactPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? "dotnet" : artifactPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = workingDirectory
        };
        if (artifactPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            startInfo.ArgumentList.Add(artifactPath);
        return startInfo;
    }

    var sourcePath = Path.Combine(repository, "tests", "ast-compile-probe", "deftype-native-defaults.xps");
    var source = await File.ReadAllTextAsync(sourcePath);
    var cli = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = repository };
    foreach (var argument in new[] { compilerPath, "compile", sourcePath, "--result-format", "json" }) cli.ArgumentList.Add(argument);
    using var cliProcess = Process.Start(cli) ?? throw new Exception("Could not start DefType CLI compilation.");
    var cliOutput = await cliProcess.StandardOutput.ReadToEndAsync();
    var cliError = await cliProcess.StandardError.ReadToEndAsync();
    await cliProcess.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
    if (cliProcess.ExitCode != 0) throw new Exception($"DefType CLI compilation failed: {cliOutput}{Environment.NewLine}{cliError}");
    using var cliJson = JsonDocument.Parse(cliOutput);
    var cliArtifact = cliJson.RootElement.GetProperty("output").GetString()!;
    var cliRun = CreateArtifactStartInfo(cliArtifact, repository);
    using var cliApp = Process.Start(cliRun) ?? throw new Exception("Could not start DefType CLI application.");
    var cliStdout = await cliApp.StandardOutput.ReadToEndAsync();
    var cliStderr = await cliApp.StandardError.ReadToEndAsync();
    await cliApp.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
    if (cliApp.ExitCode != 0 || !cliStdout.Contains("DEFTYPE_NATIVE_SIGNATURE=OK", StringComparison.Ordinal))
        throw new Exception($"DefType CLI runtime mismatch: exit={cliApp.ExitCode}, output={cliStdout}, stderr={cliStderr}");

    var root = GetProbeRoot(repository, "deftype");
    var serverStart = new ProcessStartInfo("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = repository };
    serverStart.Environment["XPSCRIPT_TEMP_ROOT"] = root;
    serverStart.ArgumentList.Add(compilerPath);
    serverStart.ArgumentList.Add("mcp");
    using var server = Process.Start(serverStart) ?? throw new Exception("Could not start DefType MCP server.");
    var stderrTask = server.StandardError.ReadToEndAsync();
    async Task<JsonElement> CallAsync(object request)
    {
        await server.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
        await server.StandardInput.FlushAsync();
        var line = await server.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)) ?? throw new Exception("DefType MCP server closed stdout.");
        using var response = JsonDocument.Parse(line);
        return response.RootElement.Clone();
    }
    await CallAsync(new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "deftype-parity", version = "1" } } });
    await server.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
    await server.StandardInput.FlushAsync();
    var response = await CallAsync(new { jsonrpc = "2.0", id = 2, method = "tools/call", @params = new { name = "xpscript_compile", arguments = new { source, filename = "deftype-native-defaults.xps", outputDirectory = Path.Combine(root, "mcp-artifacts", "deftype-native-defaults") } } });
    var content = response.GetProperty("result").GetProperty("structuredContent");
    if (content.GetProperty("result").GetString() != "ok") throw new Exception("DefType MCP compilation failed: " + response);
    var mcpArtifact = content.GetProperty("output").GetString()!;
    var mcpRun = CreateArtifactStartInfo(mcpArtifact, repository);
    using var mcpApp = Process.Start(mcpRun) ?? throw new Exception("Could not start DefType MCP application.");
    var mcpStdout = await mcpApp.StandardOutput.ReadToEndAsync();
    var mcpStderr = await mcpApp.StandardError.ReadToEndAsync();
    await mcpApp.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
    if (mcpApp.ExitCode != 0 || !mcpStdout.Contains("DEFTYPE_NATIVE_SIGNATURE=OK", StringComparison.Ordinal))
        throw new Exception($"DefType MCP runtime mismatch: exit={mcpApp.ExitCode}, output={mcpStdout}, stderr={mcpStderr}");

    server.StandardInput.Close();
    if (!server.WaitForExit(5000)) { server.Kill(true); throw new Exception("DefType MCP server did not stop."); }
    if (server.ExitCode != 0) throw new Exception("DefType MCP server exit code " + server.ExitCode + ": " + await stderrTask);
    Console.WriteLine("DEFTYPE_CLI_MCP_RUNTIME_OK");
}

async Task RunNotesSessionCompileParityAsync(string repository, string compilerPath)
{
    var root = GetProbeRoot(repository, "notes");
    var fixturePath = Path.Combine(repository, "tests", "ast-compile-probe", "notes-session-dynamic-member-compile.xps");
    var source = await File.ReadAllTextAsync(fixturePath);
    var invalidMemberSource = await File.ReadAllTextAsync(Path.Combine(repository, "tests", "ast-compile-probe", "notes-view-renamed-method-error.xps"));
    async Task<(int ExitCode, string Stdout, string Stderr)> RunCliAsync(string? stdinSource, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, WorkingDirectory = repository
        };
        start.Environment["XPSCRIPT_TEMP_ROOT"] = root;
        start.ArgumentList.Add(compilerPath);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new Exception("Could not start focused NotesSession CLI process.");
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        if (stdinSource is not null)
        {
            await process.StandardInput.WriteAsync(stdinSource);
            process.StandardInput.Close();
        }
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2)); }
        catch (TimeoutException)
        {
            process.Kill(entireProcessTree: true);
            throw new Exception("Focused NotesSession CLI operation exceeded two minutes.");
        }
        await Task.WhenAll(stdoutTask, stderrTask);
        return (process.ExitCode, await stdoutTask, await stderrTask);
    }

    Console.WriteLine("[NotesSession parity] CLI unsupported Notes member validation started: notes-view-renamed-method-error.xps");
    var cliValidation = await RunCliAsync(invalidMemberSource, "validate", "--stdin", "--filename", "notes-view-renamed-method-error.xps", "--result-format", "json");
    using (var cliDocument = JsonDocument.Parse(cliValidation.Stdout))
    {
        var result = cliDocument.RootElement;
        var errors = result.GetProperty("errors");
        if (cliValidation.ExitCode != 2 || result.GetProperty("result").GetString() != "error" ||
            errors.GetArrayLength() != 1 || errors[0].GetProperty("diagnosticCode").GetString() != "XPS2009")
            throw new Exception($"CLI Notes member validation returned an unexpected result: {cliValidation.Stdout}{Environment.NewLine}{cliValidation.Stderr}");
    }
    Console.WriteLine("[NotesSession parity] CLI unsupported member validation completed: XPS2009");

    var serverStart = new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repository
    };
    serverStart.Environment["XPSCRIPT_TEMP_ROOT"] = root;
    serverStart.ArgumentList.Add(compilerPath);
    serverStart.ArgumentList.Add("mcp");
    using var server = Process.Start(serverStart) ?? throw new Exception("Could not start focused NotesSession MCP server.");
    var stderrTask = server.StandardError.ReadToEndAsync();
    async Task<JsonElement> CallAsync(object request)
    {
        await server.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
        await server.StandardInput.FlushAsync();
        var line = await server.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30))
            ?? throw new Exception("Focused NotesSession MCP server closed stdout unexpectedly.");
        using var response = JsonDocument.Parse(line);
        return response.RootElement.Clone();
    }

    await CallAsync(new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "notes-session-parity-probe", version = "1" } } });
    await server.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
    await server.StandardInput.FlushAsync();
    Console.WriteLine("[NotesSession parity] MCP unsupported Notes member validation started: notes-view-renamed-method-error.xps");
    var mcpValidation = await CallAsync(new
    {
        jsonrpc = "2.0", id = 2, method = "tools/call",
        @params = new { name = "xpscript_ast_validate", arguments = new { source = invalidMemberSource, filename = "notes-view-renamed-method-error.xps" } }
    });
    var mcpValidationResult = mcpValidation.GetProperty("result").GetProperty("structuredContent");
    using var cliValidationDocument = JsonDocument.Parse(cliValidation.Stdout);
    var cliDiagnostic = cliValidationDocument.RootElement.GetProperty("errors")[0];
    var mcpErrors = mcpValidationResult.GetProperty("errors");
    if (mcpErrors.GetArrayLength() != 1)
        throw new Exception($"MCP Notes member validation returned an unexpected diagnostic count: {mcpValidation}");
    var mcpDiagnostic = mcpErrors[0];
    if (!mcpValidation.GetProperty("result").GetProperty("isError").GetBoolean() ||
        mcpValidationResult.GetProperty("result").GetString() != "error" ||
        mcpDiagnostic.GetProperty("diagnosticCode").GetString() != cliDiagnostic.GetProperty("diagnosticCode").GetString() ||
        mcpDiagnostic.GetProperty("line").GetInt32() != cliDiagnostic.GetProperty("line").GetInt32() ||
        mcpDiagnostic.GetProperty("position").GetInt32() != cliDiagnostic.GetProperty("position").GetInt32())
        throw new Exception($"MCP Notes member validation did not match CLI XPS2009 behavior: {mcpValidation}");
    Console.WriteLine("[NotesSession parity] MCP unsupported member validation completed: XPS2009");

    var cliOutput = Path.Combine(root, "cli-output");
    Console.WriteLine($"[NotesSession parity] CLI compile started: {fixturePath}");
    var cliCompile = await RunCliAsync(null, "compile", fixturePath, "-o", cliOutput, "--target", "console", "--single-file", "false");
    if (cliCompile.ExitCode != 0 || !cliCompile.Stdout.Contains("AST compilation succeeded", StringComparison.Ordinal))
        throw new Exception($"CLI NotesSession compile failed: {cliCompile.Stdout}{Environment.NewLine}{cliCompile.Stderr}");
    Console.WriteLine("[NotesSession parity] CLI compile completed: success");

    var mcpOutput = Path.Combine(root, "mcp-output");
    Console.WriteLine("[NotesSession parity] MCP compile started: notes-session-dynamic-member-compile.xps");
    var mcpCompile = await CallAsync(new
    {
        jsonrpc = "2.0", id = 3, method = "tools/call",
        @params = new { name = "xpscript_compile", arguments = new { source, filename = "notes-session-dynamic-member-compile.xps", outputDirectory = mcpOutput } }
    });
    var mcpCompileResult = mcpCompile.GetProperty("result").GetProperty("structuredContent");
    if (mcpCompileResult.GetProperty("result").GetString() != "ok" ||
        !mcpCompileResult.TryGetProperty("output", out var artifact) || !File.Exists(artifact.GetString()))
        throw new Exception($"MCP NotesSession compile failed: {mcpCompile}");
    Console.WriteLine("[NotesSession parity] MCP compile completed: success");

    server.StandardInput.Close();
    if (!server.WaitForExit(5000)) { server.Kill(true); throw new Exception("Focused NotesSession MCP server did not stop."); }
    if (server.ExitCode != 0) throw new Exception("Focused NotesSession MCP server exit code " + server.ExitCode + ": " + await stderrTask);
    Console.WriteLine("[NotesSession parity] MCP server shutdown completed");
    Console.WriteLine("NOTES_SESSION_CLI_MCP_PARITY_OK unsupported-member=XPS2009 compile=ok");
}

async Task RunNotesSendWarningProbeAsync(string repository, string compilerPath)
{
    var root = GetProbeRoot(repository, "notes-send-warning");
    var start = new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repository
    };
    start.Environment["XPSCRIPT_TEMP_ROOT"] = root;
    start.ArgumentList.Add(compilerPath);
    start.ArgumentList.Add("mcp");
    using var server = Process.Start(start) ?? throw new Exception("Could not start focused Notes Send MCP server.");
    var stderrTask = server.StandardError.ReadToEndAsync();
    async Task<JsonElement> CallAsync(object request)
    {
        await server.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
        await server.StandardInput.FlushAsync();
        var line = await server.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30))
            ?? throw new Exception("Focused Notes Send MCP server closed stdout unexpectedly.");
        using var document = JsonDocument.Parse(line);
        return document.RootElement.Clone();
    }

    await CallAsync(new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "notes-send-warning-probe", version = "1" } } });
    await server.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
    await server.StandardInput.FlushAsync();
    var source = await File.ReadAllTextAsync(Path.Combine(repository, "samples/notes-document-send-surface.xps"));
    var response = await CallAsync(new { jsonrpc = "2.0", id = 2, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = "notes-document-send-surface.xps" } } });
    var result = response.GetProperty("result").GetProperty("structuredContent");
    if (result.GetProperty("result").GetString() != "ok" ||
        (result.TryGetProperty("errors", out var errors) && errors.GetArrayLength() != 0) ||
        !result.GetProperty("warnings").EnumerateArray().Any(warning =>
            warning.GetProperty("severity").GetString() == "warning" &&
            warning.GetProperty("description").GetString()!.StartsWith("NotesDocument.Send attachForm=True is not supported.", StringComparison.Ordinal)))
        throw new Exception("MCP AST validation did not preserve the NotesDocument.Send warning: " + response);

    server.StandardInput.Close();
    try { await server.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
    catch (TimeoutException) { server.Kill(entireProcessTree: true); throw new Exception("Focused Notes Send MCP server did not stop."); }
    if (server.ExitCode != 0) throw new Exception("Focused Notes Send MCP server exit code " + server.ExitCode + ": " + await stderrTask);
    Console.WriteLine("MCP_NOTES_SEND_WARNING_OK");
}

var focusedRepoForNotesSend = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal) && Directory.Exists(arg)) ?? ".");
if (args.Contains("--notes-send-warning-only", StringComparer.Ordinal))
{
    var focusedCompiler = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } compilerOverride
        ? Path.GetFullPath(compilerOverride["--compiler=".Length..])
        : Path.Combine(focusedRepoForNotesSend, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    await RunNotesSendWarningProbeAsync(focusedRepoForNotesSend, focusedCompiler);
    return;
}

var focusedFixture = args.FirstOrDefault(arg => arg.StartsWith("--fixture-only=", StringComparison.Ordinal))?.Substring("--fixture-only=".Length);
if (args.Contains("--notes-session-compile-parity", StringComparer.Ordinal))
{
    var focusedRepo = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal) && Directory.Exists(arg)) ?? ".");
    var focusedCompiler = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } compilerOverride
        ? Path.GetFullPath(compilerOverride["--compiler=".Length..])
        : Path.Combine(focusedRepo, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    await RunNotesSessionCompileParityAsync(focusedRepo, focusedCompiler);
    return;
}
var focusedDeftypeRuntime = args.Contains("--deftype-runtime-only", StringComparer.Ordinal);
if (focusedDeftypeRuntime)
{
    var focusedRepo = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal) && Directory.Exists(arg)) ?? ".");
    var focusedCompiler = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } compilerOverride
        ? Path.GetFullPath(compilerOverride["--compiler=".Length..])
        : Path.Combine(focusedRepo, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    await RunFocusedDeftypeProbeAsync(focusedRepo, focusedCompiler);
    return;
}
if (focusedFixture is not null)
{
    var focusedRepo = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? ".");
    var focusedCompiler = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } compilerOverride
        ? Path.GetFullPath(compilerOverride["--compiler=".Length..])
        : Path.Combine(focusedRepo, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    var expected = focusedFixture switch
    {
        "http-mcp-runtime" => new[] { "HTTP_MCP_RUNTIME_OK" },
        "reference-runtime-batch1" => new[] { "INSTRB=3", "LEFTB=abc", "RIGHTB=def", "MIDB=bcd", "STRLEFT=one", "STRLEFTBACK=one/two", "STRRIGHT=two/three", "STRRIGHTBACK=three", "STRTOKEN=two", "LSET=abc  !", "RSET=  abc!", "UCHR=☃", "UNI=65", "CVDATE=2026", "ISLIST=True", "ISUNKNOWN=True", "ISNUMERIC=True", "REGEXVALIDATE=True", "REGEXINVALID=False", "REGEXMATCHV=12,345,7", "REGEXMATCHS=9,88", "B64ENC=RnJlZHJpaw==", "B64DEC=Fredrik" },
        "json-mutation-budget" => new[] { "JSON_MUTATION_BUDGET_OK" },
        "xml-full-surface" => new[] { "XML_FULL_SURFACE_AST_OK" },
        "json-depth-limit" => new[] { "JSON_DEPTH_LIMIT_OK" },
        "csv-parity" => new[] { "utf-8-bom", "Åsa", "False", "windows-1252", "utf-8-bom", "001", "CSV_PARITY_OK" },
        "xml-security" => new[] { "Invalid XML input.", "Invalid XML input.", "Invalid XML input.", "XML input exceeds the 8 MiB parse limit.", "External DTD identifiers and external entities are not supported.", "DTD input exceeds the 1 MiB limit.", "XML operation requires an element node.", "XML_SECURITY_OK" },
        "regex-runtime" => new[] { "REGEX_FULL_MATCH_AND_ANCHORS=OK", "REGEX_NO_MATCH_EMPTY=OK", "REGEX_EMPTY_UNICODE=OK", "REGEX_RUNTIME=OK", "REGEX_MAX_LENGTH=OK" },
        "multidimensional-erase-runtime" => new[] { "MULTIDIMENSIONAL_ERASE_RUNTIME=OK" },
        "dynamic-redim-rank-after-erase-error" => Array.Empty<string>(),
        "reference-runtime-batch3" => new[] { "ABS_FRACTION=True", "INT_NEGATIVE=-4", "ROUND_DEFAULT=3", "ROUND_DIGITS=True", "ROUND_TIES_TO_EVEN=True", "ROUND_NEGATIVE_PLACES=True", "ROUND_FRACTIONAL_PLACES=True", "FORMAT_DEFAULT=12345", "FORMAT_MASK=012345" },
        "reference-runtime-batch5" => new[] { "TIMER_RANGE=True", "TIMER_TYPE=SINGLE", "RANDOMIZE_NO_SEED=True", "RND_ZERO_REPEAT=True", "RND_NEGATIVE_REPEAT=True", "RND_POSITIVE_RANGE=True", "RND_SEEDED_SEQUENCE=True", "RND_SEEDED_NEXT=True", "RND_NUMERIC_PROMOTION=True", "RND_TYPE=SINGLE", "RANDOMIZE_EXPLICIT_TIMER_REPLAY=True" },
        "regex-invalid-pattern" or "regex-pattern-too-long" or "regex-control-character" or "regex-timeout" or "asc-empty-error" or "asc-null-error" or "sqr-negative-error" => Array.Empty<string>(),
        "ccur-currency-rounding" => new[] { "CCUR_POSITIVE_PRECISION=True", "CCUR_NEGATIVE_PRECISION=True", "CCUR_TIES_TO_EVEN=True", "CCUR_STRING=True", "CCUR_EMPTY=True", "CCUR_CONSTANT=True", "CCUR_CURRENCY_BOUNDARIES=True", "CCUR_TYPE=CURRENCY" },
        "initialized-module-date-next" => new[] { "INITIALIZED_MODULE_DATE_BYREF_OK" },
        "resume-next-rearm" => new[] { "AFTER_FIRST_ERROR", "AFTER_SECOND_ERROR", "AFTER_THIRD_ERROR", "RESUME_NEXT_REARM=OK" },
        "resume-current-next-runtime" => new[] { "RESUME_NEXT_RUNTIME=OK" },
        "resume-label-runtime" => new[] { "RESUME_LABEL_RUNTIME=OK" },
        "resume-label-loop" => new[] { "11", "2", "RESUME_LABEL_LOOP_OK" },
        "resume-label-for-loop" => new[] { "20", "2", "RESUME_LABEL_FOR_LOOP_OK" },
        "resume-label-forall-loop" => new[] { "11", "12", "2", "RESUME_LABEL_FORALL_LOOP_OK" },
        "on-error-numbered-gosub-loop" => new[] { "AFTER-1", "AFTER-2", "2", "NUMBERED_GOSUB_LOOP_OK" },
        "on-error-numbered-exit-forall" => new[] { "0", "1", "NUMBERED_EXIT_FORALL_OK" },
        "nested-handler-exit-do" => new[] { "1", "0", "1", "NESTED_HANDLER_EXIT_DO_OK" },
        "caller-handler-gosub-call" => new[] { "7101", "1", "CALLER_HANDLER_GOSUB_CALL_OK" },
        "goto-on-error-resume-next" => new[] { "11", "GOTO_ON_ERROR_RESUME_NEXT_OK" },
        "goto-on-error-handler" => new[] { "11", "GOTO_ON_ERROR_HANDLER_OK" },
        "goto-backward-error-handler" => new[] { "2", "1", "GOTO_BACKWARD_ERROR_HANDLER_OK" },
        "gosub-caller-resume-next-loop" => new[] { "2", "2", "GOSUB_CALLER_RESUME_NEXT_LOOP_OK" },
        "gosub-caller-resume-next-for-loop" => new[] { "2", "GOSUB_CALLER_RESUME_NEXT_FOR_LOOP_OK" },
        "gosub-caller-resume-next-forall-loop" => new[] { "2", "GOSUB_CALLER_RESUME_NEXT_FORALL_LOOP_OK" },
        "resume-loops" => new[] { "3", "11", "12" },
        "resume-current-loop" => new[] { "2", "0", "2", "RESUME_CURRENT_LOOP_OK" },
        "resume-current-do-forall" => new[] { "10", "1", "10", "RESUME_CURRENT_DO_FORALL_OK" },
        "gosub-resume-next-loop" => new[] { "recovered", "recovered", "3", "GOSUB_RESUME_NEXT_LOOP_OK" },
        "gosub-resume-current" => new[] { "42", "GOSUB_RESUME_CURRENT_OK" },
        "gosub-caller-resume-current" => new[] { "42", "2", "GOSUB_CALLER_RESUME_CURRENT_OK" },
        "gosub-caller-resume-next" => new[] { "CALLER_CONTINUED", "GOSUB_CALLER_RESUME_NEXT_OK" },
        "nested-resume-targets" => new[] { "outer-before", "middle-before", "middle-handler:7001", "middle-after", "outer-after" },
        "gosub-parity-audit" => new[] { "worker", "2", "after" },
        "gosub-on-error-goto" => new[] { "handled", "recovered", "after" },
        "gosub-loop" => new[] { "3" },
        "15-goto-loop" => new[] { "3", "done" },
        "goto-loop-body" => new[] { "6", "15" },
        "qualified-p-member-runtime" => new[] { "Kalle" },
        "multiple-gosub" => new[] { "one", "two", "after" },
        "nested-gosub" => new[] { "worker", "after" },
        "nested-gosub-helper" => new[] { "outer", "inner", "after" },
        "gosub-resume-next" => new[] { "recovered", "after" },
        "forall-list-alias" => new[] { "a", "b", "11", "12", "one:BLUE", "two:GREEN", "a", "a", "b", "b", "12", "13", "5", "1", "2", "2" },
        "list-membership-baseline" => new[] { "True", "False" },
        "list-byref-multiple" => new[] { "11", "22" },
        "list-byref-shared-alias-runtime" => new[] { "31", "62", "31" },
        "array-parameter-runtime-next" => new[] { "41:-2:0" },
        "list-membership" => new[] { "True", "False", "TAG_EVALUATED", "True", "3" },
        "list-erase" => new[] { "False", "True", "False", "first", "1", "False", "False", "LIST_ERASE_OK" },
        "list-byref-copyback" => new[] { "TAG_EVALUATED_ONCE", "11", "hello!" },
        "resume-handler-error" => new[] { "7001", "PROPAGATION_OK" },
        "file-io-portability" => Array.Empty<string>(),
        "deftype-runtime-parity" => new[] { "40", "41", "42", "1", "2", "PARAM_OK", "CLASS_PARAM_OK" },
        "file-position-reset" => new[] { "LOF=5", "SEEK-AFTER-PUT=6", "LOC-AFTER-PUT=5", "SEEK-RESET=1", "RESET-FREEFILE=1", "FILE-POSITION-RESET=OK" },
        "file-text-next" => new[] { "FILE_TEXT_OK" },
        "file-get-next" => new[] { "FILE_GET_OK" },
        "file-input-chars-next" => new[] { "FILE_INPUT_CHARS_OK" },
        "file-lock-next" => new[] { "FILE_LOCK_OK" },
        "file-copy-name-next" => new[] { "FILE_COPY_NAME_AST_OK" },
        "file-attributes-next" => new[] { "FILE_ATTRIBUTES_AST_OK" },
        "inline-kill-next" => new[] { "INLINE_KILL_AST_OK" },
        "file-delete-open-semantics" => OperatingSystem.IsWindows() ? new[] { "DELETE_WHILE_OPEN_BLOCKED" } : new[] { "DELETE_WHILE_OPEN_SUCCEEDED" },
        "file-runtime-next" => new[] { "FILE_RUNTIME_OK" },
        "array-storage-bounds" => new[] { "ARRAY_STORAGE_BOUNDS_OK" },
        "size-literals" => new[] { "SIZE_LITERALS_OK=2048:104857600:3221225472" },
        "typename-64bit-runtime" => new[] { "LONG", "LONG", "LONG", "LONG", "LONG", "LONG", "DOUBLE", "LONG", "LONG", "LONG", "INTEGER", "LONG" },
        "application-crypto" => new[] { "APPLICATION_CRYPTO_OK" },
        "xml-parity" => new[] { "root", "Åsa & Anna", "43", "False", "<root id=\"43\"><child>Åsa &amp; Anna</child></root>", "replaced", "5 &lt; 10 &amp; 20 &gt; 10", "XML_PARITY_OK" },
        "json-runtime" => new[] { "{\"name\":\"\\u00C5sa\",\"values\":[7],\"active\":true}", "Åsa", "Object", "True", "2", "7", "1", "7", "[null,false,3]", "Invalid JSON input.", "JSON array index out of range." },
        "json-api-parity" => new[] { "{\"name\":\"\\u00C5sa\",\"values\":[7],\"active\":true}", "Åsa", "Object", "True", "2", "7", "1", "{\"name\":\"\\u00C5sa\",\"values\":[7]}", "Number", "123", "True", "True", "True", "True", "JSON array index out of range.", "Invalid JSON input." },
        "class-destructor-derived-parity" => new[] { "LEAF", "MIDDLE", "ROOT", "DERIVED_DESTRUCTOR_PARITY_OK" },
        "json-reference" => new[] { "4", "8", "2", "1", "2", "true", "null", "null", "19", "names are ordinary variables" },
        "native-json-regression" => new[] { "DOCUMENT={\"name\":\"Alice\",\"active\":true}", "OBJCOUNT=2", "OBJNAME=Fredrik", "OBJHAS=True", "OBJCOUNT2=1", "ARRAYCOUNT=2", "ARRAYVALUE=TWO", "ARRAYCOUNT2=1", "ARRAYFIRST=TWO", "ELEMENTTYPE=Number", "ELEMENTVALUE=123", "STRINGIFY={\"name\":\"Fredrik\"}", "ENCODE=[\"TWO\"]", "CLASSJSON={\"name\":\"USER-ANNA\",\"id\":7}", "ALIASJSON={\"api-key\":\"secret\",\"end\":\"done\"}", "ALIASREAD=incoming|finished", "ALIASROUNDTRIP={\"api-key\":\"incoming\",\"end\":\"finished\"}", "DECODE={\"ok\":true}", "EMPTYJSON=null", "NULLJSON=null", "NOTHINGJSON=null" },
        "date-runtime-api" => new[] { "DATE_RUNTIME_API_OK" },
        "date-values" => new[] { "DATE_VALUES_OK" },
        "time-parts-next" => new[] { "TIME_PARTS_OK" },
        "date-date-comparison" => new[] { "DATE_LT_OK", "DATE_LTE_OK", "DATE_GT_OK", "DATE_GTE_OK", "DATE_NE_OK", "DATE_EQ_OK" },
        "date-builtins-next" => new[] { "DATE_BUILTINS_OK" },
        "date-parts-next" => new[] { "DATE_PARTS_OK" },
        "application-runtime-args" => new[] { "LOW=0", "HIGH=1", "TYPE0=STRING", "FIRST0-BEFORE=alpha", "SECOND0-BEFORE=alpha", "TYPE0-AFTER=STRING", "FIRST0-AFTER=123", "SECOND0-AFTER=alpha", "RUNTIME0-AFTER=alpha" },
        "array-sort" => new[] { "ARRAY_SORT_OK" },
        "redim-array" => new[] { "2", "9", "9" },
        "redim-preserve-bounds" => new[] { "REDIM_PRESERVE_BOUNDS_OK" },
        "redim-preserve-nonzero-lower-bound" => new[] { "REDIM_PRESERVE_NONZERO_LOWER_BOUND_OK" },
        "redim-preserve-multidimensional" => new[] { "REDIM_PRESERVE_MULTIDIMENSIONAL_OK" },
        "redim-fixed-array-next" => new[] { "0", "3", "7", "REDIM_FIXED_ARRAY=OK" },
        "shellexecute-shell-meta-next" => new[] { "SHELLEXECUTE-SHELL-META=OK" },
        "native-unicode-declaration" => new[] { "NATIVE-UNICODE-COMPILE-OK" },
        "class-method-archive-next" => new[] { "AST_ARCHIVE_CLASS_METHOD_OK" },
        "spreadsheet-mcp-file-io" => new[] { "SPREADSHEET_MCP_FILE_IO_OK" },
        "xpai-overloads-next" => new[] { "XPAI_OVERLOADS_OK" },
        "ai-api-surface-missing-next" => new[] { "AST_AI_API_SURFACE_OK" },
        "redim-dynamic-nonzero-runtime" => new[] { "REDIM_DYNAMIC_NONZERO_PRESERVE_RUNTIME=OK" },
        "colon-statements-next" => new[] { "1", "COLON:IN_STRING", "6", "15", "23", "24" },
        "multiline-string-literals" => new[] { "PIPE=first line<LF>second \"quoted\" line<LF>third | pipe", "BRACE=alpha<LF>beta \"quoted\" line<LF>gamma } brace", "SINGLE-PIPE=single \"pipe\" value", "SINGLE-BRACE=single \"brace\" value", "MULTILINE-STRING=OK" },
        "increment-compound-operators" => new[] { "INCREMENT-COMPOUND-OPERATORS=OK" },
        "variant-forall-array" => new[] { "VARIANT_FORALL_OK" },
        "type-array-redim-option-base" => new[] { "1", "3" },
        "type-array-member-index" => new[] { "42" },
        "type-array-fixed-multidimensional" => new[] { "1", "2", "22", "33" },
        "archive-case-sensitivity-regression" => new[] { "ARCHIVE_LITERAL=ARCHIVE.Path", "ARCHIVE_CASE_SENSITIVITY=OK", "ARCHIVE_CONSTRUCTOR_ARGUMENT=OK" },
        "archive-extended-memory-write" => new[] { "ARCHIVE_EXTENDED_MEMORY_WRITE=OK" },
        "archive-iterator" => new[] { "FILE=root.txt", "FILE=folder/child.txt", "ARCHIVE_ITERATOR=OK" },
        "networktools-local-safe" => new[] { "NETWORKTOOLS_AST_SAFE_OK" },
        "systeminventory-local-smoke" => new[] { "SYSTEMINVENTORY_LOCAL_SMOKE_PASS" },
        "xpjsonschema-runtime" => new[] { "XPJSONSCHEMA-RUNTIME=OK" },
        "ui-dialog-functions" => Array.Empty<string>(),
        "notes-session-identity" => Array.Empty<string>(),
        "notes-variant-document-value-read" => Array.Empty<string>(),
        "notes-agent-runtime-test" => Array.Empty<string>(),
        "type-value-copy" => new[] { "FIRST=Changed:99", "SECOND=Alice:40" },
        "type-nested-value-copy" => new[] { "NAME=Fredrik", "CITY=Linkoping", "CODE=A", "VALUE=10" },
        "module-nested-type-value-copy" => new[] { "Original", "Stockholm", "11122", "10", "20", "Stockholm" },
        "type-byval-copy" => new[] { "10" },
        "module-array-default-private" => new[] { "MODULE_DEFAULT_PRIVATE_ARRAY_OK" },
        "module-initializer-function-call" => new[] { "41", "42", "initialized", "41", "-41" },
        "local-multiple-declarations" => new[] { "XPscript: 42" },
        "reserved-identifier-member-scope" => new[] { "RESERVED_IDENTIFIER_MEMBER_SCOPE_OK" },
        "initialized-module-date-builtins-next" => new[] { "1899-12-30 12:34:56", "2026-10-31 00:00:00", "1899-12-30 12:34:56", "2026" },
        "runtime-feature-selection" => new[] { "AST_RUNTIME_FEATURE_SELECTION_OK" },
        "notes-runtime-text-only-next" => new[] { "NotesDocument NotesDatabase NotesItem", "COLON_REM_OK" },
        "notes-session-core-next" => new[] { "NOTES_SESSION_CORE_OK" },
        "notes-const-ast" => new[] { "NOTES_CONST_AST_OK" },
        "notes-view-renamed-method-text" => new[] { "NOTES_REMOVED_METHOD_TEXT_OK" },
        "notes-document-collection-removed-text" => new[] { "docs(1)", "docs.Get(1)", "docs.GetNoteIdString(1)", "LBound(docs)", "UBound(docs, 1)", "NOTES_COLLECTION_TEXT_OK" },
        "ai-tool-callback-lexical-next" => new[] { ".AddFunction(\"fake\", \"description\", \"MissingStringCallback\")", "AI_TOOL_CALLBACK_LEXICAL_OK" },
        "operators-core" => new[] { "POW=8", "INTDIV=2", "MOD=2", "XORBOOL=True", "EQVBOOL=True", "IMPBOOL=False", "ANDBITS=0", "ORBITS=15", "XORBITS=255", "LIKE_BINARY=OK", "LIKE_DIGITS=OK", "NOTBITS=-4" },
        "operators-arrays" => new[] { "LIKE-DIGITS=OK", "LIKE-QUESTION=OK", "LIKE-RANGE=OK", "LIKE-NEGATE=OK", "BRACE=Hello \"Fredrik\"", "BAR=Hello | Fredrik", "LINE-CONTINUE", "POW=64", "INTDIV=2", "MOD=2", "XORBOOL=True", "EQVBOOL=True", "IMPBOOL=False", "ANDBITS=0", "ORBITS=15", "XORBITS=255", "NOTBITS=-4", "TYPEDARRAY=1:4:One|Two|Three|Four", "REDIM=One|Two|Three|Four|Five", "APPEND=1:6:One|Two|Three|Four|Five|Six", "GETINDEX=5", "GETINDEX-MISS-NULL=OK", "EXPLODE=A|a|B|b|B", "UNIQUE=A|B", "SLICE=a|B|b", "SPLICE-REMOVED=a|B", "SPLICE-ARRAY=A|X|Y|b|B" },
        "comments-and-rem" => new[] { "COMMENTS_OK", "REM_SEPARATOR_OK", "INLINE_REM_OK", "REMEMBER_OK" },
        "rest-parameter-attributes" => Array.Empty<string>(),
        "notes-session-constructor-forms" => Array.Empty<string>(),
        "application-newline" => new[] { "NEWLINE_BEGIN", "A", "B", "NEWLINE_END" },
        _ => throw new ArgumentException("Unknown focused runtime fixture: " + focusedFixture)
    };
    var execute = !focusedFixture.Equals("notes-session-constructor-forms", StringComparison.OrdinalIgnoreCase) &&
        !focusedFixture.Equals("ui-dialog-functions", StringComparison.OrdinalIgnoreCase) &&
        !focusedFixture.Equals("notes-session-identity", StringComparison.OrdinalIgnoreCase) &&
        !focusedFixture.Equals("notes-variant-document-value-read", StringComparison.OrdinalIgnoreCase) &&
        !focusedFixture.Equals("notes-agent-runtime-test", StringComparison.OrdinalIgnoreCase);
    var expectedRuntimeFailure = focusedFixture switch
    {
        "regex-invalid-pattern" => "Regex pattern is invalid",
        "regex-pattern-too-long" => "at most 4096 characters",
        "regex-control-character" => "contains a control character",
        "regex-timeout" => "timed out",
        "asc-empty-error" => "exactly one character long",
        "asc-null-error" => "DBNull",
        "sqr-negative-error" => "Invalid procedure call or argument",
        _ => null
    };
    await RunFocusedRuntimeProbeAsync(focusedRepo, focusedCompiler, focusedFixture, expected, execute, expectedRuntimeFailure);
    return;
}
var focusedDiagnosticFixture = args.FirstOrDefault(arg => arg.StartsWith("--diagnostic-fixture-only=", StringComparison.Ordinal))?.Substring("--diagnostic-fixture-only=".Length);
if (focusedDiagnosticFixture is not null)
{
    var focusedRepo = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? ".");
    var focusedCompiler = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } compilerOverride
        ? Path.GetFullPath(compilerOverride["--compiler=".Length..])
        : Path.Combine(focusedRepo, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    var diagnostic = focusedDiagnosticFixture switch
    {
        "general-dim-empty-declaration-error" => (Code: "XPS1005", Line: 2, Column: 26),
        "multiline-string-unterminated-error" => (Code: "XPS1012", Line: 3, Column: 12),
        "xml-element-missing-constructor-argument-error" => (Code: "XPS1008", Line: 2, Column: 24),
        "xml-node-constructor-error" => (Code: "XPS1009", Line: 2, Column: 21),
        "xml-node-constructor-with-http-error" => (Code: "XPS1009", Line: 3, Column: 21),
        "native-http-json-missing-constructor-argument-error" => (Code: "XPS1012", Line: 2, Column: 19),
        "colon-empty-statement-error" => (Code: "XPS1012", Line: 2, Column: 13),
        "string-quote-invalid-variable" => (Code: "XPS1001", Line: 3, Column: 16),
        "increment-invalid-prefix" => (Code: "XPS1003", Line: 3, Column: 5),
        "compound-invalid-target-error" => (Code: "XPS1004", Line: 3, Column: 15),
        "compound-invalid-string-numeric" => (Code: "XPS1004", Line: 4, Column: 10),
        "type-array-nonconstant-bound-error" => (Code: "XPS1012", Line: 2, Column: 5),
        "dangling-line-continuation-error" => (Code: "XPS1012", Line: 2, Column: 19),
        "byref-readonly-property-error" => (Code: "XPS2004", Line: 13, Column: 10),
        "date-comparison-invalid-next" => (Code: "XPS1007", Line: 4, Column: 26),
        "deftype-invalid-range" => (Code: "XPS1012", Line: 1, Column: 8),
        "option-charset-invalid-error" => (Code: "XPS1012", Line: 1, Column: 1),
        "deftype-local-mismatch" => (Code: "XPS2001", Line: 5, Column: 14),
        "deftype-function-result-mismatch" => (Code: "XPS2001", Line: 4, Column: 14),
        "deftype-class-function-result-mismatch" => (Code: "XPS2001", Line: 5, Column: 18),
        "core-unsupported-parameter-error" => (Code: "XPS1012", Line: 1, Column: 10),
        "json-name-outside-class-error" => (Code: "XPS1012", Line: 1, Column: 1),
        "json-member-error" => (Code: "XPS2009", Line: 3, Column: 16),
        "reserved-identifier-error" => (Code: "XPS1012", Line: 2, Column: 9),
        "reserved-identifier-application-local-error" => (Code: "XPS1012", Line: 2, Column: 9),
        "reserved-identifier-body-parameter-error" => (Code: "XPS1012", Line: 1, Column: 10),
        "reserved-identifier-type-error" => (Code: "XPS1012", Line: 1, Column: 7),
        "reserved-identifier-module-global-error" => (Code: "XPS1012", Line: 1, Column: 8),
        "reserved-identifier-enum-error" => (Code: "XPS1012", Line: 1, Column: 6),
        "reserved-identifier-function-error" => (Code: "XPS1012", Line: 1, Column: 10),
        "reserved-identifier-property-error" => (Code: "XPS1012", Line: 2, Column: 25),
        "ai-tool-callback-arity-error-next" => (Code: "XPS2012", Line: 6, Column: 61),
        "notes-view-renamed-method-error" => (Code: "XPS2009", Line: 4, Column: 15),
        "notes-document-collection-index-error" => (Code: "XPS2009", Line: 3, Column: 11),
        "notes-document-collection-lbound-error" => (Code: "XPS2009", Line: 3, Column: 11),
        "notes-document-collection-ubound-error" => (Code: "XPS2009", Line: 3, Column: 11),
        "notes-document-collection-get-error" => (Code: "XPS2009", Line: 3, Column: 16),
        "notes-document-collection-get-note-id-string-error" => (Code: "XPS2009", Line: 3, Column: 16),
        "notes-variant-value-receiver-error" => (Code: "XPS1012", Line: 6, Column: 11),
        "notes-local-initializer-type-error" => (Code: "XPS2001", Line: 3, Column: 29),
        "module-initializer-function-type-error" => (Code: "XPS2001", Line: 2, Column: 28),
        _ => throw new ArgumentException("Unknown focused diagnostic fixture: " + focusedDiagnosticFixture)
    };
    var expectedConstruct = focusedDiagnosticFixture switch
    {
        "type-array-nonconstant-bound-error" => "integer constant array bound",
        "dangling-line-continuation-error" => "following source line",
        "core-unsupported-parameter-error" => "parameter declaration",
        "reserved-identifier-error" or "reserved-identifier-application-local-error" or "reserved-identifier-body-parameter-error" or "reserved-identifier-type-error" or "reserved-identifier-module-global-error" or "reserved-identifier-enum-error" or "reserved-identifier-function-error" or "reserved-identifier-property-error" => "non-reserved identifier",
        _ => null
    };
    var foundToken = focusedDiagnosticFixture switch
    {
        "dangling-line-continuation-error" => "_",
        "core-unsupported-parameter-error" => "ByVal ByRef value As Integer",
        "reserved-identifier-error" => "__xp_state",
        "reserved-identifier-application-local-error" => "Application",
        "reserved-identifier-body-parameter-error" => "Body",
        "reserved-identifier-type-error" => "XPJsonDocument",
        "reserved-identifier-module-global-error" => "Application",
        "reserved-identifier-enum-error" => "XPJsonDocument",
        "reserved-identifier-function-error" => "Application",
        "reserved-identifier-property-error" => "Body",
        _ => null
    };
    var expectedWarning = focusedDiagnosticFixture == "notes-document-send-surface"
        ? "NotesDocument.Send attachForm=True is not supported."
        : null;
    await RunFocusedDiagnosticProbeAsync(focusedRepo, focusedCompiler, focusedDiagnosticFixture,
        diagnostic.Code, diagnostic.Line, diagnostic.Column, expectedConstruct, foundToken, expectedWarning);
    return;
}

if (args.Contains("--size-literals-diagnostics-only", StringComparer.Ordinal))
{
    var sizeRepo = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? ".");
    var sizeCompiler = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } sizeOverride
        ? Path.GetFullPath(sizeOverride["--compiler=".Length..])
        : Path.Combine(sizeRepo, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    foreach (var (fixture, label) in new[]
    {
        ("size-literal-decimal-error", "decimal suffix"),
        ("size-literal-scaling-overflow-error", "suffix scaling overflow"),
        ("size-literal-input-overflow-error", "literal input overflow")
    })
    {
        Console.WriteLine($"BEGIN size literal CLI/MCP diagnostic {label}");
        await RunFocusedDiagnosticProbeAsync(sizeRepo, sizeCompiler, fixture, "XPS1012", 2, 11);
        Console.WriteLine($"END size literal CLI/MCP diagnostic {label}");
    }
    Console.WriteLine("SIZE_LITERAL_DIAGNOSTICS_OK");
    return;
}

var nativeDeclareFixture = args.Contains("--native-declare-only", StringComparer.Ordinal);
if (nativeDeclareFixture)
{
    var nativeRepo = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? ".");
    var nativeCompiler = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } nativeOverride
        ? Path.GetFullPath(nativeOverride["--compiler=".Length..])
        : Path.Combine(nativeRepo, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    await RunFocusedDiagnosticProbeAsync(nativeRepo, nativeCompiler, "native-byref-error-ast", "XPS2013", 1, 52);
    await RunFocusedRuntimeProbeAsync(nativeRepo, nativeCompiler, "native-scalar-abi", ["NATIVE_SCALAR_ABI=OK"]);
    return;
}

if (args.Contains("--numbered-error-only", StringComparer.Ordinal))
{
    var errorRepo = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? ".");
    var errorCompiler = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } errorOverride
        ? Path.GetFullPath(errorOverride["--compiler=".Length..])
        : Path.Combine(errorRepo, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    await RunFocusedRuntimeProbeAsync(errorRepo, errorCompiler, "on-error-numbered",
        ["MAIL-22", "AFTER-22", "TRAP-23", "AFTER-23"]);
    return;
}

if (args.Contains("--database-attachments-only", StringComparer.Ordinal))
{
    var attachmentRepo = Path.GetFullPath(args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? ".");
    var attachmentCompiler = args.FirstOrDefault(arg => arg.StartsWith("--compiler=", StringComparison.Ordinal)) is { } attachmentOverride
        ? Path.GetFullPath(attachmentOverride["--compiler=".Length..])
        : Path.Combine(attachmentRepo, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
    await RunFocusedRuntimeProbeAsync(attachmentRepo, attachmentCompiler, "database-attachments-next", ["DATABASE_ATTACHMENTS_OK"]);
    return;
}

var repo = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
var probeRoot = GetProbeRoot(repo, "probe");
var probeOutput = Path.Combine(probeRoot, "published-output");
// Optional compiler path lets independent verification runs use isolated builds.
var compiler = args.Length > 1 ? Path.GetFullPath(args[1])
    : Path.Combine(repo, "src", "XPScript.Compiler", "bin", "Release", "net10.0", "xpscriptc.dll");
if (!File.Exists(compiler)) throw new Exception("Release compiler artifact was not found: " + compiler);
var psi = new ProcessStartInfo("dotnet") { RedirectStandardInput=true, RedirectStandardOutput=true, RedirectStandardError=true, UseShellExecute=false, WorkingDirectory=repo };
psi.Environment["XPSCRIPT_TEMP_ROOT"] = probeRoot;
psi.ArgumentList.Add(compiler);
psi.ArgumentList.Add("mcp");
using var p=Process.Start(psi) ?? throw new Exception("Could not start MCP server.");
// Keep the server's diagnostic pipe drained while JSON-RPC responses are read.
// Otherwise a sufficiently verbose compiler request can fill stderr and block
// the server before it can write the next stdout response.
var serverStderrTask = p.StandardError.ReadToEndAsync();
void Mark(string phase) => Console.Error.WriteLine($"MCP_PROBE_PHASE={phase}");
async Task<JsonElement> CallAsync(object request)
{
    var payload = JsonSerializer.Serialize(request);
    using var requestDocument = JsonDocument.Parse(payload);
    var id = requestDocument.RootElement.GetProperty("id").ToString();
    var elapsed = Stopwatch.StartNew();
    Mark("request-" + id);
    await p.StandardInput.WriteLineAsync(payload);
    await p.StandardInput.FlushAsync();
    string line;
    try
    {
        line = await p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromMinutes(3))
            ?? throw new Exception("MCP server closed stdout for request " + id);
    }
    catch (TimeoutException ex)
    {
        if (!p.HasExited) p.Kill(entireProcessTree: true);
        throw new Exception("MCP request " + id + " did not respond within three minutes.", ex);
    }
    Mark($"response-{id}-{elapsed.ElapsedMilliseconds}ms");
    try
    {
        using var document = JsonDocument.Parse(line);
        if (document.RootElement.GetProperty("id").ToString() != id)
            throw new Exception("Unexpected MCP response id for request " + id + ": " + line);
        return document.RootElement.Clone();
    }
    catch (JsonException ex) { throw new Exception("Non-JSON data leaked to MCP stdout: " + line, ex); }
}
Mark("started");
var init=await CallAsync(new {jsonrpc="2.0",id=1,method="initialize",@params=new {protocolVersion="2025-06-18",capabilities=new{},clientInfo=new{name="xpscript-ci",version="1"}}});
Mark("initialized-response");
if (init.GetProperty("result").GetProperty("protocolVersion").GetString() != "2025-06-18") throw new Exception("Unexpected MCP protocol version.");
await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new {jsonrpc="2.0",method="notifications/initialized"})); await p.StandardInput.FlushAsync();
var removedPreprocessor = await CallAsync(new { jsonrpc="2.0", id="removed-preprocessor-early", method="tools/call", @params=new { name="xpscript_virtual_compile", arguments=new { source="Sub Main()\nEnd Sub", filename="removed-preprocessor.xps", sourcePreprocessors=Array.Empty<string>() } } });
var removedPreprocessorResult = removedPreprocessor.GetProperty("result");
var removedPreprocessorDiagnostic = removedPreprocessorResult.GetProperty("structuredContent").GetProperty("errors")[0];
if (!removedPreprocessorResult.GetProperty("isError").GetBoolean() ||
    removedPreprocessorDiagnostic.GetProperty("diagnosticCode").GetString() != "XPS8010" ||
    removedPreprocessorDiagnostic.GetProperty("description").GetString()?.Contains("source preprocessor option has been removed", StringComparison.OrdinalIgnoreCase) != true)
    throw new Exception("MCP did not preserve the removed source preprocessor diagnostic: " + removedPreprocessor);
Mark("removed-source-preprocessor-diagnostic-early");
var list=await CallAsync(new {jsonrpc="2.0",id=2,method="tools/list",@params=new{}});
Mark("tools-list-response");
var names=list.GetProperty("result").GetProperty("tools").EnumerateArray().Select(x=>x.GetProperty("name").GetString()).ToHashSet();
foreach(var name in new[]{"xpscript_ast_validate","xpscript_virtual_compile","xpscript_compile","xpscript_symbols","xpscript_describe","xpscript_explain"}) if(!names.Contains(name)) throw new Exception("Missing MCP appTool: "+name);
if (names.Contains("xpscript_validate")) throw new Exception("The retired non-AST validation tool is still exposed.");

var streamCallbackSymbols = await CallAsync(new { jsonrpc="2.0", id=5, method="tools/call", @params=new { name="xpscript_symbols", arguments=new { search="XPAi.StreamCallback" } } });
var streamCallbackDefinition = streamCallbackSymbols.GetProperty("result").GetProperty("structuredContent")
    .EnumerateArray().Single(definition => definition.GetProperty("name").GetString() == "XPAi.StreamCallback");
if (streamCallbackDefinition.GetProperty("signature").GetString() != "XPAi.StreamCallback(callback As String, context As Variant...) As XPAiResponse" ||
    !streamCallbackDefinition.GetProperty("isParamArray").GetBoolean())
    throw new Exception("MCP symbol discovery omitted the variadic XPAi.StreamCallback contract: " + streamCallbackDefinition);
Mark("xpai-streamcallback-symbol-response");

var responseJsonSchemaSymbols = await CallAsync(new { jsonrpc="2.0", id=6, method="tools/call", @params=new { name="xpscript_symbols", arguments=new { search="XPAi.ResponseJsonSchema" } } });
var responseJsonSchemaDefinition = responseJsonSchemaSymbols.GetProperty("result").GetProperty("structuredContent")
    .EnumerateArray().Single(definition => definition.GetProperty("name").GetString() == "XPAi.ResponseJsonSchema");
if (responseJsonSchemaDefinition.GetProperty("signature").GetString() != "XPAi.ResponseJsonSchema As Variant" ||
    responseJsonSchemaDefinition.GetProperty("kind").GetString() != "property")
    throw new Exception("MCP symbol discovery omitted the XPAi.ResponseJsonSchema property contract: " + responseJsonSchemaDefinition);
Mark("xpai-responsejsonschema-symbol-response");
var structuredOutputSymbols = await CallAsync(new { jsonrpc="2.0", id=7, method="tools/call", @params=new { name="xpscript_symbols", arguments=new { search="XPAi.SetResultClass" } } });
var setResultClassDefinition = structuredOutputSymbols.GetProperty("result").GetProperty("structuredContent")
    .EnumerateArray().Single(definition => definition.GetProperty("name").GetString() == "XPAi.SetResultClass");
if (setResultClassDefinition.GetProperty("signature").GetString() != "XPAi.SetResultClass(contract As Object, Optional name As String = Nothing, Optional strict As Boolean = Nothing)")
    throw new Exception("MCP symbol discovery omitted the optional XPAi.SetResultClass overload contract: " + setResultClassDefinition);
if (!setResultClassDefinition.GetProperty("parameters").EnumerateArray()
        .Select(parameter => parameter.GetProperty("name").GetString())
        .SequenceEqual(["contract", "name", "strict"]))
    throw new Exception("MCP symbol discovery omitted XPAi.SetResultClass parameter metadata: " + setResultClassDefinition);
var setJsonSchemaSymbols = await CallAsync(new { jsonrpc="2.0", id=8, method="tools/call", @params=new { name="xpscript_symbols", arguments=new { search="XPAi.SetJsonSchema" } } });
var setJsonSchemaDefinition = setJsonSchemaSymbols.GetProperty("result").GetProperty("structuredContent")
    .EnumerateArray().Single(definition => definition.GetProperty("name").GetString() == "XPAi.SetJsonSchema");
if (setJsonSchemaDefinition.GetProperty("signature").GetString() != "XPAi.SetJsonSchema(schema As Object, Optional name As String = Nothing, Optional strict As Boolean = Nothing)")
    throw new Exception("MCP symbol discovery omitted the optional XPAi.SetJsonSchema overload contract: " + setJsonSchemaDefinition);
if (!setJsonSchemaDefinition.GetProperty("parameters").EnumerateArray()
        .Select(parameter => parameter.GetProperty("name").GetString())
        .SequenceEqual(["schema", "name", "strict"]))
    throw new Exception("MCP symbol discovery omitted XPAi.SetJsonSchema parameter metadata: " + setJsonSchemaDefinition);
Mark("xpai-structured-overload-symbols");
if (args.Contains("--xpai-symbols-only", StringComparer.Ordinal))
{
    Console.WriteLine("MCP_XPAI_SYMBOLS_OK");
    return;
}

var webValidation=await CallAsync(new {jsonrpc="2.0",id=4,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source="Sub Main()\n    MissingAstMcpName = 1\nEnd Sub",filename="ast-validation.xps"}}});
var webResult=webValidation.GetProperty("result");
if (!webResult.GetProperty("isError").GetBoolean()) throw new Exception("Web source validated as a console application must be an MCP tool error.");
var webStructured=webResult.GetProperty("structuredContent");
if (webStructured.GetProperty("result").GetString() != "error") throw new Exception("Expected structured web/console mismatch error.");
if (!webStructured.GetProperty("errors").EnumerateArray().Any(error =>
    error.GetProperty("file").GetString() == "ast-validation.xps" &&
    error.GetProperty("line").GetInt32() == 2 &&
    error.GetProperty("diagnosticCode").GetString() == "XPS2008" &&
    error.GetProperty("description").GetString()?.Contains("MissingAstMcpName", StringComparison.Ordinal) == true))
    throw new Exception("AST MCP did not preserve the unknown-name source diagnostic: " + webStructured);

var concurrentRequests = Enumerable.Range(10, 8)
    .Select(id => new { jsonrpc="2.0", id, method="tools/call", @params=new { name="xpscript_symbols", arguments=new { search="XP" } } })
    .ToArray();
foreach (var request in concurrentRequests)
{
    await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
}
await p.StandardInput.FlushAsync();
var concurrentIds = new HashSet<int>();
foreach (var _ in concurrentRequests)
{
    var line = await p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)) ?? throw new Exception("MCP server closed during concurrent requests.");
    using var response = JsonDocument.Parse(line);
    concurrentIds.Add(response.RootElement.GetProperty("id").GetInt32());
}
if (!concurrentRequests.Select(request => request.id).ToHashSet().SetEquals(concurrentIds)) throw new Exception("Concurrent MCP request ids were not all returned.");
Mark("concurrent-symbols-response");
var virtualCompile = await CallAsync(new { jsonrpc="2.0", id="virtual-compile", method="tools/call", @params=new { name="xpscript_virtual_compile", arguments=new { source="Sub Main()\nEnd Sub", filename="virtual-compile.xps", runtimeIdentifier="win-x64" } } });
Mark("virtual-compile-response");
var virtualContent = virtualCompile.GetProperty("result").GetProperty("structuredContent");
if (virtualContent.GetProperty("result").GetString() != "ok" || virtualContent.GetProperty("compiler").GetString() != "ast" || virtualContent.GetProperty("info").GetProperty("info").GetBoolean() != true)
    throw new Exception("MCP virtual AST compile did not return successful extended info: " + virtualCompile);
var realCompile = await CallAsync(new { jsonrpc="2.0", id="real-compile", method="tools/call", @params=new { name="xpscript_compile", arguments=new { source="Sub Main()\nEnd Sub", filename="real-compile.xps", outputDirectory=probeOutput, runtimeIdentifier="win-x64", debug=true, securityMode="warn" } } });
var realContent = realCompile.GetProperty("result").GetProperty("structuredContent");
if (realContent.GetProperty("result").GetString() != "ok" || realContent.GetProperty("compiler").GetString() != "ast" || !File.Exists(realContent.GetProperty("output").GetString()))
    throw new Exception("MCP real AST compile did not produce an output artifact: " + realCompile);
var includeRootSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/mcp-include-case/app/sub/main.xps"));
var includeHelperSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/mcp-include-case/shared/helper.xps"));
var includeBareHelperSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/mcp-include-case/shared/bare-helper.xps"));
var includeFiles = new Dictionary<string, string>
{
    ["mcp-include-case/shared/helper.xps"] = includeHelperSource,
    ["mcp-include-case/shared/bare-helper.xps"] = includeBareHelperSource
};
var includeMainPath = Path.Combine(repo, "tests/ast-compile-probe/mcp-include-case/app/sub/main.xps");
foreach (var toolName in new[] { "xpscript_ast_validate", "xpscript_virtual_compile", "xpscript_compile" })
{
    var includeOutput = Path.Combine(probeRoot, "include-published-output-" + toolName);
    var includeArguments = new Dictionary<string, object?>
    {
        ["source"] = includeRootSource,
        ["filename"] = "mcp-include-case/app/sub/main.xps",
        ["includeFiles"] = includeFiles
    };
    if (toolName is "xpscript_virtual_compile" or "xpscript_compile") includeArguments["restricted"] = true;
    if (toolName == "xpscript_compile") includeArguments["outputDirectory"] = includeOutput;
    var includeResponse = await CallAsync(new { jsonrpc="2.0", id="include-" + toolName, method="tools/call", @params=new { name=toolName, arguments=includeArguments } });
    var includeResult = includeResponse.GetProperty("result").GetProperty("structuredContent");
    if (includeResult.GetProperty("result").GetString() != "ok")
        throw new Exception($"MCP {toolName} did not resolve Include files supplied by includeFiles: {includeResponse}");
    if (toolName == "xpscript_compile")
    {
        var includeArtifact = includeResult.GetProperty("output").GetString();
        if (!File.Exists(includeArtifact))
            throw new Exception("MCP compile with Include did not publish its output artifact: " + includeResponse);
        var includeRuntimePsi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = repo };
        includeRuntimePsi.Environment["XPSCRIPT_TEMP_ROOT"] = probeRoot;
        includeRuntimePsi.ArgumentList.Add(includeArtifact!);
        using var includeRuntime = Process.Start(includeRuntimePsi) ?? throw new Exception("Could not start MCP-generated Include application.");
        var includeStdoutTask = includeRuntime.StandardOutput.ReadToEndAsync();
        var includeStderrTask = includeRuntime.StandardError.ReadToEndAsync();
        try { await includeRuntime.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
        catch (TimeoutException)
        {
            includeRuntime.Kill(entireProcessTree: true);
            throw new Exception("MCP-generated Include application exceeded 30 seconds.");
        }
        await Task.WhenAll(includeStdoutTask, includeStderrTask);
        var includeOutputLines = (await includeStdoutTask).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (includeRuntime.ExitCode != 0 || !includeOutputLines.SequenceEqual(new[] { "42" }))
            throw new Exception($"MCP-generated Include application differed from the published/AST compatibility fixture. Exit={includeRuntime.ExitCode}; output={string.Join(" | ", includeOutputLines)}; stderr={await includeStderrTask}");
    }
}
var absoluteIncludeRoot = Path.Combine(probeRoot, "absolute-include-case");
Directory.CreateDirectory(absoluteIncludeRoot);
var absoluteIncludeHelperPath = Path.Combine(absoluteIncludeRoot, "helper.xps");
await File.WriteAllTextAsync(absoluteIncludeHelperPath, "Function AbsoluteHelperValue() As Integer\n    Return 84\nEnd Function\n");
var absoluteIncludeSource = $"Include \"{absoluteIncludeHelperPath}\"\nSub Main()\n    Print AbsoluteHelperValue()\nEnd Sub\n";
var absoluteIncludeOutput = Path.Combine(probeRoot, "absolute-include-output");
var absoluteIncludeSourceRoots = new[] { absoluteIncludeRoot };
Mark("absolute-include-start");
foreach (var toolName in new[] { "xpscript_ast_validate", "xpscript_virtual_compile", "xpscript_compile" })
{
    var absoluteArguments = new Dictionary<string, object?>
    {
        ["source"] = absoluteIncludeSource,
        ["filename"] = "absolute-include/main.xps",
        ["restricted"] = true,
        ["sourceRoots"] = absoluteIncludeSourceRoots
    };
    if (toolName == "xpscript_virtual_compile") absoluteArguments["runtimeIdentifier"] = "win-x64";
    if (toolName == "xpscript_compile") absoluteArguments["outputDirectory"] = absoluteIncludeOutput;
    var absoluteResponse = await CallAsync(new { jsonrpc="2.0", id="absolute-include-" + toolName, method="tools/call", @params=new { name=toolName, arguments=absoluteArguments } });
    var absoluteResult = absoluteResponse.GetProperty("result").GetProperty("structuredContent");
    if (absoluteResult.GetProperty("result").GetString() != "ok")
        throw new Exception($"MCP {toolName} did not resolve an authorized absolute Include path: {absoluteResponse}");
    if (toolName == "xpscript_compile")
    {
        var artifact = absoluteResult.GetProperty("output").GetString()!;
        var absoluteRuntimePsi = new ProcessStartInfo("dotnet") { RedirectStandardOutput=true, RedirectStandardError=true, UseShellExecute=false, WorkingDirectory=repo };
        absoluteRuntimePsi.Environment["XPSCRIPT_TEMP_ROOT"] = probeRoot;
        absoluteRuntimePsi.ArgumentList.Add(artifact);
        using var absoluteRuntime = Process.Start(absoluteRuntimePsi) ?? throw new Exception("Could not start MCP-generated absolute Include application.");
        var stdoutTask = absoluteRuntime.StandardOutput.ReadToEndAsync();
        var stderrTask = absoluteRuntime.StandardError.ReadToEndAsync();
        try { await absoluteRuntime.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
        catch (TimeoutException)
        {
            absoluteRuntime.Kill(entireProcessTree: true);
            throw new Exception("MCP-generated absolute Include application exceeded 30 seconds.");
        }
        await Task.WhenAll(stdoutTask, stderrTask);
        var outputLines = (await stdoutTask).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (absoluteRuntime.ExitCode != 0 || !outputLines.SequenceEqual(new[] { "84" }))
            throw new Exception($"MCP-generated absolute Include output differed. Exit={absoluteRuntime.ExitCode}; output={string.Join(" | ", outputLines)}; stderr={await stderrTask}");
    }
}
Mark("absolute-include-validation-and-runtime-ok");
var compatibilitySources = Directory.GetFiles(Path.Combine(repo, "tests", "ast-compat"), "*.xps")
    .Concat(new[] { "gosub-parity-audit", "gosub-on-error-goto", "resume-current-next-runtime", "resume-label-runtime", "resume-loops", "resume-next-rearm", "gosub-resume-next-loop", "resume-handler-error", "list-byref-copyback", "array-storage-bounds", "static-local-baseline", "forall-list-alias", "list-membership-baseline", "list-membership", "list-erase" }
        .Select(name => Path.Combine(repo, "tests", "ast-compile-probe", name + ".xps")))
    .Append(Path.Combine(repo, "samples", "if-layouts.xps"))
    .Append(Path.Combine(repo, "samples", "nested-resume-targets.xps"))
    .Append(Path.Combine(repo, "samples", "file-io-portability.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "dollar-function-aliases-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "runtime-command-binding-next.xps"))
    .Append(Path.Combine(repo, "samples", "file-position-reset.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "date-values-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "date-builtins-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "date-parts-next.xps"))
    .Append(Path.Combine(repo, "samples", "file-case-preservation.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "file-text-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "file-get-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "file-lock-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "file-copy-name-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "file-attributes-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "inline-kill-next.xps"))
    .Append(Path.Combine(repo, "samples", "file-delete-open-semantics.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "file-runtime-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "colon-statements-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "file-input-chars-next.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "redim-array.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "redim-dynamic-nonzero-runtime.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "multidimensional-redim-option-base.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "type-array-redim-option-base.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "type-array-member-index.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "type-array-fixed-multidimensional.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "variant-forall-array.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "json-reference.xps"))
    .Append(Path.Combine(repo, "samples", "type-nested-value-copy.xps"))
    .Append(Path.Combine(repo, "samples", "module-nested-type-value-copy.xps"))
    .Append(Path.Combine(repo, "samples", "type-byval-copy.xps"))
    .Append(Path.Combine(repo, "samples", "type-value-copy.xps"))
    .Append(Path.Combine(repo, "samples", "local-multiple-declarations.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "reserved-identifier-member-scope.xps"))
    .Append(Path.Combine(repo, "tests", "ast-compile-probe", "module-array-default-private-next.xps"))
    .Append(includeMainPath)
    .OrderBy(static sourcePath => Path.GetFileName(sourcePath).Equals("date-date-comparison.xps", StringComparison.Ordinal) ? 0 : 1)
    .ThenBy(static sourcePath => Path.GetFileName(sourcePath), StringComparer.Ordinal)
    .ToArray();
Mark($"cli-mcp-compatibility-validation-start-{compatibilitySources.Length}");
for (var index = 0; index < compatibilitySources.Length; index++)
{
    var sourcePath = compatibilitySources[index];
    var filename = Path.GetRelativePath(repo, sourcePath).Replace('\\', '/');
    var sourceText = await File.ReadAllTextAsync(sourcePath);
    async Task<JsonElement> ValidateMcpToolAsync(string toolName, int id)
    {
        var arguments = new Dictionary<string, object?> { ["source"] = sourceText, ["filename"] = sourcePath == includeMainPath ? "mcp-include-case/app/sub/main.xps" : filename };
        if (sourcePath == includeMainPath) arguments["includeFiles"] = includeFiles;
        var response = await CallAsync(new
        {
            jsonrpc = "2.0", id, method = "tools/call",
            @params = new { name = toolName, arguments }
        });
        var toolResult = response.GetProperty("result");
        var structured = toolResult.GetProperty("structuredContent");
        var hasErrors = structured.TryGetProperty("errors", out var errors) &&
            errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() != 0;
        if (toolResult.GetProperty("isError").GetBoolean() || structured.GetProperty("result").GetString() != "ok" ||
            hasErrors)
            throw new Exception($"MCP {toolName} rejected CLI compatibility fixture {filename}: {response}");
        return structured.Clone();
    }

    var astMcp = await ValidateMcpToolAsync("xpscript_ast_validate", 5000 + index);

    var cliPsi = new ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        WorkingDirectory = repo
    };
    cliPsi.Environment["XPSCRIPT_TEMP_ROOT"] = probeRoot;
    foreach (var argument in new[] { compiler, "validate", sourcePath, "--result-format", "json" })
        cliPsi.ArgumentList.Add(argument);
    using var cliValidation = Process.Start(cliPsi) ?? throw new Exception($"Could not start CLI validation for {filename}.");
    var cliStdoutTask = cliValidation.StandardOutput.ReadToEndAsync();
    var cliStderrTask = cliValidation.StandardError.ReadToEndAsync();
    try { await cliValidation.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
    catch (TimeoutException)
    {
        cliValidation.Kill(entireProcessTree: true);
        throw new Exception($"CLI validation exceeded 30 seconds for {filename}.");
    }
    await Task.WhenAll(cliStdoutTask, cliStderrTask);
    var cliOutput = await cliStdoutTask;
    var cliError = await cliStderrTask;
    if (cliValidation.ExitCode != 0)
    {
        var debugPsi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = repo
        };
        debugPsi.Environment["XPSCRIPT_TEMP_ROOT"] = probeRoot;
        foreach (var argument in new[] { compiler, "validate", sourcePath, "--result-format", "json", "--debug" })
            debugPsi.ArgumentList.Add(argument);
        using var debugValidation = Process.Start(debugPsi) ?? throw new Exception($"Could not start debug CLI validation for {filename}.");
        var debugStdoutTask = debugValidation.StandardOutput.ReadToEndAsync();
        var debugStderrTask = debugValidation.StandardError.ReadToEndAsync();
        try { await debugValidation.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
        catch (TimeoutException)
        {
            debugValidation.Kill(entireProcessTree: true);
            throw new Exception($"CLI debug validation exceeded 30 seconds for {filename}; initial exit was {cliValidation.ExitCode}.\n{cliOutput}\n{cliError}");
        }
        await Task.WhenAll(debugStdoutTask, debugStderrTask);
        var debugOutput = await debugStdoutTask;
        var debugError = await debugStderrTask;
        if (debugValidation.ExitCode == 0)
        {
            Console.WriteLine($"CLI_DEBUG_RETRY_RECOVERED fixture={filename} initialExit={cliValidation.ExitCode}");
            Console.WriteLine("CLI_DEBUG_RETRY_INITIAL_OUTPUT_BEGIN");
            Console.WriteLine(cliOutput);
            Console.WriteLine(cliError);
            Console.WriteLine("CLI_DEBUG_RETRY_INITIAL_OUTPUT_END");
            Console.WriteLine("CLI_DEBUG_RETRY_OUTPUT_BEGIN");
            Console.WriteLine(debugOutput);
            Console.WriteLine(debugError);
            Console.WriteLine("CLI_DEBUG_RETRY_OUTPUT_END");
            cliOutput = debugOutput;
        }
        else
        {
            throw new Exception($"CLI rejected compatibility fixture {filename} (exit {cliValidation.ExitCode}). Debug retry exit {debugValidation.ExitCode}.\nInitial output:\n{cliOutput}\n{cliError}\nDebug output:\n{debugOutput}\n{debugError}");
        }
    }
    JsonElement cliValidationResult;
    try
    {
        using var cliDocument = JsonDocument.Parse(cliOutput);
        cliValidationResult = cliDocument.RootElement.Clone();
    }
    catch (JsonException ex)
    {
        throw new Exception($"CLI validation returned invalid JSON for {filename}.\n{cliOutput}\n{cliError}", ex);
    }
    if (cliValidationResult.GetProperty("result").GetString() != astMcp.GetProperty("result").GetString() ||
        cliValidationResult.GetProperty("result").GetString() != "ok" ||
        cliValidationResult.GetProperty("errors").GetArrayLength() != 0)
        throw new Exception($"CLI/AST-MCP validation differs for {filename}. CLI={cliOutput} MCP={astMcp}");
    Mark($"cli-mcp-validated-{index + 1}-{Path.GetFileName(sourcePath)}");
}
Mark($"cli-mcp-compatibility-validation-ok-{compatibilitySources.Length}");
var mcpRuntimeCompatibility = new[]
{
    (FileName: "date-date-comparison.xps", SourcePath: "tests/ast-compat/date-date-comparison.xps", Expected: new[] { "DATE_LT_OK", "DATE_LTE_OK", "DATE_GT_OK", "DATE_GTE_OK", "DATE_NE_OK", "DATE_EQ_OK" }),
    (FileName: "initialized-module-date-next.xps", SourcePath: "tests/ast-compile-probe/initialized-module-date-next.xps", Expected: new[] { "INITIALIZED_MODULE_DATE_BYREF_OK" }),
    (FileName: "dollar-function-aliases-next.xps", SourcePath: "tests/ast-compile-probe/dollar-function-aliases-next.xps", Expected: new[] { "Error$ Format$", DateTime.Now.Year.ToString() }),
    (FileName: "runtime-command-binding-next.xps", SourcePath: "tests/ast-compile-probe/runtime-command-binding-next.xps", Expected: new[] { "RUNTIME_COMMAND_BINDING_OK" }),
    (FileName: "currency-integral-interop.xps", SourcePath: "tests/ast-compile-probe/currency-integral-interop.xps", Expected: new[] { "CURRENCY_INTEGRAL_INTEROP_OK" }),
    (FileName: "file-position-reset.xps", SourcePath: "samples/file-position-reset.xps", Expected: new[] { "LOF=5", "SEEK-AFTER-PUT=6", "LOC-AFTER-PUT=5", "SEEK-RESET=1", "RESET-FREEFILE=1", "FILE-POSITION-RESET=OK" }),
    (FileName: "file-case-preservation.xps", SourcePath: "samples/file-case-preservation.xps", Expected: new[] { "CASE_PRESERVATION=OK" }),
    (FileName: "file-text-next.xps", SourcePath: "tests/ast-compile-probe/file-text-next.xps", Expected: new[] { "FILE_TEXT_OK" }),
    (FileName: "file-get-next.xps", SourcePath: "tests/ast-compile-probe/file-get-next.xps", Expected: new[] { "FILE_GET_OK" }),
    (FileName: "file-lock-next.xps", SourcePath: "tests/ast-compile-probe/file-lock-next.xps", Expected: new[] { "FILE_LOCK_OK" }),
    (FileName: "file-copy-name-next.xps", SourcePath: "tests/ast-compile-probe/file-copy-name-next.xps", Expected: new[] { "FILE_COPY_NAME_AST_OK" }),
    (FileName: "file-attributes-next.xps", SourcePath: "tests/ast-compile-probe/file-attributes-next.xps", Expected: new[] { "FILE_ATTRIBUTES_AST_OK" }),
    (FileName: "inline-kill-next.xps", SourcePath: "tests/ast-compile-probe/inline-kill-next.xps", Expected: new[] { "INLINE_KILL_AST_OK" }),
    (FileName: "file-delete-open-semantics.xps", SourcePath: "samples/file-delete-open-semantics.xps", Expected: OperatingSystem.IsWindows() ? new[] { "DELETE_WHILE_OPEN_BLOCKED" } : new[] { "DELETE_WHILE_OPEN_SUCCEEDED" }),
    (FileName: "file-runtime-next.xps", SourcePath: "tests/ast-compile-probe/file-runtime-next.xps", Expected: new[] { "FILE_RUNTIME_OK" }),
    (FileName: "colon-statements-next.xps", SourcePath: "tests/ast-compile-probe/colon-statements-next.xps", Expected: new[] { "1", "COLON:IN_STRING", "6", "15", "23", "24" }),
    (FileName: "multiline-string-literals.xps", SourcePath: "samples/multiline-string-literals.xps", Expected: new[] { "PIPE=first line<LF>second \"quoted\" line<LF>third | pipe", "BRACE=alpha<LF>beta \"quoted\" line<LF>gamma } brace", "SINGLE-PIPE=single \"pipe\" value", "SINGLE-BRACE=single \"brace\" value", "MULTILINE-STRING=OK" }),
    (FileName: "increment-compound-operators.xps", SourcePath: "samples/increment-compound-operators.xps", Expected: new[] { "INCREMENT-COMPOUND-OPERATORS=OK" }),
    (FileName: "file-input-chars-next.xps", SourcePath: "tests/ast-compile-probe/file-input-chars-next.xps", Expected: new[] { "FILE_INPUT_CHARS_OK" }),
    (FileName: "redim-array.xps", SourcePath: "tests/ast-compile-probe/redim-array.xps", Expected: new[] { "2", "9", "9" }),
    (FileName: "redim-preserve-bounds.xps", SourcePath: "tests/ast-compile-probe/redim-preserve-bounds.xps", Expected: new[] { "REDIM_PRESERVE_BOUNDS_OK" }),
    (FileName: "redim-preserve-nonzero-lower-bound.xps", SourcePath: "tests/ast-compile-probe/redim-preserve-nonzero-lower-bound.xps", Expected: new[] { "REDIM_PRESERVE_NONZERO_LOWER_BOUND_OK" }),
    (FileName: "redim-preserve-multidimensional.xps", SourcePath: "tests/ast-compile-probe/redim-preserve-multidimensional.xps", Expected: new[] { "REDIM_PRESERVE_MULTIDIMENSIONAL_OK" }),
    (FileName: "multidimensional-erase-runtime.xps", SourcePath: "tests/ast-compile-probe/multidimensional-erase-runtime.xps", Expected: new[] { "MULTIDIMENSIONAL_ERASE_RUNTIME=OK" }),
    (FileName: "dynamic-redim-rank-after-erase-error.xps", SourcePath: "tests/ast-compile-probe/dynamic-redim-rank-after-erase-error.xps", Expected: Array.Empty<string>()),
    (FileName: "redim-fixed-array-next.xps", SourcePath: "tests/ast-compile-probe/redim-fixed-array-next.xps", Expected: new[] { "0", "3", "7", "REDIM_FIXED_ARRAY=OK" }),
    (FileName: "shellexecute-shell-meta-next.xps", SourcePath: "tests/ast-compile-probe/shellexecute-shell-meta-next.xps", Expected: new[] { "SHELLEXECUTE-SHELL-META=OK" }),
    (FileName: "native-unicode-declaration.xps", SourcePath: "samples/native-unicode-declaration.xps", Expected: new[] { "NATIVE-UNICODE-COMPILE-OK" }),
    (FileName: "class-method-archive-next.xps", SourcePath: "tests/ast-compile-probe/class-method-archive-next.xps", Expected: new[] { "AST_ARCHIVE_CLASS_METHOD_OK" }),
    (FileName: "spreadsheet-reference.xps", SourcePath: "tests/ast-compile-probe/spreadsheet-reference.xps", Expected: new[] { "SPREADSHEET_REFERENCE_OK" }),
    (FileName: "spreadsheet-mcp-file-io.xps", SourcePath: "tests/ast-compile-probe/spreadsheet-mcp-file-io.xps", Expected: new[] { "SPREADSHEET_MCP_FILE_IO_OK" }),
    (FileName: "list-byref-copyback-error.xps", SourcePath: "tests/ast-compile-probe/list-byref-copyback-error.xps", Expected: new[] { "LIST_BYREF_COPYBACK_ERROR=OK" }),
    (FileName: "redim-dynamic-nonzero-runtime.xps", SourcePath: "tests/ast-compile-probe/redim-dynamic-nonzero-runtime.xps", Expected: new[] { "REDIM_DYNAMIC_NONZERO_PRESERVE_RUNTIME=OK" }),
    (FileName: "multidimensional-redim-option-base.xps", SourcePath: "tests/ast-compile-probe/multidimensional-redim-option-base.xps", Expected: new[] { "7", "1", "1", "2", "3" }),
    (FileName: "type-array-redim-option-base.xps", SourcePath: "tests/ast-compile-probe/type-array-redim-option-base.xps", Expected: new[] { "1", "3" }),
    (FileName: "type-array-member-index.xps", SourcePath: "tests/ast-compile-probe/type-array-member-index.xps", Expected: new[] { "42" }),
    (FileName: "type-array-fixed-multidimensional.xps", SourcePath: "tests/ast-compile-probe/type-array-fixed-multidimensional.xps", Expected: new[] { "1", "2", "22", "33" }),
    (FileName: "variant-forall-array.xps", SourcePath: "tests/ast-compile-probe/variant-forall-array.xps", Expected: new[] { "VARIANT_FORALL_OK" }),
    (FileName: "json-reference.xps", SourcePath: "tests/ast-compile-probe/json-reference.xps", Expected: new[] { "4", "8", "2", "1", "2", "true", "null", "null", "19", "names are ordinary variables" }),
    (FileName: "type-nested-value-copy.xps", SourcePath: "samples/type-nested-value-copy.xps", Expected: new[] { "NAME=Fredrik", "CITY=Linkoping", "CODE=A", "VALUE=10" }),
    (FileName: "module-nested-type-value-copy.xps", SourcePath: "samples/module-nested-type-value-copy.xps", Expected: new[] { "Original", "Stockholm", "11122", "10", "20", "Stockholm" }),
    (FileName: "type-byval-copy.xps", SourcePath: "samples/type-byval-copy.xps", Expected: new[] { "10" }),
    (FileName: "type-value-copy.xps", SourcePath: "samples/type-value-copy.xps", Expected: new[] { "FIRST=Changed:99", "SECOND=Alice:40" }),
    (FileName: "local-multiple-declarations.xps", SourcePath: "samples/local-multiple-declarations.xps", Expected: new[] { "XPscript: 42" }),
    (FileName: "reserved-identifier-member-scope.xps", SourcePath: "tests/ast-compile-probe/reserved-identifier-member-scope.xps", Expected: new[] { "RESERVED_IDENTIFIER_MEMBER_SCOPE_OK" }),
    (FileName: "module-array-default-private-next.xps", SourcePath: "tests/ast-compile-probe/module-array-default-private-next.xps", Expected: new[] { "MODULE_DEFAULT_PRIVATE_ARRAY_OK" }),
    (FileName: "12-comments-and-rem.xps", SourcePath: "tests/ast-compat/12-comments-and-rem.xps", Expected: new[] { "COMMENTS_OK", "REM_SEPARATOR_OK", "INLINE_REM_OK", "REMEMBER_OK" }),
    (FileName: "14-application-newline.xps", SourcePath: "tests/ast-compat/14-application-newline.xps", Expected: new[] { "NEWLINE_BEGIN", "A", "B", "NEWLINE_END" }),
    (FileName: "15-goto-loop.xps", SourcePath: "tests/ast-compat/15-goto-loop.xps", Expected: new[] { "3", "done" }),
    (FileName: "goto-loop-body.xps", SourcePath: "tests/ast-compile-probe/goto-loop-body.xps", Expected: new[] { "6", "15" }),
    (FileName: "qualified-p-member-runtime.xps", SourcePath: "tests/ast-compile-probe/qualified-p-member-runtime.xps", Expected: new[] { "Kalle" }),
    (FileName: "nested-resume-targets.xps", SourcePath: "samples/nested-resume-targets.xps", Expected: new[] { "outer-before", "middle-before", "middle-handler:7001", "middle-after", "outer-after" }),
    (FileName: "resume-current-next-runtime.xps", SourcePath: "tests/ast-compile-probe/resume-current-next-runtime.xps", Expected: new[] { "RESUME_NEXT_RUNTIME=OK" }),
    (FileName: "resume-label-runtime.xps", SourcePath: "tests/ast-compile-probe/resume-label-runtime.xps", Expected: new[] { "RESUME_LABEL_RUNTIME=OK" }),
    (FileName: "resume-label-loop.xps", SourcePath: "tests/ast-compile-probe/resume-label-loop.xps", Expected: new[] { "11", "2", "RESUME_LABEL_LOOP_OK" }),
    (FileName: "on-error-numbered-gosub-loop.xps", SourcePath: "tests/ast-compile-probe/on-error-numbered-gosub-loop.xps", Expected: new[] { "AFTER-1", "AFTER-2", "2", "NUMBERED_GOSUB_LOOP_OK" }),
    (FileName: "on-error-numbered-exit-forall.xps", SourcePath: "tests/ast-compile-probe/on-error-numbered-exit-forall.xps", Expected: new[] { "0", "1", "NUMBERED_EXIT_FORALL_OK" }),
    (FileName: "nested-handler-exit-do.xps", SourcePath: "tests/ast-compile-probe/nested-handler-exit-do.xps", Expected: new[] { "1", "0", "1", "NESTED_HANDLER_EXIT_DO_OK" }),
    (FileName: "caller-handler-gosub-call.xps", SourcePath: "tests/ast-compile-probe/caller-handler-gosub-call.xps", Expected: new[] { "7101", "1", "CALLER_HANDLER_GOSUB_CALL_OK" }),
    (FileName: "goto-on-error-resume-next.xps", SourcePath: "tests/ast-compile-probe/goto-on-error-resume-next.xps", Expected: new[] { "11", "GOTO_ON_ERROR_RESUME_NEXT_OK" }),
    (FileName: "goto-on-error-handler.xps", SourcePath: "tests/ast-compile-probe/goto-on-error-handler.xps", Expected: new[] { "11", "GOTO_ON_ERROR_HANDLER_OK" }),
    (FileName: "goto-backward-error-handler.xps", SourcePath: "tests/ast-compile-probe/goto-backward-error-handler.xps", Expected: new[] { "2", "1", "GOTO_BACKWARD_ERROR_HANDLER_OK" }),
    (FileName: "resume-label-for-loop.xps", SourcePath: "tests/ast-compile-probe/resume-label-for-loop.xps", Expected: new[] { "20", "2", "RESUME_LABEL_FOR_LOOP_OK" }),
    (FileName: "resume-label-forall-loop.xps", SourcePath: "tests/ast-compile-probe/resume-label-forall-loop.xps", Expected: new[] { "11", "12", "2", "RESUME_LABEL_FORALL_LOOP_OK" }),
    (FileName: "gosub-caller-resume-next-loop.xps", SourcePath: "tests/ast-compile-probe/gosub-caller-resume-next-loop.xps", Expected: new[] { "2", "2", "GOSUB_CALLER_RESUME_NEXT_LOOP_OK" }),
    (FileName: "gosub-caller-resume-next-for-loop.xps", SourcePath: "tests/ast-compile-probe/gosub-caller-resume-next-for-loop.xps", Expected: new[] { "2", "GOSUB_CALLER_RESUME_NEXT_FOR_LOOP_OK" }),
    (FileName: "gosub-caller-resume-next-forall-loop.xps", SourcePath: "tests/ast-compile-probe/gosub-caller-resume-next-forall-loop.xps", Expected: new[] { "2", "GOSUB_CALLER_RESUME_NEXT_FORALL_LOOP_OK" }),
    (FileName: "resume-loops.xps", SourcePath: "tests/ast-compile-probe/resume-loops.xps", Expected: new[] { "3", "11", "12" }),
    (FileName: "resume-next-rearm.xps", SourcePath: "tests/ast-compile-probe/resume-next-rearm.xps", Expected: new[] { "AFTER_FIRST_ERROR", "AFTER_SECOND_ERROR", "AFTER_THIRD_ERROR", "RESUME_NEXT_REARM=OK" }),
    (FileName: "list-byref-copyback.xps", SourcePath: "tests/ast-compile-probe/list-byref-copyback.xps", Expected: new[] { "TAG_EVALUATED_ONCE", "11", "hello!" }),
    (FileName: "forall-list-alias.xps", SourcePath: "tests/ast-compile-probe/forall-list-alias.xps", Expected: new[] { "a", "b", "11", "12", "one:BLUE", "two:GREEN", "a", "a", "b", "b", "12", "13", "5", "1", "2", "2" }),
    (FileName: "variant-forall-array.xps", SourcePath: "tests/ast-compile-probe/variant-forall-array.xps", Expected: new[] { "VARIANT_FORALL_OK" }),
    (FileName: "list-membership-baseline.xps", SourcePath: "tests/ast-compile-probe/list-membership-baseline.xps", Expected: new[] { "True", "False" }),
    (FileName: "list-membership.xps", SourcePath: "tests/ast-compile-probe/list-membership.xps", Expected: new[] { "True", "False", "TAG_EVALUATED", "True", "3" }),
    (FileName: "list-erase.xps", SourcePath: "tests/ast-compile-probe/list-erase.xps", Expected: new[] { "False", "True", "False", "first", "1", "False", "False", "LIST_ERASE_OK" }),
    (FileName: "resume-handler-error.xps", SourcePath: "tests/ast-compile-probe/resume-handler-error.xps", Expected: new[] { "7001", "PROPAGATION_OK" }),
    (FileName: "increment-compound-operators.xps", SourcePath: "samples/increment-compound-operators.xps", Expected: new[] { "INCREMENT-COMPOUND-OPERATORS=OK" }),
    (FileName: "file-io-portability.xps", SourcePath: "samples/file-io-portability.xps", Expected: Array.Empty<string>()),
    (FileName: "deftype-runtime-parity.xps", SourcePath: "tests/ast-compile-probe/deftype-runtime-parity.xps", Expected: new[] { "40", "41", "42", "1", "2", "PARAM_OK", "CLASS_PARAM_OK" }),
    (FileName: "typename-64bit-runtime.xps", SourcePath: "tests/ast-compile-probe/typename-64bit-runtime.xps", Expected: new[] { "LONG", "LONG", "LONG", "LONG", "LONG", "LONG", "DOUBLE", "LONG", "LONG", "LONG", "INTEGER", "LONG" }),
    (FileName: "array-storage-bounds.xps", SourcePath: "tests/ast-compile-probe/array-storage-bounds.xps", Expected: new[] { "ARRAY_STORAGE_BOUNDS_OK" }),
    (FileName: "application-crypto.xps", SourcePath: "samples/application-crypto.xps", Expected: new[] { "APPLICATION_CRYPTO_OK" }),
    (FileName: "class-destructor-derived-parity.xps", SourcePath: "tests/ast-compile-probe/class-destructor-derived-parity.xps", Expected: new[] { "LEAF", "MIDDLE", "ROOT", "DERIVED_DESTRUCTOR_PARITY_OK" }),
    (FileName: "xml-parity.xps", SourcePath: "tests/ast-compile-probe/xml-parity.xps", Expected: new[] { "root", "Åsa & Anna", "43", "False", "<root id=\"43\"><child>Åsa &amp; Anna</child></root>", "replaced", "5 &lt; 10 &amp; 20 &gt; 10", "XML_PARITY_OK" }),
    (FileName: "json-runtime.xps", SourcePath: "tests/ast-compile-probe/json-runtime.xps", Expected: new[] { "{\"name\":\"\\u00C5sa\",\"values\":[7],\"active\":true}", "Åsa", "Object", "True", "2", "7", "1", "7", "[null,false,3]", "Invalid JSON input.", "JSON array index out of range." }),
    (FileName: "json-api-parity.xps", SourcePath: "tests/ast-compile-probe/json-api-parity.xps", Expected: new[] { "{\"name\":\"\\u00C5sa\",\"values\":[7],\"active\":true}", "Åsa", "Object", "True", "2", "7", "1", "{\"name\":\"\\u00C5sa\",\"values\":[7]}", "Number", "123", "True", "True", "True", "True", "JSON array index out of range.", "Invalid JSON input." }),
    (FileName: "date-runtime-api-next.xps", SourcePath: "tests/ast-compile-probe/date-runtime-api-next.xps", Expected: new[] { "DATE_RUNTIME_API_OK" }),
    (FileName: "date-values-next.xps", SourcePath: "tests/ast-compile-probe/date-values-next.xps", Expected: new[] { "DATE_VALUES_OK" }),
    (FileName: "date-builtins-next.xps", SourcePath: "tests/ast-compile-probe/date-builtins-next.xps", Expected: new[] { "DATE_BUILTINS_OK" }),
    (FileName: "date-parts-next.xps", SourcePath: "tests/ast-compile-probe/date-parts-next.xps", Expected: new[] { "DATE_PARTS_OK" }),
    (FileName: "application-runtime-args-copy.xps", SourcePath: "samples/application-runtime-args-copy.xps", Expected: new[] { "LOW=0", "HIGH=1", "TYPE0=STRING", "FIRST0-BEFORE=alpha", "SECOND0-BEFORE=alpha", "TYPE0-AFTER=STRING", "FIRST0-AFTER=123", "SECOND0-AFTER=alpha", "RUNTIME0-AFTER=alpha" }),
    (FileName: "array-sort-regression.xps", SourcePath: "samples/array-sort-regression.xps", Expected: new[] { "ARRAY_SORT_OK" }),
    (FileName: "list-byref-multiple.xps", SourcePath: "tests/ast-compile-probe/list-byref-multiple.xps", Expected: new[] { "11", "22" }),
    (FileName: "list-byref-shared-alias-runtime.xps", SourcePath: "tests/ast-compile-probe/list-byref-shared-alias-runtime.xps", Expected: new[] { "31", "62", "31" }),
    (FileName: "array-parameter-runtime-next.xps", SourcePath: "tests/ast-compile-probe/array-parameter-runtime-next.xps", Expected: new[] { "41:-2:0" }),
    (FileName: "operators-core.xps", SourcePath: "tests/ast-compile-probe/operators-core.xps", Expected: new[] { "POW=8", "INTDIV=2", "MOD=2", "XORBOOL=True", "EQVBOOL=True", "IMPBOOL=False", "ANDBITS=0", "ORBITS=15", "XORBITS=255", "LIKE_BINARY=OK", "LIKE_DIGITS=OK", "NOTBITS=-4" }),
    (FileName: "operators-arrays.xps", SourcePath: "samples/operators-arrays.xps", Expected: new[] { "LIKE-DIGITS=OK", "LIKE-QUESTION=OK", "LIKE-RANGE=OK", "LIKE-NEGATE=OK", "BRACE=Hello \"Fredrik\"", "BAR=Hello | Fredrik", "LINE-CONTINUE", "POW=64", "INTDIV=2", "MOD=2", "XORBOOL=True", "EQVBOOL=True", "IMPBOOL=False", "ANDBITS=0", "ORBITS=15", "XORBITS=255", "NOTBITS=-4", "TYPEDARRAY=1:4:One|Two|Three|Four", "REDIM=One|Two|Three|Four|Five", "APPEND=1:6:One|Two|Three|Four|Five|Six", "GETINDEX=5", "GETINDEX-MISS-NULL=OK", "EXPLODE=A|a|B|b|B", "UNIQUE=A|B", "SLICE=a|B|b", "SPLICE-REMOVED=a|B", "SPLICE-ARRAY=A|X|Y|b|B" }),
    (FileName: "12-comments-and-rem.xps", SourcePath: "tests/ast-compat/12-comments-and-rem.xps", Expected: new[] { "COMMENTS_OK", "REM_SEPARATOR_OK", "INLINE_REM_OK", "REMEMBER_OK" }),
    (FileName: "gosub-on-error-goto.xps", SourcePath: "tests/ast-compile-probe/gosub-on-error-goto.xps", Expected: new[] { "handled", "recovered", "after" }),
    (FileName: "gosub-parity-audit.xps", SourcePath: "tests/ast-compile-probe/gosub-parity-audit.xps", Expected: new[] { "worker", "2", "after" }),
    (FileName: "gosub-loop.xps", SourcePath: "tests/ast-compile-probe/gosub-loop.xps", Expected: new[] { "3" }),
    (FileName: "multiple-gosub.xps", SourcePath: "tests/ast-compile-probe/multiple-gosub.xps", Expected: new[] { "one", "two", "after" }),
    (FileName: "nested-gosub.xps", SourcePath: "tests/ast-compile-probe/nested-gosub.xps", Expected: new[] { "worker", "after" }),
    (FileName: "nested-gosub-helper.xps", SourcePath: "tests/ast-compile-probe/nested-gosub-helper.xps", Expected: new[] { "outer", "inner", "after" }),
    (FileName: "gosub-on-error.xps", SourcePath: "tests/ast-compile-probe/gosub-on-error.xps", Expected: new[] { "recovered", "after" }),
    (FileName: "gosub-resume-current.xps", SourcePath: "tests/ast-compile-probe/gosub-resume-current.xps", Expected: new[] { "42", "GOSUB_RESUME_CURRENT_OK" }),
    (FileName: "gosub-caller-resume-current.xps", SourcePath: "samples/gosub-caller-resume-current.xps", Expected: new[] { "42", "2", "GOSUB_CALLER_RESUME_CURRENT_OK" }),
    (FileName: "resume-current-loop.xps", SourcePath: "samples/resume-current-loop.xps", Expected: new[] { "2", "0", "2", "RESUME_CURRENT_LOOP_OK" }),
    (FileName: "resume-current-do-forall.xps", SourcePath: "samples/resume-current-do-forall.xps", Expected: new[] { "10", "1", "10", "RESUME_CURRENT_DO_FORALL_OK" }),
    (FileName: "gosub-caller-resume-next.xps", SourcePath: "tests/ast-compile-probe/gosub-caller-resume-next.xps", Expected: new[] { "CALLER_CONTINUED", "GOSUB_CALLER_RESUME_NEXT_OK" }),
    (FileName: "gosub-resume-next-loop.xps", SourcePath: "tests/ast-compile-probe/gosub-resume-next-loop.xps", Expected: new[] { "recovered", "recovered", "3", "GOSUB_RESUME_NEXT_LOOP_OK" })
};
foreach (var fixture in mcpRuntimeCompatibility)
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, fixture.SourcePath));
    var outputDirectory = Path.Combine(probeRoot, "mcp-runtime-compatibility-" + Path.GetFileNameWithoutExtension(fixture.FileName));
    var compile = await CallAsync(new
    {
        jsonrpc = "2.0", id = "mcp-runtime-compatibility-" + fixture.FileName, method = "tools/call",
        @params = new { name = "xpscript_compile", arguments = new { source, filename = fixture.FileName, outputDirectory } }
    });
    var compileResult = compile.GetProperty("result").GetProperty("structuredContent");
    if (compileResult.GetProperty("result").GetString() != "ok" ||
        !compileResult.TryGetProperty("output", out var artifact) || !File.Exists(artifact.GetString()))
        throw new Exception($"MCP compile failed for runtime compatibility fixture {fixture.FileName}: {compile}");

    var runtimePsi = new ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = fixture.FileName switch
        {
            "file-copy-name-next.xps" => outputDirectory,
            "file-attributes-next.xps" => Path.Combine(repo, "tests", "ast-compile-probe"),
            "inline-kill-next.xps" => outputDirectory,
            "file-delete-open-semantics.xps" => outputDirectory,
            "file-runtime-next.xps" => outputDirectory,
            "spreadsheet-mcp-file-io.xps" => outputDirectory,
            _ => repo
        }
    };
    runtimePsi.Environment["XPSCRIPT_TEMP_ROOT"] = probeRoot;
    if (fixture.FileName == "spreadsheet-mcp-file-io.xps")
    {
        var spreadsheetDirectory = Path.Combine(probeRoot, "spreadsheet-files");
        Directory.CreateDirectory(spreadsheetDirectory);
        runtimePsi.Environment["XPSCRIPT_MCP_SPREADSHEET_DIR"] = spreadsheetDirectory;
    }
    runtimePsi.ArgumentList.Add(artifact.GetString()!);
    if (fixture.FileName == "application-runtime-args-copy.xps")
    {
        runtimePsi.ArgumentList.Add("alpha");
        runtimePsi.ArgumentList.Add("beta");
    }
    using var runtime = Process.Start(runtimePsi) ?? throw new Exception($"Could not start MCP-generated application for {fixture.FileName}.");
    var stdoutTask = runtime.StandardOutput.ReadToEndAsync();
    var stderrTask = runtime.StandardError.ReadToEndAsync();
    try { await runtime.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
    catch (TimeoutException)
    {
        runtime.Kill(entireProcessTree: true);
        throw new Exception($"MCP-generated application exceeded 30 seconds for {fixture.FileName}.");
    }
    await Task.WhenAll(stdoutTask, stderrTask);
    var actual = (await stdoutTask).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (runtime.ExitCode != 0 || !actual.SequenceEqual(fixture.Expected))
        throw new Exception($"MCP runtime output differed for {fixture.FileName}. Expected [{string.Join(", ", fixture.Expected)}], got [{string.Join(", ", actual)}]. stderr={await stderrTask}");
    Mark($"mcp-runtime-compatibility-ok-{fixture.FileName}");
}
var mcpGoSubSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/nested-gosub.xps"));
var mcpGoSubOutput = Path.Combine(probeRoot, "mcp-nested-gosub-output");
var mcpGoSubCompile = await CallAsync(new { jsonrpc="2.0", id="mcp-nested-gosub-compile", method="tools/call", @params=new { name="xpscript_compile", arguments=new { source=mcpGoSubSource, filename="nested-gosub.xps", outputDirectory=mcpGoSubOutput } } });
var mcpGoSubContent = mcpGoSubCompile.GetProperty("result").GetProperty("structuredContent");
if (mcpGoSubContent.GetProperty("result").GetString() != "ok")
    throw new Exception("MCP compilation with mapped GoSub source failed: " + mcpGoSubCompile);
var mcpGoSubPsi = new ProcessStartInfo("dotnet") { RedirectStandardOutput=true, RedirectStandardError=true, UseShellExecute=false, WorkingDirectory=repo };
mcpGoSubPsi.ArgumentList.Add(mcpGoSubContent.GetProperty("output").GetString()!);
using (var mcpGoSubProcess = Process.Start(mcpGoSubPsi) ?? throw new Exception("Could not start MCP-generated GoSub application."))
{
    var stdoutTask = mcpGoSubProcess.StandardOutput.ReadToEndAsync();
    var stderrTask = mcpGoSubProcess.StandardError.ReadToEndAsync();
    try { await mcpGoSubProcess.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
    catch (TimeoutException)
    {
        mcpGoSubProcess.Kill(entireProcessTree: true);
        throw new Exception("MCP-generated GoSub application exceeded its 30 second timeout.");
    }
    await Task.WhenAll(stdoutTask, stderrTask);
    var stdout = await stdoutTask;
    var stderr = await stderrTask;
    if (mcpGoSubProcess.ExitCode != 0 || stdout.Trim().Replace(Environment.NewLine, "\n", StringComparison.Ordinal) != "worker\nafter")
        throw new Exception("MCP-generated GoSub application returned the wrong result: " + stdout + stderr);
}
Mark("mcp-nested-gosub-runtime-ok");

var invalidIncludePath = await CallAsync(new { jsonrpc="2.0", id="include-path-traversal", method="tools/call", @params=new { name="xpscript_ast_validate", arguments=new { source="Sub Main()\nEnd Sub", filename="include-path.xps", includeFiles=new Dictionary<string, string> { ["../outside.xps"] = "" } } } });
if (!invalidIncludePath.GetProperty("error").GetProperty("message").GetString()!.Contains("safe relative .xps path", StringComparison.Ordinal))
    throw new Exception("MCP accepted a traversal path in includeFiles: " + invalidIncludePath);
var invalidEntryPath = await CallAsync(new { jsonrpc="2.0", id="entry-path-traversal", method="tools/call", @params=new { name="xpscript_ast_validate", arguments=new { source="Sub Main()\nEnd Sub", filename="../outside.xps" } } });
if (!invalidEntryPath.GetProperty("error").GetProperty("message").GetString()!.Contains("safe relative .xps path", StringComparison.Ordinal))
    throw new Exception("MCP accepted a traversal path for the virtual entry point: " + invalidEntryPath);

var includeErrorRootSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/mcp-include-error-case/app/main.xps"));
var includeErrorHelperSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/mcp-include-error-case/shared/helper.xps"));
var includeErrorFiles = new Dictionary<string, string> { ["mcp-include-error-case/shared/helper.xps"] = includeErrorHelperSource };
foreach (var toolName in new[] { "xpscript_ast_validate", "xpscript_virtual_compile", "xpscript_compile" })
{
    var includeErrorOutput = Path.Combine(probeRoot, "include-error-output-" + toolName);
    var includeArguments = new Dictionary<string, object?>
    {
        ["source"] = includeErrorRootSource,
        ["filename"] = "mcp-include-error-case/app/main.xps",
        ["includeFiles"] = includeErrorFiles
    };
    if (toolName == "xpscript_compile") includeArguments["outputDirectory"] = includeErrorOutput;
    var includeResponse = await CallAsync(new { jsonrpc="2.0", id="include-error-" + toolName, method="tools/call", @params=new { name=toolName, arguments=includeArguments } });
    var toolResult = includeResponse.GetProperty("result");
    var content = toolResult.GetProperty("structuredContent");
    var includeDiagnostics = content.GetProperty("errors");
    if (!toolResult.GetProperty("isError").GetBoolean() || includeDiagnostics.GetArrayLength() == 0)
        throw new Exception($"MCP {toolName} did not preserve the included-file diagnostic location: {includeResponse}");
    var includeDiagnostic = includeDiagnostics[0];
    var includeTrace = includeDiagnostic.GetProperty("includeTrace");
    if (includeDiagnostic.GetProperty("file").GetString() != "helper.xps" ||
        includeDiagnostic.GetProperty("line").GetInt32() != 2 ||
        includeDiagnostic.GetProperty("position").GetInt32() != 11 ||
        includeDiagnostic.GetProperty("diagnosticCode").GetString() != "XPS2008" ||
        includeDiagnostic.GetProperty("category").GetString() != "symbol-resolution" ||
        includeTrace.GetArrayLength() != 1 ||
        includeTrace[0].GetProperty("file").GetString() != "main.xps" ||
        includeTrace[0].GetProperty("line").GetInt32() != 1 ||
        includeTrace[0].GetProperty("includedFile").GetString() != "helper.xps")
        throw new Exception($"MCP {toolName} did not preserve the exact included-file source map: {includeResponse}");
}
var notesSendSource = await File.ReadAllTextAsync(Path.Combine(repo, "samples/notes-document-send-surface.xps"));
var notesSendResponse = await CallAsync(new { jsonrpc = "2.0", id = "notes-send-warning", method = "tools/call",
    @params = new { name = "xpscript_ast_validate", arguments = new { source = notesSendSource, filename = "notes-document-send-surface.xps" } } });
var notesSendContent = notesSendResponse.GetProperty("result").GetProperty("structuredContent");
if (notesSendContent.GetProperty("result").GetString() != "ok" ||
    (notesSendContent.TryGetProperty("errors", out var notesSendErrors) && notesSendErrors.GetArrayLength() != 0) ||
    !notesSendContent.GetProperty("warnings").EnumerateArray().Any(warning =>
        warning.GetProperty("severity").GetString() == "warning" &&
        warning.GetProperty("description").GetString()!.StartsWith("NotesDocument.Send attachForm=True is not supported.", StringComparison.Ordinal)))
    throw new Exception("MCP AST validation did not preserve the NotesDocument.Send warning without diagnostics: " + notesSendResponse);
var classMethodsSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/class-methods-native.xps"));
var arrayBytesSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/image-array-byte-interop.xps"));
var arrayBytesResult = await CallAsync(new { jsonrpc="2.0",id="image-array-byte-interop",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=arrayBytesSource,filename="image-array-byte-interop.xps" } } });
if (arrayBytesResult.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("Native bounded Byte array validation failed: " + arrayBytesResult);
var invalidArrayBoundsSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/array-storage-bounds-error.xps"));
var invalidArrayBoundsResult = await CallAsync(new { jsonrpc="2.0",id="array-storage-bounds-error",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=invalidArrayBoundsSource,filename="array-storage-bounds-error.xps" } } });
var invalidArrayBoundsError = invalidArrayBoundsResult.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (!invalidArrayBoundsResult.GetProperty("result").GetProperty("isError").GetBoolean() || invalidArrayBoundsError.GetProperty("diagnosticCode").GetString() != "XPS1012" || invalidArrayBoundsError.GetProperty("line").GetInt32() != 2)
    throw new Exception("Invalid array bound diagnostic lost: " + invalidArrayBoundsResult);
var arrayBoundsSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/array-storage-bounds.xps"));
var arrayBoundsResult = await CallAsync(new { jsonrpc="2.0",id="array-storage-bounds",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=arrayBoundsSource,filename="array-storage-bounds.xps" } } });
if (arrayBoundsResult.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("Array storage validation failed: " + arrayBoundsResult);
foreach (var fixture in new[] { "array-parameter-runtime-next", "constructor-array-runtime-next", "method-array-runtime-next", "constructor-array-optional-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Array signature validation failed: " + result);
}
foreach (var (fixture, code, line) in new[] { ("array-storage-bounds-error", "XPS1012", 2), ("constructor-array-rank-error", "XPS1012", 2), ("constructor-array-list-error", "XPS1012", 2) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (!result.GetProperty("result").GetProperty("isError").GetBoolean() || error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line)
        throw new Exception("Array signature diagnostic lost: " + result);
    if (fixture == "constructor-array-rank-error" && error.GetProperty("position").GetInt32() != 25)
        throw new Exception("MCP constructor array-rank diagnostic lost the AST's source-precise column: " + result);
}
foreach (var imageParameterFixture in new[] { "xpimage-parameter-runtime-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", imageParameterFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=imageParameterFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=imageParameterFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("XPImage parameter validation failed: " + result);
    var imageOutput = Path.Combine(probeRoot, imageParameterFixture + "-runtime");
    var compile = await CallAsync(new { jsonrpc="2.0",id=imageParameterFixture+"-compile",method="tools/call",@params=new { name="xpscript_compile",arguments=new { source,filename=imageParameterFixture+".xps",outputDirectory=imageOutput,debug=true,securityMode="warn" } } });
    var compiled = compile.GetProperty("result").GetProperty("structuredContent");
    if (compiled.GetProperty("result").GetString() != "ok" || !compiled.TryGetProperty("output", out var artifact) || !File.Exists(artifact.GetString()))
        throw new Exception("XPImage parameter MCP compile failed: " + compile);
    var run = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = repo };
    run.ArgumentList.Add(artifact.GetString()!);
    using var imageProcess = Process.Start(run) ?? throw new Exception("Could not start MCP XPImage parameter artifact.");
    var imageOutputText = await imageProcess.StandardOutput.ReadToEndAsync();
    var imageErrorText = await imageProcess.StandardError.ReadToEndAsync();
    await imageProcess.WaitForExitAsync();
    var expectedImageOutput = string.Join(Environment.NewLine, new[] { "XPIMAGE_BYVAL_PARAMETER_CLONE_OK", "XPIMAGE_BYREF_METHOD_REPLACEMENT_OK", "XPIMAGE_BYREF_FAILURE_CLEAR_OK", "XPIMAGE_OPTIONAL_PARAMETER_NOTHING_OK", "XPIMAGE_OPTIONAL_PARAMETER_CLONE_OK", "XPIMAGE_OPTIONAL_FAILURE_CLEAR_OK" }) + Environment.NewLine;
    if (imageProcess.ExitCode != 0 || imageOutputText != expectedImageOutput)
        throw new Exception($"MCP XPImage parameter runtime regression failed (exit {imageProcess.ExitCode}): {imageOutputText}{imageErrorText}");
}
foreach (var optionalClassMethodFixture in new[] { "class-method-optional-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", optionalClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=optionalClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=optionalClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional class-method validation failed: " + result);
}
foreach (var staticClassMethodFixture in new[] { "class-method-static-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", staticClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=staticClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=staticClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Static class-method validation failed: " + result);
}
foreach (var derivedClassMethodFixture in new[] { "class-method-derived-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", derivedClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=derivedClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=derivedClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Derived class-method validation failed: " + result);
}
foreach (var referenceClassMethodFixture in new[] { "class-method-reference-next", "class-method-typed-sibling-return-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", referenceClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=referenceClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=referenceClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Reference class-method validation failed: " + result);
}
foreach (var listClassMethodFixture in new[] { "class-method-list-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", listClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=listClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=listClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("List class-method validation failed: " + result);
}
foreach (var staticListClassMethodFixture in new[] { "class-method-static-list-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", staticListClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=staticListClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=staticListClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Static List class-method validation failed: " + result);
}
foreach (var staticArrayClassMethodFixture in new[] { "class-method-static-array-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", staticArrayClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=staticArrayClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=staticArrayClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Static array class-method validation failed: " + result);
}
foreach (var objectClassMethodFixture in new[] { "class-method-object-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", objectClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=objectClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=objectClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Object class-method validation failed: " + result);
}
foreach (var variantClassMethodFixture in new[] { "class-method-variant-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", variantClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=variantClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=variantClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Variant class-method validation failed: " + result);
}
foreach (var jsonClassMethodFixture in new[] { "class-method-json-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", jsonClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=jsonClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=jsonClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("JSON class-method validation failed: " + result);
}
foreach (var jsonArrayClassMethodFixture in new[] { "class-method-json-array-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", jsonArrayClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=jsonArrayClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=jsonArrayClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("JSON array class-method validation failed: " + result);
}
foreach (var jsonDocumentClassMethodFixture in new[] { "class-method-json-document-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", jsonDocumentClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=jsonDocumentClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=jsonDocumentClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("JSON document class-method validation failed: " + result);
}
foreach (var jsonElementClassMethodFixture in new[] { "class-method-json-element-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", jsonElementClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=jsonElementClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=jsonElementClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("JSON element class-method validation failed: " + result);
}
foreach (var xmlClassMethodFixture in new[] { "class-method-xml-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", xmlClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=xmlClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=xmlClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("XML class-method validation failed: " + result);
}
foreach (var xmlDocumentClassMethodFixture in new[] { "class-method-xml-document-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", xmlDocumentClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=xmlDocumentClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=xmlDocumentClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("XML document class-method validation failed: " + result);
}
foreach (var xmlElementClassMethodFixture in new[] { "class-method-xml-element-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", xmlElementClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=xmlElementClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=xmlElementClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("XML element class-method validation failed: " + result);
}
foreach (var csvClassMethodFixture in new[] { "class-method-csv-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", csvClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=csvClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=csvClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("CSV class-method validation failed: " + result);
}
foreach (var spreadsheetClassMethodFixture in new[] { "class-method-spreadsheet-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", spreadsheetClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=spreadsheetClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=spreadsheetClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Spreadsheet class-method validation failed: " + result);
}
foreach (var httpClientClassMethodFixture in new[] { "class-method-http-client-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", httpClientClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=httpClientClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=httpClientClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("HTTP client class-method validation failed: " + result);
}
foreach (var httpRequestClassMethodFixture in new[] { "class-method-http-request-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", httpRequestClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=httpRequestClassMethodFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=httpRequestClassMethodFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("HTTP request class-method validation failed: " + result);
}
foreach (var derivedPropertyFixture in new[] { "class-property-derived-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", derivedPropertyFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=derivedPropertyFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=derivedPropertyFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Derived property validation failed: " + result);
}
foreach (var derivedPropertySetFixture in new[] { "class-property-derived-set-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", derivedPropertySetFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=derivedPropertySetFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=derivedPropertySetFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Derived property setter validation failed: " + result);
}
foreach (var derivedIndexedPropertyFixture in new[] { "class-property-derived-index-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", derivedIndexedPropertyFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=derivedIndexedPropertyFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=derivedIndexedPropertyFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Derived indexed property validation failed: " + result);
}

foreach (var derivedIndexedPropertySetFixture in new[] { "class-property-derived-index-set-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", derivedIndexedPropertySetFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = derivedIndexedPropertySetFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = derivedIndexedPropertySetFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Derived indexed property setter validation failed: " + result);
}

foreach (var parentClassMethodFixture in new[] { "class-method-parent-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", parentClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = parentClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = parentClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Parent class-method validation failed: " + result);
}

foreach (var overrideClassMethodFixture in new[] { "class-method-override-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", overrideClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = overrideClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = overrideClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Class-method override validation failed: " + result);
}

foreach (var overridePropertyFixture in new[] { "class-property-override-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", overridePropertyFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = overridePropertyFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = overridePropertyFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Property override validation failed: " + result);
}

foreach (var indexedOverridePropertyFixture in new[] { "class-property-indexed-override-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", indexedOverridePropertyFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = indexedOverridePropertyFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = indexedOverridePropertyFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Indexed property override validation failed: " + result);
}

foreach (var parentPropertyFixture in new[] { "class-property-parent-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", parentPropertyFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = parentPropertyFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = parentPropertyFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Parent property validation failed: " + result);
}

foreach (var objectOverridePropertyFixture in new[] { "class-property-object-override-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", objectOverridePropertyFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = objectOverridePropertyFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = objectOverridePropertyFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Object property override validation failed: " + result);
}

foreach (var objectParentPropertyFixture in new[] { "class-property-object-parent-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", objectParentPropertyFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = objectParentPropertyFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = objectParentPropertyFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Parent object property validation failed: " + result);
}

foreach (var optionalReferenceClassMethodFixture in new[] { "class-method-optional-reference-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", optionalReferenceClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = optionalReferenceClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = optionalReferenceClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional reference class-method validation failed: " + result);
}

foreach (var optionalUserReferenceClassMethodFixture in new[] { "class-method-optional-user-reference-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", optionalUserReferenceClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = optionalUserReferenceClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = optionalUserReferenceClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional user-reference class-method validation failed: " + result);
}

foreach (var optionalByRefReferenceClassMethodFixture in new[] { "class-method-optional-byref-reference-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", optionalByRefReferenceClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = optionalByRefReferenceClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = optionalByRefReferenceClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional ByRef reference class-method validation failed: " + result);
}

foreach (var optionalByRefUserReferenceClassMethodFixture in new[] { "class-method-optional-byref-user-reference-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", optionalByRefUserReferenceClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = optionalByRefUserReferenceClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = optionalByRefUserReferenceClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional ByRef user-reference class-method validation failed: " + result);
}

foreach (var byRefListClassMethodFixture in new[] { "class-method-list-byref-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", byRefListClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = byRefListClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = byRefListClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("ByRef List class-method validation failed: " + result);
}

foreach (var optionalListClassMethodFixture in new[] { "class-method-optional-list-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", optionalListClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = optionalListClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = optionalListClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional List class-method validation failed: " + result);
}

foreach (var optionalByRefListClassMethodFixture in new[] { "class-method-optional-byref-list-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", optionalByRefListClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = optionalByRefListClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = optionalByRefListClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional ByRef List class-method validation failed: " + result);
}

foreach (var optionalArrayClassMethodFixture in new[] { "class-method-optional-array-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", optionalArrayClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = optionalArrayClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = optionalArrayClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional array class-method validation failed: " + result);
}

foreach (var optionalByRefArrayClassMethodFixture in new[] { "class-method-optional-byref-array-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", optionalByRefArrayClassMethodFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = optionalByRefArrayClassMethodFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = optionalByRefArrayClassMethodFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional ByRef array class-method validation failed: " + result);
}
foreach (var emptySlotPropertyFixture in new[] { "class-property-empty-slot-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", emptySlotPropertyFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = emptySlotPropertyFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = emptySlotPropertyFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Empty indexed-property slot validation failed: " + result);
}
foreach (var byRefListElementCallFixture in new[] { "byref-list-element-call-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", byRefListElementCallFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = byRefListElementCallFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = byRefListElementCallFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("ByRef List-element call validation failed: " + result);
}
foreach (var derivedConstructorFailureFixture in new[] { "class-constructor-derived-failure-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", derivedConstructorFailureFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc = "2.0", id = derivedConstructorFailureFixture, method = "tools/call", @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = derivedConstructorFailureFixture + ".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Derived constructor failure validation failed: " + result);
}
foreach (var initializedModuleFixture in new[] { "initialized-module-byref-next", "initialized-module-boolean-next", "initialized-module-string-next", "initialized-module-reference-next", "initialized-module-reference-new-next", "initialized-module-reference-args-next", "initialized-module-date-next", "initialized-module-date-builtins-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", initializedModuleFixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=initializedModuleFixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=initializedModuleFixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Initialized module validation failed: " + result);
}
foreach (var fixture in new[] { "class-constructor-list", "constructor-reference-list", "image-constructor-list", "image-constructor-variant", "class-constructor-variant", "class-constructor-native", "constructor-reference-variant", "class-constructor-overloads", "class-constructor-overload-parity", "constructor-refref-module", "image-constructor-optional-refref", "class-constructor-reference-storage", "class-constructor-optional-refref", "constructor-refref-array", "constructor-refref-list", "constructor-refref-forall", "constructor-refref-optional", "class-constructor-optional-reference", "constructor-reference-optional", "image-constructor-optional-reference", "class-constructor-reference-byref", "constructor-reference-byref-simple", "constructor-reference-byref", "constructor-reference-implicit", "image-constructor-reference-byref", "class-constructor-reference", "constructor-reference-byval", "class-constructor-reference-parity", "image-constructor-reference", "constructor-optional-byref-zero", "class-constructor-optional-byref", "constructor-byref-optional", "constructor-optional-byref", "image-constructor-optional-byref", "class-constructor-mixed", "image-constructor-mixed", "class-constructor-byref", "class-constructor-byref-simple", "constructor-byref", "image-constructor-byref", "class-constructor-optional", "class-constructor-optional-parity", "constructor-optional", "image-constructor-optional", "class-constructor-derived", "class-constructor-derived-parity", "constructor-parent-forwarding", "image-constructor-derived", "class-constructor", "class-constructor-parity", "image-constructor", "constructor-xpimage-parameter-next" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Constructor validation failed: " + result);
}
foreach (var (fixture, code, line) in new[] { ("constructor-list-byref-type-error", "XPS2003", 7), ("constructor-list-byval-type-error", "XPS2004", 7), ("constructor-list-default-type-error", "XPS2001", 2), ("constructor-list-default-name-error", "XPS2008", 2), ("constructor-list-reference-type-error", "XPS2003", 11), ("constructor-list-unknown-type-error", "XPS3001", 2), ("constructor-list-method-deferred", "XPS3001", 2), ("constructor-native-byref-type-error", "XPS2003", 7), ("constructor-native-optional-type-error", "XPS2001", 2), ("constructor-variant-byref-type-error", "XPS2003", 7), ("constructor-overloads-ambiguous-error", "XPS2005", 8), ("constructor-overloads-name-error", "XPS2006", 2), ("constructor-overloads-no-match-error", "XPS2004", 8), ("constructor-overloads-private-error", "XPS2009", 8), ("constructor-parent-late-error", "XPS1012", 6), ("constructor-parent-duplicate-error", "XPS1012", 6), ("constructor-parent-root-error", "XPS1012", 3), ("constructor-parent-nested-error", "XPS1012", 6), ("constructor-parent-type-error", "XPS2004", 7), ("constructor-parent-private-error", "XPS2009", 7), ("constructor-parent-instance-error", "XPS2008", 8), ("constructor-private-base-field-error", "XPS2008", 6), ("constructor-arity-error", "XPS2004", 6), ("constructor-type-error", "XPS2004", 6), ("constructor-private-error", "XPS2009", 6), ("constructor-body-error", "XPS2008", 3), ("constructor-byref-literal-error", "XPS2001", 6), ("constructor-byref-type-error", "XPS2003", 7), ("constructor-byref-property-error", "XPS3001", 11), ("constructor-byref-indexed-property-error", "XPS3001", 11), ("constructor-byref-module-storage-error", "XPS3001", 7), ("constructor-byref-parent-literal-error", "XPS2001", 7), ("constructor-byref-parent-type-error", "XPS2003", 7), ("constructor-mixed-literal-error", "XPS2001", 6), ("constructor-mixed-type-error", "XPS2003", 7), ("constructor-mixed-default-error", "XPS2008", 2), ("constructor-optional-byref-literal-error", "XPS2001", 6), ("constructor-optional-byref-type-error", "XPS2003", 7), ("constructor-optional-byref-default-error", "XPS2008", 2), ("constructor-optional-byref-default-type-error", "XPS2001", 2), ("constructor-optional-byref-parent-literal-error", "XPS2001", 7), ("constructor-optional-order-error", "XPS1012", 2), ("constructor-optional-marker-error", "XPS1012", 2), ("constructor-optional-type-error", "XPS2001", 2), ("constructor-optional-name-error", "XPS2008", 2), ("constructor-optional-later-error", "XPS2008", 2), ("constructor-optional-self-error", "XPS2008", 2), ("constructor-optional-instance-error", "XPS2008", 3), ("constructor-optional-required-error", "XPS2004", 6), ("constructor-optional-slot-error", "XPS1012", 6), ("constructor-optional-private-error", "XPS2009", 6), ("constructor-refref-element-type-error", "XPS2003", 11), ("constructor-refref-upcast-error", "XPS2003", 11), ("constructor-refref-object-error", "XPS2003", 9), ("constructor-refref-temporary-error", "XPS2001", 8), ("constructor-refref-variant-error", "XPS2003", 7), ("constructor-refref-property-error", "XPS3001", 14), ("constructor-refref-parent-error", "XPS2003", 11), ("constructor-optional-reference-type-error", "XPS2001", 2), ("constructor-optional-reference-name-error", "XPS2008", 4), ("constructor-reference-native-deferred", "XPS3001", 2), ("constructor-reference-unknown-deferred", "XPS3001", 2), ("constructor-reference-scalar-error", "XPS2004", 6), ("constructor-reference-class-error", "XPS2004", 11), ("constructor-reference-downcast-error", "XPS2004", 11), ("constructor-reference-method-deferred", "XPS3001", 6), ("constructor-required-base-deferred", "XPS2004", 5), ("constructor-overloads-duplicate-error", "XPS2006", 4) })
{
    if (fixture is "constructor-reference-native-deferred" or "constructor-list-method-deferred" or "constructor-byref-module-storage-error" or "constructor-reference-method-deferred") continue;
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (!result.GetProperty("result").GetProperty("isError").GetBoolean() || error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line)
        throw new Exception("Constructor diagnostic lost: " + result);
}
foreach (var fixture in new[] { "class-destructor-derived", "class-destructor-derived-parity", "class-destructor-derived-signature", "image-destructor-derived", "class-destructor", "class-destructor-parity", "image-destructor" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Destructor validation failed: " + result);
}
foreach (var (fixture, code, line) in new[] { ("class-destructor-parameter-error", "XPS1012", 2), ("class-destructor-duplicate-error", "XPS1012", 4), ("class-destructor-function-error", "XPS1012", 2), ("class-destructor-private-base-error", "XPS2008", 6), ("class-destructor-private-member-error", "XPS2009", 6), ("class-destructor-private-method-error", "XPS2009", 7), ("class-destructor-derived-body-error", "XPS2008", 5), ("class-destructor-body-error", "XPS2008", 3) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (!result.GetProperty("result").GetProperty("isError").GetBoolean() || error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line)
        throw new Exception("Destructor diagnostic lost: " + result);
}
foreach (var fixture in new[] { "image-field-delete", "image-property-set", "image-property-set-byval-signature", "image-property-set-byref-signature", "image-property-get", "image-property-signature-only", "http-reference-properties", "http-property-signature-only", "http-property-index-deferred", "tabular-reference-properties", "tabular-reference-signatures", "native-reference-properties", "native-reference-signatures" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Native accessor validation failed: " + result);
}
foreach (var (fixture, code, line) in new[] { ("image-property-set-mode-error", "XPS2001", 8), ("image-property-set-type-error", "XPS2001", 8), ("image-property-readonly-error", "XPS2001", 7), ("image-property-private-error", "XPS2009", 7), ("image-property-body-error", "XPS2008", 3), ("http-property-type-error", "XPS2001", 8), ("http-property-mode-error", "XPS2001", 8), ("http-property-readonly-error", "XPS2001", 7), ("http-property-file-type-error", "XPS2001", 8), ("tabular-property-type-error", "XPS2001", 8), ("tabular-property-mode-error", "XPS2001", 8), ("tabular-property-frombytes-error", "XPS1012", 7), ("tabular-property-readonly-error", "XPS2001", 7), ("native-property-type-error", "XPS2001", 8), ("native-property-mode-error", "XPS2001", 8) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (!result.GetProperty("result").GetProperty("isError").GetBoolean() || error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line)
        throw new Exception("Native accessor diagnostic lost: " + result);
}
var inheritedSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/inherited-reference-runtime.xps"));
var inheritedResult = await CallAsync(new { jsonrpc="2.0",id="inherited-reference-runtime",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=inheritedSource,filename="inherited-reference-runtime.xps" } } });
if (inheritedResult.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Inherited reference validation failed: " + inheritedResult);
foreach (var (fixture, code, line) in new[] { ("inherited-reference-downcast-error", "XPS2001", 11), ("inherited-reference-sibling-error", "XPS2001", 13), ("inherited-reference-isolation-error", "XPS2001", 11), ("inheritance-cycle-error", "XPS1012", 1), ("inheritance-self-cycle-error", "XPS1012", 1), ("inheritance-unknown-base-error", "XPS2008", 1) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (!result.GetProperty("result").GetProperty("isError").GetBoolean() || error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line)
        throw new Exception("Inherited reference diagnostic lost: " + result);
}
foreach (var fixture in new[] { "indexed-object-runtime", "indexed-object-properties" })
{
    var path = fixture == "indexed-object-properties" ? Path.Combine(repo, "samples", fixture + ".xps") : Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps");
    var source = await File.ReadAllTextAsync(path);
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Typed/indexed object validation failed: " + result);
}
foreach (var (fixture, line) in new[] { ("object-property-member-mode-error", 7), ("object-property-declaration-error", 2), ("object-property-mode-error", 7), ("object-property-scalar-error", 7), ("object-property-type-error", 11), ("object-property-let-error", 7), ("object-property-call-target-error", 4) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (!result.GetProperty("result").GetProperty("isError").GetBoolean() || error.GetProperty("diagnosticCode").GetString() != "XPS2001" || error.GetProperty("line").GetInt32() != line)
        throw new Exception("Object accessor diagnostic lost: " + result);
}
var objectPropertySource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/object-property-set.xps"));
var objectPropertyResult = await CallAsync(new { jsonrpc="2.0",id="object-property-set",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=objectPropertySource,filename="object-property-set.xps" } } });
if (objectPropertyResult.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Object Property Set validation failed: " + objectPropertyResult);
foreach (var fixture in new[] { "indexed-optional-simple", "indexed-optional-runtime" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Optional index validation failed: " + result);
}
foreach (var (fixture, code, line) in new[] { ("indexed-optional-order-error", "XPS1012", 2), ("indexed-optional-default-error", "XPS2001", 2), ("indexed-optional-name-error", "XPS2008", 2), ("indexed-optional-later-error", "XPS2008", 2), ("indexed-optional-signature-error", "XPS1012", 5), ("indexed-optional-value-error", "XPS1012", 2), ("indexed-optional-required-error", "XPS2002", 8), ("indexed-optional-marker-error", "XPS1012", 2) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture + ".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (!result.GetProperty("result").GetProperty("isError").GetBoolean() || error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line)
        throw new Exception("Optional index diagnostic lost: " + result);
}
var staticEarlySource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/static-array.xps"));
var staticEarlyValidation = await CallAsync(new { jsonrpc="2.0",id="static-array-early",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=staticEarlySource,filename="static-array.xps" } } });
if (staticEarlyValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST Static array storage failed: " + staticEarlyValidation);
var elementIndexSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/indexed-byref-elements-runtime.xps"));
var elementIndexResult = await CallAsync(new { jsonrpc="2.0",id="indexed-byref-elements-runtime",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=elementIndexSource,filename="indexed-byref-elements-runtime.xps" } } });
if (elementIndexResult.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST element ByRef index validation failed: " + elementIndexResult);
var moduleIndexSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/indexed-byref-module-runtime.xps"));
var moduleIndexResult = await CallAsync(new { jsonrpc="2.0",id="indexed-byref-module-runtime",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=moduleIndexSource,filename="indexed-byref-module-runtime.xps" } } });
if (moduleIndexResult.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST module ByRef index validation failed: " + moduleIndexResult);
var byRefIndexSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/indexed-byref-runtime.xps"));
var byRefIndexResult = await CallAsync(new { jsonrpc="2.0",id="indexed-byref-runtime",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=byRefIndexSource,filename="indexed-byref-runtime.xps" } } });
if (byRefIndexResult.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST ByRef index validation failed: " + byRefIndexResult);
foreach (var (fixture, code, line) in new[] { ("indexed-byref-module-type-error", "XPS2003", 9), ("indexed-byref-property-error", "XPS3001", 16), ("indexed-byref-literal-error", "XPS2001", 8), ("indexed-byref-type-error", "XPS2003", 9), ("indexed-byref-mode-error", "XPS1012", 5), ("indexed-byref-complex-error", "XPS2003", 9) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture+".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line) throw new Exception("ByRef index diagnostic lost: " + result);
}
foreach (var indexedFixture in new[] { "indexed-byref-list-lifetime", "list-stable-storage", "indexed-byref-elements-simple", "indexed-byref-module-simple", "indexed-byref-module-storage-error", "indexed-byref-field-capability", "indexed-properties-runtime", "indexed-get-parity" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", indexedFixture+".xps"));
    foreach (var indexedTool in new[] { "xpscript_ast_validate" })
    {
        var result = await CallAsync(new { jsonrpc="2.0",id=indexedFixture+indexedTool,method="tools/call",@params=new { name=indexedTool,arguments=new { source,filename=indexedFixture+".xps" } } });
        if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Indexed property validation failed: " + result);
    }
}
foreach (var (fixture, code, line) in new[] { ("indexed-signature-error", "XPS1012", 5), ("indexed-readonly-error", "XPS2001", 8), ("indexed-writeonly-error", "XPS2001", 7), ("indexed-arity-error", "XPS2002", 8), ("indexed-type-error", "XPS2003", 8), ("indexed-private-error", "XPS2009", 8) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture+".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line) throw new Exception("Indexed diagnostic lost: " + result);
}
var propertiesSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/class-properties-native.xps"));
var propertyCapabilitySource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/class-properties-capability.xps"));
var propertyCapability = await CallAsync(new { jsonrpc="2.0",id="property-capability",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=propertyCapabilitySource,filename="class-properties-capability.xps" } } });
if (propertyCapability.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST property capability failed: " + propertyCapability);
foreach (var propertyTool in new[] { "xpscript_ast_validate" })
{
    var result = await CallAsync(new { jsonrpc="2.0",id="properties-"+propertyTool,method="tools/call",@params=new { name=propertyTool,arguments=new { source=propertiesSource,filename="class-properties-native.xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("Property validation failed: " + result);
}
foreach (var (fixture, code, line) in new[] { ("class-property-readonly-error", "XPS2001", 8), ("class-property-writeonly-error", "XPS2001", 9), ("class-property-private-error", "XPS2009", 8), ("class-property-body-error", "XPS2008", 3), ("class-property-type-error", "XPS1012", 5) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture+".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line) throw new Exception("Property diagnostic lost: " + result);
}
var classCaseSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe/class-method-case.xps"));
var classCaseResult = await CallAsync(new { jsonrpc="2.0",id="class-method-case",method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=classCaseSource,filename="class-method-case.xps" } } });
if (classCaseResult.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST class case regression: " + classCaseResult);
foreach (var classTool in new[] { "xpscript_ast_validate" })
{
    var result = await CallAsync(new { jsonrpc="2.0",id="class-methods-"+classTool,method="tools/call",@params=new { name=classTool,arguments=new { source=classMethodsSource,filename="class-methods-native.xps" } } });
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("MCP class method compilation failed: " + result);
}
foreach (var (fixture, code, line) in new[] { ("class-method-scope-error", "XPS2008", 6), ("class-method-private-error", "XPS2009", 7), ("class-field-private-error", "XPS2009", 6), ("class-method-body-error", "XPS2008", 3), ("class-method-typed-sibling-member-error", "XPS2009", 11) })
{
    var classSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", fixture+".xps"));
    var result = await CallAsync(new { jsonrpc="2.0",id=fixture,method="tools/call",@params=new { name="xpscript_ast_validate",arguments=new { source=classSource,filename=fixture+".xps" } } });
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != line) throw new Exception("Class method diagnostic span/code lost: " + result);
}
foreach (var appFixture in new[] { "application-with", "application-native", "application-services", "application-metadata", "application-unused" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", appFixture + ".xps"));
    foreach (var appTool in new[] { "xpscript_ast_validate" })
    {
        var result = await CallAsync(new { jsonrpc="2.0",id=appFixture+appTool,method="tools/call",@params=new { name=appTool,arguments=new { source,filename=appFixture+".xps" } } });
        if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("MCP Application rejected: " + appFixture + appTool + result);
    }
}
foreach (var (appFixture, code) in new[] { ("application-member-error", "XPS2009"), ("application-readonly-error", "XPS2001"), ("application-args-readonly-error", "XPS2001"), ("application-arity-error", "XPS2004"), ("application-constructor-error", "XPS1009") })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests/ast-compile-probe", appFixture + ".xps"));
    foreach (var appTool in new[] { "xpscript_ast_validate" })
    {
        var result = await CallAsync(new { jsonrpc="2.0",id=appFixture+appTool,method="tools/call",@params=new { name=appTool,arguments=new { source,filename=appFixture+".xps" } } });
        var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
        if (error.GetProperty("diagnosticCode").GetString() != code || error.GetProperty("line").GetInt32() != 2) throw new Exception("Application MCP code/span lost: " + appFixture + appTool + result);
    }
}
foreach (var sheetFixture in new[] { "spreadsheet-runtime", "spreadsheet-reference", "spreadsheet-unused", "spreadsheet-csv-inferred", "spreadsheet-tocsv-inferred", "spreadsheet-fromworksheet" })
{
    var sourcePath = Path.Combine(repo, "tests", "ast-compile-probe", sheetFixture + ".xps");
    var source = await File.ReadAllTextAsync(sourcePath);
    var result = await CallAsync(new {jsonrpc="2.0",id=sheetFixture,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source,filename=sheetFixture+".xps"}}});
    var mcpValidation = result.GetProperty("result").GetProperty("structuredContent");
    var cliValidationStart = new ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repo
    };
    cliValidationStart.Environment["XPSCRIPT_TEMP_ROOT"] = probeRoot;
    foreach (var argument in new[] { compiler, "validate", sourcePath, "--result-format", "json" })
        cliValidationStart.ArgumentList.Add(argument);
    using var cliValidation = Process.Start(cliValidationStart) ?? throw new Exception($"Could not start CLI validation for {sheetFixture}.");
    var cliOutputTask = cliValidation.StandardOutput.ReadToEndAsync();
    var cliErrorTask = cliValidation.StandardError.ReadToEndAsync();
    try { await cliValidation.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
    catch (TimeoutException)
    {
        cliValidation.Kill(entireProcessTree: true);
        throw new Exception($"CLI validation exceeded 30 seconds for {sheetFixture}.");
    }
    await Task.WhenAll(cliOutputTask, cliErrorTask);
    var cliOutput = await cliOutputTask;
    var cliError = await cliErrorTask;
    if (cliValidation.ExitCode is not (0 or 2))
        throw new Exception($"CLI validation failed unexpectedly for {sheetFixture}: {cliOutput}{Environment.NewLine}{cliError}");
    using var cliDocument = JsonDocument.Parse(cliOutput);
    var cliValidationResult = cliDocument.RootElement;
    var cliErrors = cliValidationResult.GetProperty("errors").EnumerateArray().ToArray();
    var mcpErrors = mcpValidation.TryGetProperty("errors", out var mcpErrorArray)
        ? mcpErrorArray.EnumerateArray().ToArray()
        : [];
    if (sheetFixture == "spreadsheet-runtime"
        && (mcpValidation.GetProperty("result").GetString() != "ok" || cliValidationResult.GetProperty("result").GetString() != "ok"))
        throw new Exception($"Spreadsheet runtime must validate successfully through CLI and MCP: CLI={cliOutput}; MCP={mcpValidation}");
    if (mcpValidation.GetProperty("result").GetString() != cliValidationResult.GetProperty("result").GetString() ||
        mcpErrors.Length != cliErrors.Length)
        throw new Exception($"CLI/MCP spreadsheet validation result differs for {sheetFixture}: CLI={cliOutput}; MCP={mcpValidation}");
    for (var index = 0; index < cliErrors.Length; index++)
        foreach (var field in new[] { "diagnosticCode", "line", "position", "description" })
            if (mcpErrors[index].GetProperty(field).ToString() != cliErrors[index].GetProperty(field).ToString())
                throw new Exception($"CLI/MCP spreadsheet diagnostic differs for {sheetFixture} at {field}: CLI={cliOutput}; MCP={mcpValidation}");
}
foreach (var sheetFixture in new[] { ("spreadsheet-member-error", "XPS2009", 3), ("spreadsheet-constructor-error", "XPS1009", 2),
    ("spreadsheet-readonly-error", "XPS2001", 3), ("spreadsheet-private-setter-error", "XPS2001", 3), ("spreadsheet-arity-error", "XPS2004", 3) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", sheetFixture.Item1 + ".xps"));
    var result = await CallAsync(new {jsonrpc="2.0",id="sheet-invalid-"+sheetFixture.Item1,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source,filename=sheetFixture.Item1+".xps"}}});
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (error.GetProperty("diagnosticCode").GetString() != sheetFixture.Item2 || error.GetProperty("line").GetInt32() != sheetFixture.Item3) throw new Exception("Spreadsheet diagnostic code/span lost.");
}
foreach (var httpFixture in new[] { "http-runtime", "http-unused" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", httpFixture + ".xps"));
    foreach (var httpTool in new[] { "xpscript_ast_validate" })
    {
        var result = await CallAsync(new {jsonrpc="2.0",id=httpFixture+httpTool,method="tools/call",@params=new{name=httpTool,arguments=new{source,filename=httpFixture+".xps"}}});
        if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("MCP rejected native HTTP fixture: " + httpFixture + httpTool + " " + result.GetProperty("result").GetProperty("structuredContent"));
    }
}
foreach (var httpFixture in new[] { ("http-member-error", "XPS2009", 3), ("http-constructor-error", "XPS1009", 2), ("http-readonly-error", "XPS2001", 3), ("http-arity-error", "XPS2004", 3) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", httpFixture.Item1 + ".xps"));
    var result = await CallAsync(new {jsonrpc="2.0",id="http-invalid-"+httpFixture.Item1,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source,filename=httpFixture.Item1+".xps"}}});
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (error.GetProperty("diagnosticCode").GetString() != httpFixture.Item2 || error.GetProperty("line").GetInt32() != httpFixture.Item3) throw new Exception("HTTP diagnostic code/span lost.");
}
foreach (var xmlFixture in new[] { "xml-parent", "xml-with-call", "xml-runtime", "xml-reference", "xml-security", "xml-parity", "xml-unused", "xml-escape-only" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", xmlFixture + ".xps"));
    var result = await CallAsync(new {jsonrpc="2.0",id="xml-"+xmlFixture,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source,filename=xmlFixture+".xps"}}});
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
        throw new Exception("AST MCP rejected XML fixture: " + xmlFixture);
}
foreach (var xmlFixture in new[] { ("xml-member-error", "XPS2009", 3), ("xml-constructor-error", "XPS1009", 2),
    ("xml-element-constructor-error", "XPS1008", 2), ("xml-readonly-error", "XPS2001", 3),
    ("xml-index-readonly-error", "XPS2001", 3), ("xml-arity-error", "XPS2004", 3), ("xml-static-error", "XPS2009", 2) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", xmlFixture.Item1 + ".xps"));
    var result = await CallAsync(new {jsonrpc="2.0",id="xml-invalid-"+xmlFixture.Item1,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source,filename=xmlFixture.Item1+".xps"}}});
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (error.GetProperty("diagnosticCode").GetString() != xmlFixture.Item2 || error.GetProperty("line").GetInt32() != xmlFixture.Item3)
        throw new Exception("AST MCP XML diagnostic lost its code or span: " + xmlFixture.Item1);
}
foreach (var csvFixture in new[] { "csv-runtime", "csv-reference", "csv-parity", "csv-unused", "csv-escape-only" })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", csvFixture + ".xps"));
    var result = await CallAsync(new {jsonrpc="2.0",id="csv-"+csvFixture,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source,filename=csvFixture+".xps"}}});
    if (result.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
        throw new Exception("AST MCP rejected CSV fixture: " + csvFixture);
}
foreach (var csvFixture in new[] { ("csv-member-error", "XPS2009", 3), ("csv-constructor-error", "XPS1009", 2),
    ("csv-readonly-error", "XPS2001", 3), ("csv-writefile-error", "XPS1011", 3), ("csv-load-arity-error", "XPS1010", 3) })
{
    var source = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", csvFixture.Item1 + ".xps"));
    var result = await CallAsync(new {jsonrpc="2.0",id="csv-invalid-"+csvFixture.Item1,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source,filename=csvFixture.Item1+".xps"}}});
    var error = result.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (error.GetProperty("diagnosticCode").GetString() != csvFixture.Item2 || error.GetProperty("line").GetInt32() != csvFixture.Item3)
        throw new Exception("AST MCP CSV diagnostic lost its code or span: " + csvFixture.Item1);
}
var astValidation=await CallAsync(new {jsonrpc="2.0",id=25,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source="Sub Main()\n    Print \"AST_MCP_OK\"\nEnd Sub",filename="ast-agent.xps"}}});
var astResult=astValidation.GetProperty("result").GetProperty("structuredContent");
if (astResult.GetProperty("result").GetString()!="ok" || astResult.GetProperty("compiler").GetString()!="ast") throw new Exception("MCP validation did not use the AST compiler.");
var staticSource="Sub Accumulate()\n    Static value As Long\n    value = value + 1\n    Print value\nEnd Sub\n\nSub Main()\n    Accumulate()\n    Accumulate()\nEnd Sub";
var staticValidation=await CallAsync(new {jsonrpc="2.0",id=26,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=staticSource,filename="static-local-parity.xps"}}});
var staticResult=staticValidation.GetProperty("result").GetProperty("structuredContent");
if (staticResult.GetProperty("result").GetString()!="ok") throw new Exception("AST MCP validation rejected the Static lifetime parity fixture.");
var listCopybackSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "list-byref-copyback.xps"));
var listCopybackValidation = await CallAsync(new {jsonrpc="2.0",id=29,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=listCopybackSource,filename="list-byref-copyback.xps"}}});
if (listCopybackValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP validation rejected the List ByRef copy-back CLI fixture.");
var listMultipleSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "list-byref-multiple-error.xps"));
var listMultipleValidation = await CallAsync(new {jsonrpc="2.0",id=30,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=listMultipleSource,filename="list-byref-multiple-error.xps"}}});
if (listMultipleValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("AST MCP rejected multiple List ByRef arguments.");
var listByRefExpressionSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "list-byref-expression-error.xps"));
var listByRefExpressionValidation = await CallAsync(new {jsonrpc="2.0",id=30_1,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=listByRefExpressionSource,filename="list-byref-expression-error.xps"}}});
if (listByRefExpressionValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("AST MCP rejected List ByRef function expressions.");
var listFunctionsSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "list-functions.xps"));
var listFunctionsValidation = await CallAsync(new {jsonrpc="2.0",id=30_2,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=listFunctionsSource,filename="list-functions.xps"}}});
if (listFunctionsValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected List parameter and return semantics.");
var listOverloadsSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "list-parameter-overloads.xps"));
var listOverloadsValidation = await CallAsync(new {jsonrpc="2.0",id=30_20,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=listOverloadsSource,filename="list-parameter-overloads.xps"}}});
if (listOverloadsValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected typed List parameter overloads.");
var isElementValidation = await CallAsync(new {jsonrpc="2.0",id=30_3,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source="Sub Main()\n    Print IsElement(1)\nEnd Sub",filename="list-iselement-invalid.xps"}}});
var isElementError = isElementValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (isElementError.GetProperty("line").GetInt32() != 2 || !isElementError.GetProperty("description").GetString()!.Contains("IsElement requires one keyed List access")) throw new Exception("MCP lost IsElement argument diagnostics.");
var listTypeRequestId = 30_4;
foreach (var listInvalid in new[] { "list-parameter-type-error", "list-initializer-type-error" })
{
    var invalidSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", listInvalid + ".xps"));
    var invalidValidation = await CallAsync(new {jsonrpc="2.0",id=listTypeRequestId++,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=invalidSource,filename=listInvalid + ".xps"}}});
    var invalidResult = invalidValidation.GetProperty("result");
    var invalidPath = Path.Combine(repo, "tests", "ast-compile-probe", listInvalid + ".xps");
    var cliStart = new ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repo
    };
    cliStart.Environment["XPSCRIPT_TEMP_ROOT"] = probeRoot;
    foreach (var argument in new[] { compiler, "validate", invalidPath, "--result-format", "json" })
        cliStart.ArgumentList.Add(argument);
    using var cliValidation = Process.Start(cliStart) ?? throw new Exception("Could not start CLI List type diagnostic validation: " + listInvalid);
    var cliOutputTask = cliValidation.StandardOutput.ReadToEndAsync();
    var cliErrorTask = cliValidation.StandardError.ReadToEndAsync();
    try { await cliValidation.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
    catch (TimeoutException)
    {
        cliValidation.Kill(entireProcessTree: true);
        throw new Exception("CLI List type diagnostic validation exceeded 30 seconds: " + listInvalid);
    }
    await Task.WhenAll(cliOutputTask, cliErrorTask);
    using var cliDocument = JsonDocument.Parse(await cliOutputTask);
    var cliResult = cliDocument.RootElement;
    var invalidErrors = invalidResult.GetProperty("structuredContent").GetProperty("errors");
    var expectedCode = listInvalid == "list-parameter-type-error" ? "XPS2003" : "XPS2001";
    var expectedLine = listInvalid == "list-parameter-type-error" ? 7 : 3;
    if (!invalidResult.GetProperty("isError").GetBoolean() || invalidErrors.GetArrayLength() != 1 ||
        invalidErrors[0].GetProperty("diagnosticCode").GetString() != expectedCode || invalidErrors[0].GetProperty("line").GetInt32() != expectedLine ||
        cliValidation.ExitCode != 2 || cliResult.GetProperty("result").GetString() != "error" || cliResult.GetProperty("errors").GetArrayLength() != 1 ||
        cliResult.GetProperty("errors")[0].GetProperty("diagnosticCode").GetString() != expectedCode ||
        invalidErrors[0].GetProperty("diagnosticCode").GetString() != cliResult.GetProperty("errors")[0].GetProperty("diagnosticCode").GetString() ||
        invalidErrors[0].GetProperty("line").GetInt32() != cliResult.GetProperty("errors")[0].GetProperty("line").GetInt32() ||
        invalidErrors[0].GetProperty("position").GetInt32() != cliResult.GetProperty("errors")[0].GetProperty("position").GetInt32())
        throw new Exception($"CLI/MCP List element type diagnostics differ: {listInvalid}; CLI={await cliOutputTask}; MCP={invalidResult}");
}
var aliasByRefSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "forall-list-byref.xps"));
var aliasByRefValidation = await CallAsync(new {jsonrpc="2.0",id=31,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=aliasByRefSource,filename="forall-list-byref.xps"}}});
if (aliasByRefValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected the ForAll ByRef CLI fixture.");
var aliasMultipleSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "forall-list-byref-multiple-error.xps"));
var aliasMultipleValidation = await CallAsync(new {jsonrpc="2.0",id=32,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=aliasMultipleSource,filename="forall-list-byref-multiple-error.xps"}}});
if (aliasMultipleValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("AST MCP rejected multiple ForAll List ByRef aliases.");
var gotoNestedSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "goto-nested-for-error.xps"));
var gotoNestedValidation = await CallAsync(new {jsonrpc="2.0",id=33,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=gotoNestedSource,filename="goto-nested-for-error.xps"}}});
var gotoNestedError = gotoNestedValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (gotoNestedError.GetProperty("line").GetInt32() != 4 || gotoNestedError.GetProperty("position").GetInt32() != 5)
    throw new Exception("AST MCP GoTo loop diagnostic lost the GoTo source span.");
var gotoIntoForAllSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "goto-into-forall-error.xps"));
var gotoIntoForAllValidation = await CallAsync(new {jsonrpc="2.0",id=35,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=gotoIntoForAllSource,filename="goto-into-forall-error.xps"}}});
var gotoIntoForAllError = gotoIntoForAllValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (gotoIntoForAllError.GetProperty("description").GetString() is not { } gotoIntoForAllMessage || !gotoIntoForAllMessage.Contains("same loop scope", StringComparison.OrdinalIgnoreCase) || gotoIntoForAllError.GetProperty("line").GetInt32() != 3)
    throw new Exception("AST MCP did not preserve the ForAll loop-entry diagnostic.");
var gotoDeclarationSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "goto-declaration-error.xps"));
var gotoDeclarationValidation = await CallAsync(new {jsonrpc="2.0",id=34,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=gotoDeclarationSource,filename="goto-declaration-error.xps"}}});
var gotoDeclarationError = gotoDeclarationValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (gotoDeclarationError.GetProperty("line").GetInt32() != 2 || gotoDeclarationError.GetProperty("position").GetInt32() != 5)
    throw new Exception("AST MCP GoTo declaration diagnostic lost the GoTo source span.");
var optionBaseSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "option-base.xps"));
var optionBaseValidation = await CallAsync(new {jsonrpc="2.0",id=35,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=optionBaseSource,filename="option-base.xps"}}});
if (optionBaseValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("AST MCP rejected the Option Base array fixture.");
var errorHandlingSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "on-error-error.xps"));
var errorHandlingValidation = await CallAsync(new {jsonrpc="2.0",id=36,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=errorHandlingSource,filename="on-error-error.xps"}}});
if (errorHandlingValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected On Error Resume Next.");
var numberedErrorHandlingSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "on-error-numbered.xps"));
var numberedErrorHandlingValidation = await CallAsync(new {jsonrpc="2.0",id=36_1,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=numberedErrorHandlingSource,filename="on-error-numbered.xps"}}});
if (numberedErrorHandlingValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected numbered On Error handlers.");
var resumeSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "resume-error.xps"));
var resumeValidation = await CallAsync(new {jsonrpc="2.0",id=37,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=resumeSource,filename="resume-error.xps"}}});
if (resumeValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected Resume syntax.");
var resumeRuntimeSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "resume-runtime.xps"));
var resumeRuntimeValidation = await CallAsync(new {jsonrpc="2.0",id=37_1,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=resumeRuntimeSource,filename="resume-runtime.xps"}}});
if (resumeRuntimeValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected executable Resume fixture.");
var resumeRuntimeOutput = Path.Combine(probeRoot, "resume-runtime-mcp");
var resumeRuntimeCompile = await CallAsync(new {jsonrpc="2.0",id="resume-runtime-compile",method="tools/call",@params=new{name="xpscript_compile",arguments=new{source=resumeRuntimeSource,filename="resume-runtime.xps",outputDirectory=resumeRuntimeOutput,runtimeIdentifier=RuntimeInformation.RuntimeIdentifier,debug=true,securityMode="warn"}}});
var resumeRuntimeCompileResult = resumeRuntimeCompile.GetProperty("result").GetProperty("structuredContent");
if (resumeRuntimeCompileResult.GetProperty("result").GetString() != "ok" || resumeRuntimeCompileResult.GetProperty("compiler").GetString() != "ast" || !resumeRuntimeCompileResult.TryGetProperty("output", out var resumeRuntimeArtifact) || !File.Exists(resumeRuntimeArtifact.GetString()))
    throw new Exception("MCP did not compile the executable Resume fixture through the production AST path: " + resumeRuntimeCompile);
var resumeRuntimeProcessInfo = new ProcessStartInfo("dotnet") { RedirectStandardOutput=true, RedirectStandardError=true, UseShellExecute=false, WorkingDirectory=repo };
resumeRuntimeProcessInfo.ArgumentList.Add(resumeRuntimeArtifact.GetString()!);
using var resumeRuntimeProcess = Process.Start(resumeRuntimeProcessInfo) ?? throw new Exception("Could not start MCP Resume artifact.");
var resumeRuntimeStdout = resumeRuntimeProcess.StandardOutput.ReadToEndAsync();
var resumeRuntimeStderr = resumeRuntimeProcess.StandardError.ReadToEndAsync();
try { await resumeRuntimeProcess.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(3)); }
catch (TimeoutException) { resumeRuntimeProcess.Kill(entireProcessTree:true); throw new Exception("MCP Resume artifact timed out after three minutes."); }
var resumeRuntimeActual = await resumeRuntimeStdout;
var resumeRuntimeErrorText = await resumeRuntimeStderr;
var resumeRuntimeExpected = string.Join(Environment.NewLine, new[] { "AUTOMATIC_NEXT_OK", "RETRY_OK", "7001", "inner failure", "NEXT_OK", "LABEL_OK" }) + Environment.NewLine;
if (resumeRuntimeProcess.ExitCode != 0 || resumeRuntimeActual != resumeRuntimeExpected)
    throw new Exception($"MCP Resume runtime differed from the CLI fixture. Exit={resumeRuntimeProcess.ExitCode}; stdout={resumeRuntimeActual}; stderr={resumeRuntimeErrorText}");
var resumeUnknownValidation = await CallAsync(new {jsonrpc="2.0",id=37_2,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source="Sub Main()\n    On Error GoTo missing\nEnd Sub",filename="resume-unknown-label.xps"}}});
var resumeUnknownError = resumeUnknownValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (resumeUnknownError.GetProperty("line").GetInt32() != 2 || !resumeUnknownError.GetProperty("description").GetString()!.Contains("Unknown label 'missing'")) throw new Exception("MCP lost unknown error-handler label diagnostics.");
foreach (var jsonFixture in new[] { "json-runtime", "json-reference", "json-api-parity" })
{
    var jsonSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", jsonFixture + ".xps"));
    var jsonValidation = await CallAsync(new {jsonrpc="2.0",id=3700 + jsonFixture.Length,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=jsonSource,filename=jsonFixture + ".xps"}}});
    var jsonResult = jsonValidation.GetProperty("result").GetProperty("structuredContent");
    if (jsonResult.GetProperty("result").GetString() != "ok" || jsonResult.GetProperty("compiler").GetString() != "ast") throw new Exception("MCP rejected shared JSON runtime fixture: " + jsonFixture);
}
var sharedRuntimeSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "shared-runtime.xps"));
var sharedRuntimeValidation = await CallAsync(new {jsonrpc="2.0",id=3798,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=sharedRuntimeSource,filename="shared-runtime.xps"}}});
if (sharedRuntimeValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("MCP rejected shared scalar runtime fixture.");
var jsonInvalidSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "json-member-error.xps"));
var jsonInvalidValidation = await CallAsync(new {jsonrpc="2.0",id=3799,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=jsonInvalidSource,filename="json-member-error.xps"}}});
var jsonInvalidError = jsonInvalidValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (jsonInvalidError.GetProperty("diagnosticCode").GetString() != "XPS2009" || jsonInvalidError.GetProperty("line").GetInt32() != 3 || jsonInvalidError.GetProperty("position").GetInt32() != 16) throw new Exception("MCP JSON member diagnostic lost its code or source position.");
if (args.Contains("--ast-error-flow-only"))
{
    p.Kill(entireProcessTree: true);
    Console.WriteLine("AST_MCP_ERROR_FLOW_OK");
    return;
}
var withSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "with-error.xps"));
var withValidation = await CallAsync(new {jsonrpc="2.0",id=38,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=withSource,filename="with-error.xps"}}});
if (withValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected the valid With fixture.");
var imageSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "xpimage-error.xps"));
var imageValidation = await CallAsync(new {jsonrpc="2.0",id=39,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=imageSource,filename="xpimage-error.xps"}}});
if (imageValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected native XPImage construction.");
var imageRuntimeSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "xpimage-runtime.xps"));
var imageRuntimeValidation = await CallAsync(new {jsonrpc="2.0",id=3901,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=imageRuntimeSource,filename="xpimage-runtime.xps"}}});
if (imageRuntimeValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected image loaders, effects or ownership.");
var imageVariantSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "xpimage-variant-return.xps"));
var imageVariantValidation = await CallAsync(new {jsonrpc="2.0",id=3902,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=imageVariantSource,filename="xpimage-variant-return.xps"}}});
if (imageVariantValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected image Variant returns.");
foreach (var imageInvalid in new[] { ("xpimage-constructor-error", "XPS2004"), ("xpimage-member-error", "XPS2009"), ("xpimage-readonly-error", "XPS2001") })
{
    var invalidSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", imageInvalid.Item1 + ".xps"));
    var invalidValidation = await CallAsync(new {jsonrpc="2.0",id="image-"+imageInvalid.Item1,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=invalidSource,filename=imageInvalid.Item1+".xps"}}});
    var invalidError = invalidValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
    if (invalidError.GetProperty("diagnosticCode").GetString() != imageInvalid.Item2 || invalidError.GetProperty("line").GetInt32() != 3)
        throw new Exception("MCP image diagnostic lost its code or source line: " + imageInvalid.Item1);
}
var optionalImageSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "constructor-xpimage-optional-next.xps"));
var optionalImageValidation = await CallAsync(new {jsonrpc="2.0",id=3903,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=optionalImageSource,filename="constructor-xpimage-optional-next.xps"}}});
if (optionalImageValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("MCP Optional XPImage constructor validation failed.");
var optionalImageFailureSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "constructor-xpimage-optional-failure-next.xps"));
var optionalImageFailureValidation = await CallAsync(new {jsonrpc="2.0",id=3904,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=optionalImageFailureSource,filename="constructor-xpimage-optional-failure-next.xps"}}});
if (optionalImageFailureValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("MCP Optional XPImage constructor failure validation failed.");
var imageByRefBindingSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "constructor-xpimage-byref-binding-next.xps"));
var imageByRefBindingValidation = await CallAsync(new {jsonrpc="2.0",id=3905,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=imageByRefBindingSource,filename="constructor-xpimage-byref-binding-next.xps"}}});
if (imageByRefBindingValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("MCP XPImage ByRef constructor binding validation failed.");
var imageByRefFailureSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "constructor-xpimage-byref-failure-next.xps"));
var imageByRefFailureValidation = await CallAsync(new {jsonrpc="2.0",id=3906,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=imageByRefFailureSource,filename="constructor-xpimage-byref-failure-next.xps"}}});
if (imageByRefFailureValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("MCP XPImage ByRef constructor failure validation failed.");
var imageByRefTypeSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "constructor-xpimage-byref-type-error-next.xps"));
var imageByRefTypeValidation = await CallAsync(new {jsonrpc="2.0",id=3907,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=imageByRefTypeSource,filename="constructor-xpimage-byref-type-error-next.xps"}}});
var imageByRefTypeError = imageByRefTypeValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (imageByRefTypeError.GetProperty("diagnosticCode").GetString() != "XPS2003" || imageByRefTypeError.GetProperty("line").GetInt32() != 8)
    throw new Exception("MCP XPImage ByRef constructor type diagnostic lost its contract.");
var scalarArraySource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "constructor-scalar-array-next.xps"));
var scalarArrayValidation = await CallAsync(new {jsonrpc="2.0",id=3908,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=scalarArraySource,filename="constructor-scalar-array-next.xps"}}});
if (scalarArrayValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("MCP scalar array constructor validation failed.");
var classFieldArraySource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "class-field-array-syntax-next.xps"));
var classFieldArrayValidation = await CallAsync(new {jsonrpc="2.0",id=3910,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=classFieldArraySource,filename="class-field-array-syntax-next.xps"}}});
if (classFieldArrayValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("MCP class-field array syntax validation failed.");
var classFieldArrayRuntimeSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "class-field-array-runtime-next.xps"));
var classFieldArrayRuntimeValidation = await CallAsync(new {jsonrpc="2.0",id=3911,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=classFieldArrayRuntimeSource,filename="class-field-array-runtime-next.xps"}}});
if (classFieldArrayRuntimeValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("MCP class-field array runtime validation failed.");
var imageArraySource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "class-field-xpimage-array-next.xps"));
var imageArrayValidation = await CallAsync(new {jsonrpc="2.0",id=3912,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=imageArraySource,filename="class-field-xpimage-array-next.xps"}}});
if (imageArrayValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("MCP XPImage array validation failed.");
var imageArrayFailureSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "class-field-xpimage-array-failure-next.xps"));
var imageArrayFailureValidation = await CallAsync(new {jsonrpc="2.0",id=3913,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=imageArrayFailureSource,filename="class-field-xpimage-array-failure-next.xps"}}});
if (imageArrayFailureValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("MCP XPImage array failure validation failed.");
var implicitMemberSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "implicit-member-error.xps"));
var implicitMemberValidation = await CallAsync(new {jsonrpc="2.0",id=40,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=implicitMemberSource,filename="implicit-member-error.xps"}}});
var implicitMemberError = implicitMemberValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (implicitMemberError.GetProperty("line").GetInt32() != 2 || implicitMemberError.GetProperty("position").GetInt32() != 11 || implicitMemberError.GetProperty("description").GetString() is not { } implicitMessage || !implicitMessage.Contains("requires an active With scope", StringComparison.OrdinalIgnoreCase)) throw new Exception("AST MCP implicit-member diagnostics lost the source span or stable message.");
var goSubSource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "unsupported-gosub.xps"));
var goSubValidation = await CallAsync(new {jsonrpc="2.0",id=41,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=goSubSource,filename="unsupported-gosub.xps"}}});
var goSubError = goSubValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (goSubError.GetProperty("diagnosticCode").GetString() != "XPS1012" || goSubError.GetProperty("file").GetString() != "unsupported-gosub.xps" || goSubError.GetProperty("line").GetInt32() != 3 || goSubError.GetProperty("position").GetInt32() != 9 || goSubError.GetProperty("description").GetString() != "Unknown GoSub label 'worker'.")
    throw new Exception("AST MCP GoSub diagnostic mismatch: " + goSubValidation);
var staticArraySource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "static-array.xps"));
var staticArrayValidation = await CallAsync(new {jsonrpc="2.0",id=42,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=staticArraySource,filename="static-array.xps"}}});
if (staticArrayValidation.GetProperty("result").GetProperty("structuredContent").GetProperty("result").GetString() != "ok") throw new Exception("AST MCP rejected the Static array lifecycle fixture.");
var astDiagnostic=await CallAsync(new {jsonrpc="2.0",id=27,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source="Sub Main(\n    Print 1\nEnd Sub",filename="ast-error.xps"}}});
var astDiagnosticResult=astDiagnostic.GetProperty("result").GetProperty("structuredContent");
var astErrors=astDiagnosticResult.GetProperty("errors");
if (astDiagnosticResult.GetProperty("result").GetString()!="error" || astErrors.GetArrayLength()==0 || astErrors[0].GetProperty("file").GetString()!="ast-error.xps" || string.IsNullOrWhiteSpace(astErrors[0].GetProperty("diagnosticCode").GetString())) throw new Exception("AST MCP diagnostics lost the stable code or source filename.");
var astDiagnosticDebug=await CallAsync(new {jsonrpc="2.0",id=28,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source="Sub Main(\n    Print 1\nEnd Sub",filename="ast-error.xps",debug=true}}});
var astDebugError=astDiagnosticDebug.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (astDebugError.GetProperty("diagnosticCode").GetString()!=astErrors[0].GetProperty("diagnosticCode").GetString() || astDebugError.GetProperty("line").GetInt32()!=astErrors[0].GetProperty("line").GetInt32() || astDebugError.GetProperty("position").GetInt32()!=astErrors[0].GetProperty("position").GetInt32()) throw new Exception("AST MCP debug mode changed source diagnostic identity.");
var astInternalFailureSource="Sub Main()\n    Print missingValue\nEnd Sub";
var astInternalFailureDebug=await CallAsync(new {jsonrpc="2.0",id=280,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=astInternalFailureSource,filename="ast-internal-error.xps",debug=true}}});
var astInternalFailure=astInternalFailureDebug.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
var astInternalDetails=astInternalFailure.GetProperty("properties").EnumerateArray().Single(property=>property.GetProperty("name").GetString()=="debugDetails").GetProperty("value").GetString();
var astInternalFailureNormal=await CallAsync(new {jsonrpc="2.0",id=281,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=astInternalFailureSource,filename="ast-internal-error.xps"}}});
var astNormalProperties=astInternalFailureNormal.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0].GetProperty("properties");
if (astInternalFailure.GetProperty("diagnosticCode").GetString()!="XPS2008" || string.IsNullOrWhiteSpace(astInternalDetails) || !astInternalDetails.Contains("CompilerException",StringComparison.Ordinal) || !astInternalDetails.Contains("Undefined variable 'missingValue'",StringComparison.Ordinal) || astNormalProperties.ValueKind!=JsonValueKind.Null && astNormalProperties.EnumerateArray().Any(property=>property.GetProperty("name").GetString()=="debugDetails")) throw new Exception("AST MCP debug mode must include the compiler exception while normal mode keeps it private.");
var astSemanticDiagnostic=await CallAsync(new {jsonrpc="2.0",id=29,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source="Sub Main()\n    Print missingValue\nEnd Sub",filename="ast-semantic-error.xps"}}});
var astSemanticError=astSemanticDiagnostic.GetProperty("result").GetProperty("structuredContent").GetProperty("errors")[0];
if (astSemanticError.GetProperty("diagnosticCode").GetString()!="XPS2008" || astSemanticError.GetProperty("category").GetString()!="symbol-resolution" || astSemanticError.GetProperty("file").GetString()!="ast-semantic-error.xps" || astSemanticError.GetProperty("line").GetInt32()!=2 || astSemanticError.GetProperty("position").GetInt32()!=11 || astSemanticError.GetProperty("endColumn").GetInt32()<=astSemanticError.GetProperty("position").GetInt32()) throw new Exception("AST MCP semantic diagnostics lost source mapping.");
var astParityRoot=Path.Combine(probeRoot,"ast-parity");
Directory.CreateDirectory(astParityRoot);
try
{
    var astParitySource=Path.Combine(astParityRoot,"ast-error.xps");
    await File.WriteAllTextAsync(astParitySource,"Sub Main(\n    Print 1\nEnd Sub");
    var astCli=new ProcessStartInfo("dotnet"){RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false,WorkingDirectory=repo};
    foreach(var arg in new[]{compiler,"ast-compile",astParitySource,"-o",Path.Combine(astParityRoot,"output")}) astCli.ArgumentList.Add(arg);
    using var astProcess=Process.Start(astCli) ?? throw new Exception("Could not start AST CLI parity process.");
    var astCliErrorTask = astProcess.StandardError.ReadToEndAsync();
    var astCliOutputTask = astProcess.StandardOutput.ReadToEndAsync();
    await Task.WhenAll(astCliErrorTask, astCliOutputTask, astProcess.WaitForExitAsync());
    var astCliError = await astCliErrorTask;
    if(astProcess.ExitCode!=2 || !astCliError.Contains("ast-error.xps:3:8: XPS1012:",StringComparison.Ordinal)) throw new Exception("AST CLI diagnostic parity fixture did not preserve its mapped identity.");
    var mcpDiagnostic=astErrors[0];
    if(mcpDiagnostic.GetProperty("diagnosticCode").GetString()!="XPS1012" || mcpDiagnostic.GetProperty("line").GetInt32()!=3 || mcpDiagnostic.GetProperty("position").GetInt32()!=8) throw new Exception("AST MCP diagnostic identity does not match AST CLI.");
}
finally { try { Directory.Delete(astParityRoot,true); } catch { } }
var callbackAritySource = await File.ReadAllTextAsync(Path.Combine(repo, "tests", "ast-compile-probe", "ai-tool-callback-arity-error-next.xps"));
var callbackArityMcpResponse = await CallAsync(new
{
    jsonrpc = "2.0", id = "ai-tool-callback-arity", method = "tools/call",
    @params = new { name = "xpscript_ast_validate", arguments = new { source = callbackAritySource, filename = "ai-tool-callback-arity-error-next.xps" } }
});
var callbackArityMcpResult = callbackArityMcpResponse.GetProperty("result").GetProperty("structuredContent");
var callbackArityMcpDiagnostic = callbackArityMcpResult.GetProperty("errors")[0];
if (callbackArityMcpResult.GetProperty("result").GetString() != "error" || callbackArityMcpDiagnostic.GetProperty("diagnosticCode").GetString() != "XPS2012")
    throw new Exception("AST MCP did not retain the XPAITool callback arity diagnostic.");
var callbackArityCli = new ProcessStartInfo("dotnet")
{
    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
    UseShellExecute = false, WorkingDirectory = repo
};
foreach (var argument in new[] { compiler, "validate", "--stdin", "--filename", "ai-tool-callback-arity-error-next.xps", "--result-format", "json" })
    callbackArityCli.ArgumentList.Add(argument);
using (var callbackArityProcess = Process.Start(callbackArityCli) ?? throw new Exception("Could not start callback arity CLI validation."))
{
    var stdoutTask = callbackArityProcess.StandardOutput.ReadToEndAsync();
    var stderrTask = callbackArityProcess.StandardError.ReadToEndAsync();
    await callbackArityProcess.StandardInput.WriteAsync(callbackAritySource);
    callbackArityProcess.StandardInput.Close();
    try { await callbackArityProcess.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
    catch (TimeoutException)
    {
        callbackArityProcess.Kill(entireProcessTree: true);
        throw new Exception("Callback arity CLI validation exceeded 30 seconds.");
    }
    await Task.WhenAll(stdoutTask, stderrTask);
    using var callbackArityDocument = JsonDocument.Parse(await stdoutTask);
    var callbackArityCliResult = callbackArityDocument.RootElement;
    var callbackArityCliDiagnostic = callbackArityCliResult.GetProperty("errors")[0];
    if (callbackArityProcess.ExitCode == 0 || callbackArityCliResult.GetProperty("result").GetString() != "error" ||
        DiagnosticIdentity(callbackArityCliDiagnostic) != DiagnosticIdentity(callbackArityMcpDiagnostic))
        throw new Exception($"CLI/MCP callback arity diagnostic differs. CLI={callbackArityCliResult} MCP={callbackArityMcpResult}");
}
Mark("cli-mcp-ai-tool-callback-arity-diagnostic-ok");
foreach (var (fixture, code, line, column) in new[]
{
    ("compound-invalid-string-numeric.xps", "XPS1004", 4, 10),
    ("general-dim-empty-declaration-error.xps", "XPS1005", 2, 26),
    ("multiline-string-unterminated-error.xps", "XPS1012", 3, 12),
    ("xml-element-missing-constructor-argument-error.xps", "XPS1008", 2, 24),
    ("xml-node-constructor-error.xps", "XPS1009", 2, 21),
    ("xml-node-constructor-with-http-error.xps", "XPS1009", 3, 21),
    ("compound-invalid-target-error.xps", "XPS1004", 3, 15),
    ("preprocessor-column-seek-error.xps", "XPS2008", 2, 11),
    ("preprocessor-column-print-error.xps", "XPS2008", 3, 15),
    ("preprocessor-column-get-error.xps", "XPS2008", 3, 10),
    ("preprocessor-column-lock-error.xps", "XPS2008", 2, 11),
    ("preprocessor-column-unlock-error.xps", "XPS2008", 2, 13),
    ("preprocessor-column-kill-error.xps", "XPS2008", 2, 10),
    ("preprocessor-column-input-error.xps", "XPS2008", 3, 18),
    ("preprocessor-column-redim-error.xps", "XPS2008", 3, 18),
    ("preprocessor-span-option-base-error.xps", "XPS2008", 3, 11)
})
{
    var fixturePath = fixture is "compound-invalid-string-numeric.xps" or "general-dim-empty-declaration-error.xps" or "multiline-string-unterminated-error.xps" or "xml-element-missing-constructor-argument-error.xps" or "xml-node-constructor-error.xps" or "xml-node-constructor-with-http-error.xps"
        ? Path.Combine(repo, "samples", fixture)
        : Path.Combine(repo, "tests", "ast-compile-probe", fixture);
    var source = await File.ReadAllTextAsync(fixturePath);
    var mcpResponse = await CallAsync(new
    {
        jsonrpc = "2.0", id = "source-diagnostic-" + fixture, method = "tools/call",
        @params = new { name = "xpscript_ast_validate", arguments = new { source, filename = fixture } }
    });
    if (!mcpResponse.TryGetProperty("result", out var mcpToolResult) ||
        !mcpToolResult.TryGetProperty("structuredContent", out var mcpStructured) ||
        !mcpStructured.TryGetProperty("errors", out var mcpErrors) || mcpErrors.GetArrayLength() == 0)
        throw new Exception($"MCP validation did not return a structured diagnostic for {fixture}: {mcpResponse}");
    var mcpDiagnostic = mcpErrors[0];
    var cliPsi = new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        UseShellExecute = false, WorkingDirectory = repo
    };
    foreach (var argument in new[] { compiler, "validate", "--stdin", "--filename", fixture, "--result-format", "json" })
        cliPsi.ArgumentList.Add(argument);
    using var cliProcess = Process.Start(cliPsi) ?? throw new Exception($"Could not start CLI validation for {fixture}.");
    var stdoutTask = cliProcess.StandardOutput.ReadToEndAsync();
    var stderrTask = cliProcess.StandardError.ReadToEndAsync();
    await cliProcess.StandardInput.WriteAsync(source);
    cliProcess.StandardInput.Close();
    try { await cliProcess.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
    catch (TimeoutException)
    {
        cliProcess.Kill(entireProcessTree: true);
        throw new Exception($"CLI validation exceeded 30 seconds for {fixture}.");
    }
    await Task.WhenAll(stdoutTask, stderrTask);
    using var cliDocument = JsonDocument.Parse(await stdoutTask);
    var cliResult = cliDocument.RootElement;
    var cliDiagnostic = cliResult.GetProperty("errors")[0];
    if (cliProcess.ExitCode == 0 || DiagnosticIdentity(cliDiagnostic) != DiagnosticIdentity(mcpDiagnostic) ||
        mcpDiagnostic.GetProperty("diagnosticCode").GetString() != code ||
        mcpDiagnostic.GetProperty("line").GetInt32() != line || mcpDiagnostic.GetProperty("position").GetInt32() != column)
        throw new Exception($"CLI/MCP diagnostic differs or lost source span for {fixture}. CLI={cliResult} MCP={mcpDiagnostic}");
}
Mark("cli-mcp-file-statement-diagnostics-ok");
const string diagnosticSource = "Sub Main()\n    Print missingValue\nEnd Sub";
async Task<JsonElement> ValidateMcpAsync(int id, bool debug)
{
    var validation=await CallAsync(new {jsonrpc="2.0",id,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=diagnosticSource,filename="agent.xps",debug}}});
    var toolResult=validation.GetProperty("result");
    if (!toolResult.GetProperty("isError").GetBoolean()) throw new Exception("Compiler validation failures must be reported as MCP tool errors.");
    var value=toolResult.GetProperty("structuredContent");
    if (value.GetProperty("result").GetString() != "error") throw new Exception("Expected compiler validation error result.");
    return value.Clone();
}
var structured=await ValidateMcpAsync(3,false);
var diagnostics=structured.GetProperty("errors").EnumerateArray().ToArray();
if (diagnostics.Length == 0) throw new Exception("Expected at least one structured compiler diagnostic.");
if (diagnostics.Any(x=>!x.TryGetProperty("diagnosticCode",out var code) || string.IsNullOrWhiteSpace(code.GetString()))) throw new Exception("MCP validation returned a diagnostic without a stable diagnostic code.");
if (diagnostics.Any(x=>x.TryGetProperty("file",out var file) && file.GetString()!="agent.xps")) throw new Exception("MCP validation did not preserve the virtual filename.");
var structuredDebug=await ValidateMcpAsync(30,true);

static string DiagnosticIdentity(JsonElement diagnostic) => string.Join("|",
    diagnostic.TryGetProperty("diagnosticCode",out var code)?code.GetString():"",
    diagnostic.TryGetProperty("file",out var file)?file.GetString():"",
    diagnostic.TryGetProperty("line",out var line)?line.GetInt32():0,
    diagnostic.TryGetProperty("position",out var position)?position.GetInt32():0,
    diagnostic.TryGetProperty("endLine",out var endLine)?endLine.GetInt32():0,
    diagnostic.TryGetProperty("endColumn",out var endColumn)?endColumn.GetInt32():0,
    diagnostic.TryGetProperty("description",out var description)?description.GetString():"");
var mcpNormalIdentity=DiagnosticIdentity(structured.GetProperty("errors")[0]);
var mcpDebugIdentity=DiagnosticIdentity(structuredDebug.GetProperty("errors")[0]);
if (mcpNormalIdentity != mcpDebugIdentity) throw new Exception($"MCP debug changed source diagnostic identity. normal={mcpNormalIdentity} debug={mcpDebugIdentity}");

var cliRoot=Path.Combine(probeRoot,"mcp-parity");
Directory.CreateDirectory(cliRoot);
var cliSource=Path.Combine(cliRoot,"agent.xps");
await File.WriteAllTextAsync(cliSource,diagnosticSource);
async Task<JsonElement> CompileCliAsync(bool debug)
{
    var cliPsi=new ProcessStartInfo("dotnet"){RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false,WorkingDirectory=repo};
    foreach(var arg in new[]{compiler,"compile",cliSource,"--result-format","json"}) cliPsi.ArgumentList.Add(arg);
    if(debug) cliPsi.ArgumentList.Add("--debug");
    using var cli=Process.Start(cliPsi) ?? throw new Exception("Could not start CLI compiler.");
    // Drain both redirected pipes concurrently. Reading stdout to completion
    // before stderr can deadlock when the compiler emits enough diagnostics
    // to fill stderr's OS pipe buffer.
    var stdoutTask = cli.StandardOutput.ReadToEndAsync();
    var stderrTask = cli.StandardError.ReadToEndAsync();
    await Task.WhenAll(stdoutTask, stderrTask, cli.WaitForExitAsync());
    var stdout = await stdoutTask;
    var stderr = await stderrTask;
    if(cli.ExitCode==0) throw new Exception("Expected CLI compilation to fail for parity fixture.");
    try { using var doc=JsonDocument.Parse(stdout); return doc.RootElement.Clone(); }
    catch(Exception ex) { throw new Exception("CLI did not return JSON diagnostics. stdout="+stdout+" stderr="+stderr,ex); }
}
try
{
    var cliNormal=await CompileCliAsync(false);
    var cliDebug=await CompileCliAsync(true);
    var cliNormalIdentity=DiagnosticIdentity(cliNormal.GetProperty("errors")[0]);
    var cliDebugIdentity=DiagnosticIdentity(cliDebug.GetProperty("errors")[0]);
    if(cliNormalIdentity != cliDebugIdentity) throw new Exception($"CLI debug changed source diagnostic identity. normal={cliNormalIdentity} debug={cliDebugIdentity}");
    if(cliNormalIdentity != mcpNormalIdentity) throw new Exception($"CLI/MCP diagnostic mismatch. cli={cliNormalIdentity} mcp={mcpNormalIdentity}");
}
finally { try { Directory.Delete(cliRoot,true); } catch { } }
var nonzeroRedimSource=await File.ReadAllTextAsync(Path.Combine(repo,"tests","ast-compile-probe","redim-nonzero-error.xps"));
var nonzeroRedimValidation=await CallAsync(new {jsonrpc="2.0",id=43,method="tools/call",@params=new{name="xpscript_ast_validate",arguments=new{source=nonzeroRedimSource,filename="redim-nonzero-error.xps"}}});
var nonzeroRedimResult=nonzeroRedimValidation.GetProperty("result");
if (nonzeroRedimResult.GetProperty("isError").GetBoolean() || nonzeroRedimResult.GetProperty("structuredContent").GetProperty("result").GetString() != "ok")
    throw new Exception("AST MCP rejected implemented dynamic non-zero ReDim bounds.");
await RunFocusedDiagnosticProbeAsync(repo, compiler, "date-comparison-invalid-next", "XPS1007", 4, 26);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "notes-view-renamed-method-error", "XPS2009", 4, 15);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "notes-document-collection-index-error", "XPS2009", 3, 11);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "notes-document-collection-lbound-error", "XPS2009", 3, 11);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "notes-document-collection-ubound-error", "XPS2009", 3, 11);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "notes-document-collection-get-error", "XPS2009", 3, 16);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "notes-document-collection-get-note-id-string-error", "XPS2009", 3, 16);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "notes-local-initializer-type-error", "XPS2001", 3, 29);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "deftype-invalid-range", "XPS1012", 1, 8);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "deftype-local-mismatch", "XPS2001", 5, 14);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "deftype-function-result-mismatch", "XPS2001", 4, 14);
await RunFocusedDiagnosticProbeAsync(repo, compiler, "deftype-class-function-result-mismatch", "XPS2001", 5, 18);
await RunFocusedRuntimeProbeAsync(repo, compiler, "notes-const-ast", ["NOTES_CONST_AST_OK"]);
await RunFocusedRuntimeProbeAsync(repo, compiler, "notes-view-renamed-method-text", ["NOTES_REMOVED_METHOD_TEXT_OK"]);
await RunFocusedRuntimeProbeAsync(repo, compiler, "notes-document-collection-removed-text", ["docs(1)", "docs.Get(1)", "docs.GetNoteIdString(1)", "LBound(docs)", "UBound(docs, 1)", "NOTES_COLLECTION_TEXT_OK"]);
await RunFocusedRuntimeProbeAsync(repo, compiler, "database-attachments-next", ["DATABASE_ATTACHMENTS_OK"]);
var tool = list.GetProperty("result").GetProperty("tools").EnumerateArray().Single(x=>x.GetProperty("name").GetString()=="xpscript_ast_validate");
var properties = tool.GetProperty("inputSchema").GetProperty("properties");
if (!properties.TryGetProperty("debug", out var debugProperty) || debugProperty.GetProperty("type").GetString()!="boolean") throw new Exception("MCP validate must expose boolean debug mode.");
p.StandardInput.Close(); if(!p.WaitForExit(5000)){p.Kill(true);throw new Exception("MCP server did not stop after stdin closed.");}
var serverStderr = await serverStderrTask;
if(p.ExitCode!=0) throw new Exception("MCP server exit code "+p.ExitCode+": "+serverStderr);
Console.WriteLine("MCP protocol probe passed.");
