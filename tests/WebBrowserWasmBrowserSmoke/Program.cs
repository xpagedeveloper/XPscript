using System.Net;
using Microsoft.Playwright;
using XPScript.Web.Compiler;

var root = Path.Combine(Path.GetTempPath(), "xps-browser-wasm-browser-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var source = Path.Combine(root, "app.xps");
    await File.WriteAllTextAsync(source, """
[Platform:browser-wasm]

Sub Main()
    Dim book As New XPSpreadsheet()
    Call book.AddWorksheet("Browser")
    Dim workbookBytes As Variant
    workbookBytes = book.ToBytes()
    Call book.FromBytes(workbookBytes)
    If book.WorksheetCount <> 1 Then Error 5, "In-memory workbook round-trip failed"

    Dim fileError As String
    On Error Resume Next
    Call book.SaveAs("browser-file.xlsx")
    fileError = Error$
    On Error GoTo 0
    If fileError <> "XPSpreadsheet file operations are not available in browser-wasm." Then Error 5, "Unexpected spreadsheet result: " & fileError
    Print "WASM_SPREADSHEET_BOUNDARY_OK"

    Dim form As New UIForm("Browser interaction")
    form.Background = "#e8f0ff"
    Call ShowToast("WASM form ready", "Normal", "TopLeft", 30)
    Dim nameField As New UIText("name")
    nameField.Label = "Name"
    Call form.Add(nameField)
    Dim activity As New UIActivityIndicator("activity")
    activity.Label = "Loading"
    activity.IsRunning = True
    Call form.Add(activity)
    Dim markets As New UIMultiListBox("markets")
    markets.Label = "Markets"
    Call markets.AddOption("Sweden")
    Call markets.AddOption("Norway")
    Call markets.AddOption("Denmark")
    markets.OnChange = MarketsChanged
    Call form.Add(markets)
    Dim slides As New UICarousel("slides")
    Call slides.AddSource("data:image/png;base64,AA==")
    Call slides.AddSource("data:image/png;base64,AQ==")
    slides.OnChange = CarouselChanged
    Call form.Add(slides)
    Dim product As New UIAutoComplete("product")
    product.OnSearch = FindProducts
    product.OnChange = RecordChange
    Call form.Add(product)
    Dim saveButton As New UIButton("save")
    saveButton.Label = "Save"
    saveButton.OnClick = SaveForm
    Call form.Add(saveButton)
    Call form.Show(False)
End Sub

Function FindProducts(query As String) As XPJsonArray
    Dim options As New XPJsonArray
    Dim option As New XPJsonObject
    Call option.Set("text", query & " Display")
    Call option.Set("value", query & "-value")
    Call options.Add(option)
    Set FindProducts = options
End Function

Sub RecordChange(evt As UIEventObject)
    Print "WASM_BROWSER_AUTOCOMPLETE_ON_CHANGE_OK|" & evt.EventType & "|" & CStr(evt.EventValue)
End Sub

Sub MarketsChanged(evt As UIEventObject)
    Print "WASM_BROWSER_MULTISELECT_CHANGE_OK|" & CStr(evt.ValueCount) & "|" & evt.GetValue(0) & "|" & evt.GetValue(1)
End Sub

Sub CarouselChanged(evt As UIEventObject)
    Print "WASM_BROWSER_CAROUSEL_ON_CHANGE_OK|" & evt.EventType & "|" & CStr(evt.EventValue)
End Sub

Sub SaveForm()
End Sub
""");
    await using var unit = await new XpsWebCompiler().CompileAsync(source, root);
    var appRoot = Directory.EnumerateFiles(root, "main.js", SearchOption.AllDirectories)
        .Select(Path.GetDirectoryName)
        .FirstOrDefault(path => path is not null &&
            File.Exists(Path.Combine(path, "index.html")) &&
            File.Exists(Path.Combine(path, "_framework", "dotnet.js")))
        ?? throw new InvalidOperationException("WASM publish root was not found.");
    var frameworkRoot = Path.Combine(appRoot, "_framework");
    var coreLibraries = Directory.EnumerateFiles(frameworkRoot, "System.Private.CoreLib.*")
        .Where(file => Path.GetExtension(file) is ".dll" or ".wasm")
        .Select(file => $"{Path.GetFileName(file)} ({new FileInfo(file).Length} bytes)")
        .ToArray();
    var externalBootConfig = Path.Combine(frameworkRoot, "dotnet.boot.js");
    var bootConfig = File.Exists(externalBootConfig) ? externalBootConfig : Path.Combine(frameworkRoot, "dotnet.js");
    var bootText = await File.ReadAllTextAsync(bootConfig);
    Console.WriteLine($"WASM_CORELIB_FILES={string.Join(", ", coreLibraries)}");
    Console.WriteLine($"WASM_BOOT_CONFIG={Path.GetFileName(bootConfig)}; mentions CoreLib={bootText.Contains("System.Private.CoreLib", StringComparison.Ordinal)}");
    if (coreLibraries.Length == 0)
        throw new InvalidOperationException($"{source}: published WASM framework is missing System.Private.CoreLib.");
    var port = Random.Shared.Next(18000, 28000);
    // Serve from a short deployment path so browser requests avoid Windows
    // extended-path cache directories.
    var serverRoot = Path.Combine(root, "site");
    var deploymentRoot = Path.Combine(serverRoot, "app.xps");
    foreach (var file in Directory.EnumerateFiles(appRoot, "*", SearchOption.AllDirectories))
    {
        var target = Path.Combine(deploymentRoot, Path.GetRelativePath(appRoot, file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target);
    }
    using var server = new WasmStaticFileServer(serverRoot, port);
    server.Start();
    using var playwright = await Playwright.CreateAsync();
    var browserErrors = new List<string>();
    var chromiumPath = new[]
        {
            "/usr/bin/google-chrome-stable", "/usr/bin/google-chrome", "/usr/bin/chromium",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe")
        }
        .FirstOrDefault(File.Exists);
    await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
    {
        Headless = true,
        ExecutablePath = chromiumPath
    });
    var normalMotionContext = await browser.NewContextAsync(new BrowserNewContextOptions { ReducedMotion = ReducedMotion.NoPreference });
    var normalMotionPage = await normalMotionContext.NewPageAsync();
    await normalMotionPage.GotoAsync($"http://127.0.0.1:{port}/app.xps/", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
    var normalMotionIndicator = normalMotionPage.GetByRole(AriaRole.Progressbar, new() { Name = "Loading" });
    await normalMotionIndicator.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 120000 });
    var normalMotionAnimation = await normalMotionIndicator.EvaluateAsync<string>("element => getComputedStyle(element).animationName");
    if (normalMotionAnimation != "xpscript-uiform-spin")
        throw new InvalidOperationException($"Browser-WASM activity animation was not active when motion is allowed: {normalMotionAnimation}.");
    Console.WriteLine("WASM_BROWSER_ACTIVITY_NORMAL_MOTION_OK");
    await normalMotionContext.CloseAsync();
    var context = await browser.NewContextAsync(new BrowserNewContextOptions { ReducedMotion = ReducedMotion.Reduce });
    var page = await context.NewPageAsync();
    var spreadsheetBoundaryPassed = false;
    var autocompleteChangePayload = string.Empty;
    var multiSelectChangePayload = string.Empty;
    var carouselChangePayload = string.Empty;
    page.Console += (_, message) =>
    {
        if (message.Text == "WASM_SPREADSHEET_BOUNDARY_OK") spreadsheetBoundaryPassed = true;
        if (message.Text.StartsWith("WASM_BROWSER_AUTOCOMPLETE_ON_CHANGE_OK|", StringComparison.Ordinal)) autocompleteChangePayload = message.Text;
        if (message.Text.StartsWith("WASM_BROWSER_MULTISELECT_CHANGE_OK|", StringComparison.Ordinal)) multiSelectChangePayload = message.Text;
        if (message.Text.StartsWith("WASM_BROWSER_CAROUSEL_ON_CHANGE_OK|", StringComparison.Ordinal)) carouselChangePayload = message.Text;
        if (message.Type is "error" or "warning") Console.WriteLine($"BROWSER_CONSOLE_{message.Type.ToUpperInvariant()}: {message.Text}");
    };
    page.PageError += (_, error) =>
    {
        browserErrors.Add(error);
        Console.WriteLine($"BROWSER_PAGE_ERROR: {error}");
    };
    page.Response += (_, response) =>
    {
        if (response.Status >= 400 || response.Url.Contains("CoreLib", StringComparison.Ordinal))
            Console.WriteLine($"BROWSER_HTTP_{response.Status}: {response.Url}");
    };
    page.RequestFailed += (_, request) => Console.WriteLine($"BROWSER_REQUEST_FAILED: {request.Url}: {request.Failure}");
    await page.GotoAsync($"http://127.0.0.1:{port}/app.xps/", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
    var name = page.Locator("input[name='name']");
    var wasmFormBackground = await page.Locator("form.xpscript-uiform").EvaluateAsync<string>("element => getComputedStyle(element).backgroundColor");
    if (wasmFormBackground != "rgb(232, 240, 255)")
        throw new InvalidOperationException("WASM UIForm background color was not applied.");
    var wasmToast = page.GetByRole(AriaRole.Status).Filter(new LocatorFilterOptions { HasTextString = "WASM form ready" });
    await wasmToast.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 120000 });
    var wasmToastBackground = await wasmToast.EvaluateAsync<string>("element => getComputedStyle(element).backgroundColor");
    if (wasmToastBackground != "rgb(232, 240, 255)")
        throw new InvalidOperationException("WASM toast did not follow the UIForm background color.");
    await wasmToast.GetByRole(AriaRole.Button, new() { Name = "Close notification" }).ClickAsync();
    await wasmToast.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });
    try
    {
        await name.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 120000 });
    }
    catch (TimeoutException exception)
    {
        var html = await page.Locator("body").InnerHTMLAsync();
        var preview = html.Length <= 12000 ? html : html[..12000];
        throw new InvalidOperationException($"WASM UIForm did not render input[name='name']. Page errors: {string.Join(" | ", browserErrors)}. DOM:\n{preview}", exception);
    }
    await name.FillAsync("Alice");
    var activityIndicator = page.GetByRole(AriaRole.Progressbar, new() { Name = "Loading" });
    await activityIndicator.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
    var reducedMotionAnimation = await activityIndicator.EvaluateAsync<string>("element => getComputedStyle(element).animationName");
    var reducedMotionBusy = await activityIndicator.GetAttributeAsync("aria-busy");
    if (reducedMotionAnimation != "none" || reducedMotionBusy != "true")
        throw new InvalidOperationException($"Browser-WASM activity indicator ignored reduced-motion preference or running state: animation={reducedMotionAnimation}, busy={reducedMotionBusy}.");
    Console.WriteLine("WASM_BROWSER_ACTIVITY_REDUCED_MOTION_OK");
    var product = page.Locator("input[name='product']");
    await product.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
    await product.FillAsync("needle");
    var productOptions = page.Locator("datalist option");
    try
    {
        await productOptions.Filter(new LocatorFilterOptions { HasTextString = "Needle Display" }).WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached, Timeout = 15000 });
    }
    catch (TimeoutException exception)
    {
        var html = await page.Locator("body").InnerHTMLAsync();
        throw new InvalidOperationException($"Autocomplete search did not render options. Browser errors: {string.Join(" | ", browserErrors)}. DOM:\n{html}", exception);
    }
    if (await productOptions.CountAsync() != 1 || await productOptions.First.GetAttributeAsync("value") != "needle-value")
        throw new InvalidOperationException($"Browser-WASM UIAutoComplete.OnSearch did not render the returned text/value option. Options={await productOptions.AllInnerTextsAsync()}; value={(await productOptions.First.GetAttributeAsync("value") ?? "<null>")}; DOM={await page.Locator("body").InnerHTMLAsync()}");
    Console.WriteLine("WASM_BROWSER_AUTOCOMPLETE_ON_SEARCH_OK");
    await product.FillAsync("selected-value");
    await product.DispatchEventAsync("change");
    if (autocompleteChangePayload != "WASM_BROWSER_AUTOCOMPLETE_ON_CHANGE_OK|onchange|selected-value")
        throw new InvalidOperationException($"Browser-WASM UIAutoComplete.OnChange did not run independently after OnSearch: {autocompleteChangePayload}");
    var markets = page.Locator("select[name='markets']");
    await markets.SelectOptionAsync(new[] { "Sweden", "Denmark" });
    await page.WaitForFunctionAsync("() => document.querySelectorAll('select[name=markets] option:checked').length === 2");
    if (multiSelectChangePayload != "WASM_BROWSER_MULTISELECT_CHANGE_OK|2|Sweden|Denmark")
        throw new InvalidOperationException($"Browser-WASM UIMultiListBox.OnChange lost its selected values: {multiSelectChangePayload}");
    if (await markets.Locator("option:checked").CountAsync() != 2)
        throw new InvalidOperationException("Browser-WASM multi-select values were not preserved after OnChange rerender.");
    Console.WriteLine("WASM_BROWSER_MULTISELECT_ON_CHANGE_VALUES_OK");
    var carousel = page.Locator(".xpscript-uiform-carousel");
    try { await carousel.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 }); }
    catch (TimeoutException exception) { var html = await page.Locator("body").InnerHTMLAsync(); throw new InvalidOperationException($"Browser-WASM carousel did not render. Page errors: {string.Join(" | ", browserErrors)}. DOM:\n{html}", exception); }
    await carousel.Locator(".xps-carousel-next").ClickAsync();
    if (carouselChangePayload != "WASM_BROWSER_CAROUSEL_ON_CHANGE_OK|onchange|1")
        throw new InvalidOperationException($"Browser-WASM UICarousel.OnChange event mismatch: {carouselChangePayload}");
    if (await carousel.Locator(".xps-carousel-slide:not([hidden])").CountAsync() != 1)
        throw new InvalidOperationException("Browser-WASM carousel did not advance to its second slide.");
    Console.WriteLine("WASM_BROWSER_CAROUSEL_ON_CHANGE_OK");
    Console.WriteLine("WASM_BROWSER_CALLBACK_PRESERVES_MULTISELECT_OK");
    Console.WriteLine("WASM_BROWSER_AUTOCOMPLETE_ON_CHANGE_VERIFIED");
    if (!spreadsheetBoundaryPassed) throw new InvalidOperationException($"{source}: spreadsheet browser boundary marker missing.");
    if (await name.InputValueAsync() != "Alice") throw new InvalidOperationException("WASM text input failed.");
    await page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
    Console.WriteLine("WASM_BROWSER_TEXT_OK");
    Console.WriteLine("WASM_BROWSER_BUTTON_OK");
}
finally
{
    try { Directory.Delete(root, true); } catch { }
}

sealed class WasmStaticFileServer(string root, int port) : IDisposable
{
    private readonly HttpListener _listener = new();

    public void Start()
    {
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = Task.Run(ServeAsync);
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (HttpListenerException) when (!_listener.IsListening) { return; }
            catch (ObjectDisposedException) { return; }
            _ = Task.Run(() => Respond(context));
        }
    }

    private void Respond(HttpListenerContext context)
    {
        try
        {
            var relative = Uri.UnescapeDataString(context.Request.Url?.AbsolutePath.TrimStart('/') ?? string.Empty);
            if (relative.Length == 0 || relative.EndsWith("/", StringComparison.Ordinal)) relative += "index.html";
            var file = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            var rootPrefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!file.StartsWith(rootPrefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) || !File.Exists(file))
            {
                context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }

            var bytes = File.ReadAllBytes(file);
            context.Response.StatusCode = 200;
            context.Response.ContentType = Path.GetExtension(file).ToLowerInvariant() switch
            {
                ".html" => "text/html; charset=utf-8",
                ".js" or ".mjs" => "text/javascript; charset=utf-8",
                ".json" => "application/json; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".wasm" => "application/wasm",
                _ => "application/octet-stream"
            };
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes);
            context.Response.Close();
        }
        catch
        {
            try { context.Response.Abort(); } catch { }
        }
    }

    public void Dispose()
    {
        if (_listener.IsListening) _listener.Stop();
        _listener.Close();
    }
}
