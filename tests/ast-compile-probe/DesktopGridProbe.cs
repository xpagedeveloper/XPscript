using Avalonia.Controls;
using Avalonia;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Text.Json;
using XPScript.UI.Desktop;

internal static class DesktopGridProbe
{
    public static async Task RunAsync()
    {
        VerifyDesktopMediaEventDocument();
        await VerifyFormRightClickRoutingAsync();
        await VerifyListViewEventAsync();
        await Dispatcher.UIThread.InvokeAsync(VerifyChoiceStateAfterReactiveUpdate);
        await VerifyMultiChoiceEventAsync();
        await VerifyAutocompleteProviderAsync();
        await VerifyPanelCompositionAsync();
        VerifyDesktopCarouselEventBridge();
        await VerifyGridCallbackStateAsync();
        const string request = """
        {"title":"Grid regression","width":400,"height":320,
         "grids":[{"name":"outer","columns":1,"enabled":false},{"name":"inner","columns":1,"parentId":"outer","font":"Arial","fontSize":18,"width":360,"height":180}],
         "fields":[{"name":"edit","label":"Edit","type":"TextField","options":[],"parentId":"inner","siblingIndex":2},
                   {"name":"locked","label":"Locked","type":"TextField","options":[],"parentId":"inner","siblingIndex":0,"enabled":false}],
         "buttons":[{"name":"save","label":"Save","style":"Default","parentId":"inner","siblingIndex":1,"layoutRow":2,"layoutColumn":1,"columnSpan":1,"rowSpan":1,"enabled":true,"visible":true}]}
        """;
        var host = typeof(DesktopFormHost);
        var desktopListHost = typeof(DesktopFormHost).Assembly.GetType("XPScript.UI.Desktop.DesktopListViewHost")
            ?? throw new Exception("Desktop standalone UIListView host is missing.");
        var dispatchPointerEvent = desktopListHost.GetMethod("DispatchPointerEvent", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?? throw new Exception("Desktop standalone UIListView pointer dispatcher is missing.");
        var standaloneTokens = new List<string>();
        var standaloneValues = new List<string>();
        object?[] rightClickArgs = [true, true, 0, (Func<string, string, string>)((token, value) => { standaloneTokens.Add(token); standaloneValues.Add(value); return "state"; }), string.Empty];
        if (!(bool)dispatchPointerEvent.Invoke(null, rightClickArgs)! || (string)rightClickArgs[4]! != "state" ||
            !standaloneTokens.SequenceEqual(new[] { "rightclick" }) || !standaloneValues.SequenceEqual(new[] { "0" }))
            throw new Exception("Desktop standalone UIListView right-click did not dispatch exactly once with the row under the pointer.");
        object?[] noRowArgs = [true, true, -1, (Func<string, string, string>)((_, _) => throw new Exception("Right-click on empty list space must not dispatch.")), string.Empty];
        if ((bool)dispatchPointerEvent.Invoke(null, noRowArgs)!)
            throw new Exception("Desktop standalone UIListView dispatched right-click without a hit-tested row.");
        Console.WriteLine("DESKTOP_LISTVIEW_RIGHT_CLICK_POINTER_ROW_OK");
        var windowGetter = host.GetMethod("GetWindowForTests", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var run = Task.Run(() => DesktopFormHost.ShowDialog(request));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!run.IsCompleted)
        {
            await Task.Delay(100, timeout.Token);
            if (Avalonia.Application.Current is null) continue;
            var checkedWindow = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (windowGetter.Invoke(null, null) is not Window window) return false;
                try
                {
                    var save = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == "Save");
                    if (save.Parent is not Grid grid || grid.Children.Count != 3 || Grid.GetRow(save) != 1 || Grid.GetColumn(save) != 0)
                        throw new Exception("Button did not render in its component-owned grid position between field siblings.");
                    var configuredEditor = grid.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
                    var innerGrid = window.GetVisualDescendants().OfType<Grid>().FirstOrDefault(candidate => candidate.Width == 360);
                    if (configuredEditor?.FontSize != 18 || configuredEditor.FontFamily?.Name != "Arial" || innerGrid?.Height != 180)
                        throw new Exception($"Desktop nested grid did not apply its configured dimensions and typography (font={configuredEditor?.FontFamily?.Name}/{configuredEditor?.FontSize}, grid={innerGrid?.Width}/{innerGrid?.Height}).");
                    var renderedOrder = grid.Children.Select(control => control switch
                    {
                        StackPanel fieldPanel => fieldPanel.Children.OfType<TextBlock>().FirstOrDefault()?.Text,
                        Button button => button.Content?.ToString(),
                        _ => null
                    }).ToArray();
                    if (!renderedOrder.SequenceEqual(["Locked", "Save", "Edit"]))
                        throw new Exception("Desktop renderer did not preserve component sibling order: " + string.Join(",", renderedOrder));
                    var editors = grid.GetVisualDescendants().OfType<TextBox>().ToArray();
                    if (editors.Length != 2 || editors.Any(e => e.IsEffectivelyEnabled || !e.IsEffectivelyVisible) || save.IsEffectivelyEnabled)
                        throw new Exception("Disabled grid did not gate visible children.");
                    grid.GetVisualAncestors().OfType<StackPanel>().Single(p => !p.IsEnabled).IsEnabled = true;
                    if (editors[0].IsEffectivelyEnabled || !editors[1].IsEffectivelyEnabled || !save.IsEffectivelyEnabled)
                        throw new Exception("Child state was lost when enabling the grid.");
                    return true;
                }
                finally { window.Close(); }
            });
            if (!checkedWindow) continue;
            await run.WaitAsync(timeout.Token);
            Console.WriteLine("DESKTOP_GRID_RESTORE_OK");
            return;
        }
        await run;
        throw new Exception("Grid window closed before inspection.");
    }

    private static void VerifyDesktopCarouselEventBridge()
    {
        var bridge = typeof(DesktopFormHost).Assembly.GetType("XPScript.UI.Desktop.XpsUIDesktopRuntimeBridge")!;
        var createHtml = bridge.GetMethod("CreateCarouselHtml", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var fieldType = typeof(DesktopFormHost).Assembly.GetType("XPScript.UI.Desktop.DesktopFormField")!;
        var options = Array.CreateInstance(typeof(DesktopFormOption), 0);
        var field = Activator.CreateInstance(fieldType, "slides", "Slides", "Carousel", false, null, null, null, null, null, options)!;
        fieldType.GetProperty("CarouselSources")!.SetValue(field, new[] { "data:image/png;base64,AA==", "data:image/png;base64,AQ==" });
        fieldType.GetProperty("OnChangeHandler")!.SetValue(field, "SlideChanged");
        var html = (string)createHtml.Invoke(null, [field])!;
        if (!html.Contains("kind:'xps-carousel'", StringComparison.Ordinal) ||
            !html.Contains("field:\"slides\"", StringComparison.Ordinal) ||
            !html.Contains("index:i", StringComparison.Ordinal) ||
            !html.Contains("window.invokeCSharpAction", StringComparison.Ordinal))
            throw new Exception("Desktop carousel HTML did not emit the registered slide-change event.");
        var parsedRequest = XpsUIDesktopRuntimeBridge.ParseRequest(JsonSerializer.Serialize(new DesktopFormRequest("Carousel", 320, 240, true, [
            new DesktopFormField("slides", "Slides", "Carousel", false, null, null, null, null, null, Array.Empty<DesktopFormOption>())
            {
                OnChangeHandler = "SlideChanged",
                CarouselSources = ["data:image/png;base64,AA==", "data:image/png;base64,AQ=="]
            }
        ]) { InstanceId = "carousel-parse-probe" }));
        var parsedCarousel = parsedRequest.Fields.Single();
        if (parsedCarousel.Type != "WebView" || parsedCarousel.WebViewHtml.Length == 0 ||
            parsedCarousel.OnChangeHandler != "SlideChanged" || parsedCarousel.CarouselSources.Count != 2)
            throw new Exception("Desktop carousel request was not transformed into a WebView while preserving its event metadata.");
        var tryRead = typeof(DesktopFormHost).Assembly.GetType("XPScript.UI.Desktop.DesktopMediaHost")!
            .GetMethod("TryReadCarouselEvent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        object?[] valid = ["{\"kind\":\"xps-carousel\",\"field\":\"slides\",\"index\":1}", "slides", 2, -1];
        if (!(bool)tryRead.Invoke(null, valid)! || (int)valid[3]! != 1)
            throw new Exception("Desktop carousel message did not preserve the selected slide index.");
        foreach (var rejected in new[]
        {
            "not json",
            "{\"kind\":7,\"field\":\"slides\",\"index\":1}",
            "{\"kind\":\"xps-carousel\",\"field\":7,\"index\":1}",
            "{\"kind\":\"xps-carousel\",\"field\":\"other\",\"index\":1}",
            "{\"kind\":\"xps-carousel\",\"field\":\"slides\",\"index\":2}",
            "{\"kind\":\"xps-media\",\"field\":\"slides\",\"index\":1}"
        })
        {
            object?[] invalid = [rejected, "slides", 2, -1];
            if ((bool)tryRead.Invoke(null, invalid)!) throw new Exception("Desktop carousel bridge accepted an invalid or unauthorized message: " + rejected);
        }
        Console.WriteLine("DESKTOP_CAROUSEL_EVENT_BRIDGE_OK");
    }

    private static async Task VerifyGridCallbackStateAsync()
    {
        const string request = """
        {"title":"Grid callback state","width":400,"height":240,
         "grids":[{"name":"outer","columns":1,"enabled":false},{"name":"lockedOuter","columns":1,"enabled":false}],
         "fields":[{"name":"enabledChild","label":"Enabled child","type":"TextField","parentId":"outer","options":[]},
                   {"name":"disabledChild","label":"Disabled child","type":"TextField","parentId":"outer","enabled":false,"options":[]},
                   {"name":"fieldPatchChild","label":"Field patch child","type":"TextField","parentId":"lockedOuter","options":[]}],
         "buttons":[{"name":"toggle","label":"Toggle","style":"Default","parentId":"outer","enabled":true,"visible":true,"onClick":"Toggle"},
                    {"name":"fieldPatch","label":"Field patch","style":"Default","parentId":"lockedOuter","enabled":true,"visible":true,"onClick":"FieldPatch"}]}
        """;
        var host = typeof(DesktopFormHost);
        var windowGetter = host.GetMethod("GetWindowForTests", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var run = Task.Run(() => DesktopFormHost.ShowDialog(request, (token, _) =>
            token switch
            {
                "click:toggle" => """{"grids":[{"id":"outer","enabled":true}]}""",
                "click:fieldPatch" => """{"fields":[{"name":"fieldPatchChild","enabled":true}]}""",
                _ => "{}"
            }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!run.IsCompleted)
        {
            await Task.Delay(100, timeout.Token);
            if (Avalonia.Application.Current is null) continue;
            var checkedWindow = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (windowGetter.Invoke(null, null) is not Window window) return false;
                try
                {
                    var fields = window.GetVisualDescendants().OfType<StackPanel>()
                        .Where(panel => panel.Children.OfType<TextBlock>().Any(label => label.Text is "Enabled child" or "Disabled child" or "Field patch child"))
                        .ToDictionary(panel => panel.Children.OfType<TextBlock>().First(label => label.Text is "Enabled child" or "Disabled child" or "Field patch child").Text switch
                        {
                            "Enabled child" => "enabledChild",
                            "Disabled child" => "disabledChild",
                            _ => "fieldPatchChild"
                        },
                            panel => panel.Children.OfType<TextBox>().Single(), StringComparer.Ordinal);
                    var buttons = window.GetVisualDescendants().OfType<Button>()
                        .Where(button => button.Content?.ToString() is "Toggle" or "Field patch")
                        .ToDictionary(button => button.Content!.ToString()!, StringComparer.Ordinal);
                    var toggle = buttons["Toggle"];
                    if (fields.Count != 3 || fields.Values.Any(field => field.IsEffectivelyEnabled) || toggle.IsEffectivelyEnabled)
                        throw new Exception("Desktop callback grid regression did not start disabled.");
                    toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    if (!fields["enabledChild"].IsEffectivelyEnabled || fields["disabledChild"].IsEffectivelyEnabled || !toggle.IsEffectivelyEnabled)
                        throw new Exception("Desktop grid callback did not restore child-owned enabled state.");
                    buttons["Field patch"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    if (fields["fieldPatchChild"].IsEffectivelyEnabled)
                        throw new Exception("A field-only callback enabled a component under its disabled parent grid.");
                    return true;
                }
                finally { window.Close(); }
            });
            if (!checkedWindow) continue;
            await run.WaitAsync(timeout.Token);
            Console.WriteLine("DESKTOP_GRID_CALLBACK_STATE_OK");
            Console.WriteLine("DESKTOP_GRID_FIELD_PATCH_INHERITANCE_OK");
            return;
        }
        await run;
        throw new Exception("Grid callback window closed before inspection.");
    }

    private static void VerifyDesktopMediaEventDocument()
    {
        var mediaType = typeof(DesktopFormHost).Assembly.GetType("XPScript.UI.Desktop.DesktopMediaHost")!;
        var buildHtml = mediaType.GetMethod("BuildHtmlWithSource", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var html = (string)buildHtml.Invoke(null, ["Audio", "media.mp3", "Sound", "sound"] )!;
        foreach (var expected in new[] { "<audio", "field=\"sound\"", "'play','pause','ended','error'", "kind:'xps-media'", "window.invokeCSharpAction" })
            if (!html.Contains(expected, StringComparison.Ordinal)) throw new Exception("Desktop media event document is missing " + expected);
        if (html.Contains("<video", StringComparison.Ordinal)) throw new Exception("Desktop audio document unexpectedly used a video element.");
        var videoHtml = (string)buildHtml.Invoke(null, ["Video", "media.mp4", "Film", "film"] )!;
        if (!videoHtml.Contains("<video", StringComparison.Ordinal) || !videoHtml.Contains("field=\"film\"", StringComparison.Ordinal))
            throw new Exception("Desktop video event document did not retain the video element and field ID.");
        var tryRead = mediaType.GetMethod("TryReadEvent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        object?[] args = ["{\"kind\":\"xps-media\",\"field\":\"sound\",\"event\":\"ended\",\"value\":{\"position\":8,\"duration\":8,\"isPlaying\":false}}", "sound", null, null];
        if (!(bool)tryRead.Invoke(null, args)! || (string)args[2]! != "ended" || (string)args[3]! != "{\"position\":8,\"duration\":8,\"isPlaying\":false}")
            throw new Exception("Desktop media message did not preserve the ended event and JSON value.");
        if (!html.Contains("position:Math.round(media.currentTime*1000)", StringComparison.Ordinal) ||
            !html.Contains("Math.round(media.duration*1000)", StringComparison.Ordinal) ||
            !html.Contains("isPlaying:!media.paused", StringComparison.Ordinal))
            throw new Exception("Desktop media document does not use the shared Android media event payload properties.");
        foreach (var rejected in new[]
        {
            "not json",
            "{\"kind\":\"xps-media\",\"field\":\"other\",\"event\":\"play\",\"value\":{}}",
            "{\"kind\":\"xps-media\",\"field\":\"sound\",\"event\":\"navigate\",\"value\":{}}",
            "{\"kind\":7,\"field\":\"sound\",\"event\":\"play\",\"value\":{}}"
        })
        {
            object?[] rejectedArgs = [rejected, "sound", null, null];
            if ((bool)tryRead.Invoke(null, rejectedArgs)!) throw new Exception("Desktop media bridge accepted an invalid or unauthorized message: " + rejected);
        }
        Console.WriteLine("DESKTOP_MEDIA_EVENT_DOCUMENT_OK");
    }

    private static void VerifyChoiceStateAfterReactiveUpdate()
    {
        var hostAssembly = typeof(DesktopFormHost).Assembly;
        var fieldType = hostAssembly.GetType("XPScript.UI.Desktop.DesktopFormField")!;
        var optionType = hostAssembly.GetType("XPScript.UI.Desktop.DesktopFormOption")!;
        var option = Activator.CreateInstance(optionType, "Enabled choice", "enabled")!;
        var options = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(optionType))!;
        options.Add(option);
        var field = Activator.CreateInstance(fieldType, "choice", "Choice", "CheckBoxGroup", false, null, null, null, null, null, options)!;
        var editor = new StackPanel { IsEnabled = false };
        var update = typeof(DesktopFormHost).GetMethod("ApplyReactiveUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        update.Invoke(null, [field, editor, null, options, new[] { "enabled" }]);
        var choice = editor.Children.OfType<CheckBox>().Single();
        if (choice.IsEnabled || choice.IsChecked != true)
            throw new Exception("Desktop choice component did not preserve its disabled editor state after reactive option replacement.");
        Console.WriteLine("DESKTOP_CHOICE_ENABLED_PATCH_OK");
    }

    private static async Task VerifyMultiChoiceEventAsync()
    {
        const string request = """
        {"title":"Multi-choice event","width":400,"height":240,
         "fields":[{"name":"interests","label":"Interests","type":"CheckBoxGroup","options":[{"tag":"Science","value":"SCI"},{"tag":"Art","value":"ART"}],"changeCallback":true,"values":[]}]}
        """;
        var host = typeof(DesktopFormHost);
        var windowGetter = host.GetMethod("GetWindowForTests", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var callbackCount = 0;
        var statePatch = """{"fields":[{"name":"interests","options":[{"tag":"Operations","value":"OPS"},{"tag":"Art studio","value":"ART"}],"values":["OPS"]}]}""";
        var run = Task.Run(() => DesktopFormHost.ShowDialog(request, (token, value) =>
        {
            if (token != "change:interests") throw new Exception("Unexpected multi-choice callback: " + token);
            callbackCount++;
            return callbackCount == 1 ? "{}" : statePatch;
        }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!run.IsCompleted)
        {
            await Task.Delay(100, timeout.Token);
            if (Avalonia.Application.Current is null) continue;
            var checkedWindow = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (windowGetter.Invoke(null, null) is not Window window) return false;
                try
                {
                    var checkboxes = window.GetVisualDescendants().OfType<CheckBox>().Where(item => item.Tag is "SCI" or "ART").ToArray();
                    if (checkboxes.Length != 2) throw new Exception("Desktop checkbox group did not render both options.");
                    checkboxes.Single(item => Equals(item.Tag, "SCI")).IsChecked = true;
                    checkboxes.Single(item => Equals(item.Tag, "ART")).IsChecked = true;
                    Dispatcher.UIThread.RunJobs();
                    Dispatcher.UIThread.RunJobs();
                    var updated = window.GetVisualDescendants().OfType<CheckBox>().Where(item => item.Tag is "OPS" or "ART" or "SCI").ToArray();
                    if (updated.Length != 2 || updated.Single(item => Equals(item.Tag, "OPS")).IsChecked != true || updated.Single(item => Equals(item.Tag, "ART")).IsChecked != false || updated.Any(item => Equals(item.Tag, "SCI")))
                        throw new Exception("Desktop checkbox-group callback did not replace options and restore selected values.");
                    if (!Equals(updated.Single(item => Equals(item.Tag, "OPS")).Content, "Operations") || !Equals(updated.Single(item => Equals(item.Tag, "ART")).Content, "Art studio"))
                        throw new Exception("Desktop checkbox-group callback did not update option labels.");
                    return true;
                }
                finally { window.Close(); }
            });
            if (!checkedWindow) continue;
            await run.WaitAsync(timeout.Token);
            if (callbackCount < 2) throw new Exception("Desktop checkbox-group change did not dispatch both selection changes.");
            Console.WriteLine("DESKTOP_CHOICE_GROUP_EVENT_OK");
            Console.WriteLine("DESKTOP_CHOICE_STATE_PATCH_OK");
            return;
        }
        await run;
        throw new Exception("Multi-choice window closed before inspection.");
    }

    private static async Task VerifyAutocompleteProviderAsync()
    {
        const string request = """
        {"title":"Autocomplete provider","width":400,"height":240,
         "fields":[{"name":"product","label":"Product","type":"AutoCompleteField","options":[],"onSearchHandler":"FindProducts"}]}
        """;
        var host = typeof(DesktopFormHost);
        var windowGetter = host.GetMethod("GetWindowForTests", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var callbackTokens = new List<string>();
        var callbackValues = new List<string>();
        var run = Task.Run(() => DesktopFormHost.ShowDialog(request, (token, value) =>
        {
            callbackTokens.Add(token);
            callbackValues.Add(value);
            return """{"fields":[{"name":"product","value":"needle-value","options":[{"tag":"needle display","value":"needle-value"}]}]}""";
        }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!run.IsCompleted)
        {
            await Task.Delay(100, timeout.Token);
            if (Avalonia.Application.Current is null) continue;
            var checkedWindow = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (windowGetter.Invoke(null, null) is not Window window) return false;
                try
                {
                    var combo = window.GetVisualDescendants().OfType<ComboBox>().Single();
                    combo.Text = "needle";
                    Dispatcher.UIThread.RunJobs();
                    if (callbackTokens.Count != 1 || callbackTokens[0] != "search:product" || callbackValues[0] != "needle")
                        throw new Exception("Desktop UIAutoComplete did not dispatch the typed query to OnSearch.");
                    var options = combo.ItemsSource?.Cast<DesktopFormOption>().ToArray() ?? Array.Empty<DesktopFormOption>();
                    if (options.Length != 1 || options[0].Tag != "needle display" || options[0].Value != "needle-value")
                        throw new Exception("Desktop UIAutoComplete did not apply provider option text/value pairing.");
                    return true;
                }
                finally { window.Close(); }
            });
            if (!checkedWindow) continue;
            await run.WaitAsync(timeout.Token);
            Console.WriteLine("DESKTOP_AUTOCOMPLETE_PROVIDER_OK");
            return;
        }
        await run;
        throw new Exception("Autocomplete window closed before inspection.");
    }

    private static async Task VerifyPanelCompositionAsync()
    {
        const string request = """
        {"title":"Panel composition","width":400,"height":240,"gridColumns":1,
         "fields":[{"name":"details","id":"details","label":"Details","type":"Panel","options":[],"siblingIndex":0},
                   {"name":"title","id":"title","label":"Nested title","type":"TextField","options":[],"parentId":"details","siblingIndex":0}]}
        """;
        var host = typeof(DesktopFormHost);
        var windowGetter = host.GetMethod("GetWindowForTests", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var run = Task.Run(() => DesktopFormHost.ShowDialog(request));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!run.IsCompleted)
        {
            await Task.Delay(100, timeout.Token);
            if (Avalonia.Application.Current is null) continue;
            var checkedWindow = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (windowGetter.Invoke(null, null) is not Window window) return false;
                try
                {
                    var panel = window.GetVisualDescendants().OfType<Border>().Single(border =>
                        border.Child is StackPanel content && content.GetVisualDescendants().OfType<TextBlock>().Any(block => block.Text == "Nested title"));
                    var content = (StackPanel)panel.Child!;
                    var nestedLabel = content.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text == "Nested title");
                    if (!nestedLabel.GetVisualAncestors().Contains(content))
                        throw new Exception("Desktop panel did not render its child component inside panel content.");
                    return true;
                }
                finally { window.Close(); }
            });
            if (!checkedWindow) continue;
            await run.WaitAsync(timeout.Token);
            Console.WriteLine("DESKTOP_PANEL_COMPOSITION_OK");
            return;
        }
        await run;
        throw new Exception("Panel window closed before inspection.");
    }

    private static async Task VerifyFormRightClickRoutingAsync()
    {
        const string request = """
        {"title":"UIForm right-click","width":420,"height":320,
         "fields":[{"name":"text","label":"Text","type":"TextField","options":[],"value":"value"}],
         "grids":[{"name":"outer","id":"outer","columns":1,"width":300}],
         "buttons":[{"name":"save","label":"Save","style":"Default","enabled":true,"visible":true}] ,
         "onRightClick":"FormRightClicked"}
        """;
        var host = typeof(DesktopFormHost);
        var windowGetter = host.GetMethod("GetWindowForTests", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var callbackTokens = new List<string>();
        var callbackValues = new List<string>();
        var run = Task.Run(() => DesktopFormHost.ShowDialog(request, (token, value) =>
        {
            callbackTokens.Add(token);
            callbackValues.Add(value);
            return "{}";
        }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!run.IsCompleted)
        {
            await Task.Delay(100, timeout.Token);
            if (Avalonia.Application.Current is null) continue;
            var inspected = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (windowGetter.Invoke(null, null) is not Window window) return false;
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var editor = window.GetVisualDescendants().OfType<TextBox>().First(candidate => candidate.Text == "value");
                    var button = window.GetVisualDescendants().OfType<Button>().Single(candidate => candidate.Content?.ToString() == "Save");
                    var grid = window.GetVisualDescendants().OfType<Grid>().Single(candidate => Math.Abs(candidate.Width - 300) < 0.1);
                    foreach (var target in new Control[] { editor, button, grid })
                    {
                        target.RaiseEvent(new PointerReleasedEventArgs(target, new Pointer(1, PointerType.Mouse, true), target,
                            new Point(2, 2), 1, new PointerPointProperties(RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonReleased),
                            KeyModifiers.None, MouseButton.Right) { RoutedEvent = InputElement.PointerReleasedEvent });
                    }
                    var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().First(candidate => candidate.Content is StackPanel);
                    scroll.RaiseEvent(new PointerReleasedEventArgs(scroll, new Pointer(1, PointerType.Mouse, true), scroll,
                        new Point(2, 2), 1, new PointerPointProperties(RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonReleased),
                        KeyModifiers.None, MouseButton.Right) { RoutedEvent = InputElement.PointerReleasedEvent });
                    return true;
                }
                finally { window.Close(); }
            });
            if (!inspected) continue;
            await run.WaitAsync(timeout.Token);
            foreach (var token in new[] { "rightclick:text", "rightclick:save", "rightclick:outer", "rightclick:__xps_uiform" })
                if (callbackTokens.Count(candidate => candidate == token) != 1)
                    throw new Exception("Desktop UIForm right-click did not reach the form exactly once for " + token + ": " + string.Join(",", callbackTokens));
            Console.WriteLine("DESKTOP_UIFORM_RIGHTCLICK_ALL_COMPONENTS_OK");
            return;
        }
        await run;
        throw new Exception("UIForm right-click routing window closed before inspection.");
    }

    private static async Task VerifyListViewEventAsync()
    {
        const string request = """
        {"title":"List regression","width":400,"height":320,
         "fields":[{"name":"customers","label":"Customers","type":"ListView","options":[],
                    "listViewColumns":["id|ID","name|Name"],
                    "listViewRows":[{"id":"42","name":"Ada"},{"id":"43","name":"Grace"}],
                    "multiSelect":true,"onClick":"Clicked","onDoubleClick":"DoubleClicked","onRightClick":"RightClicked",
                    "onFocus":"Focused","onBlur":"Blurred","onKeyDown":"KeyDown","onKeyUp":"KeyUp"}]}
        """;
        var host = typeof(DesktopFormHost);
        var windowGetter = host.GetMethod("GetWindowForTests", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var callbackTokens = new List<string>();
        var callbackValues = new List<string>();
        var run = Task.Run(() => DesktopFormHost.ShowDialog(request, (token, value) =>
        {
            callbackTokens.Add(token);
            callbackValues.Add(value);
            return "{}";
        }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!run.IsCompleted)
        {
            await Task.Delay(100, timeout.Token);
            if (Avalonia.Application.Current is null) continue;
            var checkedWindow = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (windowGetter.Invoke(null, null) is not Window window) return false;
                try
                {
                    var list = window.GetVisualDescendants().OfType<ListBox>().Single();
                    if (list.ItemsSource is not IEnumerable<int> rows || !rows.SequenceEqual([0, 1]))
                        throw new Exception("Desktop UIListView did not render both row indexes.");
                    var rowResolver = typeof(DesktopFormHost).GetMethod("ListViewRowIndexAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                        ?? throw new Exception("Desktop UIListView hit-test helper is missing.");
                    Dispatcher.UIThread.RunJobs();
                    if (list.ContainerFromIndex(0) is not Control firstRow ||
                        Convert.ToInt32(rowResolver.Invoke(null, [list, firstRow.Bounds.Center])) != 0)
                        throw new Exception("Desktop UIListView hit testing did not resolve the first rendered row independently of selection.");
                    if (Convert.ToInt32(rowResolver.Invoke(null, [list, new Avalonia.Point(-1, -1)])) != -1)
                        throw new Exception("Desktop UIListView hit testing mapped empty space to a row.");
                    list.SelectedIndex = 1;
                    Dispatcher.UIThread.RunJobs();
                    (list.SelectedItems ?? throw new Exception("Desktop UIListView multi-select collection is unavailable.")).Add(0);
                    Dispatcher.UIThread.RunJobs();
                    if (Convert.ToInt32(rowResolver.Invoke(null, [list, firstRow.Bounds.Center])) != 0)
                        throw new Exception("Desktop UIListView hit testing substituted the selected row for the row under the pointer.");
                    list.Focus();
                    list.RaiseEvent(new KeyEventArgs
                    {
                        RoutedEvent = InputElement.KeyDownEvent,
                        Key = Key.K,
                        PhysicalKey = PhysicalKey.K,
                        KeySymbol = "k",
                        KeyModifiers = KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift | KeyModifiers.Meta
                    });
                    list.RaiseEvent(new KeyEventArgs
                    {
                        RoutedEvent = InputElement.KeyUpEvent,
                        Key = Key.K,
                        PhysicalKey = PhysicalKey.K,
                        KeySymbol = "k",
                        KeyModifiers = KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift | KeyModifiers.Meta
                    });
                    return true;
                }
                finally { window.Close(); }
            });
            if (!checkedWindow) continue;
            await run.WaitAsync(timeout.Token);
            if (callbackTokens.Count(token => token == "selection:customers") != 2 || callbackTokens.Contains("click:customers"))
                throw new Exception("Desktop UIListView keyboard selection must update selection state without firing OnClick; got " + string.Join(",", callbackTokens));
            var selectionIndex = callbackTokens.LastIndexOf("selection:customers");
            using (var state = JsonDocument.Parse(callbackValues[selectionIndex]))
            {
                var selected = state.RootElement.GetProperty("selectedIndexes");
                if (selected.GetArrayLength() != 2 || selected[0].GetInt32() != 1 || selected[1].GetInt32() != 0)
                    throw new Exception("Desktop UIListView multi-selection update did not preserve both selected row indexes.");
            }
            var keyIndex = callbackTokens.IndexOf("keydown:customers");
            if (keyIndex < 0)
                throw new Exception("Desktop UIListView keydown handler did not dispatch: " + string.Join(",", callbackTokens));
            using (var keyState = JsonDocument.Parse(callbackValues[keyIndex]))
                if (keyState.RootElement.GetProperty("key").GetString() != "k" ||
                    keyState.RootElement.GetProperty("code").GetString() != "KeyK" ||
                    !keyState.RootElement.GetProperty("ctrlKey").GetBoolean() ||
                    !keyState.RootElement.GetProperty("altKey").GetBoolean() ||
                    !keyState.RootElement.GetProperty("shiftKey").GetBoolean() ||
                    !keyState.RootElement.GetProperty("metaKey").GetBoolean())
                    throw new Exception("Desktop UIListView keydown payload did not preserve key and modifiers: " + callbackValues[keyIndex]);
            var keyUpIndex = callbackTokens.IndexOf("keyup:customers");
            if (keyUpIndex < 0)
                throw new Exception("Desktop UIListView keyup handler did not dispatch: " + string.Join(",", callbackTokens));
            if (keyIndex >= keyUpIndex)
                throw new Exception("Desktop UIListView keyboard event ordering changed; keydown must precede keyup.");
            using (var keyUpState = JsonDocument.Parse(callbackValues[keyUpIndex]))
                if (keyUpState.RootElement.GetProperty("key").GetString() != "k" ||
                    keyUpState.RootElement.GetProperty("code").GetString() != "KeyK" ||
                    !keyUpState.RootElement.GetProperty("ctrlKey").GetBoolean() ||
                    !keyUpState.RootElement.GetProperty("altKey").GetBoolean() ||
                    !keyUpState.RootElement.GetProperty("shiftKey").GetBoolean() ||
                    !keyUpState.RootElement.GetProperty("metaKey").GetBoolean())
                    throw new Exception("Desktop UIListView keyup payload did not preserve key and all modifiers.");
            foreach (var focusToken in new[] { "focus:customers", "blur:customers" })
            {
                var focusIndex = callbackTokens.IndexOf(focusToken);
                if (focusIndex < 0)
                    throw new Exception("Desktop UIListView focus event payload mismatch: " + string.Join(",", callbackTokens.Select((token, index) => token + "=" + callbackValues[index])));
                using var focusState = JsonDocument.Parse(callbackValues[focusIndex]);
                var indexes = focusState.RootElement.GetProperty("selectedIndexes");
                if ((focusToken.StartsWith("focus:", StringComparison.Ordinal) && indexes.GetArrayLength() != 0) ||
                    (focusToken.StartsWith("blur:", StringComparison.Ordinal) && (indexes.GetArrayLength() != 2 || indexes[0].GetInt32() != 1 || indexes[1].GetInt32() != 0)))
                    throw new Exception("Desktop UIListView focus event did not preserve its current selection state.");
            }
            var source = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
            if (!source.Contains("key = string.IsNullOrEmpty(args.KeySymbol) ? args.Key.ToString() : args.KeySymbol, code = args.PhysicalKey switch", StringComparison.Ordinal) ||
                !source.Contains("\"doubleclick\" => sourceField.OnDoubleClick.Length > 0", StringComparison.Ordinal) ||
                !source.Contains("\"rightclick\" => sourceField.OnRightClick.Length > 0", StringComparison.Ordinal) ||
                !source.Contains("TriggerEvent(\"doubleclick:\" + name", StringComparison.Ordinal) ||
                !source.Contains("TriggerEvent(\"rightclick:\" + name", StringComparison.Ordinal) ||
                !source.Contains("control.AddHandler(InputElement.TappedEvent, (_, _) => TriggerEvent(\"click:\" + name", StringComparison.Ordinal) ||
                source.Contains("control.AddHandler(InputElement.PointerPressedEvent, (_, _) => TriggerEvent(\"click:\" + name", StringComparison.Ordinal) ||
                !source.Contains("if (field.Type == \"ListView\" && editor is Grid", StringComparison.Ordinal) ||
                !source.Contains("selectedIndexes = selected", StringComparison.Ordinal) ||
                !source.Contains("TriggerEvent(\"selection:\" + sourceField.Name", StringComparison.Ordinal) ||
                !source.Contains("TriggerEvent(\"click:\" + sourceField.Name", StringComparison.Ordinal) ||
                !source.Contains("clickedIndex = TappedRowIndex(args)", StringComparison.Ordinal) ||
                !source.Contains("selectedIndexes = listViewList.SelectedItems", StringComparison.Ordinal) ||
                !source.Contains("\"focus\" => sourceField.OnFocus.Length > 0", StringComparison.Ordinal) ||
                !source.Contains("\"blur\" => sourceField.OnBlur.Length > 0", StringComparison.Ordinal) ||
                !source.Contains("\"keydown\" => sourceField.OnKeyDown.Length > 0", StringComparison.Ordinal) ||
                !source.Contains("\"keyup\" => sourceField.OnKeyUp.Length > 0", StringComparison.Ordinal) ||
                !source.Contains("internal static int ListViewRowIndexAt(ListBox list, Point position)", StringComparison.Ordinal) ||
                !File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "XPScript.UI.Desktop", "DesktopListViewHost.cs")).Contains("if (args.InitialPressMouseButton != MouseButton.Right) return;", StringComparison.Ordinal) ||
                !File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "XPScript.UI.Desktop", "DesktopListViewHost.cs")).Contains("DesktopFormHost.ListViewRowIndexAt(list, args.GetPosition(list))", StringComparison.Ordinal) ||
                !source.Contains("clickedIndex = TappedRowIndex(args)", StringComparison.Ordinal) ||
                !source.Contains("clickedIndex = PointerRowIndex(args)", StringComparison.Ordinal))
                throw new Exception("Desktop UIListView pointer event routing or selected-index payload changed.");
            var dispatcherSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs"));
            if (!dispatcherSource.Contains("eventValue = clickedIndex >= 0 && clickedIndex < field.ListRows.Count ? field.ListRows.Get(clickedIndex) : null;", StringComparison.Ordinal) ||
                dispatcherSource.Contains("if (clickedIndex < 0) clickedIndex = listSelectionIndexes.LastOrDefault(-1);", StringComparison.Ordinal))
                throw new Exception("UIForm ListView pointer events must not substitute a selected row when hit testing returns no row.");
            Console.WriteLine("DESKTOP_LISTVIEW_EVENT_OK");
            return;
        }
        await run;
        throw new Exception("UIListView window closed before inspection.");
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "AstCompileProbe.csproj")))
                return Path.GetFullPath(Path.Combine(directory.FullName, "..", ".."));
        throw new DirectoryNotFoundException("AST probe project root was not found from the probe output directory.");
    }
}
