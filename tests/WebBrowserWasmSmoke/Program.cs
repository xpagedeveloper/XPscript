using System.Diagnostics;
using XPScript.Web.Compiler;
using XPScript.Web.Runtime;

var tempRoot = Environment.GetEnvironmentVariable("XPSCRIPT_TEMP_ROOT");
var root = Path.Combine(string.IsNullOrWhiteSpace(tempRoot) ? Path.GetTempPath() : tempRoot,
    "xps-browser-wasm-smoke-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    Console.WriteLine($"WASM_SMOKE_HOST_RUNTIME={Environment.Version}");
    Console.WriteLine("WASM_BRIDGE_INSTALLER_REGRESSION=begin");
    const string bridgeSource = "Sub Main()\n    Dim http As New XPHttpClient\nEnd Sub\n";
    var bridgeTemp = Path.Combine(root, "bridge.xps");
    await File.WriteAllTextAsync(bridgeTemp, bridgeSource);
    var bridgeGenerated = await XPScript.Compiler.AstCompiler.GenerateRestrictedSourceAsync(
        bridgeSource, bridgeTemp, Path.Combine(root, "bridge-ast"),
        XPScript.Compiler.CompilerDriver.CurrentRuntimeIdentifier(), [root]);
    var installedBridge = BrowserWasmServerBridgeTransportInstaller.TransformGenerated(bridgeGenerated);
    if (!installedBridge.Contains("XPScriptBrowserServerBridgeTransport.Send(method, url, bodyValue, _headers)", StringComparison.Ordinal))
        throw new Exception("Browser WASM bridge transport was not installed into generated HttpClient runtime.");
    Console.WriteLine("WASM_BRIDGE_INSTALLER_REGRESSION=passed");
    Directory.CreateDirectory(Path.Combine(root, "assets"));
    File.Copy(Path.GetFullPath(Path.Combine("samples", "assets", "test-application-icon.ico")),
        Path.Combine(root, "assets", "test-application-icon.ico"));
    var sourcePath = Path.Combine(root, "app.xps");
    await File.WriteAllTextAsync(sourcePath, """
[Platform:browser-wasm]
Application.Title = "Browser icon smoke"
Application.Icon = "assets/test-application-icon.ico"

[ServerSide]
Function ServerTransform(value As String) As String
    ServerTransform = UCase(value) & "-SERVER"
End Function

Sub NameChanged(evt As Variant, context As String)
    Print "NAME-EVENT=" & evt.EventType & ":" & context
End Sub

Sub SaveClicked(evt As Variant, context As String, mode As Integer)
    Print "SAVE-EVENT=" & evt.EventType & ":" & context & ":" & CStr(mode)
End Sub

Sub Main()
    Print ServerTransform("wasm")
    Dim http As New XPHttpClient
    Call http.SetBearerToken("browser-wasm-smoke-token")
    Dim bridgeResponse As XPHttpResponse
    Set bridgeResponse = http.Get("__xpscript_bridge/capability")
    Call http.Dispose()
    Dim form As New UIForm("Browser Smoke")
    Call form.AddTextField("name", "Name")
    Call form.SetOnChangeCallback("name", "NameChanged", "browser")
    Call form.AddButtonCallback("save", "Save", "SaveClicked", "browser", 2)
    Call form.AddTab("details", "Details")
    Dim grid As Variant
    Set grid = form.AddGrid("detailsGrid", 2)
    Call grid.SetTab("details")
    Call form.Navigate("page2")
    Call form.ShowDialog()
    Call form.Hide()
End Sub
""");

    var wasmSource = await File.ReadAllTextAsync(sourcePath);
    var wasmSyntax = new XPScript.Compiler.Syntax.DeclarationParser(wasmSource).ParseCompilationUnit();
    var parser = XpsWebSourceTransforms.ParseRouteMetadata(wasmSource, wasmSyntax);
    if (!string.Equals(parser.Platform, "browser-wasm", StringComparison.Ordinal)) throw new Exception("Platform metadata was not detected.");

    var resolver = new XpsWebPathResolver(root);
    var asset = resolver.Resolve("/app.xps/_framework/dotnet.js");
    if (!asset.Found || asset.RouteFunction != XpsWebPathResolver.BrowserWasmAssetRoute) throw new Exception("WASM asset route was not resolved.");
    var mainAsset = resolver.Resolve("/app.xps/main.js");
    if (!mainAsset.Found || mainAsset.RouteFunction != XpsWebPathResolver.BrowserWasmAssetRoute) throw new Exception("WASM main.js route was not resolved.");

    var compiler = new XpsWebCompiler();
    Console.WriteLine("WASM_ARCHIVE_DOWNLOAD=begin");
    var serverArchivePath = Path.Combine(root, "server-archive.xps");
    await File.WriteAllTextAsync(serverArchivePath, """
[Platform:browser-wasm]

[Anonymous]
[ServerSide]
Sub DownloadArchive()
    Dim archive As New Archive()
    archive.Create("zip")
    archive.AddText("payload.txt", "server")
    Dim data As Variant
    data = archive.ToBytes()
    Call archive.SendToBrowser("server.zip")
End Sub

Sub Main()
    DownloadArchive()
End Sub
""");
    await using (var archiveUnit = await compiler.CompileAsync(serverArchivePath, root))
    {
        if (!archiveUnit.Routes.ContainsKey(XpsWebPathResolver.BrowserWasmAssetRoute))
            throw new Exception("[ServerSide] Archive browser-WASM compile did not produce the WASM route.");

        var archiveSource = await File.ReadAllTextAsync(serverArchivePath);
        var compilerIdentity = typeof(XpsWebCompiler).Assembly.ManifestModule.ModuleVersionId.ToString("N");
        var archiveTargetFramework = Environment.GetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK") is { Length: > 0 } configuredArchiveTargetFramework
            ? configuredArchiveTargetFramework
            : "net10.0";
        var sourceHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(archiveSource + "\0" + compilerIdentity + "\0" + "4" + "\0" + archiveTargetFramework)));
        var procedureId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(sourceHash + "\0" + "DOWNLOADARCHIVE"))).ToLowerInvariant()[..32];
        var archiveSession = new SmokeSession();
        var archiveServer = Server(root);
        var archiveHeaders = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["X-XPS-WASM-Bridge"] = new[] { "1" },
            ["Sec-Fetch-Site"] = new[] { "same-origin" },
            ["Origin"] = new[] { "http://localhost" }
        };
        var archiveCapabilityResponse = new XpsWebResponse();
        await archiveUnit.InvokeAsync(XpsWebPathResolver.BrowserWasmAssetRoute, new XpsWebContext(
            BridgeRequest("/server-archive.xps/__xpscript_bridge/capability", archiveHeaders),
            archiveCapabilityResponse, archiveServer, new XpsWebPrincipal(false), new SmokeApplicationState(), archiveSession));
        if (archiveCapabilityResponse.StatusCode != 200)
            throw new Exception($"Archive browser download could not acquire a bridge capability: HTTP {archiveCapabilityResponse.StatusCode}.");
        using var archiveCapabilityDocument = System.Text.Json.JsonDocument.Parse(archiveCapabilityResponse.Body);
        var archiveCapability = archiveCapabilityDocument.RootElement.GetProperty("capability").GetString()
            ?? throw new Exception("Archive browser download received an empty bridge capability.");
        archiveHeaders["X-XPS-WASM-Capability"] = new[] { archiveCapability };
        var archiveCsrfContext = new XpsWebContext(
            BridgeRequest("/server-archive.xps/__xpscript_bridge", archiveHeaders),
            new XpsWebResponse(), archiveServer, new XpsWebPrincipal(false), new SmokeApplicationState(), archiveSession);
        archiveHeaders[XpsWebSecurity.CsrfHeaderName] = new[] { XpsWebSecurity.IssueCsrfToken(archiveCsrfContext) };

        var archiveDownloadResponse = new XpsWebResponse();
        var previousConsoleErrors = Environment.GetEnvironmentVariable("XPSCRIPT_WEB_CONSOLE_ERRORS");
        Environment.SetEnvironmentVariable("XPSCRIPT_WEB_CONSOLE_ERRORS", "1");
        try
        {
            await archiveUnit.InvokeAsync(XpsWebPathResolver.BrowserWasmAssetRoute, new XpsWebContext(
                BridgePostRequest("/server-archive.xps/__xpscript_bridge", archiveHeaders, procedureId),
                archiveDownloadResponse, archiveServer, new XpsWebPrincipal(false), new SmokeApplicationState(), archiveSession));
        }
        finally { Environment.SetEnvironmentVariable("XPSCRIPT_WEB_CONSOLE_ERRORS", previousConsoleErrors); }
        if (archiveDownloadResponse.StatusCode != 200)
            throw new Exception($"Archive browser download returned HTTP {archiveDownloadResponse.StatusCode}, body '{System.Text.Encoding.UTF8.GetString(archiveDownloadResponse.Body.Span)}'.");
        if (!string.Equals(archiveDownloadResponse.ContentType, "application/json; charset=utf-8", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Archive browser download bridge did not return a JSON envelope.");
        using var downloadDocument = System.Text.Json.JsonDocument.Parse(archiveDownloadResponse.Body);
        var download = downloadDocument.RootElement.GetProperty("download");
        if (!download.GetProperty("contentType").GetString()!.Equals("application/zip", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Archive browser download did not preserve application/zip.");
        if (!download.GetProperty("contentDisposition").GetString()!.Contains("server.zip", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Archive browser download did not preserve the download filename.");
        var archiveBytes = Convert.FromBase64String(download.GetProperty("base64").GetString()!);
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(archiveBytes));
        var payload = archive.GetEntry("payload.txt") ?? throw new Exception("Archive browser download omitted payload.txt.");
        using var payloadReader = new StreamReader(payload.Open());
        if (await payloadReader.ReadToEndAsync() != "server")
            throw new Exception("Archive browser download changed the payload.");
        var browserModulePath = Directory.EnumerateFiles(Path.Combine(root, ".xpscript-cache", "wasm-bridge"), "xpscript-browser.js", SearchOption.AllDirectories)
            .FirstOrDefault();
        if (browserModulePath is null)
            throw new Exception("Archive browser download did not produce the browser bridge module.");
        var browserModuleText = await File.ReadAllTextAsync(browserModulePath);
        foreach (var marker in new[] { "download.base64", "new Blob([bytes]", "anchor.download = fileName" })
            if (!browserModuleText.Contains(marker, StringComparison.Ordinal))
                throw new Exception($"Archive browser download bridge is missing '{marker}'.");
    }
    Console.WriteLine("WASM_ARCHIVE_DOWNLOAD=passed");

    await using var unit = await compiler.CompileAsync(sourcePath, root);
    if (!unit.Routes.ContainsKey("Index") || !unit.Routes.ContainsKey(XpsWebPathResolver.BrowserWasmAssetRoute)) throw new Exception("Synthetic WASM routes are missing.");

    var companion = Directory.EnumerateFiles(Path.Combine(root, ".xpscript-cache", "wasm-bridge"), "XPScript.BrowserServer.dll", SearchOption.AllDirectories).FirstOrDefault();
    if (companion is null) throw new Exception("[ServerSide] browser-WASM compile did not produce a server companion assembly.");

    var compilerAssembly = typeof(XPScript.Compiler.AstCompiler).Assembly;
    var nativeHttpRuntimeType = compilerAssembly.GetType("XPScript.Compiler.NativeHttpRuntimeSource", throwOnError: true)!;
    var nativeHttpRuntime = (string?)nativeHttpRuntimeType.GetField(
        "Code",
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetRawConstantValue();
    if (string.IsNullOrEmpty(nativeHttpRuntime))
        throw new Exception("Browser-WASM security test could not inspect the compiler HTTP runtime source.");
    if (!nativeHttpRuntime.Contains("AllowAutoRedirect = false", StringComparison.Ordinal))
        throw new Exception("Browser-WASM HTTP runtime permits automatic redirects that could forward credentials to an unintended origin.");
    if (!nativeHttpRuntime.Contains("UseCookies = false", StringComparison.Ordinal))
        throw new Exception("Browser-WASM HTTP runtime unexpectedly enables the native cookie container.");
    if (!nativeHttpRuntime.Contains("AllowAutoRedirect = false", StringComparison.Ordinal) ||
        !nativeHttpRuntime.Contains("UseCookies = false", StringComparison.Ordinal))
        throw new Exception("Browser-WASM HTTP credential isolation invariants are missing.");

    var correlationCookieName = XpsWebClientCorrelation.CookieNameFor("browser-wasm-cookie-smoke");
    var correlationValue = XpsWebClientCorrelation.GetOrCreate(new Dictionary<string, string>(), correlationCookieName, out var correlationCreated);
    if (!correlationCreated) throw new Exception("Browser-WASM cookie regression did not create a fresh correlation cookie.");
    foreach (var secure in new[] { false, true })
    {
        var cookieResponse = new XpsWebResponse();
        XpsWebClientCorrelation.SetCookie(cookieResponse, correlationCookieName, correlationValue, secure);
        if (!cookieResponse.Headers.TryGetValue("Set-Cookie", out var cookieValues) || cookieValues.Count != 1)
            throw new Exception("Browser-WASM correlation cookie was not emitted.");
        var cookie = cookieValues[0];
        if (!cookie.Contains("; HttpOnly", StringComparison.Ordinal) ||
            !cookie.Contains("; SameSite=Lax", StringComparison.Ordinal) ||
            !cookie.Contains("; Max-Age=2592000", StringComparison.Ordinal))
            throw new Exception("Browser-WASM correlation cookie is missing HttpOnly, SameSite=Lax or the 30-day lifetime.");
        if (secure != cookie.Contains("; Secure", StringComparison.Ordinal))
            throw new Exception("Browser-WASM correlation cookie Secure flag does not match HTTP/HTTPS transport.");
    }

    var noHeaderResponse = new XpsWebResponse();
    await unit.InvokeAsync(XpsWebPathResolver.BrowserWasmAssetRoute, new XpsWebContext(
        BridgeRequest("/app.xps/__xpscript_bridge/capability", new Dictionary<string, IReadOnlyList<string>>()),
        noHeaderResponse,
        Server(root),
        new XpsWebPrincipal(false),
        new SmokeApplicationState(),
        new SmokeSession()));
    if (noHeaderResponse.StatusCode != 403) throw new Exception("Server bridge capability endpoint accepted a request without the bridge header.");

    var bridgeHeaders = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["X-XPS-WASM-Bridge"] = new[] { "1" },
        ["Sec-Fetch-Site"] = new[] { "same-origin" },
        ["Origin"] = new[] { "http://localhost" }
    };
    var capabilityResponse = new XpsWebResponse();
    await unit.InvokeAsync(XpsWebPathResolver.BrowserWasmAssetRoute, new XpsWebContext(
        BridgeRequest("/app.xps/__xpscript_bridge/capability", bridgeHeaders),
        capabilityResponse,
        Server(root),
        new XpsWebPrincipal(false),
        new SmokeApplicationState(),
        new SmokeSession()));
    if (capabilityResponse.StatusCode != 200 || !capabilityResponse.Body.Contains("capability", StringComparison.Ordinal))
        throw new Exception("Server bridge capability endpoint did not issue a session-bound capability.");

    var authenticatedPath = Path.Combine(root, "authenticated.xps");
    await File.WriteAllTextAsync(authenticatedPath, """
[Platform:browser-wasm]

[Authenticated]
[ServerSide]
Function SecureServerValue() As String
    SecureServerValue = "secure"
End Function

Sub Main()
    Print SecureServerValue()
End Sub
""");
    await using (var authenticatedUnit = await compiler.CompileAsync(authenticatedPath, root))
    {
        if (!authenticatedUnit.Routes["Index"].Policy.AllowAnonymous ||
            !authenticatedUnit.Routes[XpsWebPathResolver.BrowserWasmAssetRoute].Policy.AllowAnonymous)
            throw new Exception("Browser-WASM shell or assets require authentication and would prevent login UI from loading.");

        var anonymousBridgeResponse = new XpsWebResponse();
        await authenticatedUnit.InvokeAsync(XpsWebPathResolver.BrowserWasmAssetRoute, new XpsWebContext(
            BridgeRequest("/authenticated.xps/__xpscript_bridge", new Dictionary<string, IReadOnlyList<string>>()),
            anonymousBridgeResponse,
            Server(root),
            new XpsWebPrincipal(false),
            new SmokeApplicationState(),
            new SmokeSession()));
        if (anonymousBridgeResponse.StatusCode != 403)
            throw new Exception("Authenticated Browser-WASM bridge accepted an anonymous request.");
    }

    var mixedPolicyPath = Path.Combine(root, "mixed-policy.xps");
    await File.WriteAllTextAsync(mixedPolicyPath, """
[Platform:browser-wasm]

[Anonymous]
[ServerSide]
Function Login() As String
    Login = "login"
End Function

[Authenticated]
[ServerSide]
Function PrivateRoute() As String
    PrivateRoute = "private"
End Function

Sub Main()
    Print Login()
End Sub
""");
    await using (var mixedPolicyUnit = await compiler.CompileAsync(mixedPolicyPath, root))
    {
        if (!mixedPolicyUnit.Routes["Index"].Policy.AllowAnonymous)
            throw new Exception("Mixed-policy Browser-WASM application did not keep its login-capable shell anonymous.");
    }

    var policyPath = Path.Combine(root, "bridge-policy.xps");
    await File.WriteAllTextAsync(policyPath, """
[Platform:browser-wasm]

[Anonymous]
[ServerSide]
Function PublicBridge() As String
    PublicBridge = "public"
End Function

[Authenticated]
[ServerSide]
Function AuthBridge() As String
    AuthBridge = "auth"
End Function

[Role:Admin]
[ServerSide]
Function AdminBridge() As String
    AdminBridge = "admin"
End Function

[Rule:CanRead]
[ServerSide]
Function RuleBridge() As String
    RuleBridge = "rule"
End Function

Sub Main()
    Print PublicBridge()
End Sub
""");
    await using (var policyUnit = await compiler.CompileAsync(policyPath, root))
    {
        var policyHeaders = new Dictionary<string, IReadOnlyList<string>>(bridgeHeaders, StringComparer.OrdinalIgnoreCase)
        {
            ["Authorization"] = new[] { "Bearer browser-wasm-policy-test" }
        };
        var policySession = new SmokeSession();
        var policyCapabilityResponse = new XpsWebResponse();
        await policyUnit.InvokeAsync(XpsWebPathResolver.BrowserWasmAssetRoute, new XpsWebContext(
            BridgeRequest("/bridge-policy.xps/__xpscript_bridge/capability", policyHeaders),
            policyCapabilityResponse, Server(root), new XpsWebPrincipal(false), new SmokeApplicationState(), policySession));
        if (policyCapabilityResponse.StatusCode != 200 ||
            !policyCapabilityResponse.Body.Contains("capability", StringComparison.Ordinal))
            throw new Exception($"Browser-WASM policy regression could not acquire a bridge capability: HTTP {policyCapabilityResponse.StatusCode}, body '{policyCapabilityResponse.Body}'.");

        using var capabilityDocument = System.Text.Json.JsonDocument.Parse(policyCapabilityResponse.Body);
        var capability = capabilityDocument.RootElement.GetProperty("capability").GetString()
            ?? throw new Exception("Browser-WASM policy regression received an empty bridge capability.");
        policyHeaders["X-XPS-WASM-Capability"] = new[] { capability };

        static string ProcedureId(string sourceIdentity, string procedureName)
        {
            var bytes = System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(sourceIdentity + "\0" + procedureName.ToUpperInvariant()));
            return Convert.ToHexString(bytes).ToLowerInvariant()[..32];
        }

        var policySource = await File.ReadAllTextAsync(policyPath);
        var compilerIdentity = typeof(XpsWebCompiler).Assembly.ManifestModule.ModuleVersionId.ToString("N");
        var targetFramework = Environment.GetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK") is { Length: > 0 } configuredTargetFramework
            ? configuredTargetFramework
            : "net10.0";
        var sourceHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(policySource + "\0" + compilerIdentity + "\0" + "4" + "\0" + targetFramework)));

        async Task<(int StatusCode, string Body)> InvokePolicyAsync(string procedureName, XpsWebPrincipal principal)
        {
            var response = new XpsWebResponse();
            var previousConsoleErrors = Environment.GetEnvironmentVariable("XPSCRIPT_WEB_CONSOLE_ERRORS");
            Environment.SetEnvironmentVariable("XPSCRIPT_WEB_CONSOLE_ERRORS", "1");
            try
            {
                await policyUnit.InvokeAsync(XpsWebPathResolver.BrowserWasmAssetRoute, new XpsWebContext(
                    BridgePostRequest("/bridge-policy.xps/__xpscript_bridge", policyHeaders, ProcedureId(sourceHash, procedureName)),
                    response, Server(root), principal, new SmokeApplicationState(), policySession));
            }
            finally
            {
                Environment.SetEnvironmentVariable("XPSCRIPT_WEB_CONSOLE_ERRORS", previousConsoleErrors);
            }
            return (response.StatusCode, System.Text.Encoding.UTF8.GetString(response.Body.Span));
        }

        var publicResult = await InvokePolicyAsync("PublicBridge", new XpsWebPrincipal(false));
        if (publicResult.StatusCode != 200)
            throw new Exception($"Anonymous Browser-WASM server operation was not callable anonymously: HTTP {publicResult.StatusCode}, body '{publicResult.Body}'.");
        if ((await InvokePolicyAsync("AuthBridge", new XpsWebPrincipal(false))).StatusCode != 401)
            throw new Exception("Authenticated Browser-WASM server operation did not reject an anonymous principal with 401.");
        if ((await InvokePolicyAsync("AuthBridge", new XpsWebPrincipal(true, "user"))).StatusCode != 200)
            throw new Exception("Authenticated Browser-WASM server operation rejected an authenticated principal.");
        if ((await InvokePolicyAsync("AdminBridge", new XpsWebPrincipal(true, "user"))).StatusCode != 403)
            throw new Exception("Role-protected Browser-WASM server operation did not reject a principal without the required role.");
        if ((await InvokePolicyAsync("AdminBridge", new XpsWebPrincipal(true, "admin", roles: new[] { "Admin" }))).StatusCode != 200)
            throw new Exception("Role-protected Browser-WASM server operation rejected the required role.");
        if ((await InvokePolicyAsync("RuleBridge", new XpsWebPrincipal(true, "user"))).StatusCode != 403)
            throw new Exception("Rule-protected Browser-WASM server operation did not reject a principal without the required rule.");
        if ((await InvokePolicyAsync("RuleBridge", new XpsWebPrincipal(true, "reader", rules: new[] { "CanRead" }))).StatusCode != 200)
            throw new Exception("Rule-protected Browser-WASM server operation rejected the required rule.");
    }

    var imagePath = Path.Combine(root, "server-xpimage.xps");
    await File.WriteAllTextAsync(imagePath, """
[Platform:browser-wasm]

[ServerSide]
Function ImageOnServer() As Long
    Dim image As New XPImage(8, 8, "#336699")
    ImageOnServer = Len(image.ToBytes("png"))
End Function

Sub Main()
    Print ImageOnServer()
End Sub
""");
    await using (var imageUnit = await compiler.CompileAsync(imagePath, root))
    {
        if (!imageUnit.Routes.ContainsKey(XpsWebPathResolver.BrowserWasmAssetRoute))
            throw new Exception("[ServerSide] XPImage browser-WASM compile did not produce the WASM route.");
    }

    var unsafeImagePath = Path.Combine(root, "unsafe-xpimage.xps");
    await File.WriteAllTextAsync(unsafeImagePath, """
[Platform:browser-wasm]

Function ImageInBrowser() As Long
    Dim image As New XPImage(8, 8, "#336699")
    ImageInBrowser = Len(image.ToBytes("png"))
End Function

Sub Main()
    Print ImageInBrowser()
End Sub
""");
    try
    {
        await using var ignored = await compiler.CompileAsync(unsafeImagePath, root);
        throw new Exception("Unannotated XPImage browser-WASM code compiled without [ServerSide].");
    }
    catch (XpsWebCompilationException ex) when (ex.Message.Contains("not marked [ServerSide]", StringComparison.OrdinalIgnoreCase))
    {
        if (ex.DiagnosticCode != "XPS3002" || ex.Category != "execution-context")
            throw new Exception("XPImage missing [ServerSide] diagnostic was not structured as XPS3002.");
    }

    var unsafeArchivePath = Path.Combine(root, "unsafe-archive.xps");
    await File.WriteAllTextAsync(unsafeArchivePath, """
[Platform:browser-wasm]

Function ArchiveInBrowser() As Long
    Dim archive As New Archive()
    archive.Create("zip")
    ArchiveInBrowser = Len(archive.ToBytes())
End Function

Sub Main()
    Print ArchiveInBrowser()
End Sub
""");
    try
    {
        await using var ignored = await compiler.CompileAsync(unsafeArchivePath, root);
        throw new Exception("Unannotated Archive browser-WASM code compiled without [ServerSide].");
    }
    catch (XpsWebCompilationException ex) when (ex.Message.Contains("not marked [ServerSide]", StringComparison.OrdinalIgnoreCase))
    {
        if (ex.DiagnosticCode != "XPS3002" || ex.Category != "execution-context")
            throw new Exception("Archive missing [ServerSide] diagnostic was not structured as XPS3002.");
    }

    var cryptoPath = Path.Combine(root, "server-crypto.xps");
    await File.WriteAllTextAsync(cryptoPath, """
[Platform:browser-wasm]

[ServerSide]
Function EncryptOnServer(value As String, password As String) As String
    EncryptOnServer = Application.Crypto.Encrypt(value, password)
End Function

Sub Main()
    Print EncryptOnServer("secret", "password")
End Sub
""");
    await using (var cryptoUnit = await compiler.CompileAsync(cryptoPath, root))
    {
        if (!cryptoUnit.Routes.ContainsKey(XpsWebPathResolver.BrowserWasmAssetRoute))
            throw new Exception("[ServerSide] Application.Crypto browser-WASM compile did not produce the WASM route.");
    }

    var inertCryptoPath = Path.Combine(root, "inert-crypto.xps");
    await File.WriteAllTextAsync(inertCryptoPath, """
[Platform:browser-wasm]

Function BrowserOnly() As String
    ' Application.Crypto.Encrypt must not make this procedure server-side.
    BrowserOnly = "Application.Crypto.Encrypt is documentation text"
End Function

Sub Main()
    Print BrowserOnly()
End Sub
""");
    await using (var inertCryptoUnit = await compiler.CompileAsync(inertCryptoPath, root))
    {
        if (!inertCryptoUnit.Routes.ContainsKey(XpsWebPathResolver.BrowserWasmAssetRoute))
            throw new Exception("Application.Crypto text in comments/strings broke browser-WASM compilation.");
    }

    var unsafeCryptoPath = Path.Combine(root, "unsafe-crypto.xps");
    await File.WriteAllTextAsync(unsafeCryptoPath, """
[Platform:browser-wasm]

Function EncryptInBrowser(value As String, password As String) As String
    EncryptInBrowser = Application.Crypto.Encrypt(value, password)
End Function

Sub Main()
    Print EncryptInBrowser("secret", "password")
End Sub
""");
    try
    {
        await using var ignored = await compiler.CompileAsync(unsafeCryptoPath, root);
        throw new Exception("Unannotated Application.Crypto browser-WASM code compiled without [ServerSide].");
    }
    catch (XpsWebCompilationException ex) when (ex.Message.Contains("not marked [ServerSide]", StringComparison.OrdinalIgnoreCase))
    {
        if (ex.DiagnosticCode != "XPS3002" || ex.Category != "execution-context")
            throw new Exception("Application.Crypto missing [ServerSide] diagnostic was not structured as XPS3002.");
    }

    var unsafePath = Path.Combine(root, "unsafe-server.xps");
    await File.WriteAllTextAsync(unsafePath, """
[Platform:browser-wasm]

Function UnsafeDb() As Variant
    Dim db As New XPDBSQLite("unsafe.db")
    UnsafeDb = db.Query("SELECT 1")
End Function

Sub Main()
    Print "UNSAFE"
End Sub
""");
    try
    {
        await using var ignored = await compiler.CompileAsync(unsafePath, root);
        throw new Exception("Unannotated XPDB browser-WASM code compiled without [ServerSide].");
    }
    catch (XpsWebCompilationException ex) when (ex.Message.Contains("not marked [ServerSide]", StringComparison.OrdinalIgnoreCase))
    {
        if (ex.DiagnosticCode != "XPS3002" || ex.Category != "execution-context")
            throw new Exception("Missing [ServerSide] diagnostic was not structured as XPS3002.");
        if (!ex.Properties.TryGetValue("symbol", out var symbol) || symbol != "UnsafeDb")
            throw new Exception("Missing [ServerSide] diagnostic did not identify the offending procedure.");
        if (!ex.Properties.TryGetValue("target", out var target) || target != "browser-wasm")
            throw new Exception("Missing [ServerSide] diagnostic did not identify browser-wasm.");
        if (!ex.Properties.TryGetValue("currentContext", out var currentContext) || currentContext != "Client")
            throw new Exception("Missing [ServerSide] diagnostic did not identify the client context.");
        if (!ex.Properties.TryGetValue("requiredContext", out var requiredContext) || requiredContext != "ServerSide")
            throw new Exception("Missing [ServerSide] diagnostic did not identify the required context.");
    }

    var indexRequest = new XpsWebRequest(
        "GET", "/app.xps", "", "",
        new Dictionary<string, IReadOnlyList<string>>(), null, 0, ReadOnlyMemory<byte>.Empty,
        "localhost", "http", "127.0.0.1", "HTTP/1.1", new Dictionary<string, string>());
    var indexResponse = new XpsWebResponse();
    var indexContext = new XpsWebContext(
        indexRequest,
        indexResponse,
        new XpsServerInfo("browser-wasm-smoke", root, XpsWebHostingMode.Kestrel, DateTimeOffset.UtcNow, "test"),
        new XpsWebPrincipal(false),
        new SmokeApplicationState());
    await unit.InvokeAsync("Index", indexContext);
    if (indexResponse.StatusCode != 200 || indexResponse.Body.Length == 0)
        throw new Exception($"Synthetic browser-WASM index handler returned HTTP {indexResponse.StatusCode} with {indexResponse.Body.Length} bytes.");
    if (!indexResponse.Headers.TryGetValue("Content-Security-Policy", out var cspValues))
        throw new Exception("Browser-WASM index response did not contain a Content-Security-Policy header.");
    var scriptDirective = cspValues
        .SelectMany(value => value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .FirstOrDefault(value => value.StartsWith("script-src ", StringComparison.Ordinal));
    if (scriptDirective is null)
        throw new Exception("Browser-WASM Content-Security-Policy did not contain script-src.");
    var scriptSources = scriptDirective.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1).ToArray();
    if (!scriptSources.Contains("'wasm-unsafe-eval'", StringComparer.Ordinal))
        throw new Exception("Browser-WASM Content-Security-Policy did not permit WebAssembly compilation.");
    if (scriptSources.Contains("'unsafe-eval'", StringComparer.Ordinal))
        throw new Exception("Browser-WASM Content-Security-Policy permitted unrestricted JavaScript eval.");

    var request = new XpsWebRequest(
        "GET", "/app.xps/main.js", "", "",
        new Dictionary<string, IReadOnlyList<string>>(), null, 0, ReadOnlyMemory<byte>.Empty,
        "localhost", "http", "127.0.0.1", "HTTP/1.1", new Dictionary<string, string>());
    var response = new XpsWebResponse();
    var context = new XpsWebContext(
        request,
        response,
        new XpsServerInfo("browser-wasm-smoke", root, XpsWebHostingMode.Kestrel, DateTimeOffset.UtcNow, "test"),
        new XpsWebPrincipal(false),
        new SmokeApplicationState());
    await unit.InvokeAsync(XpsWebPathResolver.BrowserWasmAssetRoute, context);
    if (response.StatusCode != 200 || response.Body.Length == 0)
        throw new Exception($"Synthetic browser-WASM main.js handler returned HTTP {response.StatusCode} with {response.Body.Length} bytes.");

    var frameworkRequest = new XpsWebRequest(
        "GET", "/app.xps/_framework/dotnet.js", "", "",
        new Dictionary<string, IReadOnlyList<string>>(), null, 0, ReadOnlyMemory<byte>.Empty,
        "localhost", "http", "127.0.0.1", "HTTP/1.1", new Dictionary<string, string>());
    var frameworkResponse = new XpsWebResponse();
    var frameworkContext = new XpsWebContext(
        frameworkRequest,
        frameworkResponse,
        new XpsServerInfo("browser-wasm-smoke", root, XpsWebHostingMode.Kestrel, DateTimeOffset.UtcNow, "test"),
        new XpsWebPrincipal(false),
        new SmokeApplicationState());
    await unit.InvokeAsync(XpsWebPathResolver.BrowserWasmAssetRoute, frameworkContext);
    if (frameworkResponse.StatusCode != 200 || frameworkResponse.Body.Length == 0)
        throw new Exception($"Synthetic browser-WASM dotnet.js handler returned HTTP {frameworkResponse.StatusCode} with {frameworkResponse.Body.Length} bytes.");

    var cacheRoot = Path.Combine(root, ".xpscript-cache", "wasm-bridge");
    var appRoots = Directory.EnumerateFiles(cacheRoot, "index.html", SearchOption.AllDirectories)
        .Select(Path.GetDirectoryName)
        .Where(path => path is not null &&
            File.Exists(Path.Combine(path!, "main.js")) &&
            File.Exists(Path.Combine(path!, "xpscript-browser.js")) &&
            Directory.Exists(Path.Combine(path!, "_framework")))
        .Select(path => path!)
        .ToArray();
    var matchingRoots = new List<string>();
    foreach (var appRoot in appRoots)
    {
        var candidateBootstrap = await File.ReadAllTextAsync(Path.Combine(appRoot, "index.html"));
        Console.WriteLine($"[WASM smoke] cached app root: {appRoot}; base={ExtractBaseHref(candidateBootstrap)}");
        if (candidateBootstrap.Contains("<base href=\"/app.xps/\">", StringComparison.Ordinal))
            matchingRoots.Add(appRoot);
    }
    Console.WriteLine($"[WASM smoke] cache root: {cacheRoot}; index roots: {appRoots.Length}; matching app.xps roots: {matchingRoots.Count}");
    if (matchingRoots.Count != 1)
        throw new Exception($"Expected exactly one cached Browser-WASM application for app.xps, found {matchingRoots.Count}.");

    var frameworkRoot = matchingRoots[0];
    var dotnetJs = Directory.EnumerateFiles(Path.Combine(frameworkRoot, "_framework"), "dotnet.js", SearchOption.TopDirectoryOnly).FirstOrDefault();
    if (dotnetJs is null) throw new Exception("WASM publish output was not cached.");
    if (!File.Exists(Path.Combine(frameworkRoot, "index.html")) ||
        !File.Exists(Path.Combine(frameworkRoot, "main.js")) ||
        !File.Exists(Path.Combine(frameworkRoot, "xpscript-browser.js")))
        throw new Exception("Browser-WASM bootstrap assets are not colocated with the published _framework directory.");

    var bootstrap = await File.ReadAllTextAsync(Path.Combine(frameworkRoot, "index.html"));
    if (!bootstrap.Contains("<base href=\"/app.xps/\">", StringComparison.Ordinal))
        throw new Exception("Browser WASM bootstrap does not anchor relative assets to its owning .xps route.");

    var browserModule = await File.ReadAllTextAsync(Path.Combine(frameworkRoot, "xpscript-browser.js"));
    if (!File.Exists(Path.Combine(frameworkRoot, "assets", "test-application-icon.ico")))
        throw new Exception("Browser-WASM Application.Icon asset was not copied into the published app bundle.");
    if (!browserModule.Contains("link.href=icon", StringComparison.Ordinal))
        throw new Exception("Browser-WASM favicon module does not assign the configured Application.Icon.");
    if (!browserModule.Contains("url !== '__xpscript_bridge' && !url.startsWith('__xpscript_bridge/')", StringComparison.Ordinal) ||
        !browserModule.Contains("xhr.open(safeMethod, url, false)", StringComparison.Ordinal))
        throw new Exception("Browser-WASM server bridge no longer enforces a same-origin relative bridge URL.");
    foreach (var requiredMarker in new[]
    {
        "gridTemplateColumns", "form-select", "readOnly", "request.buttons", "xpscript:form-result",
        "multilistbox", "selectedOptions", "select.multiple", "field.placeholder", "field.regexPattern", "field.schemaValidationError", "aria-invalid", "xpscript-uiform-error", "_schema_error", "field.dateMinimum", "field.dateMaximum", "field.timeMinimum", "field.timeMaximum", "field.dateTimeMinimum", "field.dateTimeMaximum", "field.monthMinimum", "field.monthMaximum", "field.tooltip",
        "type === 'separator'", "type === 'spacer'", "export function stageRequestState", "export function consumeRequestState",
        "export function navigate", "export function applyApplicationMetadata", "export function setEventDispatcher",
        "dispatchUiEvent", "change:${field.name", "button:${definition.name", "xpscript:form-error", "mergeByName"
    })
    {
        if (!browserModule.Contains(requiredMarker, StringComparison.Ordinal))
            throw new Exception($"Browser UIForm renderer is missing parity marker '{requiredMarker}'.");
    }
    if (browserModule.Contains("eval(", StringComparison.Ordinal))
        throw new Exception("Browser UIForm module uses unrestricted JavaScript eval.");

    var mainModule = await File.ReadAllTextAsync(Path.Combine(frameworkRoot, "main.js"));
    foreach (var requiredImport in new[]
    {
        "stageRequestState", "consumeRequestState", "navigate", "applyApplicationMetadata", "renderForm",
        "setEventDispatcher", "getAssemblyExports", "XPScript.UI.Browser.dll", "BrowserFormHost.DispatchEvent"
    })
    {
        if (!mainModule.Contains(requiredImport, StringComparison.Ordinal))
            throw new Exception($"Browser WASM bootstrap did not register '{requiredImport}'.");
    }

    Console.WriteLine("browser-wasm smoke passed");
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    var project = Directory.Exists(root)
        ? Directory.EnumerateFiles(root, "BrowserApp.csproj", SearchOption.AllDirectories).FirstOrDefault()
        : null;
    if (project is not null)
    {
        Console.Error.WriteLine($"Diagnostic browser project: {project}");
        var diagnosticOutput = Path.Combine(Path.GetDirectoryName(project)!, "diagnostic-publish");
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = Path.GetDirectoryName(project)!,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var arg in new[] { "publish", project, "-c", "Release", "--no-restore", "--nologo", "-v:minimal", "-o", diagnosticOutput })
            psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi);
        if (process is not null)
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            try { await Task.WhenAll(stdout, stderr, process.WaitForExitAsync()).WaitAsync(TimeSpan.FromMinutes(2)); }
            catch (TimeoutException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                Console.Error.WriteLine("Diagnostic browser publish timed out.");
                throw new AggregateException(ex, new TimeoutException($"Diagnostic publish timed out for {project}."));
            }
            var diagnostic = await stdout + Environment.NewLine + await stderr;
            const int tailLength = 24000;
            if (diagnostic.Length > tailLength) diagnostic = diagnostic[^tailLength..];
            Console.Error.WriteLine("=== browser-wasm diagnostic publish tail ===");
            Console.Error.WriteLine(diagnostic);
            Console.Error.WriteLine($"=== diagnostic publish exit code: {process.ExitCode} ===");
        }
    }
    throw;
}
finally
{
    try { Directory.Delete(root, true); } catch { }
}

static string ExtractBaseHref(string html)
{
    const string marker = "<base href=\"";
    var start = html.IndexOf(marker, StringComparison.Ordinal);
    if (start < 0) return "<missing>";
    start += marker.Length;
    var end = html.IndexOf('"', start);
    return end < 0 ? "<unterminated>" : html[start..end];
}

static XpsWebRequest BridgeRequest(string path, IReadOnlyDictionary<string, IReadOnlyList<string>> headers) => new(
    "GET", path, "", "", headers, null, 0, ReadOnlyMemory<byte>.Empty,
    "localhost", "http", "127.0.0.1", "HTTP/1.1", new Dictionary<string, string>());

static XpsWebRequest BridgePostRequest(string path, IReadOnlyDictionary<string, IReadOnlyList<string>> headers, string procedureId) =>
    new("POST", path, "", "", headers, "application/json", null,
        System.Text.Encoding.UTF8.GetBytes($"{{\"procedure\":\"{procedureId}\",\"arguments\":[]}}"),
        "localhost", "http", "127.0.0.1", "HTTP/1.1", new Dictionary<string, string>());

static XpsServerInfo Server(string root) =>
    new("browser-wasm-server-side-smoke", root, XpsWebHostingMode.Kestrel, DateTimeOffset.UtcNow, "test");

sealed class SmokeApplicationState : IXpsApplicationState
{
    public int Count => 0;
    public IReadOnlyList<string> Keys => Array.Empty<string>();
    public object? Get(string name) => null;
    public void Set(string name, object? value) { }
    public bool Exists(string name) => false;
    public bool Remove(string name) => false;
    public bool Unset(string name) => false;
    public void Clear() { }
}

sealed class SmokeSession : IXpsSession
{
    private readonly Dictionary<string, object?> _state = new(StringComparer.OrdinalIgnoreCase);
    public string Id { get; private set; } = "wasm-server-side-smoke-session";
    public bool Started => true;
    public int Count => _state.Count;
    public IReadOnlyList<string> Keys => _state.Keys.ToArray();
    public bool IsAuthenticated => false;
    public string? UserId => null;
    public string? UserName => null;
    public IReadOnlyCollection<string> Rules => Array.Empty<string>();
    public string Start() => Id;
    public object? Get(string name) => _state.TryGetValue(name, out var value) ? value : null;
    public void Set(string name, object? value) => _state[name] = value;
    public bool Exists(string name) => _state.ContainsKey(name);
    public bool Remove(string name) => _state.Remove(name);
    public bool Unset(string name) => _state.Remove(name);
    public void Clear() => _state.Clear();
    public bool HasRule(string rule) => false;
    public void Authenticate(string? userId = null, string? userName = null, string? rules = null) { }
    public void SignOut() { }
    public string RotateId() => Id = Guid.NewGuid().ToString("N");
    public string RegenerateId() => RotateId();
    public void Abandon() => _state.Clear();
    public void Destroy() => _state.Clear();
}
