using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using XPScript.Web.Compiler;
using XPScript.Web.Kestrel;
using XPScript.Web.Runtime;

var root = Path.Combine(Path.GetTempPath(), "xps-wasm-serverside-browser-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var serverOnly = args.Contains("--server-only", StringComparer.OrdinalIgnoreCase);
var readOnlyOnly = args.Contains("--readonly-only", StringComparer.OrdinalIgnoreCase);
var searchOnly = args.Contains("--search-only", StringComparer.OrdinalIgnoreCase);
var gridOnly = args.Contains("--grid-only", StringComparer.OrdinalIgnoreCase);
var carouselOnly = args.Contains("--carousel-only", StringComparer.OrdinalIgnoreCase);
var accessibilityOnly = args.Contains("--accessibility-only", StringComparer.OrdinalIgnoreCase);
var eventsOnly = args.Contains("--events-only", StringComparer.OrdinalIgnoreCase);
try
{
    Environment.SetEnvironmentVariable("XPSCRIPT_WEB_CONSOLE_ERRORS", "1");
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK")))
        Environment.SetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK", "net10.0");
    if (!serverOnly) await File.WriteAllTextAsync(Path.Combine(root, "index.xps"), """
[Platform:browser-wasm]
Public StateGrid As UIGrid
[ServerSide]
Function ServerTransform() As String
    ServerTransform = "WASM-SERVER"
End Function
Sub RefreshCities(form As UIForm)
    Dim city As Variant
    Set city = form.GetField("city")
    Call city.ClearOptions()
    If form.GetFieldValue("country") = "Norway" Then
        Call city.AddOption("Oslo")
        Call city.AddOption("Bergen")
    Else
        Call city.AddOption("Stockholm")
        Call city.AddOption("Gothenburg")
    End If
End Sub
Sub Main()
    Dim form As New UIForm("WASM ServerSide")
    Dim tabs As Variant
    Dim mainTab As Variant
    tabs = form.AddTabContainer("mainTabs")
    mainTab = tabs.AddTab("main", "Main")
    mainTab.Background = "#e8f0ff"
    mainTab.Font = "Arial"
    mainTab.FontSize = 18
    mainTab.Bold = True
    mainTab.SelectedBackground = "#3366CC"
    mainTab.SelectedFontColor = "#FFFFFF"
    mainTab.SelectedFontSize = 20
    mainTab.SelectedBold = True
    Dim detailsTab As Variant
    detailsTab = tabs.AddTab("details", "Details")
    detailsTab.Background = "#F0F0F0"
    detailsTab.FontColor = "#111111"
    detailsTab.FontSize = 13
    tabs.TabPlacement = "Bottom"
    Dim stateGrid As New UIGrid("stateGrid")
    Set StateGrid = stateGrid
    stateGrid.TabName = "main"
    Dim gridChild As New UIText("gridChild")
    gridChild.TabName = "main"
    Dim gridLocked As New UIText("gridLocked")
    gridLocked.TabName = "main"
    gridLocked.Enabled = False
    Dim gridAction As New UIButton("gridAction")
    gridAction.TabName = "main"
    gridAction.Label = "Disable parent grid"
    gridAction.OnClick = DisableStateGrid
    Call form.Add(stateGrid)
    Call stateGrid.Add(gridChild)
    Call stateGrid.Add(gridLocked)
    Call stateGrid.Add(gridAction)
    gridChild.SelectedValue = "VISIBLE"
    Dim customers As New UIListView("customers")
    Dim rows As New XPJsonArray
    Dim customer As New XPJsonObject
    Call customer.Set("name", "Ada")
    Call rows.Add(customer)
    customers.Data = rows
    Call customers.AddColumn("name", "Customer")
    customers.OnClick = RecordListRowClick
    customers.OnFocus = RecordListFocus
    customers.OnKeyDown = RecordListKey
    customers.OnKeyUp = RecordListKey
    Call form.Add(customers)
    Dim status As New UIText("status")
    status.Label = "Status"
    status.TabName = "main"
    status.OnClick = RecordFieldEvent
    status.OnFocus = RecordFieldEvent
    status.OnBlur = RecordFieldEvent
    status.OnKeyDown = RecordFieldKey
    status.OnKeyUp = RecordFieldKey
    Call form.Add(status)
    status.SelectedValue = "CLIENT"
    Dim country As New UIComboBox("country")
    country.Label = "Country"
    Call form.Add(country)
    Call country.AddOption("Sweden")
    Call country.AddOption("Norway")
    Dim city As New UIComboBox("city")
    city.Label = "City"
    city.RegionId = "cityRegion"
    Call form.Add(city)
    Call city.AddOption("Stockholm")
    Call city.AddOption("Gothenburg")
    Call country.SetRefreshOnChange("cityRegion", "RefreshCities")
    Dim interests As New UICheckBoxGroup("interests")
    interests.Label = "Interests"
    Call interests.AddOption("Science", "SCI")
    Call interests.AddOption("Art", "ART")
    interests.OnChange = RecordChoiceGroupChange
    Call form.Add(interests)
    Dim localAction As New UIButton("localAction")
    localAction.Label = "Local action"
    localAction.OnClick = HandleLocalAction
    localAction.OnRightClick = HandleLocalAction
    Call form.Add(localAction)
    Dim send As New UIButton("send")
    send.Label = "Send to server"
    send.OnClick = HandleSend
    Call form.Add(send)
    Call form.Show(False)
End Sub
Sub RecordListFocus(evt As UIEventObject)
    Print "WASM_LIST_FOCUS=" & evt.EventType & ":" & evt.EventId
End Sub
Sub RecordFieldEvent(evt As UIEventObject)
    Print "WASM_FIELD_EVENT=" & evt.EventType & ":" & evt.EventId & ":" & CStr(evt.EventValue)
End Sub
Sub RecordFieldKey(evt As UIEventObject)
    Print "WASM_FIELD_KEY=" & evt.EventType & ":" & evt.EventId & ":" & evt.EventValue.Get("key") & ":" & evt.EventValue.Get("code") & ":" & evt.EventValue.Get("ctrlKey") & ":" & evt.EventValue.Get("shiftKey")
End Sub
Sub RecordChoiceGroupChange(evt As UIEventObject)
    Print "WASM_CHOICE_GROUP=" & evt.EventType & ":" & evt.EventId & ":" & TypeName(evt.EventValue) & ":" & evt.ValueCount & ":" & evt.GetValue(0) & "," & evt.GetValue(1)
End Sub
Sub RecordListRowClick(evt As UIEventObject)
    Print "WASM_LIST_CLICK=" & evt.EventType & ":" & evt.EventId & ":" & evt.EventValue.Get("name")
End Sub
Sub RecordListKey(evt As UIEventObject)
    Print "WASM_LIST_KEY=" & evt.EventType & ":" & evt.EventId & ":" & evt.EventValue.Get("key") & ":" & evt.EventValue.Get("code") & ":" & evt.EventValue.Get("ctrlKey") & ":" & evt.EventValue.Get("shiftKey")
End Sub
Sub HandleSend(evt As UIEventObject)
    Print "WASM_TRACE callback HandleSend"
    Call ContinueAfterServer()
End Sub
Sub HandleLocalAction(evt As UIEventObject)
    Print "WASM_DIRECT_BUTTON=" & evt.EventType & ":" & evt.EventId
End Sub
Sub DisableStateGrid(evt As UIEventObject)
    Dim grid As UIGrid
    Set grid = evt.Form.GetComponentById("stateGrid")
    grid.Enabled = False
    grid.Visible = False
End Sub
Function ContinueAfterServer() As String
    Print "WASM_TRACE client helper entered"
    Print "WASM_TRACE before ServerSide"
    ContinueAfterServer = ServerTransform()
    Print "WASM_TRACE after ServerSide"
    Print "WASM_SERVERSIDE_EVENT_OK"
    Print "WASM_TRACE field updated"
End Function
""");
    await File.WriteAllTextAsync(Path.Combine(root, "server-ui.xps"), """
Public ResultField As Variant
Public EventResultField As Variant
Public CarouselEventResultField As Variant
Public ButtonResultField As Variant
Public ListEventResultField As Variant
Public ListFocusResultField As Variant
Public ListKeyDownResultField As Variant
Public ListKeyUpResultField As Variant
Public CheckBoxResultField As Variant
Public RadioResultField As Variant
Public GroupResultField As Variant
Public PriorityField As Variant
Public TagsField As Variant
Public ServerChoiceOptions As Variant
Public ButtonEventCount As Integer

[Anonymous]
[Get]
[Post]
Sub Index()
    Dim form As New UIForm("Server rendered events")
    Dim action As New UIText("action")
    Dim result As New UIText("result")
    Dim eventResult As New UIText("eventResult")
    Dim slides As New UICarousel("slides")
    Call slides.AddSource("data:image/png;base64,AA==")
    Call slides.AddSource("data:image/png;base64,AQ==")
    slides.OnChange = RecordCarouselChange
    Dim buttonResult As New UIText("buttonResult")
    Dim listEventResult As New UIText("listEventResult")
    Dim listFocusResult As New UIText("listFocusResult")
    Dim listKeyDownResult As New UIText("listKeyDownResult")
    Dim listKeyUpResult As New UIText("listKeyUpResult")
    Dim checkboxResult As New UIText("checkboxResult")
    Dim radioResult As New UIText("radioResult")
    Dim agreed As New UICheckBox("agreed")
    Dim priority As New UIRadioButton("priority")
    Dim tags As New UICheckBoxGroup("tags")
    Dim setChoices As New UIButton("setChoices")
    Dim save As New UIButton("save")
    Dim customers As New UIListView("customers")
    Dim rows As New XPJsonArray
    Dim customer As New XPJsonObject
    Dim secondCustomer As New XPJsonObject
    action.OnClick = RecordServerClick
    action.OnRightClick = RecordServerClick
    action.OnKeyDown = RecordServerKey
    action.OnKeyUp = RecordServerKey
    action.OnChange = RecordServerChange
    agreed.Label = "Agreed"
    agreed.OnChange = RecordServerChoiceChange
    priority.OnChange = RecordServerChoiceChange
    Call priority.AddOption("Normal", "N")
    Call priority.AddOption("Urgent", "U")
    tags.OnChange = RecordServerChoiceChange
    Call tags.AddOption("Science", "SCI")
    Call tags.AddOption("Art", "ART")
    setChoices.Label = "Set choices"
    setChoices.OnClick = SetServerChoices
    save.Label = "Save without submit"
    save.OnClick = RecordServerButton
    Call customer.Set("name", "Ada")
    Call rows.Add(customer)
    Call secondCustomer.Set("name", "Grace")
    Call rows.Add(secondCustomer)
    customers.Data = rows
    Call customers.AddColumn("name", "Customer")
    customers.MultiSelect = True
    customers.OnClick = RecordServerListEvent
    customers.OnDoubleClick = RecordServerListEvent
    customers.OnRightClick = RecordServerListEvent
    customers.OnFocus = RecordServerListEvent
    customers.OnBlur = RecordServerListEvent
    customers.OnKeyDown = RecordServerListKey
    customers.OnKeyUp = RecordServerListKey
    Set ResultField = result
    Set EventResultField = eventResult
    Set CarouselEventResultField = eventResult
    Set ButtonResultField = buttonResult
    Set ListEventResultField = listEventResult
    Set ListFocusResultField = listFocusResult
    Set ListKeyDownResultField = listKeyDownResult
    Set ListKeyUpResultField = listKeyUpResult
    Set CheckBoxResultField = checkboxResult
    Set RadioResultField = radioResult
    Set GroupResultField = eventResult
    Set PriorityField = priority
    Set TagsField = tags
    Set ServerChoiceOptions = New XPJsonArray
    Dim normalOption As New XPJsonObject
    Call normalOption.Set("text", "Standard")
    Call normalOption.Set("value", "N")
    Call ServerChoiceOptions.Add(normalOption)
    Dim customOption As New XPJsonObject
    Call customOption.Set("text", "Critical")
    Call customOption.Set("value", "C")
    Call ServerChoiceOptions.Add(customOption)
    Call form.Add(action)
    Call form.Add(result)
    Call form.Add(eventResult)
    Call form.Add(slides)
    eventResult.SelectedValue = "WAITING"
    Call form.Add(buttonResult)
    Call form.Add(listEventResult)
    Call form.Add(listFocusResult)
    Call form.Add(listKeyDownResult)
    Call form.Add(listKeyUpResult)
    Call form.Add(agreed)
    Call form.Add(priority)
    Call form.Add(tags)
    Call form.Add(checkboxResult)
    Call form.Add(radioResult)
    Call form.Add(setChoices)
    Call form.Add(customers)
    Call form.Add(save)
    action.SelectedValue = "CLICK ME"
    result.SelectedValue = "WAITING"
    buttonResult.SelectedValue = "WAITING"
    listEventResult.SelectedValue = "WAITING"
    listKeyDownResult.SelectedValue = "WAITING"
    listKeyUpResult.SelectedValue = "WAITING"
    checkboxResult.SelectedValue = "WAITING"
    Call form.ShowDialog()
End Sub

Sub RecordServerClick(evt As UIEventObject)
    ResultField.SelectedValue = evt.EventType & ":" & evt.EventId & ":" & CStr(evt.EventValue)
End Sub

Sub RecordServerKey(evt As UIEventObject)
    EventResultField.SelectedValue = evt.EventType & ":" & evt.EventId & ":" & evt.EventValue.Get("key") & ":" & evt.EventValue.Get("code") & ":" & evt.EventValue.Get("ctrlKey") & ":" & evt.EventValue.Get("shiftKey")
End Sub

Sub RecordServerChange(evt As UIEventObject)
    EventResultField.SelectedValue = evt.EventType & ":" & evt.EventId & ":" & CStr(evt.EventValue)
End Sub
Sub RecordCarouselChange(evt As UIEventObject)
    evt.Form.GetField("eventResult").SelectedValue = evt.EventType & ":" & evt.EventId & ":" & CStr(evt.EventValue)
End Sub

Sub RecordServerChoiceChange(evt As UIEventObject)
    Dim payload As String
    payload = evt.EventType & ":" & evt.EventId & ":" & CStr(evt.EventValue)
    If evt.EventId = "priority" Then RadioResultField.SelectedValue = payload
    If evt.EventId = "tags" Then
        GroupResultField.SelectedValue = evt.EventType & ":" & evt.EventId & ":" & CStr(evt.ValueCount)
        If evt.ValueCount > 0 Then GroupResultField.SelectedValue = GroupResultField.SelectedValue & ":" & evt.GetValue(0)
        If evt.ValueCount > 1 Then GroupResultField.SelectedValue = GroupResultField.SelectedValue & "," & evt.GetValue(1)
    End If
    If evt.EventId = "agreed" Then CheckBoxResultField.SelectedValue = payload
End Sub

Sub SetServerChoices(evt As UIEventObject)
    PriorityField.SetOptions(ServerChoiceOptions)
    PriorityField.SelectedValue = "C"
    Dim selectedTags As New XPJsonArray
    Call selectedTags.Add("ART")
    Call selectedTags.Add("OPS")
    TagsField.ClearOptions()
    Call TagsField.AddOption("Arts", "ART")
    Call TagsField.AddOption("Operations", "OPS")
    TagsField.SelectedValues = selectedTags
End Sub

Sub RecordServerButton(evt As UIEventObject)
    ButtonEventCount = ButtonEventCount + 1
    ButtonResultField.SelectedValue = evt.EventType & ":" & evt.EventId & ":" & CStr(ButtonEventCount)
End Sub

Sub RecordServerListEvent(evt As UIEventObject)
    If evt.EventType = "onfocus" Or evt.EventType = "onblur" Then
        ListFocusResultField.SelectedValue = evt.EventType & ":" & evt.EventId
    Else
        ListEventResultField.SelectedValue = evt.EventType & ":" & evt.EventId & ":" & evt.EventValue.Get("name")
    End If
End Sub

Sub RecordServerListKey(evt As UIEventObject)
    If evt.EventType = "onkeydown" Then
        ListKeyDownResultField.SelectedValue = evt.EventType & ":" & evt.EventId & ":" & evt.EventValue.Get("key") & ":" & evt.EventValue.Get("code")
    Else
        ListKeyUpResultField.SelectedValue = evt.EventType & ":" & evt.EventId & ":" & evt.EventValue.Get("key") & ":" & evt.EventValue.Get("code")
    End If
End Sub

""");
    await File.WriteAllTextAsync(Path.Combine(root, "server-readonly-ui.xps"), """
Public ResultField As Variant

[Anonymous]
[Get]
[Post]
Sub Index()
    Dim form As New UIForm("Read-only choice")
    Dim choice As New UIText("locked")
    Dim result As New UIText("result")
    choice.ReadOnly = True
    choice.OnChange = RecordChange
    Set ResultField = result
    Call form.Add(choice)
    Call form.Add(result)
    choice.SelectedValue = "LOCKED"
    result.SelectedValue = "WAITING"
    Call form.ShowDialog()
End Sub

Sub RecordChange(evt As UIEventObject)
    ResultField.SelectedValue = "FIRED:" & evt.EventId & ":" & CStr(evt.EventValue)
End Sub
""");
    await File.WriteAllTextAsync(Path.Combine(root, "server-search-ui.xps"), """
Public ResultField As Variant

[Anonymous]
[Get]
[Post]
Sub Index()
    Dim form As New UIForm("Autocomplete search")
    Dim search As New UIAutoComplete("product")
    Dim result As New UIText("result")
    search.OnSearch = FindProducts
    search.OnChange = RecordSearchChange
    Set ResultField = result
    Call form.Add(search)
    Call form.Add(result)
    result.SelectedValue = "WAITING"
    Call form.ShowDialog()
End Sub

Function FindProducts(query As String) As XPJsonArray
    Dim options As New XPJsonArray
    Dim option As New XPJsonObject
    Call option.Set("text", query & " Display")
    Call option.Set("value", query & "-value")
    Call options.Add(option)
    Set FindProducts = options
End Function

Sub RecordSearchChange(evt As UIEventObject)
    ResultField.SelectedValue = "CHANGED:" & evt.EventId & ":" & CStr(evt.EventValue)
End Sub
""");
    await File.WriteAllTextAsync(Path.Combine(root, "server-grid-ui.xps"), """
Public StateGrid As Variant
Public GridEventResult As Variant

[Anonymous]
[Get]
[Post]
Sub Index()
    Dim form As New UIForm("Grid state")
    Dim grid As New UIGrid("details")
    Dim enabledChild As New UIText("enabledChild")
    Dim lockedChild As New UIText("lockedChild")
    Dim childAction As New UIButton("childAction")
    childAction.Label = "Child action"
    childAction.OnClick = RecordGridChildClick
    Dim disable As New UIButton("disable")
    disable.Label = "Disable grid"
    disable.OnClick = DisableGrid
    Dim enable As New UIButton("enable")
    enable.Label = "Enable grid"
    enable.OnClick = EnableGrid
    Dim eventResult As New UIText("eventResult")
    lockedChild.Enabled = False
    Call form.Add(grid)
    Call grid.Add(enabledChild)
    Call grid.Add(lockedChild)
    Call grid.Add(childAction)
    Call form.Add(disable)
    Call form.Add(enable)
    Set GridEventResult = eventResult
    Call form.Add(eventResult)
    Set StateGrid = grid
    Call form.ShowDialog()
End Sub

Sub RecordGridChildClick(evt As UIEventObject)
    GridEventResult.SelectedValue = evt.EventType & ":" & evt.EventId & ":" & CStr(evt.EventValue)
End Sub
Sub DisableGrid(evt As UIEventObject)
    Dim grid As UIGrid
    Set grid = evt.Form.GetComponentById("details")
    grid.Enabled = False
    grid.Visible = False
End Sub
Sub EnableGrid(evt As UIEventObject)
    Dim grid As UIGrid
    Set grid = evt.Form.GetComponentById("details")
    grid.Enabled = True
    grid.Visible = True
End Sub
""");
    await File.WriteAllTextAsync(Path.Combine(root, "server-accessibility-ui.xps"), """
[Anonymous]
[Get]
[Post]
Sub Index()
    Dim form As New UIForm("Validation focus")
    Dim hidden As New UIText("hiddenInvalid")
    Dim validFocusTarget As New UIText("focusTarget")
    hidden.Label = "Hidden invalid field"
    hidden.Focusable = False
    validFocusTarget.Label = "Focus target"
    Call hidden.SetValidationError("Hidden field error")
    Call validFocusTarget.SetValidationError("Focus target error")
    Call form.Add(hidden)
    Call form.Add(validFocusTarget)
    Call form.ShowDialog()
End Sub
""");
    if (readOnlyOnly)
        File.Copy(Path.Combine(root, "server-readonly-ui.xps"), Path.Combine(root, "index.xps"), overwrite: true);
    else if (searchOnly)
        File.Copy(Path.Combine(root, "server-search-ui.xps"), Path.Combine(root, "index.xps"), overwrite: true);
    else if (gridOnly)
        File.Copy(Path.Combine(root, "server-grid-ui.xps"), Path.Combine(root, "index.xps"), overwrite: true);
    else if (carouselOnly)
        File.Copy(Path.Combine(root, "server-ui.xps"), Path.Combine(root, "index.xps"), overwrite: true);
    else if (accessibilityOnly)
        File.Copy(Path.Combine(root, "server-accessibility-ui.xps"), Path.Combine(root, "index.xps"), overwrite: true);
    else if (serverOnly)
        File.Copy(Path.Combine(root, "server-ui.xps"), Path.Combine(root, "index.xps"), overwrite: true);
    await using var dispatcher = new XpsWebDispatcher(root, new XpsWebCompilationCacheOptions { EnablePersistentCache = false, ConfigurationIdentity = "wasm-serverside-browser" });
    await using var app = XpsKestrelAdapter.Build(new XpsKestrelOptions { Address = System.Net.IPAddress.Loopback, Port = 0, AllowedHosts = ["127.0.0.1"] }, new XpsServerInfo("wasm-serverside-browser", root, XpsWebHostingMode.Kestrel, DateTimeOffset.UtcNow, "test"), dispatcher, sessions: new XpsSessionStore());
    await app.StartAsync();
    var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.Single() ?? throw new Exception("Kestrel address missing.");
    using var playwright = await Playwright.CreateAsync();
    var chromiumPath = new[]
    {
        Environment.GetEnvironmentVariable("PLAYWRIGHT_CHROMIUM_EXECUTABLE"),
        @"C:\Program Files\Google\Chrome\Application\chrome.exe",
        @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
        @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
        "/usr/bin/google-chrome-stable",
        "/usr/bin/google-chrome",
        "/usr/bin/chromium"
    }.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path));
    await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true, ExecutablePath = chromiumPath });
    var page = await browser.NewPageAsync();
    var errors = new List<string>();
    var logs = new List<string>();
    var formResults = 0;
    await page.AddInitScriptAsync("window.addEventListener('xpscript:form-result',()=>window.__xpsFormResults=(window.__xpsFormResults||0)+1)");
    page.Console += (_, message) => { Console.WriteLine($"BROWSER_{message.Type}: {message.Text}"); logs.Add(message.Text); if (message.Type == "error") errors.Add(message.Text); };
    page.PageError += (_, error) => errors.Add(error);
    page.Response += (_, response) => { if (response.Status >= 400) Console.WriteLine($"HTTP_ERROR {response.Status} {response.Url}"); };
    await page.RouteAsync("**/favicon.ico", route => route.FulfillAsync(new() { Status = 204 }));
    if (!serverOnly && !readOnlyOnly && !searchOnly && !gridOnly && !carouselOnly && !accessibilityOnly && !eventsOnly)
    {
    await page.GotoAsync(address + "/", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });
    var gridAction = page.Locator("button[data-component-id='gridAction']");
    await gridAction.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
    await gridAction.ClickAsync();
    await page.Locator("[data-component-id='stateGrid']").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 30000 });
    if (await page.Locator("#xps_gridChild").IsVisibleAsync() || await page.Locator("#xps_gridLocked").IsVisibleAsync() || await gridAction.IsVisibleAsync())
        throw new Exception("Browser-WASM grid callback patch revealed children after disabling and hiding their parent grid.");
    Console.WriteLine("WASM_GRID_CALLBACK_STATE_OK");
    var status = page.Locator("input[name='status']");
    try
    {
        await status.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
    }
    catch
    {
        Console.WriteLine("BROWSER_ERRORS=" + string.Join(" | ", errors));
        Console.WriteLine("PAGE_HTML=" + (await page.ContentAsync()).Replace('\n', ' ').Replace('\r', ' '));
        throw;
    }
    if (await status.InputValueAsync() != "CLIENT") throw new Exception("Initial WASM state missing.");
    await status.FocusAsync();
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_FIELD_EVENT=onfocus:status:CLIENT", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_FIELD_EVENT=onfocus:status:CLIENT", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UI field OnFocus did not dispatch the current field value.");
    await status.ClickAsync();
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_FIELD_EVENT=onclick:status:CLIENT", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_FIELD_EVENT=onclick:status:CLIENT", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UI field OnClick did not dispatch the current field value.");
    var statusBlurTarget = page.Locator("button").Filter(new LocatorFilterOptions { HasText = "Local action" });
    await statusBlurTarget.FocusAsync();
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_FIELD_EVENT=onblur:status:CLIENT", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_FIELD_EVENT=onblur:status:CLIENT", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UI field OnBlur did not dispatch the current field value.");
    await status.FocusAsync();
    await status.EvaluateAsync("element => element.dispatchEvent(new KeyboardEvent('keydown', { key: 'q', code: 'KeyQ', ctrlKey: true, bubbles: true }))");
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_FIELD_KEY=onkeydown:status:q:KeyQ:True:False", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_FIELD_KEY=onkeydown:status:q:KeyQ:True:False", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UI field OnKeyDown did not dispatch the structured key payload.");
    await status.EvaluateAsync("element => element.dispatchEvent(new KeyboardEvent('keyup', { key: 'q', code: 'KeyQ', shiftKey: true, bubbles: true }))");
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_FIELD_KEY=onkeyup:status:q:KeyQ:False:True", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_FIELD_KEY=onkeyup:status:q:KeyQ:False:True", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UI field OnKeyUp did not dispatch the structured key payload.");
    var listTable = page.Locator("table[data-listview='customers']");
    await listTable.FocusAsync();
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_LIST_FOCUS=onfocus:customers", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_LIST_FOCUS=onfocus:customers", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UIListView OnFocus did not dispatch.");
    await listTable.FocusAsync();
    await listTable.EvaluateAsync("element => element.dispatchEvent(new KeyboardEvent(\'keydown\', { key: \'k\', code: \'KeyK\', ctrlKey: true, bubbles: true }))");
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_LIST_KEY=onkeydown:customers:k:KeyK:True:False", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_LIST_KEY=onkeydown:customers:k:KeyK:True:False", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UIListView OnKeyDown did not dispatch.");
    listTable = page.Locator("table[data-listview='customers']");
    await listTable.FocusAsync();
    await listTable.EvaluateAsync("element => element.dispatchEvent(new KeyboardEvent(\'keyup\', { key: \'k\', code: \'KeyK\', shiftKey: true, bubbles: true }))");
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_LIST_KEY=onkeyup:customers:k:KeyK:False:True", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_LIST_KEY=onkeyup:customers:k:KeyK:False:True", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UIListView OnKeyUp did not dispatch.");
    await page.Locator("table[data-listview='customers'] tbody tr").First.ClickAsync();
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_LIST_CLICK=onclick:customers:Ada", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_LIST_CLICK=onclick:customers:Ada", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UIListView row click did not dispatch the clicked row and selection.");
    await page.EvaluateAsync("() => { window.__wasmListContextOrder = []; document.addEventListener('contextmenu', event => window.__wasmListContextOrder.push('bubble:' + event.defaultPrevented)); }");
    await page.Locator("table[data-listview='customers'] tbody tr").First.EvaluateAsync("element => element.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2 }))");
    var wasmListContextOrder = await page.EvaluateAsync<string[]>("() => window.__wasmListContextOrder");
    if (!wasmListContextOrder.SequenceEqual(new[] { "bubble:true" }))
        throw new Exception("Browser-WASM UIListView OnRightClick did not cancel contextmenu synchronously.");
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_LIST_CLICK=onrightclick:customers:Ada", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (logs.Count(line => line.Contains("WASM_LIST_CLICK=onrightclick:customers:Ada", StringComparison.OrdinalIgnoreCase)) != 1)
        throw new Exception("Browser-WASM UIListView OnRightClick did not dispatch exactly once with the clicked row.");
    await page.Locator("button").Filter(new LocatorFilterOptions { HasText = "Local action" }).ClickAsync();
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_DIRECT_BUTTON=onclick:localAction", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (logs.Count(line => line.Contains("WASM_DIRECT_BUTTON=onclick:localAction", StringComparison.OrdinalIgnoreCase)) != 1)
        throw new Exception("Browser-WASM direct UIButton.OnClick did not dispatch exactly once.");
    await page.EvaluateAsync("() => { window.__wasmContextPrevented = false; window.__wasmEventOrder = []; document.addEventListener('contextmenu', event => { window.__wasmContextPrevented = event.defaultPrevented; window.__wasmEventOrder.push('contextmenu-bubble:' + event.defaultPrevented); }, { once: true }); }");
    await page.Locator("button").Filter(new LocatorFilterOptions { HasText = "Local action" }).EvaluateAsync("element => element.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2 }))");
    var wasmContextOrder = await page.EvaluateAsync<string[]>("() => window.__wasmEventOrder");
    if (!wasmContextOrder.SequenceEqual(new[] { "contextmenu-bubble:true" }) ||
        !await page.EvaluateAsync<bool>("() => window.__wasmContextPrevented === true"))
        throw new Exception("Browser-WASM UIButton.OnRightClick did not cancel contextmenu synchronously.");
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_DIRECT_BUTTON=onrightclick:localAction", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (logs.Count(line => line.Contains("WASM_DIRECT_BUTTON=onrightclick:localAction", StringComparison.OrdinalIgnoreCase)) != 1)
        throw new Exception("Browser-WASM direct UIButton.OnRightClick did not dispatch exactly once.");
    formResults = await page.EvaluateAsync<int>("window.__xpsFormResults||0");
    if (formResults != 0 || !string.IsNullOrEmpty(await page.Locator("#xpscript-app").GetAttributeAsync("data-xpscript-result")))
        throw new Exception("Browser-WASM direct UIButton.OnClick incorrectly published a button result.");
    Console.WriteLine("WASM_DIRECT_BUTTON_EVENT_OK");
    Console.WriteLine("WASM_DIRECT_BUTTON_RIGHT_CLICK_CANCEL_OK");
    Console.WriteLine("WASM_FIELD_EVENT_VALUE_OK");
    Console.WriteLine("WASM_FIELD_KEY_EVENTS_OK");
    var interests = page.Locator("select[name='interests']");
    await interests.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
    await interests.SelectOptionAsync(new[] { "SCI", "ART" });
    for (var attempt = 0; attempt < 30 && !logs.Any(line => line.Contains("WASM_CHOICE_GROUP=onchange:interests:ARRAY:2:SCI,ART", StringComparison.OrdinalIgnoreCase)); attempt++) await Task.Delay(100);
    if (!logs.Any(line => line.Contains("WASM_CHOICE_GROUP=onchange:interests:ARRAY:2:SCI,ART", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Browser-WASM UICheckBoxGroup OnChange did not dispatch both selected option values.");
    var selectedInterestValues = await interests.EvaluateAsync<string[]>("element => Array.from(element.selectedOptions, option => option.value)");
    if (!selectedInterestValues.SequenceEqual(new[] { "SCI", "ART" }))
        throw new Exception("Browser-WASM UICheckBoxGroup did not retain both selected values in its rendered multi-select control.");
    Console.WriteLine("WASM_CHOICE_GROUP_EVENT_OK");
    Console.WriteLine("WASM_CHOICE_GROUP_EVENT_VALUES_OK");
    Console.WriteLine("WASM_LISTVIEW_POINTER_EVENT_OK");
    Console.WriteLine("WASM_LISTVIEW_RIGHT_CLICK_CANCEL_OK");
    Console.WriteLine("WASM_LISTVIEW_KEY_FOCUS_EVENTS_OK");
    var tabButton = page.Locator("[data-xps-tab]").First;
    await tabButton.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
    var tabTop = await tabButton.EvaluateAsync<double>("element => element.parentElement.getBoundingClientRect().top");
    var fieldTop = await status.EvaluateAsync<double>("element => element.getBoundingClientRect().top");
    if (tabTop <= fieldTop) throw new Exception($"Bottom tab strip was rendered above the form fields (tabs={tabTop}, field={fieldTop}).");
    if (!await tabButton.EvaluateAsync<bool>("element => element.style.backgroundColor !== '' && element.style.color !== '' && element.style.fontSize === '20px' && element.style.fontWeight === '700'"))
        throw new Exception("Selected tab formatting properties were not applied in the browser renderer.");
    var detailsTab = page.Locator("[data-xps-tab='details']");
    await detailsTab.ClickAsync();
    if (!await detailsTab.EvaluateAsync<bool>("element => element.style.backgroundColor !== '' && element.style.color !== '' && element.style.fontSize === '13px' && element.classList.contains('active')"))
        throw new Exception("Tab formatting did not update after selecting another tab.");
    await page.Locator("select[name='country']").SelectOptionAsync(new[] { "Norway" });
    await page.Locator("select[name='city'] option").Filter(new LocatorFilterOptions { HasText = "Oslo" }).WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached, Timeout = 30000 });
    var cityOptions = await page.Locator("select[name='city'] option").AllTextContentsAsync();
    if (!cityOptions.Contains("Oslo")) throw new Exception("WASM backend partial refresh did not update city options.");
    Console.WriteLine("WASM_BACKEND_PARTIAL_REFRESH_OK");
    await page.GetByRole(AriaRole.Button, new() { Name = "Send to server" }).ClickAsync();
    try
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!logs.Any(log => log.Contains("WASM_TRACE after ServerSide", StringComparison.Ordinal)) && DateTime.UtcNow < deadline)
            await Task.Delay(100);
        if (!logs.Any(log => log.Contains("WASM_TRACE after ServerSide", StringComparison.Ordinal)))
            throw new Exception("Server-side callback did not return to the client.");
    }
    catch
    {
        Console.WriteLine("BROWSER_ERRORS=" + string.Join(" | ", errors));
        Console.WriteLine("FORM_ERROR=" + await page.Locator("#xpscript-app").GetAttributeAsync("data-xpscript-error"));
        Console.WriteLine("FORM_RESULT=" + await page.Locator("#xpscript-app").GetAttributeAsync("data-xpscript-result"));
        throw;
    }
    if (errors.Count != 0) throw new Exception("Browser errors: " + string.Join(" | ", errors));
    Console.WriteLine("WASM_PLAYWRIGHT_PAGE_OK");
    Console.WriteLine("WASM_SERVERSIDE_EVENT_OK");
    }

    await page.GotoAsync(address + (serverOnly || readOnlyOnly || searchOnly || gridOnly || carouselOnly || accessibilityOnly ? "/" : "/server-ui.xps"), new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });
    if (eventsOnly)
    {
        var row = page.Locator("table[data-listview='customers'] tbody tr").First;
        await row.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        await page.EvaluateAsync("() => { window.__eventsOnlyContext = []; document.addEventListener('contextmenu', event => window.__eventsOnlyContext.push(String(event.defaultPrevented))); }");
        await row.EvaluateAsync("element => element.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2 }))");
        if (!(await page.EvaluateAsync<string[]>("() => window.__eventsOnlyContext")).SequenceEqual(new[] { "true" }))
            throw new Exception("Browser-WASM UIListView did not cancel its right-click context menu synchronously.");
        await page.WaitForFunctionAsync("() => document.querySelector('input[name=listEventResult]')?.value === 'onrightclick:customers:Ada'", null, new PageWaitForFunctionOptions { Timeout = 30000 });
        Console.WriteLine("WASM_LISTVIEW_RIGHT_CLICK_CANCEL_OK");
        return;
    }
    if (accessibilityOnly)
    {
        var hiddenInvalid = page.Locator("input[name='hiddenInvalid']");
        var focusTarget = page.Locator("input[name='focusTarget']");
        await focusTarget.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        if (await hiddenInvalid.GetAttributeAsync("autofocus") is not null)
            throw new Exception("A non-focusable invalid field received autofocus.");
        if (await focusTarget.GetAttributeAsync("autofocus") is null)
            throw new Exception("The first eligible invalid field did not receive autofocus.");
        Console.WriteLine("SERVER_WEB_ACCESSIBILITY_FIRST_INVALID_FOCUS_OK");
        return;
    }
    if (gridOnly)
    {
        var childAction = page.Locator("button[data-xps-button='childAction']");
        var enabledChild = page.Locator("input[name='enabledChild']");
        var lockedChild = page.Locator("input[name='lockedChild']");
        var gridToggle = page.Locator("button[data-xps-button='disable']");
        var gridEnable = page.Locator("button[data-xps-button='enable']");
        await enabledChild.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        await gridToggle.ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('#xps_field_enabledChild')?.hidden === true && document.querySelector('#xps_field_lockedChild')?.hidden === true", null, new PageWaitForFunctionOptions { Timeout = 10000 });
        if (!await childAction.IsDisabledAsync()) throw new Exception("Disabling a server-rendered grid did not disable its child button.");
        if (!await enabledChild.IsDisabledAsync() || !await lockedChild.IsDisabledAsync()) throw new Exception("Disabling a server-rendered grid did not disable all child controls.");
        await gridEnable.ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('[data-component-id=details]')?.hidden === false", null, new PageWaitForFunctionOptions { Timeout = 10000 });
        await page.WaitForFunctionAsync("() => document.querySelector('input[name=enabledChild]')?.disabled === false && document.querySelector('input[name=lockedChild]')?.disabled === true", null, new PageWaitForFunctionOptions { Timeout = 10000 });
        if (await enabledChild.IsDisabledAsync() || !await lockedChild.IsDisabledAsync()) throw new Exception("Re-enabling a server-rendered grid did not restore child-owned enabled state.");
        if (await childAction.IsDisabledAsync()) throw new Exception("Re-enabling a server-rendered grid did not re-enable its child button.");
        await childAction.ClickAsync();
        if (errors.Count != 0) throw new Exception("Server-rendered grid callback browser errors: " + string.Join(" | ", errors));
        await page.WaitForFunctionAsync("() => document.querySelector('input[name=eventResult]')?.value === 'onclick:childAction:childAction'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
        Console.WriteLine("SERVER_WEB_GRID_CHILD_EVENT_OK");
        if (errors.Count != 0) throw new Exception("Server-rendered grid state browser errors: " + string.Join(" | ", errors));
        Console.WriteLine("SERVER_WEB_GRID_INHERITED_STATE_OK");
        return;
    }
    if (carouselOnly)
    {
        var carousel = page.Locator("[data-carousel='slides']");
        await carousel.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        await carousel.Locator(".xpscript-uiform-carousel-next").ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('input[name=eventResult]')?.value === 'onchange:slides:1'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
        if (await carousel.GetAttributeAsync("data-carousel-index") != "1") throw new Exception("Server carousel did not advance to its next slide.");
        await carousel.Locator(".xpscript-uiform-carousel-next").ClickAsync();
        if (await carousel.GetAttributeAsync("data-carousel-index") != "1") throw new Exception("Server carousel did not keep its zero-based selected index.");
        if (errors.Count != 0) throw new Exception("Server carousel browser errors: " + string.Join(" | ", errors));
        Console.WriteLine("SERVER_WEB_CAROUSEL_NAVIGATION_OK");
        return;
    }
    if (searchOnly)
    {
        var search = page.Locator("input[name='product']");
        await search.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        var searchResponse = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var changeResponse = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Response += async (_, response) =>
        {
            if (response.Request.Method == "POST")
            {
                var body = await response.TextAsync();
                if (body.Contains("needle-value", StringComparison.Ordinal)) searchResponse.TrySetResult($"{response.Status}:{body}");
                if (body.Contains("CHANGED:product:needle", StringComparison.Ordinal)) changeResponse.TrySetResult($"{response.Status}:{body}");
            }
        };
        await search.FillAsync("needle");
        string responseBody;
        try { responseBody = await searchResponse.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        catch { throw new Exception("No server OnSearch response with options arrived. input=" + await search.EvaluateAsync<string>("element => element.outerHTML") + " errors=" + string.Join(" | ", errors)); }
        if (!responseBody.StartsWith("200:", StringComparison.Ordinal) || !responseBody.Contains("needle-value", StringComparison.Ordinal))
            throw new Exception("Server-rendered UI OnSearch returned unexpected event state: " + responseBody);
        await page.WaitForFunctionAsync("() => document.querySelector('#xps_options_product option')?.value === 'needle-value' && document.querySelector('#xps_options_product option')?.textContent === 'needle Display'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
        await search.EvaluateAsync("element => element.dispatchEvent(new Event('change', { bubbles: true }))");
        string changeBody;
        try { changeBody = await changeResponse.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        catch { throw new Exception("Server-rendered UI OnChange did not run independently after OnSearch. input=" + await search.EvaluateAsync<string>("element => element.outerHTML") + " errors=" + string.Join(" | ", errors)); }
        if (!changeBody.StartsWith("200:", StringComparison.Ordinal) || !changeBody.Contains("CHANGED:product:needle", StringComparison.Ordinal))
            throw new Exception("Server-rendered UI OnChange returned unexpected event state: " + changeBody);
        await page.WaitForFunctionAsync("() => document.querySelector('input[name=result]')?.value === 'CHANGED:product:needle'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
        if (errors.Count != 0) throw new Exception("Server-rendered OnSearch browser errors: " + string.Join(" | ", errors));
        Console.WriteLine("SERVER_WEB_ON_SEARCH_ONCHANGE_INDEPENDENT_OK");
        Console.WriteLine("SERVER_WEB_ON_SEARCH_OPTIONS_OK");
        return;
    }
    if (readOnlyOnly)
    {
        var readOnlyChoice = page.Locator("input[name='locked']");
        await readOnlyChoice.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        if (!await readOnlyChoice.EvaluateAsync<bool>("element => element.readOnly")) throw new Exception("Server-rendered read-only text field did not set the readOnly property.");
        await readOnlyChoice.EvaluateAsync("element => element.dispatchEvent(new Event('change', { bubbles: true }))");
        if (await page.Locator("input[name='result']").InputValueAsync() != "WAITING")
            throw new Exception("Server-rendered read-only choice dispatched its change handler.");
        if (errors.Count != 0) throw new Exception("Read-only server-rendered event browser errors: " + string.Join(" | ", errors));
        Console.WriteLine("SERVER_WEB_READONLY_CHOICE_OK");
        return;
    }
    var serverResult = page.Locator("input[name='result']");
    await serverResult.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
    if (await serverResult.InputValueAsync() != "WAITING") throw new Exception("Server-rendered UI event fixture did not render its initial value.");
    await page.Locator("input[name='action']").ClickAsync();
    try
    {
        await page.WaitForFunctionAsync("() => document.querySelector('input[name=result]')?.value === 'onclick:action:CLICK ME'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    }
    catch
    {
        Console.WriteLine("SERVER_UI_HTML=" + (await page.ContentAsync()).Replace('\n', ' ').Replace('\r', ' '));
        throw;
    }
    if (errors.Count != 0) throw new Exception("Server-rendered event browser errors: " + string.Join(" | ", errors));
    Console.WriteLine("SERVER_WEB_COMPONENT_EVENT_OK");
    var serverAction = page.Locator("input[name='action']");
    await serverAction.FocusAsync();
    await serverAction.EvaluateAsync("element => element.dispatchEvent(new KeyboardEvent('keydown', { key: 'q', code: 'KeyQ', ctrlKey: true, bubbles: true }))");
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=eventResult]')?.value === 'onkeydown:action:q:KeyQ:True:False'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    await serverAction.FillAsync("CHANGED");
    await serverAction.DispatchEventAsync("change");
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=eventResult]')?.value === 'onchange:action:CHANGED'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    await page.EvaluateAsync("() => { window.__serverContextPrevented = false; window.__serverEventOrder = []; document.addEventListener('contextmenu', event => { window.__serverContextPrevented = event.defaultPrevented; window.__serverEventOrder.push('contextmenu-bubble:' + event.defaultPrevented); }, { once: true }); }");
    await serverAction.EvaluateAsync("element => element.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2 }))");
    var contextOrder = await page.EvaluateAsync<string[]>("() => window.__serverEventOrder");
    if (!contextOrder.SequenceEqual(new[] { "contextmenu-bubble:true" }))
        throw new Exception("Server-rendered UI OnRightClick did not cancel contextmenu synchronously before callback completion: " + string.Join(",", contextOrder));
    await page.WaitForFunctionAsync("() => document.querySelector(\"input[name=result]\")?.value === \"onrightclick:action:CHANGED\"", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    if (!await page.EvaluateAsync<bool>("() => window.__serverContextPrevented === true"))
        throw new Exception("Server-rendered UI OnRightClick did not cancel the browser context menu.");
    Console.WriteLine("SERVER_WEB_RIGHT_CLICK_CANCEL_OK");
    await page.Locator("input[name='agreed']").CheckAsync();
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=checkboxResult]')?.value === 'onchange:agreed:True'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    Console.WriteLine("SERVER_WEB_SCALAR_CHECKBOX_EVENT_OK");
    await page.Locator("input[name='priority'][value='U']").CheckAsync();
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=radioResult]')?.value === 'onchange:priority:U'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    Console.WriteLine("SERVER_WEB_RADIO_EVENT_VALUE_OK");
    await page.Locator("input[name='tags'][value='SCI']").CheckAsync();
    await page.Locator("input[name='tags'][value='ART']").CheckAsync();
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=eventResult]')?.value === 'onchange:tags:2:SCI,ART'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    var selectedTagValues = await page.Locator("[data-xps-checkbox-group='tags']").EvaluateAsync<string[]>("element => Array.from(element.querySelectorAll('input:checked'), input => input.value)");
    if (!selectedTagValues.SequenceEqual(new[] { "SCI", "ART" })) throw new Exception("Server-rendered UICheckBoxGroup did not keep both selected values.");
    Console.WriteLine("SERVER_WEB_CHECKBOX_GROUP_EVENT_VALUES_OK");
    await page.GetByRole(AriaRole.Button, new() { Name = "Set choices" }).ClickAsync();
    try
    {
        await page.WaitForFunctionAsync("() => document.querySelector('input[name=priority][value=C]')?.checked === true && document.querySelector('input[name=priority][value=U]') === null && document.querySelector('input[name=priority][value=C]')?.parentElement.textContent === 'Critical' && document.querySelector('input[name=tags][value=ART]')?.checked === true && document.querySelector('input[name=tags][value=OPS]')?.checked === true && document.querySelector('input[name=tags][value=SCI]') === null && document.querySelector('input[name=tags][value=OPS]')?.parentElement.textContent === 'Operations'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    }
    catch
    {
        Console.WriteLine("SERVER_CHOICE_PATCH_HTML=" + (await page.ContentAsync()).Replace('\n', ' ').Replace('\r', ' '));
        throw;
    }
    Console.WriteLine("SERVER_WEB_CHOICE_STATE_PATCH_OK");
    await serverAction.EvaluateAsync("element => element.dispatchEvent(new KeyboardEvent('keyup', { key: 'q', code: 'KeyQ', shiftKey: true, bubbles: true }))");
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=eventResult]')?.value === 'onkeyup:action:q:KeyQ:False:True'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    var adaRow = page.Locator("table[data-listview='customers'] tbody tr").Filter(new LocatorFilterOptions { HasText = "Ada" });
    if (await adaRow.GetAttributeAsync("tabindex") != "0") throw new Exception("Server-rendered UIListView rows with keyboard handlers are not focusable.");
    await adaRow.FocusAsync();
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=listFocusResult]')?.value === 'onfocus:customers'", null, new PageWaitForFunctionOptions { Timeout = 30000 });
    await adaRow.EvaluateAsync("element => element.dispatchEvent(new KeyboardEvent('keydown', { key: 'k', code: 'KeyK', ctrlKey: true, bubbles: true }))");
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=listKeyDownResult]')?.value === 'onkeydown:customers:k:KeyK'", null, new PageWaitForFunctionOptions { Timeout = 30000 });
    await adaRow.EvaluateAsync("element => element.dispatchEvent(new KeyboardEvent('keyup', { key: 'k', code: 'KeyK', shiftKey: true, bubbles: true }))");
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=listKeyUpResult]')?.value === 'onkeyup:customers:k:KeyK'", null, new PageWaitForFunctionOptions { Timeout = 30000 });
    await adaRow.ClickAsync();
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=listEventResult]')?.value === 'onclick:customers:Ada'", null, new PageWaitForFunctionOptions { Timeout = 30000 });
    await adaRow.DispatchEventAsync("dblclick");
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=listEventResult]')?.value === 'ondoubleclick:customers:Ada'", null, new PageWaitForFunctionOptions { Timeout = 30000 });
    await page.EvaluateAsync("() => { window.__serverListContextOrder = []; document.addEventListener('contextmenu', event => window.__serverListContextOrder.push('bubble:' + event.defaultPrevented)); }");
    await adaRow.EvaluateAsync("element => element.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2 }))");
    var listContextOrder = await page.EvaluateAsync<string[]>("() => window.__serverListContextOrder");
    if (!listContextOrder.SequenceEqual(new[] { "bubble:true" }))
        throw new Exception("Server-rendered UIListView OnRightClick did not cancel contextmenu synchronously.");
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=listEventResult]')?.value === 'onrightclick:customers:Ada'", null, new PageWaitForFunctionOptions { Timeout = 30000 });
    if (await page.EvaluateAsync<string[]>("() => window.__serverListContextOrder").ContinueWith(task => task.Result.Count(value => value == "bubble:true")) != 1)
        throw new Exception("Server-rendered UIListView OnRightClick did not dispatch once with the clicked row.");
    await page.Locator("input[name='action']").FocusAsync();
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=listFocusResult]')?.value === 'onblur:customers'", null, new PageWaitForFunctionOptions { Timeout = 30000 });
    Console.WriteLine("SERVER_WEB_LISTVIEW_ROW_EVENTS_OK");
    var beforeButtonClickUrl = page.Url;
    var buttonRequests = new List<string>();
    page.Request += (_, request) =>
    {
        if (request.Url.Contains("server-ui.xps", StringComparison.Ordinal))
            buttonRequests.Add(request.Method + " " + request.Url);
    };
    await page.GetByRole(AriaRole.Button, new() { Name = "Save without submit" }).ClickAsync();
    await page.WaitForFunctionAsync("() => document.querySelector('input[name=buttonResult]')?.value === 'onclick:save:1'", null, new PageWaitForFunctionOptions { Timeout = 10000 });
    if (page.Url != beforeButtonClickUrl) throw new Exception("Server-rendered UIButton.OnClick also submitted the form.");
    Console.WriteLine("SERVER_WEB_BUTTON_NO_SUBMIT_OK");
    if (errors.Count != 0) throw new Exception("Server-rendered payload browser errors: " + string.Join(" | ", errors));
    Console.WriteLine("SERVER_WEB_EVENT_PAYLOADS_OK");
}
finally
{
    if (!string.Equals(Environment.GetEnvironmentVariable("XPSCRIPT_KEEP_WASM_TEST_ROOT"), "1", StringComparison.Ordinal))
    {
        try { Directory.Delete(root, true); } catch { }
    }
    else Console.WriteLine("WASM_TEST_ROOT=" + root);
}
