internal static class MauiWindowsProgramSource
{
    private const int MaximumImageBytes = 32 * 1024 * 1024;
    public const string RootApplicationXaml = """
<Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Generated.MauiAppRoot">
    <Application.Resources>
        <ResourceDictionary />
    </Application.Resources>
</Application>
""";

    public const string RootPageXaml = """
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Generated.MainPage"
             Title="XPscript MAUI Windows">
    <Grid />
</ContentPage>
""";

    public const string RootShellXaml = """
<Shell xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
       xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
       xmlns:local="clr-namespace:Generated"
       x:Class="Generated.AppShell"
       Title="XPscript">
    <ShellContent Title="Home" ContentTemplate="{DataTemplate local:MainPage}" Route="MainPage" />
</Shell>
""";

    public const string PackageManifest = """
<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
         xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
         xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
         IgnorableNamespaces="uap rescap">
  <Identity Name="com.xpagedeveloper.xpscript.generated" Publisher="CN=XPscript" Version="1.0.0.0" />
  <Properties>
    <DisplayName>XPscript</DisplayName>
    <PublisherDisplayName>XPscript</PublisherDisplayName>
    <Logo>XPscript.png</Logo>
  </Properties>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Universal" MinVersion="10.0.17763.0" MaxVersionTested="10.0.19041.0" />
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.17763.0" MaxVersionTested="10.0.19041.0" />
  </Dependencies>
  <Resources><Resource Language="x-generate" /></Resources>
  <Applications>
    <Application Id="App" Executable="$targetnametoken$.exe" EntryPoint="$targetentrypoint$">
      <uap:VisualElements DisplayName="XPscript" Description="XPscript MAUI application" Square150x150Logo="XPscript.png" Square44x44Logo="XPscript.png" BackgroundColor="transparent">
        <uap:DefaultTile Square71x71Logo="XPscript.png" Wide310x150Logo="XPscript.png" Square310x310Logo="XPscript.png" />
        <uap:SplashScreen Image="XPscript.png" />
      </uap:VisualElements>
    </Application>
  </Applications>
  <Capabilities><rescap:Capability Name="runFullTrust" /></Capabilities>
</Package>
""";

    public const string WindowsManifest = """
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <assemblyIdentity version="1.0.0.0" name="Generated.WinUI.app" />
  <application xmlns="urn:schemas-microsoft-com:asm.v3">
    <windowsSettings>
      <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/PM</dpiAware>
      <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2, PerMonitor</dpiAwareness>
      <longPathAware xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">true</longPathAware>
    </windowsSettings>
  </application>
</assembly>
""";

    public const string WindowsAppXaml = """
<maui:MauiWinUIApplication
    x:Class="Generated.WinUI.App"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:maui="using:Microsoft.Maui"
    xmlns:local="using:Generated.WinUI">
</maui:MauiWinUIApplication>
""";

    public const string WindowsAppCode = """
namespace Generated.WinUI;

public partial class App : Microsoft.Maui.MauiWinUIApplication
{
    public App() => InitializeComponent();
    protected override MauiApp CreateMauiApp() => Generated.MauiProgram.CreateMauiApp();
}
""";

    public const string Code = """
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;
using System.Text.Json;

namespace Generated
{
public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<Generated.MauiAppRoot>();
        return builder.Build();
    }
}

public sealed partial class MauiAppRoot : Microsoft.Maui.Controls.Application
{
    public MauiAppRoot() => InitializeComponent();
    private int _xpsStarted;

    protected override Microsoft.Maui.Controls.Window CreateWindow(IActivationState? activationState)
    {
        var window = new Microsoft.Maui.Controls.Window(new Generated.AppShell());
        window.Destroying += (_, _) => XPScript.MauiWindows.XpsMauiFormHost.CloseAllFormWindows();
        window.Activated += (_, _) =>
        {
            if (System.Threading.Interlocked.Exchange(ref _xpsStarted, 1) != 0) return;
            window.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () =>
            {
                                _ = System.Threading.Tasks.Task.Run(() =>
                {
                    try { Program.__xps_maui_start(); }
                    catch (Exception exception)
                    {
                        Console.Error.WriteLine("MAUI XPscript startup failed: " + exception);
                        MainThread.BeginInvokeOnMainThread(() => window.Page = new ContentPage
                        {
                            Title = "XPscript startup error",
                            Content = new ScrollView { Content = new Label { Text = exception.ToString(), Margin = 24, LineBreakMode = LineBreakMode.WordWrap } }
                        });
                    }
                });
            });
        };
        return window;
    }
}

public sealed partial class AppShell : Shell
{
    public AppShell() => InitializeComponent();
}

public sealed partial class MainPage : ContentPage
{
    public MainPage() => InitializeComponent();
}

}

namespace XPScript.MauiWindows
{

public static class XpsMauiFormHost
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Microsoft.Maui.Controls.Window> FormWindows = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, TaskCompletionSource<string>> DialogCompletions = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> VisibleForms = new(StringComparer.Ordinal);
    private static int _formWindowHostClosed;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<string, View>> Editors = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, FormRequest> ActiveRequests = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<string, Label>> ValidationLabels = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> ApplyingActionState = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, FieldEventQueue> FieldEventQueues = new(StringComparer.Ordinal);
    private static readonly System.Net.Http.HttpClient RemoteSearchClient = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, EnabledState> EnabledStates = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<string, MauiWebViewControl>> WebViews = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<string, MauiMediaControl>> MediaViews = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<MauiCarouselView>> Carousels = new(StringComparer.Ordinal);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, System.Collections.Generic.List<Microsoft.UI.Xaml.Input.KeyboardAccelerator>> ButtonShortcutAccelerators = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, object> ButtonFocusHandlers = new();
    private static ContentPage? _mainPage;

    public static void CloseAllFormWindows()
    {
        ShutdownFormWindows(DialogCompletions, FormWindows.Values, window =>
            Microsoft.Maui.Controls.Application.Current?.CloseWindow(window));
    }

    internal static void ShutdownFormWindows(IReadOnlyDictionary<Guid, TaskCompletionSource<string>> completions, IEnumerable<Microsoft.Maui.Controls.Window> windows, Action<Microsoft.Maui.Controls.Window> closeWindow)
    {
        System.Threading.Interlocked.Exchange(ref _formWindowHostClosed, 1);
        CompletePendingDialogs(completions);
        CloseRegisteredWindows(windows, closeWindow);
    }

    internal static void CompletePendingDialogs(IReadOnlyDictionary<Guid, TaskCompletionSource<string>> completions)
    {
        foreach (var completion in completions.Values.ToArray()) completion.TrySetResult("{\"result\":\"Cancel\"}");
    }

    internal static void CloseRegisteredWindows(IEnumerable<Microsoft.Maui.Controls.Window> windows, Action<Microsoft.Maui.Controls.Window> closeWindow)
    {
        foreach (var window in windows.ToArray()) closeWindow(window);
    }

    public static ContentPage CreateMainPage()
    {
        return _mainPage ??= new Generated.MainPage();
    }

    public static string ShowDialog(string requestJson)
    {
        var request = JsonSerializer.Deserialize<FormRequest>(requestJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidOperationException("MAUI UIForm request is invalid.");
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var completionId = Guid.NewGuid();
        DialogCompletions[completionId] = completion;
        if (System.Threading.Volatile.Read(ref _formWindowHostClosed) != 0)
        {
            completion.TrySetResult("{\"result\":\"Cancel\"}");
            DialogCompletions.TryRemove(completionId, out _);
            return completion.Task.GetAwaiter().GetResult();
        }
        try
        {
            var application = Microsoft.Maui.Controls.Application.Current ?? throw new InvalidOperationException("MAUI application is unavailable.");
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (completion.Task.IsCompleted) return;
                if (System.Threading.Volatile.Read(ref _formWindowHostClosed) != 0)
                {
                    completion.TrySetResult("{\"result\":\"Cancel\"}");
                    return;
                }
                try
                {
                    var content = BuildContent(request, completion, out var editors, out var validationLabels);
                    var page = CreateFormPage(request, content);
                    var window = CreateFormWindow(request, page);
                    RegisterDialogWindow(window, completion);
                    FormWindows[request.InstanceId] = window;
                    ActiveRequests[request.InstanceId] = request;
                    Editors[request.InstanceId] = editors;
                    ValidationLabels[request.InstanceId] = validationLabels;
                    application.OpenWindow(window);
                }
                catch (Exception ex) { completion.TrySetException(ex); }
            });
            return completion.Task.GetAwaiter().GetResult();
        }
        finally
        {
            DialogCompletions.TryRemove(completionId, out _);

            VisibleForms[request.InstanceId] = false;
            MainThread.InvokeOnMainThreadAsync(() => CloseWindow(request.InstanceId)).GetAwaiter().GetResult();
            Editors.TryRemove(request.InstanceId, out _);
            ValidationLabels.TryRemove(request.InstanceId, out _);
            EnabledStates.TryRemove(request.InstanceId, out _);
            WebViews.TryRemove(request.InstanceId, out _);
            MediaViews.TryRemove(request.InstanceId, out _);
            if (Carousels.TryRemove(request.InstanceId, out var carousels)) foreach (var carousel in carousels) carousel.Dispose();
        }
    }

    public static void Show(string requestJson)
    {
        var request = JsonSerializer.Deserialize<FormRequest>(requestJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidOperationException("MAUI UIForm request is invalid.");
        if (System.Threading.Volatile.Read(ref _formWindowHostClosed) != 0) return;
        var application = Microsoft.Maui.Controls.Application.Current ?? throw new InvalidOperationException("MAUI application is unavailable.");
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (System.Threading.Volatile.Read(ref _formWindowHostClosed) != 0) return;
            if (FormWindows.TryGetValue(request.InstanceId, out var existing))
            {
                application.ActivateWindow(existing);
                return;
            }
            var page = CreateFormPage(request, BuildContent(request, null, out var editors, out var validationLabels));
            var window = CreateFormWindow(request, page);
            FormWindows[request.InstanceId] = window;
            ActiveRequests[request.InstanceId] = request;
            Editors[request.InstanceId] = editors;
            ValidationLabels[request.InstanceId] = validationLabels;
            VisibleForms[request.InstanceId] = true;
            application.OpenWindow(window);
        });
    }

    public static bool IsVisible(string instanceId) => VisibleForms.TryGetValue(instanceId, out var visible) && visible;

    public static void Close(string instanceId)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            CloseWindow(instanceId);
            Editors.TryRemove(instanceId, out _);
            ValidationLabels.TryRemove(instanceId, out _);
            EnabledStates.TryRemove(instanceId, out _);
            WebViews.TryRemove(instanceId, out _);
            MediaViews.TryRemove(instanceId, out _);
            if (Carousels.TryRemove(instanceId, out var carousels)) foreach (var carousel in carousels) carousel.Dispose();
            VisibleForms[instanceId] = false;
        });
    }

    private static Microsoft.Maui.Controls.Window CreateFormWindow(FormRequest request, Page page)
    {
        var window = new Microsoft.Maui.Controls.Window(page) { Title = request.Title };
        var initialFocusApplied = 0;
        window.Destroying += (_, _) => CleanupForm(request.InstanceId);
        window.Activated += (_, _) =>
        {
            if (window.Handler?.PlatformView is Microsoft.UI.Xaml.Window nativeWindow)
                nativeWindow.DispatcherQueue.TryEnqueue(() => ApplyWindowPosition(window, request));
        };
        window.Activated += (_, _) =>
        {
            if (request.InitialFocus.Length == 0 || Volatile.Read(ref initialFocusApplied) != 0 || !Editors.TryGetValue(request.InstanceId, out var editors) || !editors.TryGetValue(request.InitialFocus, out var initialEditor)) return;
            window.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(75), () => TryApplyInitialFocus(initialEditor, ref initialFocusApplied));
        };
        var width = request.Width > 0 ? request.Width : 640;
        var height = request.Height > 0 ? request.Height : 480;
        window.Width = width;
        window.Height = height;
        if (!request.Resizable)
        {
            window.MinimumWidth = window.MaximumWidth = width;
            window.MinimumHeight = window.MaximumHeight = height;
        }
        return window;
    }

    private static bool TryApplyInitialFocus(View editor, ref int applied)
    {
        if (Volatile.Read(ref applied) != 0 || !editor.IsVisible || !editor.IsEnabled || !editor.Focus()) return false;
        return Interlocked.Exchange(ref applied, 1) == 0;
    }

    private static void ApplyWindowPosition(Microsoft.Maui.Controls.Window window, FormRequest request)
    {
        if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window nativeWindow) return;
        var displayArea = Microsoft.UI.Windowing.DisplayArea.Primary;
        var bounds = displayArea.WorkArea;
        var pixelPosition = ResolveWindowPosition(bounds.X, bounds.Y, bounds.Width, bounds.Height, 1d,
            nativeWindow.AppWindow.Size.Width, nativeWindow.AppWindow.Size.Height, request.Centered, request.Left, request.Top, request.Right, request.Bottom);
        nativeWindow.AppWindow.Move(new Windows.Graphics.PointInt32((int)Math.Round(pixelPosition.X), (int)Math.Round(pixelPosition.Y)));
    }

    private static (double X, double Y) ResolveWindowPosition(int areaX, int areaY, int areaWidth, int areaHeight,
        double scale, double width, double height, bool centered, int left, int top, int right, int bottom)
    {
        if (scale <= 0) scale = 1d;
        var x = areaX / scale;
        var y = areaY / scale;
        var workWidth = areaWidth / scale;
        var workHeight = areaHeight / scale;
        if (centered) return (x + (workWidth - width) / 2d, y + (workHeight - height) / 2d);
        return (
            left >= 0 ? x + left : right >= 0 ? x + workWidth - width - right : x,
            top >= 0 ? y + top : bottom >= 0 ? y + workHeight - height - bottom : y);
    }

    internal static void CompleteDialogWhenWindowDestroyed(Microsoft.Maui.Controls.Window window, TaskCompletionSource<string> completion)
    {
        window.Destroying += (_, _) => completion.TrySetResult("{\"result\":\"Cancel\"}");
    }

    private static void RegisterDialogWindow(Microsoft.Maui.Controls.Window window, TaskCompletionSource<string> completion)
    {
        CompleteDialogWhenWindowDestroyed(window, completion);
    }

    private static ContentPage CreateFormPage(FormRequest request, View content)
    {
        var page = new ContentPage { Title = request.Title, Content = content };
        if (!string.IsNullOrWhiteSpace(request.Background) && Color.TryParse(request.Background, out var background))
            page.BackgroundColor = background;
        return page;
    }

    private static void CloseWindow(string instanceId)
    {
        if (FormWindows.TryRemove(instanceId, out var window))
            Microsoft.Maui.Controls.Application.Current?.CloseWindow(window);
        CleanupForm(instanceId);
    }

    private static void CleanupForm(string instanceId)
    {
        FormWindows.TryRemove(instanceId, out _);
        ActiveRequests.TryRemove(instanceId, out _);
        if (Editors.TryRemove(instanceId, out var editors))
            foreach (var editor in editors.Values.OfType<IDisposable>()) editor.Dispose();
        ValidationLabels.TryRemove(instanceId, out _);
        EnabledStates.TryRemove(instanceId, out _);
        WebViews.TryRemove(instanceId, out _);
        MediaViews.TryRemove(instanceId, out _);
        if (Carousels.TryRemove(instanceId, out var carousels)) foreach (var carousel in carousels) carousel.Dispose();
        foreach (var key in FieldEventQueues.Keys.Where(key => key.StartsWith(instanceId + "\u001f", StringComparison.Ordinal)).ToArray())
            FieldEventQueues.TryRemove(key, out _);
        VisibleForms[instanceId] = false;
    }

    public static void SetActiveTab(string instanceId, string name)
    {
        if (!ActiveRequests.TryGetValue(instanceId, out var request) || !request.Tabs.Any(tab => tab.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!EnabledStates.TryGetValue(instanceId, out var state)) return;
            var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
            var actionState = adapter?.GetMethod("DispatchSubmit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, [instanceId, "tab:" + name, "{}"]) as string;
            if (!string.IsNullOrWhiteSpace(actionState) && Editors.TryGetValue(instanceId, out var editors) && ValidationLabels.TryGetValue(instanceId, out var labels))
                ApplyActionState(actionState, request, editors, labels, state.GridViews, state.Buttons);
        });
    }

    public static void FocusField(string instanceId, string fieldName)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Editors.TryGetValue(instanceId, out var editors) && editors.TryGetValue(fieldName, out var view)) view.Focus();
            else if (EnabledStates.TryGetValue(instanceId, out var state) && state.Buttons.TryGetValue(fieldName, out var button)) button.Focus();
        });
    }

    public static string GetFocusedField(string instanceId)
    {
        if (!EnabledStates.TryGetValue(instanceId, out var state)) return string.Empty;
        return state.FocusTargets.FirstOrDefault(pair => pair.Value.IsFocused).Key ?? string.Empty;
    }

    public static string FocusNext(string instanceId, string currentField, int direction)
    {
        if (!EnabledStates.TryGetValue(instanceId, out var state)) return string.Empty;
        if (!ActiveRequests.TryGetValue(instanceId, out var request)) return string.Empty;
        var ordered = OrderedFocusableTargets(request, state);
        var next = NextFocusTarget(ordered, currentField, direction);
        if (next is null || !state.FocusTargets.ContainsKey(next.Name)) return string.Empty;
        return next.Name;
    }

    private static FocusTarget[] OrderedFocusableFields(FormRequest request, EnabledState state) => request.Fields
        .Where(field => state.Editors.TryGetValue(field.Name, out var view) && view.IsVisible && view.IsEnabled &&
            state.FieldFocusProperties.TryGetValue(field.Name, out var focus) && focus.Focusable && focus.IsTabStop && !focus.AccessibilityHidden)
        .Select(field => new FocusTarget(field.Name, state.FieldFocusProperties[field.Name].TabIndex, field.RenderIndex))
        .Concat(request.Buttons.Where(button => state.Buttons.TryGetValue(button.Name, out var view) && view.IsVisible && view.IsEnabled &&
                state.ButtonFocusProperties.TryGetValue(button.Name, out var focus) && focus.Focusable && focus.IsTabStop && !focus.AccessibilityHidden)
            .Select(button => new FocusTarget(button.Name, state.ButtonFocusProperties[button.Name].TabIndex, button.RenderIndex)))
        .OrderBy(target => target.TabIndex).ThenBy(target => target.RenderIndex).ToArray();

    private static FocusTarget[] OrderedFocusableTargets(FormRequest request, EnabledState state) => request.Fields
        .Where(field => state.Editors.TryGetValue(field.Name, out var view) && view.IsVisible && view.IsEnabled &&
            state.FieldFocusProperties.TryGetValue(field.Name, out var focus) && focus.Focusable && focus.IsTabStop && !focus.AccessibilityHidden)
        .Select(field => new FocusTarget(field.Name, state.FieldFocusProperties[field.Name].TabIndex, field.RenderIndex))
        .Concat(request.Buttons.Where(button => state.Buttons.TryGetValue(button.Name, out var view) && view.IsVisible && view.IsEnabled &&
                state.ButtonFocusProperties.TryGetValue(button.Name, out var focus) && focus.Focusable && focus.IsTabStop && !focus.AccessibilityHidden)
            .Select(button => new FocusTarget(button.Name, state.ButtonFocusProperties[button.Name].TabIndex, button.RenderIndex)))
        .OrderBy(target => target.TabIndex).ThenBy(target => target.RenderIndex).ToArray();

    private static FocusTarget? NextFocusTarget(FocusTarget[] ordered, string currentField, int direction)
    {
        if (ordered.Length == 0) return null;
        var index = Array.FindIndex(ordered, field => field.Name.Equals(currentField, StringComparison.OrdinalIgnoreCase));
        if (index < 0) index = direction > 0 ? -1 : 0;
        index = direction > 0 ? (index + 1) % ordered.Length : (index - 1 + ordered.Length) % ordered.Length;
        return ordered[index];
    }

    private sealed record FocusTarget(string Name, int TabIndex, int RenderIndex);

    private sealed class FocusProperties(bool focusable, bool isTabStop, bool accessibilityHidden, int tabIndex)
    {
        public bool Focusable { get; set; } = focusable;
        public bool IsTabStop { get; set; } = isTabStop;
        public bool AccessibilityHidden { get; set; } = accessibilityHidden;
        public int TabIndex { get; set; } = tabIndex;
    }

    public static void Announce(string instanceId, string message, string priority)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        var liveSetting = ParseAnnouncementPriority(priority);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            var announcement = new Label { Text = message, Opacity = 0, InputTransparent = true };
            if (FormWindows.TryGetValue(instanceId, out var window) && window.Page is ContentPage page && page.Content is Layout layout)
            {
                void ApplyLiveSetting(bool raiseLiveRegionChanged = false)
                {
                    if (announcement.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement nativeAnnouncement)
                    {
                        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(nativeAnnouncement, message);
                        Microsoft.UI.Xaml.Automation.AutomationProperties.SetLiveSetting(nativeAnnouncement, liveSetting);
                        if (raiseLiveRegionChanged)
                            Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(nativeAnnouncement)?
                                .RaiseAutomationEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationEvents.LiveRegionChanged);
                    }
                }
                announcement.HandlerChanged += (_, _) => ApplyLiveSetting();
                ApplyLiveSetting();
                layout.Add(announcement);
                ApplyLiveSetting(raiseLiveRegionChanged: true);
                _ = Task.Delay(1000).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() => layout.Remove(announcement)));
            }
        });
    }

    internal static Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting ParseAnnouncementPriority(string? priority)
        => string.Equals(priority, "Assertive", StringComparison.OrdinalIgnoreCase)
            ? Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive
            : Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite;

    public static void Center(string instanceId)
    {
        if (!FormWindows.TryGetValue(instanceId, out var window)) return;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window nativeWindow) return;
            var displayArea = Microsoft.UI.Windowing.DisplayArea.Primary;
            var bounds = displayArea.WorkArea;
            var position = ResolveWindowPosition(bounds.X, bounds.Y, bounds.Width, bounds.Height, 1d,
                nativeWindow.AppWindow.Size.Width, nativeWindow.AppWindow.Size.Height, true, -1, -1, -1, -1);
            nativeWindow.AppWindow.Move(new Windows.Graphics.PointInt32((int)Math.Round(position.X), (int)Math.Round(position.Y)));
        });
    }
    public static void BringToFront(string instanceId)
    {
        if (!FormWindows.TryGetValue(instanceId, out var window)) return;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            Microsoft.Maui.Controls.Application.Current?.ActivateWindow(window);
        });
    }

    public static string WebViewCommand(string instanceId, string fieldName, string command, string? argument)
    {
        if (!WebViews.TryGetValue(instanceId, out var views) || !views.TryGetValue(fieldName, out var view))
            throw new InvalidOperationException("MAUI UIForm WebView is not active: " + fieldName);
        view.WaitForReadinessBeforeDispatch(command);
        if (command.Equals("script", StringComparison.OrdinalIgnoreCase))
        {
            if (MainThread.IsMainThread)
                throw new InvalidOperationException("UIWebView.InvokeScript cannot run on the MAUI UI thread; invoke it from a UI event handler.");
            return MainThread.InvokeOnMainThreadAsync(() => view.ExecuteScriptAsync(argument ?? string.Empty)).GetAwaiter().GetResult();
        }
        return MainThread.InvokeOnMainThreadAsync(() => view.Command(command, argument)).GetAwaiter().GetResult();
    }

    public static string MediaCommand(string instanceId, string fieldName, string command, string? argument)
    {
        if (!MediaViews.TryGetValue(instanceId, out var views) || !views.TryGetValue(fieldName, out var view))
            throw new InvalidOperationException("MAUI UIForm media control is not active: " + fieldName);
        return MainThread.InvokeOnMainThreadAsync(() => view.Command(command, argument)).GetAwaiter().GetResult();
    }

    private static View BuildContent(FormRequest request, TaskCompletionSource<string>? completion, out Dictionary<string, View> editors, out Dictionary<string, Label> validationLabels)
    {
        var fieldEditors = new Dictionary<string, View>(StringComparer.OrdinalIgnoreCase);
        var fieldValidationLabels = new Dictionary<string, Label>(StringComparer.OrdinalIgnoreCase);
        var fieldContainers = new Dictionary<string, View>(StringComparer.OrdinalIgnoreCase);
        var actionButtons = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        var webViews = new Dictionary<string, MauiWebViewControl>(StringComparer.OrdinalIgnoreCase);
        var mediaViews = new Dictionary<string, MauiMediaControl>(StringComparer.OrdinalIgnoreCase);
        var carouselViews = new List<MauiCarouselView>();
        var fieldOwnEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var fieldOwnVisible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var fieldReadOnly = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var fieldParentIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var fieldIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var fieldFocusProperties = request.Fields.ToDictionary(field => field.Name,
            field => new FocusProperties(field.Focusable, field.IsTabStop, field.AccessibilityHidden, field.TabIndex), StringComparer.OrdinalIgnoreCase);
        var buttonFocusProperties = request.Buttons.ToDictionary(button => button.Name,
            button => new FocusProperties(button.Focusable, button.IsTabStop, button.AccessibilityHidden, button.TabIndex), StringComparer.OrdinalIgnoreCase);
        var focusTargets = new Dictionary<string, View>(StringComparer.OrdinalIgnoreCase);
        var buttonOwnEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var buttonOwnVisible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var buttonParentIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var gridOwnEnabled = new Dictionary<string, bool>(StringComparer.Ordinal);
        var gridOwnVisible = new Dictionary<string, bool>(StringComparer.Ordinal);
        var gridParentIds = new Dictionary<string, string>(StringComparer.Ordinal);
        var layout = new VerticalStackLayout { Padding = 16, Spacing = 8 };
        var validationSummary = new Label { TextColor = Colors.Red, FontSize = 13, IsVisible = false, LineBreakMode = LineBreakMode.WordWrap };
        var root = CreateGrid(Math.Max(1, request.Grids.Where(grid => grid.ParentId.Length == 0).Select(grid => grid.Columns).DefaultIfEmpty(request.GridColumns).Max()));
        if (request.OnRightClickHandler.Length > 0 || request.Fields.Any(field => field.HasRightClickHandler) || request.Buttons.Any(button => button.HasRightClickHandler))
        {
            WireComponentEvents(root, "__xps_uiform", false, false, true, false, false, false, false,
                request, fieldEditors, fieldValidationLabels, gridViews, actionButtons);
        }
        var tabPanels = request.Tabs.ToDictionary(tab => tab.Name, _ => new VerticalStackLayout { Spacing = 8 }, StringComparer.OrdinalIgnoreCase);
        var tabRoots = request.Tabs.ToDictionary(tab => tab.Name, tab => CreateGrid(Math.Max(1, request.Grids.Where(grid => grid.ParentId.Length == 0 && grid.TabName.Equals(tab.Name, StringComparison.OrdinalIgnoreCase)).Select(grid => grid.Columns).DefaultIfEmpty(request.GridColumns).Max())), StringComparer.OrdinalIgnoreCase);
        if (request.OnRightClickHandler.Length > 0 || request.Fields.Any(field => field.HasRightClickHandler) || request.Buttons.Any(button => button.HasRightClickHandler))
            foreach (var tabRoot in tabRoots.Values)
                WireComponentEvents(tabRoot, "__xps_uiform", false, false, true, false, false, false, false,
                    request, fieldEditors, fieldValidationLabels, gridViews, actionButtons);
        var rootLayoutOrderByTab = request.Tabs.ToDictionary(tab => tab.Name, _ => new List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)>(), StringComparer.OrdinalIgnoreCase);
        var tabGridViews = request.Tabs.ToDictionary(tab => tab.Name,
            tab => request.Grids.Where(grid => grid.TabName.Equals(tab.Name, StringComparison.OrdinalIgnoreCase)).ToDictionary(grid => grid.Id,
                grid => CreateGrid(grid.Columns, grid.Width, grid.Height, grid.Background, grid.Padding), StringComparer.Ordinal), StringComparer.OrdinalIgnoreCase);
        var tabGridLayoutOrder = request.Tabs.ToDictionary(tab => tab.Name,
            tab => request.Grids.Where(grid => grid.TabName.Equals(tab.Name, StringComparison.OrdinalIgnoreCase)).ToDictionary(grid => grid.Id,
                _ => new List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)>(), StringComparer.Ordinal), StringComparer.OrdinalIgnoreCase);
        var gridViews = request.Grids.ToDictionary(grid => grid.Id,
            grid => grid.TabName.Length > 0 && tabGridViews.TryGetValue(grid.TabName, out var grids) && grids.TryGetValue(grid.Id, out var tabGrid)
                ? tabGrid
                : CreateGrid(grid.Columns, grid.Width, grid.Height, grid.Background, grid.Padding), StringComparer.Ordinal);
        if (request.OnRightClickHandler.Length > 0 || request.Fields.Any(field => field.HasRightClickHandler) || request.Buttons.Any(button => button.HasRightClickHandler))
            foreach (var (gridId, gridView) in gridViews)
                WireComponentEvents(gridView, gridId, false, false, true, false, false, false, false,
                    request, fieldEditors, fieldValidationLabels, gridViews, actionButtons);
        var gridVisibleViews = request.Grids.ToDictionary(grid => grid.Id, grid => gridViews[grid.Id], StringComparer.Ordinal);
        WebViews[request.InstanceId] = webViews;
        MediaViews[request.InstanceId] = mediaViews;
        Carousels[request.InstanceId] = carouselViews;
        var componentViews = new Dictionary<string, View>(StringComparer.Ordinal);
        var rootLayoutOrder = new List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)>();
        var gridLayoutOrder = new Dictionary<string, List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)>>(StringComparer.Ordinal);
        foreach (var grid in request.Grids) gridLayoutOrder[grid.Id] = [];
        foreach (var grid in request.Grids.OrderBy(grid => GridDepth(grid, request.Grids)))
        {
            gridViews[grid.Id].IsVisible = grid.Visible;
            gridViews[grid.Id].IsEnabled = grid.Enabled;
            gridOwnEnabled[grid.Id] = grid.OwnEnabled;
            gridOwnVisible[grid.Id] = grid.Visible;
            gridParentIds[grid.Id] = grid.ParentId;
            if (grid.TabName.Length > 0 && tabRoots.TryGetValue(grid.TabName, out var tabRoot) && rootLayoutOrderByTab.TryGetValue(grid.TabName, out var tabRootOrder) && tabGridViews.TryGetValue(grid.TabName, out var tabGrids) && tabGridLayoutOrder.TryGetValue(grid.TabName, out var tabGridOrders))
            {
                var tabView = tabGrids[grid.Id];
                AddPositioned(grid.ParentId, tabView, grid.Row, grid.Column, grid.ColumnSpan, grid.RowSpan, tabRoot, tabGrids, componentViews, tabGridOrders, tabRootOrder, grid.SiblingIndex);
            }
            else AddPositioned(grid.ParentId, gridViews[grid.Id], grid.Row, grid.Column, grid.ColumnSpan, grid.RowSpan, root, gridViews, componentViews,
                gridLayoutOrder, rootLayoutOrder, grid.SiblingIndex);
        }
        foreach (var field in request.Fields)
        {
            View editor = field.Type switch
            {
                "TextField" => new Entry { Text = field.Password ? string.Empty : FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), IsPassword = field.Password, IsEnabled = field.Enabled, IsReadOnly = field.ReadOnly },
                "PasswordField" => new Entry { Text = string.Empty, Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), IsPassword = true, IsEnabled = field.Enabled, IsReadOnly = field.ReadOnly },
                "EmailField" => new Entry { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), Keyboard = Keyboard.Email, IsEnabled = field.Enabled, IsReadOnly = field.ReadOnly },
                "UrlField" => new Entry { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), Keyboard = Keyboard.Url, IsEnabled = field.Enabled, IsReadOnly = field.ReadOnly },
                "TelField" => new Entry { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), Keyboard = Keyboard.Telephone, IsEnabled = field.Enabled, IsReadOnly = field.ReadOnly },
                "RichTextField" => new Editor { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), IsEnabled = field.Enabled, IsReadOnly = field.ReadOnly, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 120 },
                "TextArea" => new Editor { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), IsEnabled = field.Enabled, IsReadOnly = field.ReadOnly, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 96 },
                "HiddenField" => new ContentView { IsVisible = false, InputTransparent = true },
                "CheckBox" => new CheckBox { IsChecked = FieldBoolean(field), IsEnabled = field.Enabled && !field.ReadOnly },
                "Switch" => new Switch { IsToggled = FieldBoolean(field), IsEnabled = field.Enabled && !field.ReadOnly },
                "NumberField" or "DecimalField" or "CurrencyField" => new Entry { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), Keyboard = Keyboard.Numeric, IsEnabled = field.Enabled, IsReadOnly = field.ReadOnly },
                "DateField" => CreateDatePicker(field),
                "TimeField" => new TimeFieldView(field),
                "DateTimeField" => new DateTimePickerView(field),
                "MonthField" => CreateMonthPicker(field),
                "WeekField" => new WeekFieldView(field),
                "ColorField" => CreateColorField(field),
                "FileField" => new FileFieldView(field),
                "CameraPreview" => new CameraPreviewFieldView(field, request.InstanceId),
                "Image" => CreateImage(field),
                "Carousel" => CreateCarousel(field, request.InstanceId, carouselViews),
                "WebView" => CreateWebView(field),
                "Audio" or "Video" => CreateMedia(field, request.InstanceId),
                "Select" => CreateSingleChoice(field),
                "LookupField" or "AutoCompleteField" => CreateSearchChoice(field, request, fieldEditors, fieldValidationLabels, gridViews, actionButtons),
                "ListBox" or "MultiListBox" or "MultiSelect" => CreateListChoice(field),
                "RadioGroup" => CreateRadioGroup(field),
                "CheckBoxGroup" => CreateCheckBoxGroup(field),
                "ListView" => new ListViewControl(field, request.InstanceId),
                "ProgressBar" => CreateProgressBar(field),
                "ActivityIndicator" => new ActivityIndicator { IsRunning = field.ActivityRunning, IsVisible = field.ActivityRunning },
                "Slider" or "RangeField" => CreateSlider(field),
                "Separator" => new BoxView { HeightRequest = 1, BackgroundColor = Colors.Gray, HorizontalOptions = LayoutOptions.Fill },
                "Spacer" => new BoxView { HeightRequest = 16, Opacity = 0, InputTransparent = true },
                "Card" or "Panel" => CreatePanel(field),
                "ScrollView" => CreateScrollView(field),
                "Map" => CreateCapabilityMessage("Map is not available in the desktop UIForm host."),
                "DocumentViewer" => CreateWebView(field),
                "Icon" => CreateIcon(field),
                _ => CreateCapabilityMessage($"UIForm component type '{field.Type}' is not supported by the MAUI Windows host.")
            };
            ApplyControlStyle(editor, field.Font, field.FontSize, field.Width, field.Height, field.CornerRadius);
            var accessibleHelp = FormatAccessibilityHelp(field.AccessibleDescription, field.AccessibleHelpText, field.Required);
            ApplyAccessibility(editor, field.AccessibleName, field.AccessibleDescription, accessibleHelp, fieldFocusProperties[field.Name]);
            editor.AutomationId = field.Name;
            if (field.AccessKey.Length > 0) AttachAccessKey(editor, field.AccessKey);
            if (field.Tooltip.Length > 0) ToolTipProperties.SetText(editor, field.Tooltip);
            editor.IsVisible = field.Visible;
            fieldEditors.Add(field.Name, editor);
            if (field.Type == "HiddenField") continue;
            focusTargets[field.Name] = editor;
            if (editor is MauiWebViewControl webViewControl) webViews[field.Name] = webViewControl;
            if (editor is MauiMediaControl mediaControl) mediaViews[field.Name] = mediaControl;
            fieldOwnEnabled[field.Name] = field.OwnEnabled;
            fieldOwnVisible[field.Name] = field.Visible;
            fieldReadOnly[field.Name] = field.ReadOnly;
            fieldParentIds[field.Name] = field.ParentId;
            fieldIds[field.Name] = field.Id;
            if (field.Id.Length > 0 && field.Type is "Card" or "Panel" or "ScrollView") componentViews[field.Id] = editor;
            if (field.Type is not ("LookupField" or "AutoCompleteField")) WireChangeEvent(editor, field, request, fieldEditors, fieldValidationLabels, gridViews, actionButtons);
            var fieldRightClick = field.HasRightClickHandler || request.OnRightClickHandler.Length > 0;
            WireComponentEvents(editor is ListViewControl listView ? listView.NativeControl : editor, field.Name, field.HasClickHandler, field.HasDoubleClickHandler, fieldRightClick, field.HasFocusHandler, field.HasBlurHandler, field.HasKeyDownHandler, field.HasKeyUpHandler,
                request, fieldEditors, fieldValidationLabels, gridViews, actionButtons);
            var container = new Grid { RowSpacing = 4, Margin = new Thickness(4), Padding = new Thickness(Math.Max(0, field.Padding)), MinimumHeightRequest = 36 };
            container.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            container.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            container.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            if (!string.IsNullOrWhiteSpace(field.Background) && Color.TryParse(field.Background, out var fieldBackground))
                container.BackgroundColor = fieldBackground;
            container.IsVisible = field.Visible;
            container.IsEnabled = field.Enabled;
            fieldContainers[field.Name] = container;
            if (!string.IsNullOrWhiteSpace(field.Label))
            {
                var label = new Label { Text = field.Label, AutomationId = field.Name + "__label" };
                ApplyTypography(label, field.Font, field.FontSize);
                if (field.AccessibleName.Length > 0) AutomationProperties.SetName(label, field.AccessibleName);
                container.Add(label, 0, 0);
            }
            container.Add(editor, 0, 1);
            var validationLabel = new Label { Text = string.Empty, AutomationId = field.Name + "__validation", TextColor = Colors.Red, FontSize = 12, IsVisible = false, LineBreakMode = LineBreakMode.WordWrap };
            AutomationProperties.SetIsInAccessibleTree(validationLabel, true);
            fieldValidationLabels[field.Name] = validationLabel;
            container.Add(validationLabel, 0, 2);
            if (field.TabName.Length > 0 && tabRoots.TryGetValue(field.TabName, out var tabRoot) && rootLayoutOrderByTab.TryGetValue(field.TabName, out var tabRootOrder) && tabGridViews.TryGetValue(field.TabName, out var tabGrids) && tabGridLayoutOrder.TryGetValue(field.TabName, out var tabGridOrders))
                AddPositioned(field.ParentId, container, field.Row, field.Column, field.ColumnSpan, field.RowSpan, tabRoot, tabGrids, componentViews, tabGridOrders, tabRootOrder, field.SiblingIndex);
            else AddPositioned(field.ParentId, container, field.Row, field.Column, field.ColumnSpan, field.RowSpan, root, gridViews, componentViews,
                gridLayoutOrder, rootLayoutOrder, field.SiblingIndex);
        }
        foreach (var button in request.Buttons)
        {
            var action = new Button { Text = string.IsNullOrWhiteSpace(button.Label) ? button.Name : button.Label, IsEnabled = button.Enabled, IsVisible = button.Visible };
            ApplyControlStyle(action, button.Font, button.FontSize, button.Width, button.Height, button.CornerRadius);
            action.AutomationId = button.Name;
            ApplyButtonFocusProperties(action, buttonFocusProperties[button.Name], button.AccessibleName, button.AccessibleDescription,
                FormatAccessibilityHelp(button.AccessibleDescription, button.AccessibleHelpText, required: false));
            if (button.AccessKey.Length > 0) AttachAccessKey(action, button.AccessKey);
            ApplyButtonHotKey(action, button.HotKey);
            actionButtons[button.Name] = action;
            if (button.TabName.Length > 0) action.IsVisible = button.Visible && button.TabName.Equals(request.ActiveTab, StringComparison.OrdinalIgnoreCase);
            focusTargets[button.Name] = action;
            buttonOwnEnabled[button.Name] = button.OwnEnabled;
            buttonOwnVisible[button.Name] = button.Visible;
            buttonParentIds[button.Name] = button.ParentId;
            WireComponentEvents(action, button.Name, false, button.HasDoubleClickHandler, button.HasRightClickHandler || request.OnRightClickHandler.Length > 0, button.HasFocusHandler, button.HasBlurHandler, button.HasKeyDownHandler, button.HasKeyUpHandler,
                request, fieldEditors, fieldValidationLabels, gridViews, actionButtons);
            action.Clicked += async (_, _) =>
            {
                var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
                var submittedValues = JsonSerializer.Serialize(ReadEditorValues(request, fieldEditors));
                var dispatch = button.HasClickHandler
                    ? adapter?.GetMethod("DispatchSubmit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                    : adapter?.GetMethod("DispatchButton", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                var dispatchResult = await Task.Run(() => button.HasClickHandler
                    ? dispatch?.Invoke(null, [request.InstanceId, "click:" + button.Name, submittedValues]) as string
                    : dispatch?.Invoke(null, [request.InstanceId, button.Name, submittedValues]) as string);
                if (!FormWindows.ContainsKey(request.InstanceId)) return;
                var buttonSubmittedValues = ReadEditorValues(request, fieldEditors);
                var accepted = true;
                if (!string.IsNullOrWhiteSpace(dispatchResult))
                {
                    using var response = JsonDocument.Parse(dispatchResult);
                    if (response.RootElement.TryGetProperty("accepted", out var result) && result.ValueKind == JsonValueKind.False) accepted = false;
                    if (response.RootElement.ValueKind == JsonValueKind.Object && response.RootElement.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String)
                        ApplyActionState(state.GetString() ?? string.Empty, request, fieldEditors, fieldValidationLabels, gridViews, actionButtons);
                    else if (response.RootElement.ValueKind == JsonValueKind.Object)
                        ApplyActionState(dispatchResult, request, fieldEditors, fieldValidationLabels, gridViews, actionButtons);
                }
                if (accepted && (!button.HasClickHandler || button.Result.Length > 0))
                    completion?.TrySetResult(JsonSerializer.Serialize(new { result = button.Result.Length > 0 ? button.Result : button.Name, values = buttonSubmittedValues }));
            };
            AttachButtonAccessKey(action);
            if (button.TabName.Length > 0 && tabRoots.TryGetValue(button.TabName, out var buttonTabRoot) && rootLayoutOrderByTab.TryGetValue(button.TabName, out var buttonTabOrder) && tabGridViews.TryGetValue(button.TabName, out var buttonTabGrids) && tabGridLayoutOrder.TryGetValue(button.TabName, out var buttonTabGridOrders))
                AddPositioned(button.ParentId, action, button.Row, button.Column, button.ColumnSpan, button.RowSpan, buttonTabRoot, buttonTabGrids, componentViews, buttonTabGridOrders, buttonTabOrder, button.SiblingIndex);
            else AddPositioned(button.ParentId, action, button.Row, button.Column, button.ColumnSpan, button.RowSpan, root, gridViews, componentViews,
                gridLayoutOrder, rootLayoutOrder, button.SiblingIndex);
        }
        ApplyImplicitRows(root, rootLayoutOrder);
        foreach (var (gridId, children) in gridLayoutOrder)
            if (gridViews.TryGetValue(gridId, out var grid)) ApplyImplicitRows(grid, children);
        foreach (var (tabName, children) in rootLayoutOrderByTab) ApplyImplicitRows(tabRoots[tabName], children);
        foreach (var (tabName, grids) in tabGridLayoutOrder)
            foreach (var (gridId, children) in grids)
                if (tabGridViews[tabName].TryGetValue(gridId, out var grid)) ApplyImplicitRows(grid, children);
        foreach (var definition in request.Grids)
        {
            if (definition.FontSize <= 0 && string.IsNullOrWhiteSpace(definition.Font)) continue;
            if (!gridViews.TryGetValue(definition.Id, out var grid)) continue;
            foreach (var view in grid.Children.OfType<View>().SelectMany(DescendantViews).Distinct())
            {
                var field = request.Fields.FirstOrDefault(candidate => candidate.Name.Equals(view.AutomationId, StringComparison.OrdinalIgnoreCase));
                var button = request.Buttons.FirstOrDefault(candidate => candidate.Name.Equals(view.AutomationId, StringComparison.OrdinalIgnoreCase));
                if (field is not null && (field.FontSize > 0 || !string.IsNullOrWhiteSpace(field.Font)) ||
                    button is not null && (button.FontSize > 0 || !string.IsNullOrWhiteSpace(button.Font))) continue;
                ApplyControlStyle(view, definition.Font, definition.FontSize, 0, 0, 0);
            }
        }
        View formContent = root;
        if (request.Tabs.Length > 0)
        {
            var tabHost = new VerticalStackLayout { Spacing = 8 };
            var headers = new HorizontalStackLayout { Spacing = 4 };
            void SelectTab(string name)
            {
                foreach (var tab in request.Tabs)
                {
                    var active = tab.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
                    if (tabPanels.TryGetValue(tab.Name, out var panel)) panel.IsVisible = active;
                    if (headers.Children.FirstOrDefault(child => child.AutomationId.Equals("tab-" + tab.Name, StringComparison.OrdinalIgnoreCase)) is Button button)
                        ApplyTabStyle(button, tab, active);
                }
                var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
                adapter?.GetMethod("SetActiveTab", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, [request.InstanceId, name]);
            }
            foreach (var tab in request.Tabs)
            {
                var button = new Button { Text = tab.Label, AutomationId = "tab-" + tab.Name, Command = new Command(() => SelectTab(tab.Name)) };
                ApplyTabStyle(button, tab, tab.Name.Equals(request.ActiveTab, StringComparison.OrdinalIgnoreCase));
                headers.Children.Add(button);
            }
            if (!request.TabPlacement.Equals("Bottom", StringComparison.OrdinalIgnoreCase)) tabHost.Children.Add(headers);
            foreach (var tab in request.Tabs)
            {
                var panel = tabPanels[tab.Name];
                panel.AutomationId = "tab-panel-" + tab.Name;
                panel.IsVisible = tab.Name.Equals(request.ActiveTab, StringComparison.OrdinalIgnoreCase);
                panel.Children.Add(tabRoots[tab.Name]);
                tabHost.Children.Add(panel);
            }
            if (request.TabPlacement.Equals("Bottom", StringComparison.OrdinalIgnoreCase)) tabHost.Children.Add(headers);
            formContent = tabHost;
        }
        layout.Children.Add(new ScrollView { Content = formContent });
        if (completion is not null && request.ValidationSummary) layout.Children.Add(validationSummary);
        if (completion is not null && request.ShowDefaultButtons)
        {
            var buttons = new HorizontalStackLayout { Spacing = 12 };
            buttons.Children.Add(new Button { Text = "OK", Command = new Command(() =>
            {
                var acceptedDefaultButtonValues = ReadEditorValues(request, fieldEditors);
                var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
                var dispatch = adapter?.GetMethod("DispatchSubmit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                var state = dispatch?.Invoke(null, [request.InstanceId, "submit:OK", JsonSerializer.Serialize(acceptedDefaultButtonValues)]) as string;
                var accepted = true;
                if (!string.IsNullOrWhiteSpace(state))
                {
                    using var response = JsonDocument.Parse(state);
                    if (response.RootElement.TryGetProperty("accepted", out var result) && result.ValueKind == JsonValueKind.False) accepted = false;
                    if (response.RootElement.TryGetProperty("state", out var actionState) && actionState.ValueKind == JsonValueKind.String)
                        ApplyActionState(actionState.GetString() ?? string.Empty, request, fieldEditors, fieldValidationLabels, gridViews, actionButtons);
                }
                if (!accepted && request.ShowValidationErrors)
                {
                    var invalidField = request.Fields.FirstOrDefault(field => fieldValidationLabels.TryGetValue(field.Name, out var error) && error.IsVisible);
                    if (request.ValidationSummary)
                    {
                        var errorCount = fieldValidationLabels.Values.Count(error => error.IsVisible);
                        validationSummary.Text = errorCount == 1 ? "There is 1 validation error." : $"There are {errorCount} validation errors.";
                        validationSummary.IsVisible = errorCount > 0;
                        if (request.AnnounceValidationErrors && errorCount > 0)
                            Announce(request.InstanceId, validationSummary.Text, "Assertive");
                    }
                    if (request.FocusFirstError && request.InitialFocus.Length == 0 && invalidField is not null && fieldEditors.TryGetValue(invalidField.Name, out var invalidEditor))
                        MainThread.BeginInvokeOnMainThread(async () =>
                        {
                            await Task.Delay(75);
                            if (!invalidEditor.Focus()) invalidEditor.Focus();
                        });
                }
                if (accepted) completion.TrySetResult(JsonSerializer.Serialize(new { result = "OK", values = acceptedDefaultButtonValues }));
            }) });
            buttons.Children.Add(new Button { Text = "Cancel", Command = new Command(() => completion.TrySetResult("{\"result\":\"Cancel\"}")) });
            layout.Children.Add(buttons);
        }
        editors = fieldEditors;
        validationLabels = fieldValidationLabels;
        EnabledStates[request.InstanceId] = new(request, fieldEditors, fieldContainers, actionButtons, gridViews, gridVisibleViews, fieldOwnEnabled, buttonOwnEnabled, gridOwnEnabled, fieldOwnVisible, buttonOwnVisible, gridOwnVisible, fieldParentIds, buttonParentIds, gridParentIds, fieldIds, fieldReadOnly, fieldFocusProperties, buttonFocusProperties, focusTargets);
        return layout;
    }

    private static IEnumerable<View> DescendantViews(View view)
    {
        yield return view;
        IEnumerable<View> children = view switch
        {
            Layout layout => layout.Children.OfType<View>(),
            Border { Content: View content } => new[] { content },
            ContentView { Content: View content } => new[] { content },
            ScrollView { Content: View content } => [content],
            _ => Array.Empty<View>()
        };
        foreach (var child in children)
            foreach (var descendant in DescendantViews(child)) yield return descendant;
    }

    private static void ApplyActionState(string stateJson, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> actionButtons)
    {
        if (string.IsNullOrWhiteSpace(stateJson)) return;
        EnabledStates.TryGetValue(request.InstanceId, out var enabledState);
        var deferredSelectionChanges = new List<string>();
        ApplyingActionState.AddOrUpdate(request.InstanceId, 1, static (_, count) => count + 1);
        try
        {
            using var state = JsonDocument.Parse(stateJson);
            if (state.RootElement.TryGetProperty("activeTab", out var activeTabElement) && activeTabElement.ValueKind == JsonValueKind.String)
            {
                var activeTab = activeTabElement.GetString() ?? string.Empty;
                if (enabledState is not null) enabledState.ActiveTab = activeTab;
                foreach (var field in request.Fields.Where(field => field.TabName.Length > 0))
                    if (enabledState is not null && enabledState.FieldContainers.TryGetValue(field.Name, out var container))
                        container.IsVisible = field.Visible && field.TabName.Equals(activeTab, StringComparison.OrdinalIgnoreCase);
                foreach (var grid in request.Grids.Where(grid => grid.TabName.Length > 0))
                    if (enabledState is not null && enabledState.GridViews.TryGetValue(grid.Id, out var gridView))
                        gridView.IsVisible = grid.Visible && grid.TabName.Equals(activeTab, StringComparison.OrdinalIgnoreCase);
                if (enabledState is not null) ApplyOwnVisibleState(enabledState);
                if (FormWindows.TryGetValue(request.InstanceId, out var formWindow) && formWindow.Page is ContentPage { Content: ScrollView { Content: Layout tabHost } })
                {
                    foreach (var tab in request.Tabs)
                    {
                        var active = tab.Name.Equals(activeTab, StringComparison.OrdinalIgnoreCase);
                        if (tabHost.Children.FirstOrDefault(child => child.AutomationId.Equals("tab-panel-" + tab.Name, StringComparison.OrdinalIgnoreCase)) is View panel)
                            panel.IsVisible = active;
                        var header = tabHost.Children.OfType<Layout>().SelectMany(layout => layout.Children.OfType<Button>())
                            .FirstOrDefault(button => button.AutomationId.Equals("tab-" + tab.Name, StringComparison.OrdinalIgnoreCase));
                        if (header is not null) ApplyTabStyle(header, tab, active);
                    }
                }
            }
            if (state.RootElement.TryGetProperty("tabs", out var tabsElement) && tabsElement.ValueKind == JsonValueKind.Array)
            {
                var activeTab = state.RootElement.TryGetProperty("activeTab", out var tabsActiveTabElement) && tabsActiveTabElement.ValueKind == JsonValueKind.String
                    ? tabsActiveTabElement.GetString() ?? request.ActiveTab
                    : request.ActiveTab;
                foreach (var tabElement in tabsElement.EnumerateArray())
                {
                    var name = tabElement.TryGetProperty("name", out var nameElement) ? nameElement.GetString() ?? string.Empty : string.Empty;
                    var tab = request.Tabs.FirstOrDefault(candidate => candidate.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (tab is null) continue;
                    string ReadText(string property, string fallback) => tabElement.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;
                    double ReadSize(string property, double fallback) => tabElement.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : fallback;
                    bool ReadFlag(string property, bool fallback) => tabElement.TryGetProperty(property, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : fallback;
                    var updatedTab = tab with
                    {
                        Label = ReadText("label", tab.Label),
                        Background = ReadText("background", tab.Background),
                        FontColor = ReadText("fontColor", tab.FontColor),
                        Font = ReadText("font", tab.Font),
                        FontSize = ReadSize("fontSize", tab.FontSize),
                        Bold = ReadFlag("bold", tab.Bold),
                        SelectedBackground = ReadText("selectedBackground", tab.SelectedBackground),
                        SelectedFontColor = ReadText("selectedFontColor", tab.SelectedFontColor),
                        SelectedFont = ReadText("selectedFont", tab.SelectedFont),
                        SelectedFontSize = ReadSize("selectedFontSize", tab.SelectedFontSize),
                        SelectedBold = ReadFlag("selectedBold", tab.SelectedBold)
                    };
                    if (FormWindows.TryGetValue(request.InstanceId, out var window) && window.Page is ContentPage { Content: ScrollView { Content: Layout tabHost } })
                    {
                        var header = tabHost.Children.OfType<Layout>().SelectMany(layout => layout.Children.OfType<Button>()).FirstOrDefault(button => button.AutomationId.Equals("tab-" + name, StringComparison.OrdinalIgnoreCase));
                        if (header is not null)
                        {
                            header.Text = updatedTab.Label;
                            ApplyTabStyle(header, updatedTab, name.Equals(activeTab, StringComparison.OrdinalIgnoreCase));
                        }
                    }
                }
                if (enabledState is not null) ApplyOwnVisibleState(enabledState);
            }
            if (!state.RootElement.TryGetProperty("fields", out var fields) || fields.ValueKind != JsonValueKind.Array) return;
            foreach (var field in fields.EnumerateArray())
            {
                if (!field.TryGetProperty("name", out var nameElement) || nameElement.ValueKind != JsonValueKind.String) continue;
                var name = nameElement.GetString() ?? string.Empty;
                var definition = request.Fields.FirstOrDefault(candidate => candidate.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (definition is null) continue;
                if (validationLabels.TryGetValue(name, out var label))
                {
                    var message = field.TryGetProperty("validationError", out var errorElement) && errorElement.ValueKind == JsonValueKind.String ? errorElement.GetString() ?? string.Empty : string.Empty;
                    if (message.Length == 0 && definition.RegexPattern.Length > 0 && editors.TryGetValue(name, out var validationEditor))
                    {
                        var validationValue = SerializeEditorEventValue(validationEditor, definition);
                        if (validationValue.Length > 0)
                        {
                            try
                            {
                                if (!System.Text.RegularExpressions.Regex.IsMatch(validationValue, definition.RegexPattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)))
                                    message = definition.Label.Length == 0 ? $"{definition.Name} does not match the required format." : $"{definition.Label} does not match the required format.";
                            }
                            catch (RegexMatchTimeoutException)
                            {
                                message = definition.Label.Length == 0 ? $"{definition.Name} could not be validated in time." : $"{definition.Label} could not be validated in time.";
                            }
                        }
                    }
                    label.Text = message;
                    label.IsVisible = message.Length > 0;
                    if (editors.TryGetValue(name, out var validationTarget))
                    {
                        if (message.Length == 0) AutomationProperties.SetHelpText(validationTarget, definition.AccessibleHelpText.Length == 0 ? null : definition.AccessibleHelpText);
                        else
                        {
                            var combinedHelp = FormatAccessibilityHelp(definition.AccessibleDescription, definition.AccessibleHelpText, definition.Required) + " " + message;
                            AutomationProperties.SetHelpText(validationTarget, combinedHelp);
                        }
                    }
                }
                if (!editors.TryGetValue(name, out var editor)) continue;
                if (field.TryGetProperty("placeholder", out var placeholder) && placeholder.ValueKind == JsonValueKind.String)
                {
                    var placeholderText = placeholder.GetString() ?? string.Empty;
                    if (editor is Entry placeholderEntry) placeholderEntry.Placeholder = placeholderText;
                    else if (editor is Editor placeholderEditor) placeholderEditor.Placeholder = placeholderText;
                    if (editor is SearchChoiceView searchChoice) searchChoice.SetPlaceholder(placeholderText);
                }
                if (field.TryGetProperty("tooltip", out var tooltip) && tooltip.ValueKind == JsonValueKind.String)
                    ToolTipProperties.SetText(editor, tooltip.GetString());
                if (field.TryGetProperty("accessibleName", out var accessibleName) || field.TryGetProperty("accessibleDescription", out _) ||
                    field.TryGetProperty("accessibleHelpText", out _) || field.TryGetProperty("accessibilityHidden", out _) ||
                    field.TryGetProperty("focusable", out _) || field.TryGetProperty("isTabStop", out _) || field.TryGetProperty("tabIndex", out _))
                {
                    var nameValue = field.TryGetProperty("accessibleName", out accessibleName) && accessibleName.ValueKind == JsonValueKind.String ? accessibleName.GetString() ?? string.Empty : definition.AccessibleName;
                    var descriptionValue = field.TryGetProperty("accessibleDescription", out var description) && description.ValueKind == JsonValueKind.String ? description.GetString() ?? string.Empty : definition.AccessibleDescription;
                    var helpValue = field.TryGetProperty("accessibleHelpText", out var help) && help.ValueKind == JsonValueKind.String ? help.GetString() ?? string.Empty : definition.AccessibleHelpText;
                    var requiredValue = field.TryGetProperty("required", out var required) && required.ValueKind is JsonValueKind.True or JsonValueKind.False ? required.GetBoolean() : definition.Required;
                    helpValue = field.TryGetProperty("required", out required) && required.ValueKind is JsonValueKind.True or JsonValueKind.False
                        ? FormatAccessibilityHelp(definition.AccessibleDescription, definition.AccessibleHelpText, required.GetBoolean())
                        : FormatAccessibilityHelp(descriptionValue, helpValue, requiredValue);
                    var hiddenValue = field.TryGetProperty("accessibilityHidden", out var hidden) && hidden.ValueKind is JsonValueKind.True or JsonValueKind.False ? hidden.GetBoolean() : definition.AccessibilityHidden;
                    var focusableValue = field.TryGetProperty("focusable", out var focusable) && focusable.ValueKind is JsonValueKind.True or JsonValueKind.False ? focusable.GetBoolean() : definition.Focusable;
                    var tabStopValue = field.TryGetProperty("isTabStop", out var isTabStop) && isTabStop.ValueKind is JsonValueKind.True or JsonValueKind.False ? isTabStop.GetBoolean() : definition.IsTabStop;
                    var tabIndexValue = field.TryGetProperty("tabIndex", out var tabIndex) && tabIndex.TryGetInt32(out var parsedTabIndex) ? parsedTabIndex : definition.TabIndex;
                    if (enabledState is not null && enabledState.FieldFocusProperties.TryGetValue(name, out var focusProperties))
                    {
                        focusProperties.AccessibilityHidden = hiddenValue;
                        focusProperties.Focusable = focusableValue;
                        focusProperties.IsTabStop = tabStopValue;
                        focusProperties.TabIndex = tabIndexValue;
                        ApplyAccessibility(editor, nameValue, descriptionValue, helpValue, focusProperties, attachHandler: false);
                    }
                    else
                    {
                        if (field.TryGetProperty("accessibleName", out accessibleName) && accessibleName.ValueKind == JsonValueKind.String) AutomationProperties.SetName(editor, accessibleName.GetString());
                        if (field.TryGetProperty("accessibleDescription", out var accessibleDescription) && accessibleDescription.ValueKind == JsonValueKind.String) SemanticProperties.SetHint(editor, accessibleDescription.GetString());
                        if (field.TryGetProperty("accessibleHelpText", out var accessibleHelpText) && accessibleHelpText.ValueKind == JsonValueKind.String) AutomationProperties.SetHelpText(editor, accessibleHelpText.GetString());
                    }
                }
                if (editor is ListViewControl listView)
                {
                    if (field.TryGetProperty("listViewRows", out var listViewRows) && listViewRows.ValueKind == JsonValueKind.Array)
                        listView.SetRows(listViewRows);
                    if (field.TryGetProperty("selectedIndexes", out var selectedIndexes) && selectedIndexes.ValueKind == JsonValueKind.Array)
                        listView.SetSelection(selectedIndexes);
                    if (field.TryGetProperty("sortable", out var sortable) && sortable.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        listView.SetSortable(sortable.GetBoolean());
                    if (field.TryGetProperty("filterEnabled", out var filterEnabled) && filterEnabled.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        listView.SetFilterEnabled(filterEnabled.GetBoolean());
                }
                if (field.TryGetProperty("label", out var fieldLabel) && fieldLabel.ValueKind == JsonValueKind.String &&
                    enabledState is not null && enabledState.FieldContainers.TryGetValue(name, out var labelContainer))
                {
                    var renderedLabel = (labelContainer as Layout)?.Children.OfType<Label>().FirstOrDefault();
                    if (renderedLabel is not null) renderedLabel.Text = fieldLabel.GetString() ?? string.Empty;
                }
                if (field.TryGetProperty("maxLength", out var maxLength) && maxLength.ValueKind == JsonValueKind.Number && maxLength.TryGetInt32(out var maxLengthValue))
                {
                    var limit = maxLengthValue > 0 ? maxLengthValue : int.MaxValue;
                    if (editor is Entry lengthEntry) lengthEntry.MaxLength = limit;
                    if (editor is Editor lengthEditor) lengthEditor.MaxLength = limit;
                }
                if (editor is Entry numericEntry && definition.Type is ("NumberField" or "DecimalField" or "CurrencyField"))
                {
                    var minimum = field.TryGetProperty("minimum", out var minimumValue) && minimumValue.ValueKind == JsonValueKind.Number && minimumValue.TryGetDouble(out var parsedMinimum) ? parsedMinimum : (double?)null;
                    var maximum = field.TryGetProperty("maximum", out var maximumValue) && maximumValue.ValueKind == JsonValueKind.Number && maximumValue.TryGetDouble(out var parsedMaximum) ? parsedMaximum : (double?)null;
                    numericEntry.Text = ClampNumericText(numericEntry.Text, minimum, maximum);
                }
                if (editor is DatePicker datePicker)
                {
                    if (field.TryGetProperty("dateMinimum", out var dateMinimum) && dateMinimum.ValueKind == JsonValueKind.String && TryParseDate(dateMinimum.GetString() ?? string.Empty, out var parsedMinimumDate)) datePicker.MinimumDate = parsedMinimumDate.Date;
                    if (field.TryGetProperty("dateMaximum", out var dateMaximum) && dateMaximum.ValueKind == JsonValueKind.String && TryParseDate(dateMaximum.GetString() ?? string.Empty, out var parsedMaximumDate)) datePicker.MaximumDate = parsedMaximumDate.Date;
                    datePicker.Date = ClampDate(datePicker.Date ?? DateTime.Today, datePicker.MinimumDate, datePicker.MaximumDate);
                }
                if (editor is TimeFieldView timeField && (field.TryGetProperty("timeMinimum", out _) || field.TryGetProperty("timeMaximum", out _)))
                {
                    if (field.TryGetProperty("timeMinimum", out var timeMinimum)) timeField.SetMinimum(timeMinimum.ValueKind == JsonValueKind.String && TimeSpan.TryParse(timeMinimum.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var parsedMinimum) ? parsedMinimum : null);
                    if (field.TryGetProperty("timeMaximum", out var timeMaximum)) timeField.SetMaximum(timeMaximum.ValueKind == JsonValueKind.String && TimeSpan.TryParse(timeMaximum.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var parsedMaximum) ? parsedMaximum : null);
                }
                if (editor is DateTimePickerView dateTimeField && (field.TryGetProperty("dateTimeMinimum", out _) || field.TryGetProperty("dateTimeMaximum", out _)))
                {
                    if (field.TryGetProperty("dateTimeMinimum", out var dateTimeMinimum)) dateTimeField.SetMinimum(dateTimeMinimum.ValueKind == JsonValueKind.String && TryParseDate(dateTimeMinimum.GetString() ?? string.Empty, out var parsedMinimum) ? parsedMinimum : null);
                    if (field.TryGetProperty("dateTimeMaximum", out var dateTimeMaximum)) dateTimeField.SetMaximum(dateTimeMaximum.ValueKind == JsonValueKind.String && TryParseDate(dateTimeMaximum.GetString() ?? string.Empty, out var parsedMaximum) ? parsedMaximum : null);
                }
                if (editor is RangeControlView rangeControl &&
                    field.TryGetProperty("minimum", out var rangeMinimum) && rangeMinimum.ValueKind == JsonValueKind.Number && rangeMinimum.TryGetDouble(out var parsedRangeMinimum) &&
                    field.TryGetProperty("maximum", out var rangeMaximum) && rangeMaximum.ValueKind == JsonValueKind.Number && rangeMaximum.TryGetDouble(out var parsedRangeMaximum))
                {
                    var step = field.TryGetProperty("step", out var rangeStep) && rangeStep.ValueKind == JsonValueKind.Number && rangeStep.TryGetDouble(out var parsedStep) ? parsedStep : (double?)null;
                    rangeControl.SetBounds(parsedRangeMinimum, parsedRangeMaximum, step);
                }
                if (field.TryGetProperty("visible", out var visible) && visible.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    if (enabledState is not null) enabledState.FieldOwnVisible[name] = field.TryGetProperty("ownVisible", out var ownVisible) && ownVisible.ValueKind is JsonValueKind.True or JsonValueKind.False ? ownVisible.GetBoolean() : visible.GetBoolean();
                }
                if (field.TryGetProperty("ownEnabled", out var ownEnabled) && ownEnabled.ValueKind is JsonValueKind.True or JsonValueKind.False && enabledState is not null) enabledState.FieldOwnEnabled[name] = ownEnabled.GetBoolean();
                if (field.TryGetProperty("readOnly", out var readOnly) && readOnly.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    if (enabledState is not null) enabledState.FieldReadOnly[name] = readOnly.GetBoolean();
                    if (editor is Entry entry) entry.IsReadOnly = readOnly.GetBoolean();
                    if (editor is Editor textArea) textArea.IsReadOnly = readOnly.GetBoolean();
                    if (editor is MonthFieldView monthField) monthField.SetReadOnly(readOnly.GetBoolean());
                    if (editor is WeekFieldView weekField) weekField.SetReadOnly(readOnly.GetBoolean());
                }
                if (editor is ListChoiceView multiList && (definition.MultiSelect || definition.Type is "MultiListBox" or "MultiSelect") &&
                    (field.TryGetProperty("values", out var multiValues) || field.TryGetProperty("value", out multiValues)) &&
                    multiValues.ValueKind == JsonValueKind.Array)
                    ApplySelectedValues(multiList, multiValues);
                else if (field.TryGetProperty("value", out var value)) ApplyFieldValue(editor, definition, value);
                if (field.TryGetProperty("values", out var selectedValuesElement) && selectedValuesElement.ValueKind == JsonValueKind.Array &&
                    (definition.MultiSelect || definition.Type is "MultiListBox" or "MultiSelect" or "CheckBoxGroup") && editor is not ListChoiceView)
                    ApplySelectedValues(editor, selectedValuesElement);
                if (field.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Array)
                {
                    var selectionBeforeOptions = SerializeEditorEventValue(editor, definition);
                    ApplyOptions(editor, definition, options);
                    if (definition.HasChangeHandler && !selectionBeforeOptions.Equals(SerializeEditorEventValue(editor, definition), StringComparison.Ordinal))
                        deferredSelectionChanges.Add(name);
                }
                if (editor is MauiCarouselView carousel && field.TryGetProperty("carouselIndex", out var carouselIndex) && carouselIndex.TryGetInt32(out var carouselValue)) carousel.SetIndex(carouselValue);
                if (editor is ProgressBar progress && field.TryGetProperty("progressValue", out var progressValue) && progressValue.TryGetDouble(out var progressNumber)) progress.Progress = NormalizeProgress(progressNumber);
                if (editor is ActivityIndicator activity && field.TryGetProperty("activityRunning", out var running) && running.ValueKind is JsonValueKind.True or JsonValueKind.False) activity.IsRunning = running.GetBoolean();
            }
            if (state.RootElement.TryGetProperty("grids", out var grids) && grids.ValueKind == JsonValueKind.Array)
                foreach (var grid in grids.EnumerateArray())
                {
                    if (!grid.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !gridViews.TryGetValue(id.GetString() ?? string.Empty, out var view)) continue;
                    var gridId = id.GetString() ?? string.Empty;
                    var gridDefinition = request.Grids.FirstOrDefault(candidate => candidate.Id.Equals(gridId, StringComparison.Ordinal));
                    if (grid.TryGetProperty("width", out var width)) view.WidthRequest = width.ValueKind == JsonValueKind.Number && width.TryGetDouble(out var gridWidth) && gridWidth > 0 ? gridWidth : -1;
                    if (grid.TryGetProperty("height", out var height)) view.HeightRequest = height.ValueKind == JsonValueKind.Number && height.TryGetDouble(out var gridHeight) && gridHeight > 0 ? gridHeight : -1;
                    if (grid.TryGetProperty("background", out var background) && background.ValueKind == JsonValueKind.String)
                        view.BackgroundColor = Color.TryParse(background.GetString(), out var parsedBackground) ? parsedBackground : Colors.Transparent;
                    if (grid.TryGetProperty("padding", out var padding) && padding.ValueKind == JsonValueKind.Number && padding.TryGetDouble(out var parsedPadding))
                        view.Padding = new Thickness(Math.Max(0, parsedPadding));
                    if (grid.TryGetProperty("font", out var font) && grid.TryGetProperty("fontSize", out var fontSize) && gridDefinition is not null)
                    {
                        var gridFont = font.ValueKind == JsonValueKind.String ? font.GetString() ?? string.Empty : string.Empty;
                        var gridFontSize = fontSize.ValueKind == JsonValueKind.Number && fontSize.TryGetDouble(out var parsedGridFontSize) ? parsedGridFontSize : 0;
                        foreach (var child in view.Children.OfType<View>().SelectMany(DescendantViews).Distinct())
                        {
                            var fieldDefinition = request.Fields.FirstOrDefault(candidate => candidate.Name.Equals(child.AutomationId, StringComparison.OrdinalIgnoreCase));
                            var buttonDefinition = request.Buttons.FirstOrDefault(candidate => candidate.Name.Equals(child.AutomationId, StringComparison.OrdinalIgnoreCase));
                            if (fieldDefinition is not null && (fieldDefinition.FontSize > 0 || !string.IsNullOrWhiteSpace(fieldDefinition.Font)) ||
                                buttonDefinition is not null && (buttonDefinition.FontSize > 0 || !string.IsNullOrWhiteSpace(buttonDefinition.Font))) continue;
                            ApplyControlStyle(child, gridFont, gridFontSize, 0, 0, 0);
                        }
                    }
                    if (grid.TryGetProperty("visible", out var visible) && visible.ValueKind is JsonValueKind.True or JsonValueKind.False && enabledState is not null)
                        enabledState.GridOwnVisible[gridId] = grid.TryGetProperty("ownVisible", out var ownVisible) && ownVisible.ValueKind is JsonValueKind.True or JsonValueKind.False ? ownVisible.GetBoolean() : visible.GetBoolean();
                    if (grid.TryGetProperty("ownEnabled", out var ownEnabled) && ownEnabled.ValueKind is JsonValueKind.True or JsonValueKind.False && enabledState is not null) enabledState.GridOwnEnabled[gridId] = ownEnabled.GetBoolean();
                }
            if (state.RootElement.TryGetProperty("buttons", out var buttons) && buttons.ValueKind == JsonValueKind.Array)
                foreach (var button in buttons.EnumerateArray())
                {
                    if (!button.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String || !actionButtons.TryGetValue(name.GetString() ?? string.Empty, out var view)) continue;
                    if (button.TryGetProperty("visible", out var visible) && visible.ValueKind is JsonValueKind.True or JsonValueKind.False && enabledState is not null)
                        enabledState.ButtonOwnVisible[name.GetString() ?? string.Empty] = button.TryGetProperty("ownVisible", out var ownVisible) && ownVisible.ValueKind is JsonValueKind.True or JsonValueKind.False ? ownVisible.GetBoolean() : visible.GetBoolean();
                    if (button.TryGetProperty("ownEnabled", out var ownEnabled) && ownEnabled.ValueKind is JsonValueKind.True or JsonValueKind.False && enabledState is not null) enabledState.ButtonOwnEnabled[name.GetString() ?? string.Empty] = ownEnabled.GetBoolean();
                    if (button.TryGetProperty("label", out var label) && label.ValueKind == JsonValueKind.String) view.Text = label.GetString() ?? string.Empty;
                    var hasButtonFocusUpdate = button.TryGetProperty("accessibilityHidden", out _) || button.TryGetProperty("focusable", out _) || button.TryGetProperty("isTabStop", out _) || button.TryGetProperty("tabIndex", out _);
                    if (hasButtonFocusUpdate && enabledState is not null && enabledState.ButtonFocusProperties.TryGetValue(name.GetString() ?? string.Empty, out var focusProperties))
                    {
                        if (button.TryGetProperty("accessibilityHidden", out var hidden) && hidden.ValueKind is JsonValueKind.True or JsonValueKind.False) focusProperties.AccessibilityHidden = hidden.GetBoolean();
                        if (button.TryGetProperty("focusable", out var focusable) && focusable.ValueKind is JsonValueKind.True or JsonValueKind.False) focusProperties.Focusable = focusable.GetBoolean();
                        if (button.TryGetProperty("isTabStop", out var isTabStop) && isTabStop.ValueKind is JsonValueKind.True or JsonValueKind.False) focusProperties.IsTabStop = isTabStop.GetBoolean();
                        if (button.TryGetProperty("tabIndex", out var tabIndex) && tabIndex.TryGetInt32(out var parsedTabIndex)) focusProperties.TabIndex = parsedTabIndex;
                        var buttonDefinition = request.Buttons.FirstOrDefault(candidate => candidate.Name.Equals(name.GetString(), StringComparison.OrdinalIgnoreCase));
                        var accessibleNameValue = button.TryGetProperty("accessibleName", out var accessibleName) && accessibleName.ValueKind == JsonValueKind.String ? accessibleName.GetString() ?? string.Empty : buttonDefinition?.AccessibleName ?? string.Empty;
                        var accessibleDescriptionValue = button.TryGetProperty("accessibleDescription", out var accessibleDescription) && accessibleDescription.ValueKind == JsonValueKind.String ? accessibleDescription.GetString() ?? string.Empty : buttonDefinition?.AccessibleDescription ?? string.Empty;
                        var accessibleHelpTextValue = button.TryGetProperty("accessibleHelpText", out var accessibleHelpText) && accessibleHelpText.ValueKind == JsonValueKind.String ? accessibleHelpText.GetString() ?? string.Empty : buttonDefinition is null ? string.Empty : FormatAccessibilityHelp(buttonDefinition.AccessibleDescription, buttonDefinition.AccessibleHelpText, required: false);
                        ApplyButtonFocusProperties(view, focusProperties, accessibleNameValue, accessibleDescriptionValue, accessibleHelpTextValue);
                    }
                    else
                    {
                        if (button.TryGetProperty("accessibleName", out var accessibleName) && accessibleName.ValueKind == JsonValueKind.String) AutomationProperties.SetName(view, accessibleName.GetString());
                        if (button.TryGetProperty("accessibleDescription", out var accessibleDescription) && accessibleDescription.ValueKind == JsonValueKind.String) SemanticProperties.SetHint(view, accessibleDescription.GetString());
                        if (button.TryGetProperty("accessibleHelpText", out var accessibleHelpText) && accessibleHelpText.ValueKind == JsonValueKind.String) AutomationProperties.SetHelpText(view, accessibleHelpText.GetString());
                        if (button.TryGetProperty("accessibilityHidden", out var accessibilityHidden) && accessibilityHidden.ValueKind is JsonValueKind.True or JsonValueKind.False)
                            AutomationProperties.SetIsInAccessibleTree(view, !accessibilityHidden.GetBoolean());
                    }
                }
            ApplyOwnEnabledState(enabledState);
            ApplyOwnVisibleState(enabledState);
        }
        catch (JsonException) { }
        finally
        {
            if (ApplyingActionState.AddOrUpdate(request.InstanceId, 0, static (_, count) => Math.Max(0, count - 1)) == 0)
                ApplyingActionState.TryRemove(request.InstanceId, out _);
        }
        foreach (var name in deferredSelectionChanges)
            EnqueueFieldEvent("change", name, request, editors, validationLabels, gridViews, actionButtons);
    }

    private static void ApplyFieldValue(View editor, FormField field, JsonElement value)
    {
        if (field.Password || field.Type == "PasswordField") return;
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString();
        if (editor is FileFieldView fileField) { fileField.SetFiles(value); return; }
        if (editor is CameraPreviewFieldView cameraPreview) { cameraPreview.SetPath(text); return; }
        switch (editor)
        {
            case Entry entry: entry.Text = text; break;
            case Editor textArea: textArea.Text = text; break;
            case CheckBox check: check.IsChecked = FieldBoolean(value); break;
            case Switch toggle: toggle.IsToggled = FieldBoolean(value); break;
            case SingleChoicePicker choice: choice.SetSelectedValue(text); break;
            case SearchChoiceView searchChoice: searchChoice.SetSelectedValue(text); break;
            case ListChoiceView listChoice when field.MultiSelect || field.Type is "MultiListBox" or "MultiSelect": listChoice.SetValues(text.Split('\u001f', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal)); break;
            case ListChoiceView listChoice: listChoice.SetSelectedValue(text); break;
            case ChoiceGroupView choiceGroup when field.MultiSelect || field.Type == "CheckBoxGroup": choiceGroup.SetValues(text.Split('\u001f', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal)); break;
            case ChoiceGroupView choiceGroup: choiceGroup.SetSelectedValue(text); break;
            case DatePicker datePicker when TryParseDate(text, out var date): datePicker.Date = date; break;
            case TimeFieldView timeField when TimeSpan.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var time): timeField.SetValue(time); break;
            case DateTimePickerView dateTimePicker when DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var dateTime): dateTimePicker.SetValue(dateTime); break;
            case MonthFieldView monthField: monthField.Value = text; break;
            case WeekFieldView weekField: weekField.SetValue(text); break;
            case RangeControlView range when double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number): range.SetValue(number); break;
            case ColorFieldView color: color.Value = text; break;
        }
    }

    private static void ApplyOwnEnabledState(EnabledState? state)
    {
        if (state is null) return;
        bool IsParentEnabled(string parentId)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (parentId.Length > 0 && visited.Add(parentId))
            {
                var grid = state.GridViews.FirstOrDefault(pair => pair.Key.Equals(parentId, StringComparison.Ordinal));
                if (!grid.Equals(default(KeyValuePair<string, Grid>)))
                {
                    if (!state.GridOwnEnabled.GetValueOrDefault(parentId, true)) return false;
                    parentId = state.GridParentIds.GetValueOrDefault(parentId, string.Empty);
                    continue;
                }
                var parentField = state.FieldIds.FirstOrDefault(pair => pair.Value.Equals(parentId, StringComparison.Ordinal));
                if (!parentField.Equals(default(KeyValuePair<string, string>)))
                {
                    if (!state.FieldOwnEnabled.GetValueOrDefault(parentField.Key, true)) return false;
                    parentId = state.FieldParentIds.GetValueOrDefault(parentField.Key, string.Empty);
                    continue;
                }
                break;
            }
            return true;
        }

        foreach (var (name, editor) in state.Editors)
        {
            var enabled = state.FieldOwnEnabled.GetValueOrDefault(name, true) && IsParentEnabled(state.FieldParentIds.GetValueOrDefault(name, string.Empty));
            if (state.FieldReadOnly.GetValueOrDefault(name, false) && editor is CheckBox or Switch) enabled = false;
            editor.IsEnabled = enabled;
            if (editor is MonthFieldView monthField) monthField.SetEnabled(enabled);
            if (editor is WeekFieldView weekField) weekField.SetEnabled(enabled);
            if (editor is MauiCarouselView carousel) carousel.SetEnabled(enabled);
            if (editor is FileFieldView fileField) fileField.SetEnabled(enabled && !state.FieldReadOnly.GetValueOrDefault(name, false));
            if (editor is CameraPreviewFieldView cameraPreview) cameraPreview.SetEnabled(enabled && !state.FieldReadOnly.GetValueOrDefault(name, false));
        }
        foreach (var (name, container) in state.FieldContainers)
            container.IsEnabled = state.FieldOwnEnabled.GetValueOrDefault(name, true) && IsParentEnabled(state.FieldParentIds.GetValueOrDefault(name, string.Empty));
        foreach (var (name, button) in state.Buttons)
            button.IsEnabled = state.ButtonOwnEnabled.GetValueOrDefault(name, true) && IsParentEnabled(state.ButtonParentIds.GetValueOrDefault(name, string.Empty));
        foreach (var (id, grid) in state.GridViews)
            grid.IsEnabled = state.GridOwnEnabled.GetValueOrDefault(id, true) && IsParentEnabled(state.GridParentIds.GetValueOrDefault(id, string.Empty));
    }

    private static void ApplyOwnVisibleState(EnabledState? state)
    {
        if (state is null) return;
        bool IsParentVisible(string parentId)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (parentId.Length > 0 && visited.Add(parentId))
            {
                var grid = state.GridViews.FirstOrDefault(pair => pair.Key.Equals(parentId, StringComparison.Ordinal));
                if (!grid.Equals(default(KeyValuePair<string, Grid>)))
                {
                    if (!state.GridOwnVisible.GetValueOrDefault(parentId, true)) return false;
                    parentId = state.GridParentIds.GetValueOrDefault(parentId, string.Empty);
                    continue;
                }
                var parentField = state.FieldIds.FirstOrDefault(pair => pair.Value.Equals(parentId, StringComparison.Ordinal));
                if (!parentField.Equals(default(KeyValuePair<string, string>)))
                {
                    if (!state.FieldOwnVisible.GetValueOrDefault(parentField.Key, true)) return false;
                    parentId = state.FieldParentIds.GetValueOrDefault(parentField.Key, string.Empty);
                    continue;
                }
                break;
            }
            return true;
        }

        foreach (var (name, editor) in state.Editors)
        {
            var definition = state.Request.Fields.FirstOrDefault(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var visible = state.FieldOwnVisible.GetValueOrDefault(name, true) && IsParentVisible(state.FieldParentIds.GetValueOrDefault(name, string.Empty)) &&
                (definition is null || definition.TabName.Length == 0 || definition.TabName.Equals(state.ActiveTab, StringComparison.OrdinalIgnoreCase));
            editor.IsVisible = visible;
            if (state.FieldContainers.TryGetValue(name, out var container)) container.IsVisible = visible;
        }
        foreach (var (name, button) in state.Buttons)
        {
            var definition = state.Request.Buttons.FirstOrDefault(candidate => candidate.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            button.IsVisible = state.ButtonOwnVisible.GetValueOrDefault(name, true) && IsParentVisible(state.ButtonParentIds.GetValueOrDefault(name, string.Empty)) &&
                (definition is null || definition.TabName.Length == 0 || definition.TabName.Equals(state.ActiveTab, StringComparison.OrdinalIgnoreCase));
        }
        foreach (var (id, grid) in state.GridViews)
        {
            var definition = state.Request.Grids.FirstOrDefault(candidate => candidate.Id.Equals(id, StringComparison.Ordinal));
            grid.IsVisible = state.GridOwnVisible.GetValueOrDefault(id, true) && IsParentVisible(state.GridParentIds.GetValueOrDefault(id, string.Empty)) &&
                (definition is null || definition.TabName.Length == 0 || definition.TabName.Equals(state.ActiveTab, StringComparison.OrdinalIgnoreCase));
        }
    }

    private sealed class EnabledState(
        FormRequest request,
        Dictionary<string, View> editors,
        Dictionary<string, View> fieldContainers,
        Dictionary<string, Button> buttons,
        Dictionary<string, Grid> gridViews,
        Dictionary<string, Grid> gridVisible,
        Dictionary<string, bool> fieldOwnEnabled,
        Dictionary<string, bool> buttonOwnEnabled,
        Dictionary<string, bool> gridOwnEnabled,
        Dictionary<string, bool> fieldOwnVisible,
        Dictionary<string, bool> buttonOwnVisible,
        Dictionary<string, bool> gridOwnVisible,
        Dictionary<string, string> fieldParentIds,
        Dictionary<string, string> buttonParentIds,
        Dictionary<string, string> gridParentIds,
        Dictionary<string, string> fieldIds,
        Dictionary<string, bool> fieldReadOnly,
        Dictionary<string, FocusProperties> fieldFocusProperties,
        Dictionary<string, FocusProperties> buttonFocusProperties,
        Dictionary<string, View> focusTargets)
    {
        public FormRequest Request { get; } = request;
        public string ActiveTab { get; set; } = request.ActiveTab;
        public Dictionary<string, View> Editors { get; } = editors;
        public Dictionary<string, View> FieldContainers { get; } = fieldContainers;
        public Dictionary<string, Button> Buttons { get; } = buttons;
        public Dictionary<string, Grid> GridViews { get; } = gridViews;
        public Dictionary<string, Grid> GridVisible { get; } = gridVisible;
        public Dictionary<string, bool> FieldOwnEnabled { get; } = fieldOwnEnabled;
        public Dictionary<string, bool> ButtonOwnEnabled { get; } = buttonOwnEnabled;
        public Dictionary<string, bool> GridOwnEnabled { get; } = gridOwnEnabled;
        public Dictionary<string, bool> FieldOwnVisible { get; } = fieldOwnVisible;
        public Dictionary<string, bool> ButtonOwnVisible { get; } = buttonOwnVisible;
        public Dictionary<string, bool> GridOwnVisible { get; } = gridOwnVisible;
        public Dictionary<string, string> FieldParentIds { get; } = fieldParentIds;
        public Dictionary<string, string> ButtonParentIds { get; } = buttonParentIds;
        public Dictionary<string, string> GridParentIds { get; } = gridParentIds;
        public Dictionary<string, string> FieldIds { get; } = fieldIds;
        public Dictionary<string, bool> FieldReadOnly { get; } = fieldReadOnly;
        public Dictionary<string, FocusProperties> FieldFocusProperties { get; } = fieldFocusProperties;
        public Dictionary<string, FocusProperties> ButtonFocusProperties { get; } = buttonFocusProperties;
        public Dictionary<string, View> FocusTargets { get; } = focusTargets;
    }

    private static void WireChangeEvent(View editor, FormField field, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons)
    {
        if (!field.HasChangeHandler || ApplyingActionState.TryGetValue(request.InstanceId, out var applying) && applying > 0) return;
        void Dispatch() => EnqueueFieldEvent("change", field.Name, request, editors, validationLabels, gridViews, buttons);
        switch (editor)
        {
            case Entry entry: entry.TextChanged += (_, _) => Dispatch(); break;
            case Editor textArea: textArea.TextChanged += (_, _) => Dispatch(); break;
            case CheckBox check: check.CheckedChanged += (_, _) => Dispatch(); break;
            case Switch toggle: toggle.Toggled += (_, _) => Dispatch(); break;
            case DatePicker datePicker: datePicker.DateSelected += (_, _) => Dispatch(); break;
            case MonthFieldView monthField: monthField.ValueChanged += Dispatch; break;
            case WeekFieldView weekField: weekField.ValueChanged += Dispatch; break;
            case TimeFieldView timeField: timeField.ValueChanged += Dispatch; break;
            case DateTimePickerView dateTimePicker: dateTimePicker.ValueChanged += Dispatch; break;
            case ColorFieldView colorField: colorField.ValueChanged += Dispatch; break;
            case FileFieldView fileField: fileField.ValueChanged += Dispatch; break;
            case RangeControlView range: range.ValueChanged += Dispatch; break;
            case SingleChoicePicker choice: choice.SelectionChanged += Dispatch; break;
            case ListChoiceView list: list.SelectionChanged += Dispatch; break;
            case ChoiceGroupView group: group.SelectionChanged += () => EnqueueFieldEvent("change", field.Name, request, editors, validationLabels, gridViews, buttons); break;
        }
    }

    private static void DispatchChoiceGroupChange(string name, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons)
    {
        var editor = editors.GetValueOrDefault(name);
        if (editor is null) return;
        var definition = request.Fields.First(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var submitted = SerializeEditorEventValue(editor, definition);
        EnqueueFieldEvent("change", name, request, editors, validationLabels, gridViews, buttons, submitted);
    }

    private static void EnqueueFieldEvent(string kind, string name, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons, string? submittedOverride = null, CancellationToken cancellationToken = default)
    {
        var editor = editors.GetValueOrDefault(name);
        if (editor is null) return;
        var submitted = submittedOverride ?? (kind == "search" ? string.Empty : kind == "change"
            ? SerializeEditorEventValue(editor, request.Fields.First(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            : JsonSerializer.Serialize(ReadEditorValues(request, editors)));
        var queue = FieldEventQueues.GetOrAdd(request.InstanceId + "\u001f" + name, static _ => new FieldEventQueue(StringComparer.OrdinalIgnoreCase));
        if (!queue.Enqueue(new FieldEvent(kind, name, submitted, cancellationToken))) return;
        DrainFieldEvents(queue, request, editors, validationLabels, gridViews, buttons, editor.Dispatcher);
    }

    private static void DrainFieldEvents(FieldEventQueue queue, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons, IDispatcher dispatcher)
    {
        dispatcher.Dispatch(async () =>
        {
            while (true)
            {
                if (!queue.TryDequeue(out var fieldEvent))
                {
                    if (queue.FinishDrain()) continue;
                    return;
                }
                try
                {
                    if (fieldEvent.CancellationToken.IsCancellationRequested) continue;
                    var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
                    var dispatch = adapter?.GetMethod("TryDispatchSubmit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    var state = await Task.Run(() => dispatch?.Invoke(null, [request.InstanceId, fieldEvent.Kind + ":" + fieldEvent.Name, fieldEvent.Submitted]) as string ?? string.Empty);
                    if (!FormWindows.ContainsKey(request.InstanceId)) continue;
                    if (!string.IsNullOrWhiteSpace(state))
                    {
                        using var response = JsonDocument.Parse(state);
                        if (response.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                        {
                            if (validationLabels.TryGetValue(fieldEvent.Name, out var label)) { label.Text = error.GetString() ?? string.Empty; label.IsVisible = label.Text.Length > 0; }
                            continue;
                        }
                    }
                    ApplyActionState(state, request, editors, validationLabels, gridViews, buttons);
                    if (fieldEvent.Kind == "change")
                    {
                        var definition = request.Fields.First(field => field.Name.Equals(fieldEvent.Name, StringComparison.OrdinalIgnoreCase));
                        if (definition.AccessibleLive is "Polite" or "Assertive")
                        {
                            var value = ReadEditorValue(editors.GetValueOrDefault(fieldEvent.Name), definition);
                            Announce(request.InstanceId, definition.Label.Length > 0 ? definition.Label + ": " + value : fieldEvent.Name + ": " + value, definition.AccessibleLive);
                        }
                    }
                }
                catch (Exception exception) { Console.Error.WriteLine("MAUI field event failed: " + exception); }
                finally { queue.Complete(fieldEvent); }
            }
        });
    }

    private sealed record FieldEvent(string Kind, string Name, string Submitted, CancellationToken CancellationToken = default);

    private sealed class FieldEventQueue(StringComparer comparer)
    {
        private readonly object _sync = new();
        private readonly List<FieldEvent> _pending = [];
        private readonly Dictionary<string, int> _pendingKinds = new(comparer);
        private bool _running;
        private string? _activeKind;

        public bool Enqueue(FieldEvent fieldEvent)
        {
            lock (_sync)
            {
                var kindKey = fieldEvent.Kind;
                var preserveEveryEvent = kindKey.Equals("keydown", StringComparison.OrdinalIgnoreCase) ||
                    kindKey.Equals("keyup", StringComparison.OrdinalIgnoreCase);
                if (!preserveEveryEvent && _pendingKinds.ContainsKey(kindKey))
                {
                    // Keep the first same-kind event waiting in the FIFO. An event
                    // arriving during an active callback gets its own pending slot.
                    return false;
                }
                if (!preserveEveryEvent) _pendingKinds[kindKey] = _pending.Count;
                _pending.Add(fieldEvent);
                if (_running) return false;
                _running = true;
                return true;
            }
        }

        public bool TryDequeue(out FieldEvent fieldEvent)
        {
            lock (_sync)
            {
                if (_activeKind is not null || _pending.Count == 0) { fieldEvent = null!; return false; }
                fieldEvent = _pending[0];
                _pending.RemoveAt(0);
                _activeKind = fieldEvent.Kind;
                ReindexPendingKinds();
                return true;
            }
        }

        public void Complete(FieldEvent fieldEvent)
        {
            lock (_sync)
            {
                if (_activeKind is not null && comparer.Equals(_activeKind, fieldEvent.Kind))
                    _activeKind = null;
            }
        }

        public bool FinishDrain()
        {
            lock (_sync)
            {
                if (_pending.Count > 0) return true;
                _running = false;
                return false;
            }
        }

        private void ReindexPendingKinds()
        {
            _pendingKinds.Clear();
            for (var index = 0; index < _pending.Count; index++) _pendingKinds[_pending[index].Kind] = index;
        }
    }

    private static void DispatchFieldEvent(string kind, string name, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons)
    {
        if (ApplyingActionState.TryGetValue(request.InstanceId, out var applying) && applying > 0) return;
        var submitted = kind is "change" or "search"
            ? SerializeEditorEventValue(editors.GetValueOrDefault(name), request.Fields.First(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            : JsonSerializer.Serialize(ReadEditorValues(request, editors));
        var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
        var dispatch = adapter?.GetMethod("DispatchSubmit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        var state = dispatch?.Invoke(null, [request.InstanceId, kind + ":" + name, submitted]) as string;
        ApplyActionState(state ?? string.Empty, request, editors, validationLabels, gridViews, buttons);
        if (kind == "change")
        {
            var definition = request.Fields.First(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (definition.AccessibleLive.Equals("Polite", StringComparison.OrdinalIgnoreCase) || definition.AccessibleLive.Equals("Assertive", StringComparison.OrdinalIgnoreCase))
            {
                var value = ReadEditorValue(editors.GetValueOrDefault(name), definition);
                var announcement = definition.Label.Length > 0 ? definition.Label + ": " + value : name + ": " + value;
                Announce(request.InstanceId, announcement, definition.AccessibleLive);
            }
        }
    }

    private static void WireComponentEvents(View view, string name, bool click, bool doubleClick, bool rightClick, bool focus, bool blur, bool keyDown, bool keyUp,
        FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons)
    {
        void Dispatch(string kind, object? payload = null) => DispatchFieldEvent(kind, name, request, editors, validationLabels, gridViews, buttons, payload);
        if (click) view.GestureRecognizers.Add(new TapGestureRecognizer { NumberOfTapsRequired = 1, Command = new Command(() => Dispatch("click")) });
        if (doubleClick) view.GestureRecognizers.Add(new TapGestureRecognizer { NumberOfTapsRequired = 2, Command = new Command(() => Dispatch("doubleclick")) });
        if (focus) view.Focused += (_, _) => Dispatch("focus");
        if (blur) view.Unfocused += (_, _) => Dispatch("blur");
        if (!rightClick && !keyDown && !keyUp) return;
        var attachedNativeElements = new HashSet<Microsoft.UI.Xaml.UIElement>(ReferenceEqualityComparer.Instance);
        static bool IsWithin(Microsoft.UI.Xaml.DependencyObject? node, Microsoft.UI.Xaml.DependencyObject ancestor)
        {
            for (var current = node; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
                if (ReferenceEquals(current, ancestor)) return true;
            return false;
        }
        void AttachNativeInputHandlers()
        {
            foreach (var descendant in DescendantViews(view))
            {
                if (descendant.Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement nativeElement || !attachedNativeElements.Add(nativeElement)) continue;
                if (rightClick)
                {
                    nativeElement.AddHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent,
                        new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) =>
                        {
                            var point = args.GetCurrentPoint(nativeElement);
                            if (args.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse &&
                                Equals(point.Properties.PointerUpdateKind, Windows.UI.Input.PointerUpdateKind.RightButtonReleased))
                            {
                                var source = args.OriginalSource as Microsoft.UI.Xaml.DependencyObject;
                                var isControlRoot = ReferenceEquals(source, nativeElement);
                                for (var parent = source is null ? null : Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(source);
                                    parent is not null && !isControlRoot;
                                    parent = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(parent))
                                    if (ReferenceEquals(parent, nativeElement)) isControlRoot = true;
                                if (!isControlRoot) return;
                                if (attachedNativeElements.Any(candidate => !ReferenceEquals(candidate, nativeElement) &&
                                    IsWithin(candidate, nativeElement) && source is not null && IsWithin(source, candidate))) return;
                                args.Handled = true;
                                DispatchFormRightClick(name, request, editors, validationLabels, gridViews, buttons);
                            }
                        }), true);
                }
                if (keyDown)
                    nativeElement.AddHandler(Microsoft.UI.Xaml.UIElement.KeyDownEvent,
                        new Microsoft.UI.Xaml.Input.KeyEventHandler((_, args) =>
                        {
                            Dispatch("keydown", CreateKeyPayload(args));
                        }), true);
                if (keyUp)
                    nativeElement.AddHandler(Microsoft.UI.Xaml.UIElement.KeyUpEvent,
                        new Microsoft.UI.Xaml.Input.KeyEventHandler((_, args) => Dispatch("keyup", CreateKeyPayload(args))), true);
            }
        }
        foreach (var descendant in DescendantViews(view)) descendant.HandlerChanged += (_, _) => AttachNativeInputHandlers();
        AttachNativeInputHandlers();
    }

    private static void DispatchFormRightClick(string componentName, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons)
    {
        if (request.OnRightClickHandler.Length == 0 && !request.Fields.Any(field => field.Name.Equals(componentName, StringComparison.OrdinalIgnoreCase) && field.HasRightClickHandler) &&
            !request.Buttons.Any(button => button.Name.Equals(componentName, StringComparison.OrdinalIgnoreCase) && button.HasRightClickHandler) &&
            !request.Grids.Any(grid => grid.Id.Equals(componentName, StringComparison.Ordinal))) return;
        DispatchFieldEvent("rightclick", componentName, request, editors, validationLabels, gridViews, buttons, null);
    }

    private static object CreateKeyPayload(Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
    {
        var modifiers = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control);
        var alt = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Menu);
        var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift);
        var meta = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.LeftWindows) |
                   Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.RightWindows);
        return new
        {
            key = args.Key.ToString(),
            code = args.OriginalKey.ToString(),
            altKey = alt.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down),
            ctrlKey = modifiers.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down),
            shiftKey = shift.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down),
            metaKey = meta.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)
        };
    }

    private static void DispatchFieldEvent(string kind, string name, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons, object? payload)
    {
        if (kind == "rightclick")
        {
            var componentId = name;
            var submittedRightClick = JsonSerializer.Serialize(new { componentId, values = ReadEditorValues(request, editors) });
            var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
            var dispatchRightClick = adapter?.GetMethod("DispatchSubmit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var state = dispatchRightClick?.Invoke(null, [request.InstanceId, "rightclick:" + name, submittedRightClick]) as string;
            ApplyActionState(state ?? string.Empty, request, editors, validationLabels, gridViews, buttons);
            return;
        }
        var submitted = kind is "keydown" or "keyup" ? JsonSerializer.Serialize(payload ?? new { key = string.Empty }) :
            kind == "change" && request.Fields.First(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Type == "RadioGroup"
                ? JsonSerializer.Serialize(new[] { SerializeEditorEventValue(editors.GetValueOrDefault(name), request.Fields.First(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) }) :
            kind == "change" ? SerializeEditorEventValue(editors.GetValueOrDefault(name), request.Fields.First(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) :
            JsonSerializer.Serialize(ReadEditorValues(request, editors));
        EnqueueFieldEvent(kind, name, request, editors, validationLabels, gridViews, buttons, submitted);
    }

    private static string SerializeEditorEventValue(View? editor, FormField field)
    {
        var value = ReadEditorValue(editor, field);
        return value is IEnumerable enumerable && value is not string
            ? JsonSerializer.Serialize(enumerable.Cast<object?>().ToArray())
            : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static void ApplySelectedValues(View editor, JsonElement values)
    {
        var selected = values.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString() ?? string.Empty).ToHashSet(StringComparer.Ordinal);
        if (editor is ListChoiceView list) list.SetValues(selected);
        else if (editor is ChoiceGroupView group) group.SetValues(selected);
    }

    private static void ApplyOptions(View editor, FormField field, JsonElement options)
    {
        var parsed = options.EnumerateArray().Select(option => option.ValueKind == JsonValueKind.Object
            ? new FormOption(option.TryGetProperty("tag", out var tag) ? tag.GetString() ?? string.Empty : string.Empty,
                option.TryGetProperty("value", out var value) ? value.GetString() ?? string.Empty : string.Empty)
            : new FormOption(option.ValueKind == JsonValueKind.String ? option.GetString() ?? string.Empty : string.Empty,
                option.ValueKind == JsonValueKind.String ? option.GetString() ?? string.Empty : string.Empty)).ToArray();
        var selected = ReadEditorValue(editor, field);
        var selectedValues = selected switch { string scalar when scalar.Length > 0 => new HashSet<string>([scalar], StringComparer.Ordinal), string[] many => many.ToHashSet(StringComparer.Ordinal), _ => new HashSet<string>(StringComparer.Ordinal) };
        if (editor is SingleChoicePicker single) single.SetOptions(parsed, selectedValues.FirstOrDefault() ?? string.Empty);
        else if (editor is SearchChoiceView search) search.SetOptions(parsed, selectedValues.FirstOrDefault() ?? string.Empty);
        else if (editor is ListChoiceView list) list.SetOptions(parsed, selectedValues);
        else if (editor is ChoiceGroupView group) group.SetOptions(parsed, selectedValues);
    }

    private static Grid CreateGrid(int columns, double width = 0, double height = 0, string background = "", double padding = 0)
    {
        var grid = new Grid { ColumnSpacing = 0, RowSpacing = 8, Padding = new Thickness(Math.Max(0, padding)) };
        if (width > 0) grid.WidthRequest = width;
        if (height > 0) grid.HeightRequest = height;
        if (!string.IsNullOrWhiteSpace(background) && Color.TryParse(background, out var parsedBackground)) grid.BackgroundColor = parsedBackground;
        for (var index = 0; index < Math.Clamp(columns, 1, 64); index++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        return grid;
    }

    private static void ApplyTabStyle(Button button, FormTab tab, bool active)
    {
        var background = active ? tab.SelectedBackground : tab.Background;
        var color = active ? tab.SelectedFontColor : tab.FontColor;
        var font = active ? tab.SelectedFont : tab.Font;
        var fontSize = active ? tab.SelectedFontSize : tab.FontSize;
        button.BackgroundColor = !string.IsNullOrWhiteSpace(background) && Color.TryParse(background, out var parsedBackground) ? parsedBackground : Colors.Transparent;
        button.TextColor = !string.IsNullOrWhiteSpace(color) && Color.TryParse(color, out var parsedColor) ? parsedColor : Colors.Black;
        if (!string.IsNullOrWhiteSpace(font)) button.FontFamily = font;
        if (fontSize > 0) button.FontSize = fontSize;
        button.FontAttributes = (active ? tab.SelectedBold : tab.Bold) ? FontAttributes.Bold : FontAttributes.None;
    }

    private static void ApplyControlStyle(View view, string font, double fontSize, double width, double height, double cornerRadius)
    {
        if (width > 0) view.WidthRequest = width;
        if (height > 0) view.HeightRequest = height;
        switch (view)
        {
            case Button button:
                if (fontSize > 0) button.FontSize = fontSize;
                if (font.Length > 0) button.FontFamily = font;
                if (cornerRadius > 0) button.CornerRadius = (int)Math.Clamp(Math.Round(cornerRadius), 0, 1000);
                break;
            case Label label:
                if (fontSize > 0) label.FontSize = fontSize;
                if (font.Length > 0) label.FontFamily = font;
                break;
            case Entry entry:
                if (fontSize > 0) entry.FontSize = fontSize;
                if (font.Length > 0) entry.FontFamily = font;
                break;
            case Editor editor:
                if (fontSize > 0) editor.FontSize = fontSize;
                if (font.Length > 0) editor.FontFamily = font;
                break;
            case Picker picker:
                if (fontSize > 0) picker.FontSize = fontSize;
                if (font.Length > 0) picker.FontFamily = font;
                break;
            case DatePicker picker:
                if (fontSize > 0) picker.FontSize = fontSize;
                if (font.Length > 0) picker.FontFamily = font;
                break;
            case TimePicker picker:
                if (fontSize > 0) picker.FontSize = fontSize;
                if (font.Length > 0) picker.FontFamily = font;
                break;
            case TimeFieldView timeField when timeField.Content is TimePicker picker:
                if (fontSize > 0) picker.FontSize = fontSize;
                if (font.Length > 0) picker.FontFamily = font;
                break;
        }
    }

    private static void ApplyTypography(Label label, string font, double fontSize)
    {
        if (fontSize > 0) label.FontSize = fontSize;
        if (font.Length > 0) label.FontFamily = font;
    }

    internal static string FormatAccessibilityHelp(string description, string helpText, bool required)
    {
        var parts = new List<string>(3);
        if (description.Length > 0) parts.Add(description);
        if (helpText.Length > 0) parts.Add(helpText);
        if (required) parts.Add("Required.");
        return string.Join(" ", parts);
    }

    private static void ApplyAccessibility(View view, string name, string description, string helpText, FocusProperties focusProperties, bool attachHandler = true)
    {
        AutomationProperties.SetName(view, name.Length > 0 ? name : null);
        SemanticProperties.SetHint(view, description.Length > 0 ? description : null);
        AutomationProperties.SetHelpText(view, helpText.Length > 0 ? helpText : null);
        AutomationProperties.SetIsInAccessibleTree(view, !focusProperties.AccessibilityHidden);
        void ApplyNativeFocusProperties()
        {
            if (view.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement nativeView)
            {
                nativeView.IsTabStop = focusProperties.Focusable && focusProperties.IsTabStop && !focusProperties.AccessibilityHidden;
                nativeView.AllowFocusOnInteraction = focusProperties.Focusable && !focusProperties.AccessibilityHidden;
                nativeView.TabIndex = focusProperties.TabIndex;
            }
        }
        if (attachHandler) view.HandlerChanged += (_, _) => ApplyNativeFocusProperties();
        ApplyNativeFocusProperties();
    }

    private static void AttachAccessKey(View view, string accessKey)
    {
        void Apply() { if (view.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement nativeView) Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessKey(nativeView, accessKey); }
        view.HandlerChanged += (_, _) => Apply();
        Apply();
    }

    private static void ApplyButtonFocusProperties(Button button, FocusProperties focusProperties, string name, string description, string helpText)
    {
        AutomationProperties.SetName(button, name.Length > 0 ? name : null);
        SemanticProperties.SetHint(button, description.Length > 0 ? description : null);
        AutomationProperties.SetHelpText(button, helpText.Length > 0 ? helpText : null);
        AutomationProperties.SetIsInAccessibleTree(button, !focusProperties.AccessibilityHidden);
        void ApplyNativeButtonProperties()
        {
            if (button.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Control nativeButton)
            {
                nativeButton.IsTabStop = focusProperties.Focusable && focusProperties.IsTabStop && !focusProperties.AccessibilityHidden;
                nativeButton.AllowFocusOnInteraction = focusProperties.Focusable && !focusProperties.AccessibilityHidden;
                nativeButton.IsEnabled = button.IsEnabled;
            }
            if (button.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement nativeElement)
                nativeElement.TabIndex = focusProperties.TabIndex;
        }
        if (button.Handler is null && !ButtonFocusHandlers.TryGetValue(button, out _))
        {
            button.HandlerChanged += (_, _) => ApplyNativeButtonProperties();
            ButtonFocusHandlers.Add(button, new object());
        }
        ApplyNativeButtonProperties();
    }

    private static void ApplyButtonHotKey(Button button, string hotKey)
    {
        if (string.IsNullOrWhiteSpace(hotKey)) return;
        void AttachAccelerator()
        {
            if (button.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.Button nativeButton) return;
            if (!ButtonShortcutAccelerators.TryGetValue(button, out var attached))
            {
                attached = new System.Collections.Generic.List<Microsoft.UI.Xaml.Input.KeyboardAccelerator>();
                ButtonShortcutAccelerators.Add(button, attached);
            }
            foreach (var oldAccelerator in attached) nativeButton.KeyboardAccelerators.Remove(oldAccelerator);
            attached.Clear();
            if (!TryCreateKeyboardAccelerator(hotKey, out var accelerator)) return;
            accelerator.Invoked += (_, args) =>
            {
                if (!button.IsEnabled || !button.IsVisible) return;
                button.SendClicked();
                args.Handled = true;
            };
            nativeButton.KeyboardAccelerators.Add(accelerator);
            attached.Add(accelerator);
        }
        button.HandlerChanged += (_, _) => AttachAccelerator();
        AttachAccelerator();
    }

    private static void AttachButtonAccessKey(Button button)
    {
        void Attach()
        {
            if (button.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.Button nativeButton) return;
            nativeButton.AccessKeyInvoked -= OnAccessKeyInvoked;
            nativeButton.AccessKeyInvoked += OnAccessKeyInvoked;
        }

        void OnAccessKeyInvoked(Microsoft.UI.Xaml.UIElement sender, Microsoft.UI.Xaml.Input.AccessKeyInvokedEventArgs args)
        {
            if (!button.IsEnabled || !button.IsVisible) return;
            button.SendClicked();
            args.Handled = true;
        }

        button.HandlerChanged += (_, _) => Attach();
        Attach();
    }

    private static bool TryCreateKeyboardAccelerator(string hotKey, out Microsoft.UI.Xaml.Input.KeyboardAccelerator accelerator)
    {
        accelerator = new Microsoft.UI.Xaml.Input.KeyboardAccelerator();
        var parts = hotKey.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        var modifiers = Windows.System.VirtualKeyModifiers.None;
        string? keyName = null;
        foreach (var part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase)) modifiers |= Windows.System.VirtualKeyModifiers.Control;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) modifiers |= Windows.System.VirtualKeyModifiers.Menu;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) modifiers |= Windows.System.VirtualKeyModifiers.Shift;
            else if (part.Equals("Meta", StringComparison.OrdinalIgnoreCase) || part.Equals("Cmd", StringComparison.OrdinalIgnoreCase) || part.Equals("Win", StringComparison.OrdinalIgnoreCase)) return false;
            else if (keyName is null) keyName = part;
            else return false;
        }
        if (keyName is null || !Enum.TryParse<Windows.System.VirtualKey>(keyName, true, out var key)) return false;
        accelerator.Key = key;
        accelerator.Modifiers = modifiers;
        return true;
    }

    private static bool HotKeyMatches(string hotKey, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
    {
        var modifiers = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control);
        var alt = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Menu);
        var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift);
        var meta = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.LeftWindows) |
                   Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.RightWindows);
        var controlDown = modifiers.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var altDown = alt.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var shiftDown = shift.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var metaDown = meta.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        return HotKeyMatches(hotKey, args.Key.ToString(), controlDown, altDown, shiftDown, metaDown);
    }

    internal static bool HotKeyMatches(string hotKey, string key, bool controlDown, bool altDown, bool shiftDown, bool metaDown)
    {
        var parts = hotKey.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        var expectControl = false;
        var expectAlt = false;
        var expectShift = false;
        var expectMeta = false;
        string? expectedKey = null;
        foreach (var part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                if (expectControl) return false;
                expectControl = true;
            }
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                if (expectAlt) return false;
                expectAlt = true;
            }
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                if (expectShift) return false;
                expectShift = true;
            }
            else if (part.Equals("Meta", StringComparison.OrdinalIgnoreCase) || part.Equals("Cmd", StringComparison.OrdinalIgnoreCase) || part.Equals("Win", StringComparison.OrdinalIgnoreCase))
            {
                if (expectMeta) return false;
                expectMeta = true;
            }
            else if (expectedKey is null) expectedKey = part;
            else return false;
        }
        return expectedKey is not null && expectedKey.Equals(key, StringComparison.OrdinalIgnoreCase) &&
            controlDown == expectControl && altDown == expectAlt && shiftDown == expectShift && metaDown == expectMeta;
    }

    private static void AddPositioned(string parentId, View view, int row, int column, int columnSpan, int rowSpan, Grid root, Dictionary<string, Grid> gridViews, Dictionary<string, View> componentViews,
        Dictionary<string, List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)>> gridLayoutOrder,
        List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)> rootLayoutOrder, int siblingIndex)
    {
        if (parentId.Length > 0 && componentViews.TryGetValue(parentId, out var componentParent))
        {
            var content = componentParent switch
            {
                Border { Content: VerticalStackLayout stack } => stack,
                ScrollView scroll when scroll.Content is VerticalStackLayout stack => stack,
                _ => null
            };
            if (content is not null)
            {
                content.Children.Add(view);
                return;
            }
        }
        var grid = parentId.Length > 0 && gridViews.TryGetValue(parentId, out var parent) ? parent : root;
        var targetRow = row > 0 ? row - 1 : -1;
        var targetColumn = column > 0 ? column - 1 : 0;
        while (grid.ColumnDefinitions.Count <= targetColumn) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var childOrder = parentId.Length > 0 && gridLayoutOrder.TryGetValue(parentId, out var nested) ? nested : rootLayoutOrder;
        var targetColumnSpan = column > 0 ? Math.Clamp(columnSpan, 1, 64) : Math.Max(1, grid.ColumnDefinitions.Count);
        childOrder.Add((siblingIndex, view, targetRow, targetColumn, targetColumnSpan, Math.Clamp(rowSpan, 1, 64)));
    }

    private static void ApplyImplicitRows(Grid grid, List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)> children)
    {
        var ordered = children.OrderBy(item => item.Order).ToArray();
        var nextRow = 0;
        var reservedRows = ordered.Where(item => item.Row >= 0)
            .SelectMany(item => Enumerable.Range(item.Row, item.RowSpan))
            .ToHashSet();
        foreach (var item in ordered)
        {
            var row = item.Row;
            if (row < 0)
            {
                while (reservedRows.Contains(nextRow)) nextRow++;
                row = nextRow;
            }
            nextRow = Math.Max(nextRow, row + item.RowSpan);
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Add(item.View, item.Column, row);
            Grid.SetColumnSpan(item.View, item.ColumnSpan);
            Grid.SetRowSpan(item.View, item.RowSpan);
        }
    }

    private static int GridDepth(FormGrid grid, FormGrid[] grids)
    {
        var depth = 0;
        var parentId = grid.ParentId;
        while (parentId.Length > 0 && depth < grids.Length)
        {
            var parent = grids.FirstOrDefault(candidate => candidate.Id.Equals(parentId, StringComparison.Ordinal));
            if (parent is null) break;
            depth++;
            parentId = parent.ParentId;
        }
        return depth;
    }

    private static string SerializeValues(FormRequest request, Dictionary<string, View> editors)
    {
        var values = ReadEditorValues(request, editors);
        return JsonSerializer.Serialize(new { result = "OK", values });
    }

    private static Dictionary<string, object?> ReadEditorValues(FormRequest request, Dictionary<string, View> editors) => request.Fields.ToDictionary(field => field.Name,
        field => editors.TryGetValue(field.Name, out var editor) ? ReadEditorValue(editor, field) : null,
        StringComparer.OrdinalIgnoreCase);

    private static string FieldText(FormField field) => field.Value.ValueKind switch
    {
        JsonValueKind.String => field.Value.GetString() ?? string.Empty,
        JsonValueKind.Number => field.Value.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
        _ => field.Value.GetRawText()
    };

    private static int TextMaxLength(FormField field) => field.MaxLength is > 0 and <= int.MaxValue ? (int)field.MaxLength.Value : int.MaxValue;

    private static bool FieldBoolean(FormField field) => FieldBoolean(field.Value);

    private static bool FieldBoolean(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.Number => value.TryGetDouble(out var number) && number != 0,
        JsonValueKind.String => (value.GetString() ?? string.Empty).Equals("true", StringComparison.OrdinalIgnoreCase) || value.GetString() == "1",
        _ => false
    };

    private static object? ReadEditorValue(View editor, FormField field) => field.Type == "HiddenField" ? JsonElementValue(field.Value) : editor switch
    {
        Entry entry when field.Type is "NumberField" or "DecimalField" or "CurrencyField" && decimal.TryParse(entry.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var number) => number,
        Entry entry => entry.Text ?? string.Empty,
        Editor textArea => textArea.Text ?? string.Empty,
        CheckBox checkBox => checkBox.IsChecked,
        ColorFieldView colorField => colorField.Value,
        FileFieldView fileField => fileField.Value,
        CameraPreviewFieldView cameraPreview => cameraPreview.Value,
        Switch toggle => toggle.IsToggled,
        RangeControlView range when field.Type is "Slider" or "RangeField" => range.Value,
        ProgressBar progress => progress.Progress,
        DatePicker datePicker => (datePicker.Date ?? DateTime.Today).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        TimeFieldView timeField => timeField.Value.ToString("hh\\:mm\\:ss", System.Globalization.CultureInfo.InvariantCulture),
        DateTimePickerView dateTimePicker => dateTimePicker.Value.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
        WeekFieldView weekField => weekField.Value,
        MonthFieldView monthField => monthField.Value,
        SingleChoicePicker choicePicker => choicePicker.SelectedValue,
        SearchChoiceView searchChoice => searchChoice.SelectedValue,
        ChoiceGroupView choiceGroup when field.MultiSelect || field.Type == "CheckBoxGroup" => choiceGroup.SelectedValues,
        ChoiceGroupView choiceGroup => choiceGroup.SelectedValue,
        ListChoiceView listChoice when field.MultiSelect || field.Type is "MultiListBox" or "MultiSelect" => listChoice.SelectedValues,
        ListChoiceView listChoice => listChoice.SelectedValue,
        MauiCarouselView carousel => carousel.SelectedIndex,
        ListViewControl listView => listView.SelectedRows.Select(row => (object?)row.ToJson()).ToArray(),
        _ => null
    };

    private static object? JsonElementValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetDecimal(out var number) ? number : value.GetRawText(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array or JsonValueKind.Object => value.Clone(),
        _ => null
    };

    private static View CreateSingleChoice(FormField field)
    {
        var picker = new Picker { Title = field.Placeholder, IsEnabled = field.Enabled };
        foreach (var option in field.Options) picker.Items.Add(option.Text);
        var selected = Array.FindIndex(field.Options, option => option.Value.Equals(FieldText(field), StringComparison.Ordinal));
        if (selected >= 0) picker.SelectedIndex = selected;
        picker.SelectedIndexChanged += (_, _) => { };
        return new SingleChoicePicker(picker, field.Options);
    }

    private static View CreateSearchChoice(FormField field, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons)
    {
        var picker = new SearchChoiceView(field);
        if (field.HasSearchHandler)
            picker.SearchRequested += async (query, token) => await DispatchSearchEvent(field, query, token, request, editors, validationLabels, gridViews, buttons);
        else if (field.RemoteSearch)
            picker.SearchRequested += async (query, token) => await DispatchRemoteSearch(field, query, token, picker, validationLabels);
        picker.SelectionChanged += () =>
        {
            if (!field.HasChangeHandler || ApplyingActionState.TryGetValue(request.InstanceId, out var applying) && applying > 0) return;
            EnqueueFieldEvent("change", field.Name, request, editors, validationLabels, gridViews, buttons);
        };
        return picker;
    }

    private static async Task DispatchSearchEvent(FormField field, string query, CancellationToken token, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons)
    {
        if (query.Length < field.SearchMinimumCharacters) return;
        try { await Task.Delay(250, token); }
        catch (OperationCanceledException) { return; }
        if (token.IsCancellationRequested) return;
        if (token.IsCancellationRequested) return;
        var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
        var dispatch = adapter?.GetMethod("TryDispatchSubmit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        var state = dispatch?.Invoke(null, [request.InstanceId, "search:" + field.Name, JsonSerializer.Serialize(query)]) as string ?? string.Empty;
        if (token.IsCancellationRequested || string.IsNullOrWhiteSpace(state)) return;
        try
        {
            using var response = JsonDocument.Parse(state);
            if (response.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
            {
                if (validationLabels.TryGetValue(field.Name, out var label)) { label.Text = error.GetString() ?? string.Empty; label.IsVisible = label.Text.Length > 0; }
                return;
            }
            ApplyActionState(state, request, editors, validationLabels, gridViews, buttons);
        }
        catch (JsonException exception) { Console.Error.WriteLine("MAUI search response was invalid: " + exception.Message); }
    }

    private static async Task DispatchRemoteSearch(FormField field, string query, CancellationToken token, SearchChoiceView picker, Dictionary<string, Label> validationLabels)
    {
        query = query.Trim();
        if (query.Length < field.SearchMinimumCharacters || token.IsCancellationRequested) return;
        try
        {
            var uriBuilder = new UriBuilder(field.DataSourceUrl);
            var queryString = uriBuilder.Query.TrimStart('?');
            var parameters = queryString.Length == 0 ? new List<string>() : queryString.Split('&').ToList();
            parameters.RemoveAll(parameter => parameter.StartsWith(Uri.EscapeDataString(field.SearchParameter) + "=", StringComparison.OrdinalIgnoreCase) || parameter.StartsWith("limit=", StringComparison.OrdinalIgnoreCase));
            parameters.Add(Uri.EscapeDataString(field.SearchParameter) + "=" + Uri.EscapeDataString(query));
            parameters.Add("limit=" + field.RemoteSearchMaxResults.ToString(System.Globalization.CultureInfo.InvariantCulture));
            uriBuilder.Query = string.Join('&', parameters);
            using var response = await RemoteSearchClient.GetAsync(uriBuilder.Uri, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > 1_048_576)
                throw new InvalidOperationException("Remote search response exceeds the 1 MiB limit.");
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            while (true)
            {
                var read = await stream.ReadAsync(chunk, token);
                if (read == 0) break;
                if (buffer.Length + read > 1_048_576)
                    throw new InvalidOperationException("Remote search response exceeds the 1 MiB limit.");
                buffer.Write(chunk, 0, read);
            }
            using var document = JsonDocument.Parse(buffer.ToArray());
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("Remote search response must be a JSON array.");
            var options = document.RootElement.EnumerateArray().Take(field.RemoteSearchMaxResults)
                .Where(row => row.ValueKind == JsonValueKind.Object)
                .Select(row => new FormOption(ReadRemoteMember(row, field.LabelMember), ReadRemoteMember(row, field.ValueMember)))
                .Where(option => option.Value.Length > 0)
                .ToArray();
            if (token.IsCancellationRequested) return;
            picker.SetOptions(options, picker.SelectedValue);
            if (validationLabels.TryGetValue(field.Name, out var errorLabel)) errorLabel.IsVisible = false;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (token.IsCancellationRequested) return;
            if (validationLabels.TryGetValue(field.Name, out var errorLabel))
            {
                errorLabel.Text = "Remote search failed: " + exception.Message;
                errorLabel.IsVisible = true;
            }
        }
    }

    private static string ReadRemoteMember(JsonElement row, string member)
    {
        if (!row.TryGetProperty(member, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return string.Empty;
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString();
    }

    private static View CreateListChoice(FormField field) => new ListChoiceView(field, field.Type is "MultiListBox" or "MultiSelect");
    private static View CreateRadioGroup(FormField field) => new ChoiceGroupView(field, radio: true);
    private static View CreateCheckBoxGroup(FormField field) => new ChoiceGroupView(field, radio: false);

    private static View CreateImage(FormField field)
    {
        var image = new Image { Source = ResolveImageSource(field.ImageSource, field.ImageCertificateValidation), Aspect = Aspect.AspectFit, IsEnabled = field.Enabled };
        SemanticProperties.SetDescription(image, field.ImageAltText);
        return image;
    }

    private static View CreateWebView(FormField field)
    {
        var view = new WebView { HeightRequest = 280, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill, IsEnabled = field.Enabled };
        if (!string.IsNullOrWhiteSpace(field.WebViewHtml)) view.Source = new HtmlWebViewSource { Html = field.WebViewHtml };
        else view.Source = new UrlWebViewSource { Url = ResolveWebViewSource(field.WebViewSource, field.Type == "DocumentViewer") };
        var control = new MauiWebViewControl(view, field);
        if (!string.IsNullOrWhiteSpace(field.WebViewUserAgent))
            view.HandlerChanged += (_, _) => control.ApplyUserAgent();
        return control;
    }

    private static View CreateMedia(FormField field, string instanceId)
    {
        var control = new MauiMediaControl(field, instanceId);
        return control;
    }

    private static View CreateCarousel(FormField field, string instanceId, List<MauiCarouselView> carousels)
    {
        var carousel = new MauiCarouselView(field, instanceId);
        carousels.Add(carousel);
        return carousel;
    }

    private static string ResolveWebViewSource(string source, bool allowDocumentFilePath = false)
    {
        var normalized = string.IsNullOrWhiteSpace(source) ? "about:blank" : source.Trim();
        if (Uri.TryCreate(normalized, UriKind.Absolute, out var absolute))
        {
            if (absolute.Scheme is "http" or "https" or "about" or "data") return absolute.AbsoluteUri;
            if (allowDocumentFilePath && absolute.IsFile) normalized = absolute.LocalPath;
            else throw new InvalidOperationException("MAUI UIForm WebView accepts only HTTP, HTTPS, about, and data URLs.");
        }
        var relative = normalized.Replace('/', Path.DirectorySeparatorChar);
        var rooted = Path.IsPathRooted(relative);
        if (allowDocumentFilePath && !rooted && relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == ".."))
            throw new InvalidOperationException("MAUI UIForm DocumentViewer paths cannot contain '..'.");
        if (!allowDocumentFilePath && relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == ".."))
            throw new InvalidOperationException("MAUI UIForm WebView asset paths cannot contain '..'.");
        var fullPath = Path.GetFullPath(rooted ? relative : Path.Combine(AppContext.BaseDirectory, relative));
        if (allowDocumentFilePath)
        {
            if (!rooted)
            {
                var appRoot = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!fullPath.StartsWith(appRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("MAUI UIForm DocumentViewer path is outside the application directory.");
            }
            var currentPath = Path.GetPathRoot(fullPath) ?? throw new InvalidOperationException("MAUI UIForm DocumentViewer path has no root.");
            foreach (var segment in fullPath[currentPath.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                currentPath = Path.Combine(currentPath, segment);
                if ((File.GetAttributes(currentPath) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("MAUI UIForm DocumentViewer paths may not resolve through symbolic links or reparse points.");
            }
        }
        else
        {
            var basePath = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(basePath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI UIForm WebView asset path is outside the application directory.");
        }
        if (!File.Exists(fullPath)) throw new FileNotFoundException("MAUI UIForm WebView asset was not found.", fullPath);
        return new Uri(fullPath).AbsoluteUri;
    }

    private sealed class MauiWebViewControl : ContentView
    {
        private readonly WebView _view;
        private readonly TaskCompletionSource<bool> _webViewReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private string _source;
        private string _html;
        private string _userAgent;
        private string _background;
        private readonly bool _allowDocumentFilePath;
        public MauiWebViewControl(WebView view, FormField field)
        {
            _view = view;
            _source = field.WebViewSource;
            _html = field.WebViewHtml;
            _userAgent = field.WebViewUserAgent;
            _background = field.WebViewBackground;
            _allowDocumentFilePath = field.Type == "DocumentViewer";
            Content = view;
            if (!string.IsNullOrWhiteSpace(_background) && Color.TryParse(_background, out var color)) BackgroundColor = color;
            view.HandlerChanged += (_, _) => AttachWebViewReadiness();
            AttachWebViewReadiness();
        }
        private void AttachWebViewReadiness()
        {
            if (_view.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.WebView2 nativeView) return;
            if (nativeView.CoreWebView2 is not null) { _webViewReady.TrySetResult(true); return; }
            nativeView.CoreWebView2Initialized += (_, args) =>
            {
                if (args.Exception is null && nativeView.CoreWebView2 is not null) _webViewReady.TrySetResult(true);
                else _webViewReady.TrySetException(args.Exception ?? new InvalidOperationException("WebView2 initialization completed without a CoreWebView2 instance."));
            };
        }
        public void ApplyUserAgent()
        {
            if (string.IsNullOrWhiteSpace(_userAgent) || _view.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.WebView2 nativeView) return;
            nativeView.CoreWebView2Initialized += (_, _) => nativeView.CoreWebView2.Settings.UserAgent = _userAgent;
            if (nativeView.CoreWebView2 is not null) nativeView.CoreWebView2.Settings.UserAgent = _userAgent;
        }
        internal static void WaitForReadinessBeforeDispatch(Task<bool> readiness, string command, bool isMainThread)
        {
            if (!RequiresCoreWebView2(command) || readiness.IsCompleted) return;
            if (isMainThread)
                throw new InvalidOperationException("MAUI UIForm WebView2 is still initializing on the UI thread; retry this command after initialization.");
            try { readiness.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult(); }
            catch (TimeoutException exception) { throw new TimeoutException("MAUI UIForm WebView2 did not initialize within 15 seconds.", exception); }
        }
        public void WaitForReadinessBeforeDispatch(string command) => WaitForReadinessBeforeDispatch(_webViewReady.Task, command, MainThread.IsMainThread);
        private static bool RequiresCoreWebView2(string command) => command.ToLowerInvariant() is
            "back" or "forward" or "cangoback" or "cangoforward" or "script" or "copy" or "cut" or "paste" or
            "selectall" or "undo" or "redo" or "stop" or "print" or "pdf" or "cookies:get" or "cookies:set" or
            "cookies:delete" or "cookies:clear";
        public string Command(string command, string? argument)
        {
            switch (command.ToLowerInvariant())
            {
                case "source": return _html.Length > 0 ? "data:text/html," + Uri.EscapeDataString(_html) : _source;
                case "navigate":
                    _source = ResolveWebViewSource(argument ?? "about:blank", _allowDocumentFilePath); _html = string.Empty;
                    _view.Source = new UrlWebViewSource { Url = _source }; return _source;
                case "html":
                    _html = argument ?? string.Empty; _view.Source = new HtmlWebViewSource { Html = _html }; return "true";
                case "back": return WithCoreWebView2(core => { if (!core.CanGoBack) return "false"; core.GoBack(); return "true"; });
                case "forward": return WithCoreWebView2(core => { if (!core.CanGoForward) return "false"; core.GoForward(); return "true"; });
                case "cangoback": return WithCoreWebView2(core => core.CanGoBack.ToString().ToLowerInvariant());
                case "cangoforward": return WithCoreWebView2(core => core.CanGoForward.ToString().ToLowerInvariant());
                case "script": return ExecuteScriptAsync(argument ?? string.Empty).GetAwaiter().GetResult();
                case "adapterinfo": return "WebView2 (MAUI Windows)";
                case "copy": return ExecuteEditCommand("copy");
                case "cut": return ExecuteEditCommand("cut");
                case "paste": return ExecuteEditCommand("paste");
                case "selectall": return ExecuteEditCommand("selectAll");
                case "undo": return ExecuteEditCommand("undo");
                case "redo": return ExecuteEditCommand("redo");
                case "refresh":
                    if (_view.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.WebView2 nativeView || nativeView.CoreWebView2 is null) return "false";
                    nativeView.CoreWebView2.Reload(); return "true";
                case "stop": return WithCoreWebView2(core => { core.Stop(); return "true"; });
                case "print": return WithCoreWebView2(core => { core.ShowPrintUI(Microsoft.Web.WebView2.Core.CoreWebView2PrintDialogKind.Browser); return "true"; });
                case "pdf": return WithCoreWebView2(core =>
                {
                    var path = PreparePrintPdfPath(argument);
                    var settings = core.Environment.CreatePrintSettings();
                    if (!core.PrintToPdfAsync(path, settings).GetAwaiter().GetResult()) throw new IOException("WebView did not write the PDF file.");
                    return path;
                });
                case "cookies:get": return WithCoreWebView2(core =>
                {
                    var uri = _view.Source is UrlWebViewSource urlSource ? urlSource.Url : string.Empty;
                    var cookies = core.CookieManager.GetCookiesAsync(uri ?? string.Empty).GetAwaiter().GetResult();
                    return JsonSerializer.Serialize(cookies.Select(cookie => new
                    {
                        cookie.Name,
                        cookie.Value,
                        cookie.Domain,
                        cookie.Path,
                        secure = cookie.IsSecure,
                        httpOnly = cookie.IsHttpOnly,
                        expires = cookie.Expires <= 0 ? null : DateTimeOffset.FromUnixTimeSeconds((long)cookie.Expires).ToString("O", System.Globalization.CultureInfo.InvariantCulture)
                    }));
                });
                case "cookies:set": return WithCoreWebView2(core =>
                {
                    using var document = JsonDocument.Parse(argument ?? "{}");
                    var cookie = CreateCookie(core.CookieManager, document.RootElement, includeValue: true);
                    core.CookieManager.AddOrUpdateCookie(cookie);
                    return "true";
                });
                case "cookies:delete": return WithCoreWebView2(core =>
                {
                    using var document = JsonDocument.Parse(argument ?? "{}");
                    var cookie = CreateCookie(core.CookieManager, document.RootElement, includeValue: false);
                    core.CookieManager.DeleteCookie(cookie);
                    return "true";
                });
                case "cookies:clear": return WithCoreWebView2(core =>
                {
                    var uri = _view.Source is UrlWebViewSource urlSource ? urlSource.Url : string.Empty;
                    var cookies = core.CookieManager.GetCookiesAsync(uri ?? string.Empty).GetAwaiter().GetResult();
                    foreach (var cookie in cookies) core.CookieManager.DeleteCookie(cookie);
                    return "true";
                });
                case "platformhandle": throw new NotSupportedException("MAUI UIForm WebView PlatformHandle is not available on Windows.");
                case "useragent:get": return _userAgent;
                case "useragent:set": _userAgent = argument ?? string.Empty; ApplyUserAgent(); return _userAgent;
                case "background:get": return _background;
                case "background:set":
                    if (!string.IsNullOrWhiteSpace(argument))
                    {
                        if (!Color.TryParse(argument, out var parsed)) throw new ArgumentException("Invalid WebView background color: " + argument);
                        BackgroundColor = parsed;
                        _background = argument;
                    }
                    return _background;
                default: throw new NotSupportedException($"MAUI UIForm WebView command '{command}' is not supported on Windows.");
            }
        }
        public async Task<string> ExecuteScriptAsync(string script)
        {
            if (_view.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.WebView2 nativeView || nativeView.CoreWebView2 is null)
                throw new InvalidOperationException("MAUI UIForm WebView2 is not ready.");
            return NormalizeScriptResult(await nativeView.CoreWebView2.ExecuteScriptAsync(script));
        }
        private string WithCoreWebView2(Func<Microsoft.Web.WebView2.Core.CoreWebView2, string> action)
        {
            if (!_webViewReady.Task.IsCompleted)
                throw new InvalidOperationException("MAUI UIForm WebView2 command was dispatched before readiness was confirmed.");
            _webViewReady.Task.GetAwaiter().GetResult();
            if (_view.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.WebView2 nativeView || nativeView.CoreWebView2 is null)
                throw new InvalidOperationException("MAUI UIForm WebView2 initialization completed without a CoreWebView2 instance.");
            return action(nativeView.CoreWebView2);
        }
        private string ExecuteEditCommand(string command) => WithCoreWebView2(core =>
        {
            core.ExecuteScriptAsync("document.execCommand(" + JsonSerializer.Serialize(command) + ")").GetAwaiter().GetResult();
            return "true";
        });
        internal static string NormalizeScriptResult(string? jsonResult)
        {
            if (string.IsNullOrEmpty(jsonResult)) return string.Empty;
            try
            {
                using var document = JsonDocument.Parse(jsonResult);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.String) return root.GetString() ?? string.Empty;
                if (root.ValueKind == JsonValueKind.Null || root.ValueKind == JsonValueKind.Undefined) return string.Empty;
                if (root.ValueKind == JsonValueKind.True) return "true";
                if (root.ValueKind == JsonValueKind.False) return "false";
                return root.ToString();
            }
            catch (JsonException)
            {
                return jsonResult;
            }
        }
        internal static string PreparePrintPdfPath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("WebView PrintToPdf requires a file path.");
            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            return fullPath;
        }
        private static Microsoft.Web.WebView2.Core.CoreWebView2Cookie CreateCookie(
            Microsoft.Web.WebView2.Core.CoreWebView2CookieManager manager, JsonElement root, bool includeValue)
        {
            static string Read(JsonElement value, string name, string fallback = "") =>
                value.TryGetProperty(name, out var property) ? property.GetString() ?? fallback : fallback;
            var name = Read(root, "name");
            var domain = Read(root, "domain");
            var path = Read(root, "path", "/");
            if (name.Length == 0 || domain.Length == 0) throw new ArgumentException("WebView cookies require name and domain.");
            return manager.CreateCookie(name, includeValue ? Read(root, "value") : string.Empty, domain, path.Length == 0 ? "/" : path);
        }
    }

    private sealed class MauiCarouselView : ContentView, IDisposable
    {
        private readonly FormField _field;
        private readonly string _instanceId;
        private readonly Image _image = new() { Aspect = Aspect.AspectFit, HeightRequest = 220, HorizontalOptions = LayoutOptions.Fill };
        private readonly Label _counter;
        private readonly Button _previous = new() { Text = "‹", AutomationId = "carousel-previous" };
        private readonly Button _next = new() { Text = "›", AutomationId = "carousel-next" };
        private readonly IDispatcherTimer? _timer;
        private int _index;
        private bool _enabled;
        public int SelectedIndex => _index;

        public MauiCarouselView(FormField field, string instanceId)
        {
            _field = field;
            _instanceId = instanceId;
            _counter = new Label { AutomationId = field.Name + "__counter", HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
            _enabled = field.Enabled;
            _index = field.CarouselSources.Length == 0 ? 0 : Math.Clamp(field.CarouselIndex, 0, field.CarouselSources.Length - 1);
            _previous.Clicked += (_, _) => Move(-1);
            _next.Clicked += (_, _) => Move(1);
            var controls = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 16, Children = { _previous, _counter, _next } };
            Content = new VerticalStackLayout { Spacing = 4, Children = { _image, controls } };
            Update();
            if (field.CarouselAutoAdvance > 0 && field.CarouselSources.Length > 1)
            {
                _timer = Dispatcher.CreateTimer();
                _timer.Interval = TimeSpan.FromMilliseconds(field.CarouselAutoAdvance);
                _timer.IsRepeating = true;
                _timer.Tick += (_, _) => Move(1);
                _timer.Start();
            }
        }

        private void Move(int direction)
        {
            if (_field.CarouselSources.Length == 0) return;
            var next = _index + direction;
            if (next < 0) next = _field.CarouselLoop ? _field.CarouselSources.Length - 1 : 0;
            if (next >= _field.CarouselSources.Length) next = _field.CarouselLoop ? 0 : _field.CarouselSources.Length - 1;
            if (next == _index) return;
            _index = next;
            Update();
            if (!_field.HasChangeHandler) return;
            var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
            var dispatch = adapter?.GetMethod("DispatchSubmit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            dispatch?.Invoke(null, [_instanceId, "change:" + _field.Name, System.Text.Json.JsonSerializer.Serialize(_index)]);
        }

        private void Update()
        {
            _image.Source = _field.CarouselSources.Length == 0 ? null : ResolveImageSource(_field.CarouselSources[_index], "Strict");
            _image.IsVisible = _field.CarouselSources.Length > 0;
            _counter.Text = _field.CarouselSources.Length == 0 ? "No carousel items" : $"{_index + 1} / {_field.CarouselSources.Length}";
            _previous.IsEnabled = _enabled && (_field.CarouselLoop || _index > 0);
            _next.IsEnabled = _enabled && (_field.CarouselLoop || _index < _field.CarouselSources.Length - 1);
        }

        public void SetEnabled(bool enabled) { _enabled = enabled; Update(); }

        public void SetIndex(int index)
        {
            if (_field.CarouselSources.Length == 0) return;
            _index = Math.Clamp(index, 0, _field.CarouselSources.Length - 1);
            Update();
        }

        public void Dispose() => _timer?.Stop();
    }

    private sealed class MauiMediaControl : ContentView, IDisposable
    {
        private readonly WebView _view;
        private readonly FormField _field;
        private readonly string _instanceId;
        private readonly string _tag;
        private string _source;
        private bool _ready;
        private bool _messageAttached;
        private bool _disposed;
        private Microsoft.Web.WebView2.Core.CoreWebView2? _messageCore;
        private Microsoft.Web.WebView2.Core.CoreWebView2? _navigationCore;
        private Windows.Foundation.TypedEventHandler<Microsoft.Web.WebView2.Core.CoreWebView2, Microsoft.Web.WebView2.Core.CoreWebView2WebMessageReceivedEventArgs>? _messageHandler;
        private long _position;
        private long _duration;
        private bool _isPlaying;

        public MauiMediaControl(FormField field, string instanceId)
        {
            _field = field;
            _instanceId = instanceId;
            _tag = field.Type == "Video" ? "video" : "audio";
            _source = string.IsNullOrWhiteSpace(field.MediaSource) ? string.Empty : ResolveMediaSource(field.MediaSource, field.Type);
            _view = new WebView { HeightRequest = field.Type == "Video" ? 280 : 72, HorizontalOptions = LayoutOptions.Fill, IsEnabled = field.Enabled };
            _view.Source = new HtmlWebViewSource { Html = BuildHtml() };
            _view.HandlerChanged += OnViewHandlerChanged;
            Content = _view;
        }

        private void OnViewHandlerChanged(object? sender, EventArgs args) => ApplyMediaProperties();

        public string Command(string command, string? argument)
        {
            switch (command.ToLowerInvariant())
            {
                case "source":
                    _source = string.IsNullOrWhiteSpace(argument) ? string.Empty : ResolveMediaSource(argument, _field.Type);
                    _ready = false;
                    _position = 0;
                    _duration = 0;
                    _isPlaying = false;
                    _view.Source = new HtmlWebViewSource { Html = BuildHtml() };
                    return _source;
                case "play": _isPlaying = true; Execute("document.querySelector('" + _tag + "').play();", "true"); return "true";
                case "pause": _isPlaying = false; Execute("document.querySelector('" + _tag + "').pause();", "true"); return "true";
                case "stop": _isPlaying = false; _position = 0; return Execute("(()=>{const m=document.querySelector('" + _tag + "');m.pause();m.currentTime=0;return 'true'})()", "true");
                case "position":
                    if (argument is not null && long.TryParse(argument, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var milliseconds))
                    { _position = Math.Max(0, milliseconds); Execute("document.querySelector('" + _tag + "').currentTime=" + (_position / 1000d).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ";", "true"); }
                    return Query("Math.round(document.querySelector('" + _tag + "').currentTime*1000)", _position.ToString(System.Globalization.CultureInfo.InvariantCulture));
                case "autoplay": return SetBoolean("autoplay", argument, _field.MediaAutoPlay);
                case "loop": return SetBoolean("loop", argument, _field.MediaLoop);
                case "muted": return SetBoolean("muted", argument, _field.MediaMuted);
                case "volume": return SetNumber("volume", argument, 1, 0, 1);
                case "rate": return SetNumber("playbackRate", argument, 1, 0.0625, 16);
                case "position:get": return Query("Math.round(document.querySelector('" + _tag + "').currentTime*1000)", _position.ToString(System.Globalization.CultureInfo.InvariantCulture));
                case "duration": return Query("Number.isFinite(document.querySelector('" + _tag + "').duration)?Math.round(document.querySelector('" + _tag + "').duration*1000):0", _duration.ToString(System.Globalization.CultureInfo.InvariantCulture));
                case "playing":
                case "isplaying": return Query("String(!document.querySelector('" + _tag + "').paused)", _isPlaying.ToString().ToLowerInvariant());
                default: throw new NotSupportedException("MAUI UIForm media command is not supported: " + command);
            }
        }

        private string SetBoolean(string property, string? argument, bool fallback)
        {
            var value = bool.TryParse(argument, out var parsed) ? parsed : fallback;
            Execute("document.querySelector('" + _tag + "')." + property + "=" + value.ToString().ToLowerInvariant() + ";", "true");
            return value.ToString().ToLowerInvariant();
        }

        private string SetNumber(string property, string? argument, double fallback, double minimum, double maximum)
        {
            if (argument is null) return Query("document.querySelector('" + _tag + "')." + property, fallback.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            if (!double.TryParse(argument, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value) || value < minimum || value > maximum)
                throw new InvalidOperationException("UIForm media " + property + " value is outside the supported range.");
            Execute("document.querySelector('" + _tag + "')." + property + "=" + value.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ";", "true");
            return value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        private string Query(string script, string fallback)
        {
            if (!_ready || _view.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.WebView2 nativeView || nativeView.CoreWebView2 is null) return fallback;
            try
            {
                var result = nativeView.CoreWebView2.ExecuteScriptAsync(script).GetAwaiter().GetResult();
                using var json = JsonDocument.Parse(result);
                return json.RootElement.ValueKind == JsonValueKind.String ? json.RootElement.GetString() ?? fallback : json.RootElement.ToString();
            }
            catch { return fallback; }
        }

        private string Execute(string script, string fallback)
        {
            if (!_ready || _view.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.WebView2 nativeView || nativeView.CoreWebView2 is null) return fallback;
            try { return nativeView.CoreWebView2.ExecuteScriptAsync(script).GetAwaiter().GetResult(); }
            catch { return fallback; }
        }

        private void ApplyMediaProperties()
        {
            if (_disposed || _view.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.WebView2 nativeView) return;
            void Apply()
            {
                if (_disposed || nativeView.CoreWebView2 is null) return;
                _ready = true;
                if (!ReferenceEquals(_messageCore, nativeView.CoreWebView2))
                {
                    DetachMessageHandler();
                    _messageCore = nativeView.CoreWebView2;
                    _messageHandler = (_, args) =>
                    {
                        if (_disposed) return;
                        try
                        {
                            using var message = JsonDocument.Parse(args.WebMessageAsJson);
                            var root = message.RootElement;
                            if (!root.TryGetProperty("kind", out var kindElement) || !root.TryGetProperty("field", out var fieldElement)) return;
                            var kind = kindElement.GetString() ?? string.Empty;
                            var name = fieldElement.GetString() ?? string.Empty;
                            if (!name.Equals(_field.Name, StringComparison.OrdinalIgnoreCase)) return;
                            var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
                            if (kind == "xps-media")
                            {
                                var eventName = root.GetProperty("event").GetString() ?? string.Empty;
                                var value = root.GetProperty("value").GetRawText();
                                adapter?.GetMethod("DispatchComponentEvent", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                                    ?.Invoke(null, [_instanceId, eventName, name, value]);
                            }
                            else if (kind == "xps-media-state")
                            {
                                var position = root.GetProperty("position").GetInt64();
                                var duration = root.GetProperty("duration").GetInt64();
                                var isPlaying = root.GetProperty("isPlaying").GetBoolean();
                                _position = position;
                                _duration = duration;
                                _isPlaying = isPlaying;
                            }
                        }
                        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException) { }
                    };
                    _messageCore.WebMessageReceived += _messageHandler;
                    _messageAttached = true;
                }
                nativeView.CoreWebView2.Settings.IsScriptEnabled = true;
                if (!ReferenceEquals(_navigationCore, nativeView.CoreWebView2))
                {
                    if (_navigationCore is not null) _navigationCore.NavigationCompleted -= OnMediaDocumentNavigationCompleted;
                    _navigationCore = nativeView.CoreWebView2;
                    _navigationCore.NavigationCompleted += OnMediaDocumentNavigationCompleted;
                }
                ApplyCurrentDocumentProperties(nativeView.CoreWebView2);
            }
            nativeView.CoreWebView2Initialized += (_, _) => Apply();
            Apply();
        }

        private void OnMediaDocumentNavigationCompleted(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs args)
        {
            if (sender is Microsoft.Web.WebView2.Core.CoreWebView2 core && args.IsSuccess)
                ApplyCurrentDocumentProperties(core);
        }

        private void ApplyCurrentDocumentProperties(Microsoft.Web.WebView2.Core.CoreWebView2 core)
        {
            if (_disposed) return;
            _ = core.ExecuteScriptAsync("(()=>{const m=document.querySelector('" + _tag + "');if(!m)return;m.autoplay=" + _field.MediaAutoPlay.ToString().ToLowerInvariant() + ";m.loop=" + _field.MediaLoop.ToString().ToLowerInvariant() + ";m.muted=" + _field.MediaMuted.ToString().ToLowerInvariant() + "})()");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _ready = false;
            DetachMessageHandler();
            if (_navigationCore is not null) _navigationCore.NavigationCompleted -= OnMediaDocumentNavigationCompleted;
            _navigationCore = null;
            _view.HandlerChanged -= OnViewHandlerChanged;
        }

        private void DetachMessageHandler()
        {
            if (_messageCore is not null && _messageHandler is not null)
                _messageCore.WebMessageReceived -= _messageHandler;
            _messageCore = null;
            _messageHandler = null;
            _messageAttached = false;
        }

        private string BuildHtml()
        {
            if (string.IsNullOrWhiteSpace(_source)) return "<html><body></body></html>";
            var tag = _tag;
            var fieldName = JsonSerializer.Serialize(_field.Name);
            var source = System.Net.WebUtility.HtmlEncode(_source);
            var label = System.Net.WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(_field.Label) ? _field.Name : _field.Label);
            var autoplay = _field.MediaAutoPlay ? " autoplay" : string.Empty;
            var loop = _field.MediaLoop ? " loop" : string.Empty;
            var muted = _field.MediaMuted ? " muted" : string.Empty;
            return "<html><body style=\"margin:0;background:transparent;display:flex;align-items:center;justify-content:center\"><" + tag + " controls playsinline preload=\"metadata\"" + autoplay + loop + muted + " aria-label=\"" + label + "\" style=\"max-width:100%;width:100%;max-height:100%\" src=\"" + source + "\"></" + tag + "><script>(()=>{const m=document.querySelector('" + tag + "');const field=" + fieldName + ";for(const type of ['play','pause','ended','error'])m.addEventListener(type,()=>{const duration=Number.isFinite(m.duration)?Math.round(m.duration*1000):null;const value=type==='error'?{message:m.error?.message||'Media playback error.',position:Math.round(m.currentTime*1000),duration,isPlaying:!m.paused}:{position:Math.round(m.currentTime*1000),duration,isPlaying:!m.paused};window.chrome.webview.postMessage(JSON.stringify({kind:'xps-media',field,event:type,value}));});m.addEventListener('timeupdate',()=>window.chrome.webview.postMessage(JSON.stringify({kind:'xps-media-state',field,position:Math.round(m.currentTime*1000),duration:Number.isFinite(m.duration)?Math.round(m.duration*1000):0,isPlaying:!m.paused})));})();</script></body></html>";
        }

        private static string ResolveMediaSource(string source, string type)
        {
            var value = (source ?? string.Empty).Trim();
            if (value.Length == 0) throw new InvalidOperationException("UIForm media source is empty.");
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
            {
                if (uri.Scheme is "http" or "https") return uri.AbsoluteUri;
                if (uri.Scheme == "data" && uri.OriginalString.StartsWith("data:" + (type == "Audio" ? "audio/" : "video/"), StringComparison.OrdinalIgnoreCase)) return uri.OriginalString;
                if (uri.IsFile) value = uri.LocalPath;
                else throw new InvalidOperationException("UIForm media source scheme is not supported on MAUI Windows.");
            }
            var relative = value.Replace('\\', '/');
            if (relative.Split('/', StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == "..")) throw new InvalidOperationException("UIForm media path may not contain '..'.");
            var rooted = Path.IsPathRooted(relative);
            var path = rooted ? Path.GetFullPath(relative) : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, relative));
            var basePath = Path.GetFullPath(AppContext.BaseDirectory);
            if (!rooted && !path.StartsWith(basePath, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("UIForm media path is outside the application directory.");
            if (!File.Exists(path)) throw new FileNotFoundException("UIForm media asset was not found.", path);
            var info = new FileInfo(path);
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidOperationException("UIForm media assets may not resolve through symbolic links or reparse points.");
            return new Uri(path).AbsoluteUri;
        }
    }

    private static View CreateMonthPicker(FormField field)
    {
        return new MonthFieldView(field);
    }

    private sealed class MonthFieldView : HorizontalStackLayout
    {
        private readonly Picker _month = new() { Title = "Month", WidthRequest = 132 };
        private readonly Entry _year = new() { Keyboard = Keyboard.Numeric, WidthRequest = 96, MaxLength = 4 };
        private int _minimumMonth = 1;
        private int _minimumYear = 1;
        private int _maximumMonth = 12;
        private int _maximumYear = 9999;
        private bool _updating;
        private bool _fieldEnabled = true;
        private bool _readOnly;
        public event Action? ValueChanged;
        public string Value
        {
            get => int.TryParse(_year.Text, out var year) && _month.SelectedIndex >= 0
                ? year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture) + "-" + (_month.SelectedIndex + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture)
                : string.Empty;
            set
            {
                if (!TryParseMonth(value, out var year, out var month)) return;
                _updating = true;
                _year.Text = year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture);
                _month.SelectedIndex = month - 1;
                ApplyMonthBounds();
                _updating = false;
            }
        }
        public MonthFieldView(FormField field)
        {
            Spacing = 8;
            _month.ItemsSource = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.MonthNames.Take(12).ToArray();
            if (TryParseMonth(field.MonthMinimum, out var minimumYear, out var minimumMonth)) { _minimumYear = minimumYear; _minimumMonth = minimumMonth; }
            if (TryParseMonth(field.MonthMaximum, out var maximumYear, out var maximumMonth)) { _maximumYear = maximumYear; _maximumMonth = maximumMonth; }
            _year.TextChanged += (_, _) => { ApplyMonthBounds(); if (!_updating) ValueChanged?.Invoke(); };
            _month.SelectedIndexChanged += (_, _) => { ApplyMonthBounds(); if (!_updating) ValueChanged?.Invoke(); };
            Children.Add(_month);
            Children.Add(_year);
            var initial = TryParseMonth(FieldText(field), out _, out _) ? FieldText(field) : DateTime.Today.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            _updating = true;
            SetMonthSelection(initial);
            _updating = false;
        }
        private void SetMonthSelection(string value)
        {
            if (!TryParseMonth(value, out var year, out var month)) return;
            _year.Text = year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture);
            _month.SelectedIndex = month - 1;
            ApplyMonthBounds();
            if (_month.SelectedIndex < 0) _month.SelectedIndex = Math.Clamp(month - 1, 0, 11);
        }
        public void SetReadOnly(bool readOnly) { _readOnly = readOnly; ApplyEnabledState(); }
        public void SetEnabled(bool enabled) { _fieldEnabled = enabled; ApplyEnabledState(); }
        private void ApplyEnabledState()
        {
            _year.IsEnabled = _fieldEnabled && !_readOnly;
            _year.IsReadOnly = _readOnly;
            var validYear = int.TryParse(_year.Text, out var year) && year >= _minimumYear && year <= _maximumYear;
            _month.IsEnabled = _fieldEnabled && !_readOnly && validYear;
            ApplyMonthBounds();
        }
        private void ApplyMonthBounds()
        {
            if (!int.TryParse(_year.Text, out var year)) return;
            var minimum = year == _minimumYear ? _minimumMonth - 1 : 0;
            var maximum = year == _maximumYear ? _maximumMonth - 1 : 11;
            if (year < _minimumYear || year > _maximumYear) maximum = -1;
            _month.IsEnabled = _fieldEnabled && !_readOnly && maximum >= minimum;
            if (maximum < 0) return;
            if (_month.SelectedIndex < minimum) _month.SelectedIndex = minimum;
            if (_month.SelectedIndex > maximum) _month.SelectedIndex = maximum;
        }
        private static bool TryParseMonth(string value, out int year, out int month)
        {
            year = month = 0;
            var parts = value.Split('-', StringSplitOptions.TrimEntries);
            return parts.Length == 2 && int.TryParse(parts[0], out year) && int.TryParse(parts[1], out month) && year is >= 1 and <= 9999 && month is >= 1 and <= 12;
        }
    }

    private static RangeControlView CreateSlider(FormField field) => new(field);

    private sealed class RangeControlView : ContentView
    {
        private readonly Slider _slider;
        private double _step;
        private bool _updating;
        public event Action? ValueChanged;
        public double Value => SnapValue(_slider.Value, _slider.Minimum, _slider.Maximum, _step);

        public RangeControlView(FormField field)
        {
            var minimum = field.RangeMinimum;
            var maximum = field.RangeMaximum > minimum ? field.RangeMaximum : minimum + 1;
            _step = field.RangeStep;
            _slider = new Slider { Minimum = minimum, Maximum = maximum, Value = SnapValue(field.RangeValue, minimum, maximum, _step), MinimumTrackColor = Colors.DodgerBlue, IsEnabled = field.Enabled && !field.ReadOnly };
            _slider.ValueChanged += (_, args) =>
            {
                if (_updating) return;
                var snapped = SnapValue(args.NewValue, _slider.Minimum, _slider.Maximum, _step);
                if (Math.Abs(snapped - args.NewValue) > 0.0000001)
                {
                    _updating = true;
                    try { _slider.Value = snapped; }
                    finally { _updating = false; }
                }
                ValueChanged?.Invoke();
            };
            _slider.HandlerChanged += (_, _) => ApplyNativeStep();
            ApplyNativeStep();
            Content = _slider;
        }

        public void SetValue(double value)
        {
            _updating = true;
            try { _slider.Value = SnapValue(value, _slider.Minimum, _slider.Maximum, _step); }
            finally { _updating = false; }
        }

        private void ApplyNativeStep()
        {
            if (_step > 0 && _slider.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Slider nativeSlider)
            {
                nativeSlider.StepFrequency = _step;
                nativeSlider.SnapsTo = Microsoft.UI.Xaml.Controls.Primitives.SliderSnapsTo.StepValues;
            }
        }

        public void SetBounds(double minimum, double maximum, double? step = null)
        {
            if (step is not null && double.IsFinite(step.Value) && step.Value > 0) _step = step.Value;
            if (NormalizeRange(_slider.Value, minimum, maximum, _step) is not { } normalized) return;
            _updating = true;
            try
            {
                _slider.Minimum = normalized[0];
                _slider.Maximum = normalized[1];
                _slider.Value = normalized[2];
                if (_slider.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Slider nativeSlider && _step > 0)
                {
                    nativeSlider.StepFrequency = _step;
                    nativeSlider.SnapsTo = Microsoft.UI.Xaml.Controls.Primitives.SliderSnapsTo.StepValues;
                }
            }
            finally { _updating = false; }
        }
    }

    internal static double SnapValue(double value, double minimum, double maximum, double step)
    {
        var bounded = Math.Clamp(value, minimum, maximum);
        if (!double.IsFinite(step) || step <= 0) return bounded;
        return Math.Clamp(minimum + Math.Round((bounded - minimum) / step, MidpointRounding.AwayFromZero) * step, minimum, maximum);
    }

    internal static double[]? NormalizeRange(double current, double minimum, double maximum, double step = 0)
    {
        if (!double.IsFinite(current) || !double.IsFinite(minimum) || !double.IsFinite(maximum) || maximum <= minimum) return null;
        return [minimum, maximum, SnapValue(current, minimum, maximum, step)];
    }

    private static View CreateColorField(FormField field) => new ColorFieldView(field);

    private static string ClampNumericText(string? text, double? minimum, double? maximum)
    {
        var value = text ?? string.Empty;
        if (!double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)) return value;
        if (minimum is not null && parsed < minimum.Value) return minimum.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (maximum is not null && parsed > maximum.Value) return maximum.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return value;
    }

    private sealed class FileFieldView : VerticalStackLayout
    {
        private readonly FormField _field;
        private readonly Label _name = new() { VerticalTextAlignment = TextAlignment.Center };
        private readonly Label _error = new() { TextColor = Colors.Red, FontSize = 12, IsVisible = false, LineBreakMode = LineBreakMode.WordWrap };
        private readonly Button _choose = new() { Text = "Choose file" };
        private readonly List<JsonElement> _files = [];
        public event Action? ValueChanged;
        public object Value => _field.Multiple ? _files.ToArray() : _files.Count == 0 ? string.Empty : _files[0];
        public void SetEnabled(bool enabled) => _choose.IsEnabled = enabled;
        public void SetFiles(JsonElement value)
        {
            var files = NormalizeFiles(value, _field.Multiple);
            _files.Clear();
            _files.AddRange(files);
            _name.Text = string.Join(", ", _files.Select(item => item.TryGetProperty("fileName", out var fileName) ? fileName.GetString() ?? string.Empty : string.Empty));
            _error.Text = string.Empty;
            _error.IsVisible = false;
        }
        private static JsonElement[] NormalizeFiles(JsonElement value, bool multiple)
        {
            var files = value.ValueKind switch
            {
                JsonValueKind.Array => value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object).ToArray(),
                JsonValueKind.Object => new[] { value },
                _ => Array.Empty<JsonElement>()
            };
            return !multiple && files.Length > 1 ? [files[0]] : files;
        }
        public FileFieldView(FormField field)
        {
            _field = field;
            Spacing = 6;
            SetFiles(field.Value);
            _choose.IsEnabled = field.Enabled && !field.ReadOnly;
            _choose.Clicked += async (_, _) => await ChooseFilesAsync();
            Children.Add(_choose);
            Children.Add(_name);
            Children.Add(_error);
        }

        private async Task ChooseFilesAsync()
        {
            try
            {
                var options = new PickOptions { PickerTitle = "Choose file" };
                if (!string.IsNullOrWhiteSpace(_field.Accept))
                {
                    var patterns = PickerExtensions(_field.Accept);
                    if (patterns.Length > 0) options.FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>> { [DevicePlatform.WinUI] = patterns });
                }
                var picked = _field.Multiple ? await FilePicker.Default.PickMultipleAsync(options) : [await FilePicker.Default.PickAsync(options)];
                if (picked is null) return;
                var parsed = new List<JsonElement>();
                foreach (var file in picked)
                {
                    if (file is null) continue;
                    if (!AcceptsFile(file.FileName, _field.Accept)) throw new InvalidOperationException($"File '{file.FileName}' does not match the configured Accept types.");
                    await using var input = await file.OpenReadAsync();
                    await using var output = new MemoryStream();
                    var buffer = new byte[81920];
                    while (true)
                    {
                        var read = await input.ReadAsync(buffer);
                        if (read == 0) break;
                        if (output.Length + read > _field.MaxFileBytes) throw new InvalidOperationException($"File '{file.FileName}' exceeds the configured {_field.MaxFileBytes} byte limit.");
                        await output.WriteAsync(buffer.AsMemory(0, read));
                    }
                    var bytes = output.ToArray();
                    parsed.Add(JsonSerializer.SerializeToElement(new { fileName = Path.GetFileName(file.FileName), contentType = GetContentType(file.FileName), length = bytes.LongLength, base64 = Convert.ToBase64String(bytes) }));
                }
                if (parsed.Count == 0) return;
                _files.Clear();
                _files.AddRange(parsed);
                _name.Text = string.Join(", ", parsed.Select(item => item.GetProperty("fileName").GetString()));
                _error.Text = string.Empty;
                _error.IsVisible = false;
                ValueChanged?.Invoke();
            }
            catch (Exception exception)
            {
                _error.Text = exception.Message;
                _error.IsVisible = true;
            }
        }

        private static bool AcceptsFile(string fileName, string accept)
        {
            if (string.IsNullOrWhiteSpace(accept)) return true;
            var extension = Path.GetExtension(fileName);
            var contentType = GetContentType(fileName);
            return accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(pattern => pattern.StartsWith(".", StringComparison.Ordinal) && extension.Equals(pattern, StringComparison.OrdinalIgnoreCase) ||
                                pattern.EndsWith("/*", StringComparison.Ordinal) && contentType.StartsWith(pattern[..^1], StringComparison.OrdinalIgnoreCase) ||
                                pattern.Contains('/', StringComparison.Ordinal) && pattern.Equals(contentType, StringComparison.OrdinalIgnoreCase));
        }

        internal static bool AcceptsFileForTests(string fileName, string accept) => AcceptsFile(fileName, accept);

        private static string[] PickerExtensions(string accept)
        {
            var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pattern in accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (pattern.StartsWith(".", StringComparison.Ordinal) && pattern.Length > 1) extensions.Add(pattern);
                else if (pattern.EndsWith("/*", StringComparison.Ordinal))
                {
                    foreach (var (mime, knownExtensions) in KnownMimeExtensions)
                        if (mime.StartsWith(pattern[..^1], StringComparison.OrdinalIgnoreCase)) extensions.UnionWith(knownExtensions);
                }
                else if (KnownMimeExtensions.TryGetValue(pattern, out var mapped)) extensions.UnionWith(mapped);
            }
            return extensions.ToArray();
        }

        private static readonly IReadOnlyDictionary<string, string[]> KnownMimeExtensions = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["text/plain"] = [".txt", ".text"], ["text/csv"] = [".csv"], ["text/html"] = [".html", ".htm"],
            ["application/json"] = [".json"], ["application/pdf"] = [".pdf"], ["application/xml"] = [".xml"],
            ["application/zip"] = [".zip"], ["image/png"] = [".png"], ["image/jpeg"] = [".jpg", ".jpeg"],
            ["image/gif"] = [".gif"], ["image/webp"] = [".webp"], ["image/bmp"] = [".bmp"],
            ["image/svg+xml"] = [".svg"], ["audio/mpeg"] = [".mp3"], ["audio/wav"] = [".wav"],
            ["video/mp4"] = [".mp4"], ["video/webm"] = [".webm"]
        };

        private static string GetContentType(string fileName)
        {
            var extension = Path.GetExtension(fileName);
            foreach (var (contentType, extensions) in KnownMimeExtensions)
                if (extensions.Contains(extension, StringComparer.OrdinalIgnoreCase)) return contentType;
            return extension.ToLowerInvariant() switch
            {
                ".text" => "text/plain", ".htm" => "text/html", _ => "application/octet-stream"
            };
        }
    }

    private sealed class CameraPreviewFieldView : VerticalStackLayout
    {
        private readonly FormField _field;
        private readonly string _instanceId;
        private readonly Button _choose;
        private readonly Label _path = new() { VerticalTextAlignment = TextAlignment.Center };
        private readonly Label _error = new() { TextColor = Colors.Red, FontSize = 12, IsVisible = false, LineBreakMode = LineBreakMode.WordWrap };
        public string Value { get; private set; }
        public void SetEnabled(bool enabled) => _choose.IsEnabled = enabled;
        public void SetPath(string value)
        {
            Value = value ?? string.Empty;
            _path.Text = Value;
            _error.Text = string.Empty;
            _error.IsVisible = false;
        }
        public CameraPreviewFieldView(FormField field, string instanceId)
        {
            _field = field;
            _instanceId = instanceId;
            Value = FieldText(field);
            Spacing = 6;
            _choose = new Button { Text = string.IsNullOrWhiteSpace(field.Label) ? "Choose image" : field.Label, IsEnabled = field.Enabled && !field.ReadOnly };
            _path.Text = Value;
            _choose.Clicked += async (_, _) => await ChooseImageAsync();
            Children.Add(_choose);
            Children.Add(_path);
            Children.Add(_error);
        }

        private async Task ChooseImageAsync()
        {
            try
            {
                var options = new PickOptions
                {
                    PickerTitle = string.IsNullOrWhiteSpace(_field.Label) ? "Choose image" : _field.Label,
                    FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                    {
                        [DevicePlatform.WinUI] = [".png", ".jpg", ".jpeg", ".webp"]
                    })
                };
                var picked = await FilePicker.Default.PickAsync(options);
                if (picked is null) return;
                if (!new[] { ".png", ".jpg", ".jpeg", ".webp" }.Any(extension => picked.FileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Selected file is not a supported image.");
                SetPath(picked.FullPath);
                var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
                adapter?.GetMethod("DispatchSubmit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                    ?.Invoke(null, [_instanceId, "change:" + _field.Name, JsonSerializer.Serialize(Value)]);
            }
            catch (Exception exception)
            {
                _error.Text = exception.Message;
                _error.IsVisible = true;
            }
        }
    }

    internal static double NormalizeProgress(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;

    private static View CreateProgressBar(FormField field)
    {
        if (field.ProgressIndeterminate) return new ActivityIndicator { IsRunning = true, IsVisible = field.Visible, IsEnabled = field.Enabled };
        return new ProgressBar { Progress = NormalizeProgress(field.ProgressValue), IsVisible = field.Visible, IsEnabled = field.Enabled };
    }

    private sealed class ColorFieldView : VerticalStackLayout
    {
        private readonly BoxView _preview;
        private readonly Entry _entry;
        private readonly Grid _palette;
        private bool _settingPaletteValue;
        public event Action? ValueChanged;
        public string Value { get => _entry.Text ?? string.Empty; set { _entry.Text = value; _preview.Color = TryParseHexColor(value) ?? Colors.Transparent; } }
        public ColorFieldView(FormField field)
        {
            Spacing = 4;
            _entry = new Entry { Text = FieldText(field), Placeholder = "#RRGGBB", IsEnabled = field.Enabled && !field.ReadOnly, IsReadOnly = field.ReadOnly, MaxLength = 7 };
            _preview = new BoxView { WidthRequest = 32, HeightRequest = 32, VerticalOptions = LayoutOptions.Center };
            var choose = new Button { Text = "Choose color", IsEnabled = field.Enabled && !field.ReadOnly, AutomationId = field.Name + "-choose-color" };
            _palette = new Grid { IsVisible = false, ColumnSpacing = 2, RowSpacing = 2, Padding = 4, BackgroundColor = Colors.White };
            const int columns = 18;
            const int rows = 8;
            for (var column = 0; column < columns; column++) _palette.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            for (var row = 0; row < rows; row++) _palette.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var row = 0; row < rows; row++)
            for (var column = 0; column < columns; column++)
            {
                var color = ColorMapColorAt(columns, rows, column, row);
                var swatch = new Button { WidthRequest = 24, HeightRequest = 24, Padding = 0, BackgroundColor = color, AutomationId = field.Name + "-color-" + row.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + column.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                AutomationProperties.SetName(swatch, "Select " + ToHexColor(color));
                swatch.Clicked += (_, _) =>
                {
                    _settingPaletteValue = true;
                    try { Value = ToHexColor(color); }
                    finally { _settingPaletteValue = false; }
                    _palette.IsVisible = false;
                    ValueChanged?.Invoke();
                };
                _palette.Add(swatch, column, row);
            }
            choose.Clicked += (_, _) => _palette.IsVisible = !_palette.IsVisible;
            _preview.Color = TryParseHexColor(_entry.Text) ?? Colors.Transparent;
            _entry.TextChanged += (_, args) =>
            {
                _preview.Color = TryParseHexColor(args.NewTextValue) ?? Colors.Transparent;
                if (!_settingPaletteValue) ValueChanged?.Invoke();
            };
            var editorRow = new HorizontalStackLayout { Spacing = 8, Children = { _preview, _entry, choose } };
            Children.Add(editorRow);
            Children.Add(_palette);
        }
    }

    private static Color ColorMapColorAt(int width, int height, int x, int y)
    {
        var hue = width <= 1 ? 0d : (double)x / (width - 1) * 360d;
        var saturation = height <= 1 ? 1d : (double)y / (height - 1);
        var chroma = saturation;
        var segment = hue / 60d;
        var intermediate = chroma * (1d - Math.Abs(segment % 2d - 1d));
        var (red, green, blue) = segment switch
        {
            < 1d => (chroma, intermediate, 0d), < 2d => (intermediate, chroma, 0d),
            < 3d => (0d, chroma, intermediate), < 4d => (0d, intermediate, chroma),
            < 5d => (intermediate, 0d, chroma), _ => (chroma, 0d, intermediate)
        };
        return Color.FromRgb((byte)Math.Round(red * 255d), (byte)Math.Round(green * 255d), (byte)Math.Round(blue * 255d));
    }

    private static string ToHexColor(Color color)
        => $"#{(int)Math.Round(color.Red * 255d):X2}{(int)Math.Round(color.Green * 255d):X2}{(int)Math.Round(color.Blue * 255d):X2}";

    private static Color? TryParseHexColor(string? value)
    {
        if (value is null || value.Length != 7 || value[0] != '#' || !uint.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var rgb)) return null;
        return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    private static View CreatePanel(FormField field)
        => new Border
        {
            WidthRequest = field.Width > 0 ? field.Width : -1,
            HeightRequest = field.Height > 0 ? field.Height : -1,
            Padding = field.Padding > 0 ? field.Padding : 8,
            Stroke = Colors.LightGray,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (int)Math.Clamp(Math.Round(field.CornerRadius), 0, 1000) },
            BackgroundColor = !string.IsNullOrWhiteSpace(field.Background) && Color.TryParse(field.Background, out var background) ? background : Colors.Transparent,
            Content = new VerticalStackLayout { Spacing = 8, MinimumHeightRequest = 24 }
        };

    private static View CreateScrollView(FormField field)
        => new ScrollView
        {
            IsEnabled = field.Enabled,
            HeightRequest = field.Height > 0 ? field.Height : -1,
            MaximumHeightRequest = field.Height > 0 ? field.Height : 320,
            Content = new VerticalStackLayout { Spacing = 4, MinimumHeightRequest = 24 }
        };

    private static View CreateCapabilityMessage(string message)
    {
        var label = new Label { Text = message, LineBreakMode = LineBreakMode.WordWrap };
        SemanticProperties.SetDescription(label, message);
        return label;
    }

    private static View CreateIcon(FormField field)
    {
        var label = new Label
        {
            Text = string.IsNullOrWhiteSpace(field.IconName) ? field.Label : field.IconName,
            FontSize = 20,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            InputTransparent = true
        };
        var accessibleName = string.IsNullOrWhiteSpace(field.IconAccessibleName) ? field.Label : field.IconAccessibleName;
        SemanticProperties.SetDescription(label, accessibleName);
        if (field.IconAccessibilityHidden || accessibleName.Length == 0)
            AutomationProperties.SetIsInAccessibleTree(label, false);
        return label;
    }

    private sealed class ListViewControl : ContentView
    {
        private readonly CollectionView _collection;
        private readonly FormField _field;
        private readonly string _instanceId;
        private readonly Grid _listLayout;
        private readonly Grid _header;
        private readonly Entry _filter;
        private MauiListRow[] _rows;
        private MauiListRow[] _displayRows;
        private bool _restoringSelection;
        private bool _sortable;
        private bool _filterEnabled;
        private string _filterText = string.Empty;
        private string _sortColumn = string.Empty;
        private bool _sortAscending;
        public MauiListRow[] SelectedRows => _collection.SelectedItems.OfType<MauiListRow>().ToArray();
        public View NativeControl => _collection;
        public ListViewControl(FormField field, string instanceId)
        {
            _field = field;
            _instanceId = instanceId;
            _rows = ParseRows(field.ListRows);
            _displayRows = _rows;
            _sortable = field.Sortable;
            _filterEnabled = field.FilterEnabled;
            _collection = new CollectionView { SelectionMode = field.MultiSelect ? SelectionMode.Multiple : SelectionMode.Single, ItemsSource = _displayRows, IsEnabled = field.Enabled };
            _listLayout = new Grid { RowSpacing = 0 };
            _header = new Grid { ColumnSpacing = 8, BackgroundColor = Colors.LightGray, Padding = new Thickness(6) };
            _filter = new Entry { Placeholder = "Filter", IsVisible = _filterEnabled, Margin = new Thickness(4, 2) };
            _filter.TextChanged += (_, args) => { _filterText = args.NewTextValue ?? string.Empty; RefreshRows(); };
            BuildHeader();
            _listLayout.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _listLayout.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _listLayout.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            Grid.SetRow(_filter, 0);
            _listLayout.Children.Add(_filter);
            Grid.SetRow(_header, 1);
            _listLayout.Children.Add(_header);
            Grid.SetRow(_collection, 2);
            _listLayout.Children.Add(_collection);
            _listLayout.MinimumHeightRequest = 120;
            _listLayout.MaximumHeightRequest = 480;
            _collection.ItemTemplate = new DataTemplate(() =>
            {
                var row = new Grid { ColumnSpacing = 8, Padding = new Thickness(6) };
                for (var index = 0; index < field.ListColumns.Length; index++)
                {
                    row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                    var label = new Label { VerticalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.TailTruncation };
                    label.SetBinding(Label.TextProperty, new Binding($"Cells[{index}]"));
                    Grid.SetColumn(label, index);
                    row.Children.Add(label);
                }
                if (_field.HasClickHandler)
                {
                    row.GestureRecognizers.Add(new TapGestureRecognizer
                    {
                        NumberOfTapsRequired = 1,
                        Command = new Command(() =>
                        {
                            if (row.BindingContext is MauiListRow item) DispatchPointer(Array.IndexOf(_rows, item), "click", selectClickedRow: true);
                        })
                    });
                }
                if (_field.HasDoubleClickHandler)
                {
                    Microsoft.UI.Xaml.UIElement? attachedNativeRow = null;
                    void AttachDoubleTap()
                    {
                        if (row.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement nativeRow)
                        {
                            if (ReferenceEquals(attachedNativeRow, nativeRow)) return;
                            attachedNativeRow = nativeRow;
                            nativeRow.AddHandler(Microsoft.UI.Xaml.UIElement.DoubleTappedEvent,
                                new Microsoft.UI.Xaml.Input.DoubleTappedEventHandler((_, _) =>
                                {
                                    if (row.BindingContext is MauiListRow item) DispatchPointer(Array.IndexOf(_rows, item), "doubleclick", selectClickedRow: true);
                                }), true);
                        }
                    }
                    row.HandlerChanged += (_, _) => AttachDoubleTap();
                    AttachDoubleTap();
                }
                if (_field.HasRightClickHandler || ActiveRequests.TryGetValue(_instanceId, out var activeRequest) && activeRequest.OnRightClickHandler.Length > 0)
                {
                    Microsoft.UI.Xaml.UIElement? attachedNativeRow = null;
                    void AttachRightClick()
                    {
                        if (row.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement nativeRow)
                        {
                            if (ReferenceEquals(attachedNativeRow, nativeRow)) return;
                            attachedNativeRow = nativeRow;
                            nativeRow.AddHandler(Microsoft.UI.Xaml.UIElement.RightTappedEvent,
                                new Microsoft.UI.Xaml.Input.RightTappedEventHandler((_, args) =>
                                {
                                    if (row.BindingContext is MauiListRow item)
                                        DispatchPointer(Array.IndexOf(_rows, item), "rightclick", selectClickedRow: true);
                                }), true);
                        }
                    }
                    row.HandlerChanged += (_, _) => AttachRightClick();
                    AttachRightClick();
                }
                return row;
            });
            _collection.SelectionChanged += (_, args) =>
            {
                if (_restoringSelection) return;
                var selectedIndexes = _rows.Select((row, index) => (row, index)).Where(item => args.CurrentSelection.Contains(item.row)).Select(item => item.index).ToArray();
                Dispatch("selection", new { selectedIndexes, clickedIndex = -1 });
            };
            foreach (var index in field.SelectedIndexes)
                if (index >= 0 && index < _rows.Length) _collection.SelectedItems.Add(_rows[index]);
            Content = _listLayout;
        }
        private void BuildHeader()
        {
            _header.Children.Clear();
            _header.ColumnDefinitions.Clear();
            foreach (var column in _field.ListColumns)
            {
                var index = _header.ColumnDefinitions.Count;
                _header.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                View heading;
                if (_sortable)
                {
                    var button = new Button { Text = column.Text, Padding = new Thickness(4, 2), HorizontalOptions = LayoutOptions.Fill };
                    button.Clicked += (_, _) =>
                    {
                        if (_sortColumn.Equals(column.Value, StringComparison.OrdinalIgnoreCase)) _sortAscending = !_sortAscending;
                        else { _sortColumn = column.Value; _sortAscending = true; }
                        RefreshRows();
                    };
                    heading = button;
                }
                else heading = new Label { Text = column.Text, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center };
                Grid.SetColumn(heading, index);
                _header.Children.Add(heading);
            }
        }
        public void SetSortable(bool value)
        {
            if (_sortable == value) return;
            _sortable = value;
            if (!value) _sortColumn = string.Empty;
            BuildHeader();
            RefreshRows();
        }
        public void SetFilterEnabled(bool value)
        {
            if (_filterEnabled == value) return;
            _filterEnabled = value;
            _filter.IsVisible = value;
            if (!value) _filter.Text = _filterText = string.Empty;
            RefreshRows();
        }
        private void RefreshRows()
        {
            var selected = SelectedRows;
            IEnumerable<MauiListRow> rows = _rows;
            var filterText = NormalizeFilterText(_filterText);
            if (_filterEnabled && filterText.Length > 0)
                rows = rows.Where(row => MatchesFilter(row, filterText));
            if (_sortable && _sortColumn.Length > 0)
            {
                var columnIndex = Array.FindIndex(_field.ListColumns, column => column.Value.Equals(_sortColumn, StringComparison.OrdinalIgnoreCase));
                if (columnIndex >= 0)
                    rows = rows.Select((row, order) => (row, order))
                        .OrderBy(item => item.row.Cells[columnIndex], Comparer<string>.Create((left, right) =>
                            _sortAscending ? CompareValues(left, right) : CompareValues(right, left)))
                        .ThenBy(item => item.order)
                        .Select(item => item.row);
            }
            _displayRows = rows.ToArray();
            _restoringSelection = true;
            try
            {
                _collection.ItemsSource = _displayRows;
                _collection.SelectedItems.Clear();
                foreach (var row in selected)
                    if (_displayRows.Contains(row)) _collection.SelectedItems.Add(row);
            }
            finally { _restoringSelection = false; }
        }
        private static bool MatchesFilter(MauiListRow row, string filterText)
            => row.Cells.Any(cell => cell.Contains(filterText, StringComparison.CurrentCultureIgnoreCase));
        private static string NormalizeFilterText(string filterText) => filterText.Trim();
        private static int CompareValues(string left, string right)
        {
            if (decimal.TryParse(left, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var leftNumber) &&
                decimal.TryParse(right, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var rightNumber))
                return leftNumber.CompareTo(rightNumber);
            if (bool.TryParse(left, out var leftBoolean) && bool.TryParse(right, out var rightBoolean))
                return leftBoolean.CompareTo(rightBoolean);
            if (DateTime.TryParse(left, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var leftDate) &&
                DateTime.TryParse(right, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var rightDate))
                return leftDate.CompareTo(rightDate);
            return StringComparer.CurrentCultureIgnoreCase.Compare(left, right);
        }
        private MauiListRow[] ParseRows(IEnumerable<string> jsonRows)
            => jsonRows.Select(json =>
            {
                try
                {
                    using var document = JsonDocument.Parse(json);
                    var cells = _field.ListColumns.Select(column => document.RootElement.TryGetProperty(column.Value, out var value) ? value.ToString() : string.Empty).ToArray();
                    var data = System.Text.Json.Nodes.JsonNode.Parse(json) as System.Text.Json.Nodes.JsonObject ?? new System.Text.Json.Nodes.JsonObject();
                    return new MauiListRow(cells, data);
                }
                catch (JsonException) { return new MauiListRow(_field.ListColumns.Select(_ => string.Empty).ToArray(), new System.Text.Json.Nodes.JsonObject()); }
            }).ToArray();
        public void SetRows(JsonElement rows)
        {
            if (rows.ValueKind != JsonValueKind.Array) return;
            var serialized = rows.EnumerateArray().Select(row => row.GetRawText()).ToArray();
            _restoringSelection = true;
            try
            {
                _rows = ParseRows(serialized);
                RefreshRows();
            }
            finally { _restoringSelection = false; }
        }
        public void SetSelection(JsonElement indexes)
        {
            if (indexes.ValueKind != JsonValueKind.Array) return;
            _restoringSelection = true;
            try
            {
                _collection.SelectedItems.Clear();
                foreach (var index in indexes.EnumerateArray())
                    if (index.TryGetInt32(out var value) && value >= 0 && value < _rows.Length && !_collection.SelectedItems.Contains(_rows[value]))
                        _collection.SelectedItems.Add(_rows[value]);
            }
            finally { _restoringSelection = false; }
        }
        private void Dispatch(string kind, object payload)
        {
            var adapter = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("XPScriptUIMauiAdapter", throwOnError: false)).FirstOrDefault(type => type is not null);
            var method = adapter?.GetMethod("DispatchComponentEvent", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            method?.Invoke(null, [_instanceId, kind, _field.Name, JsonSerializer.Serialize(payload)]);
        }
        private void DispatchPointer(int clickedIndex, string kind, bool selectClickedRow)
        {
            if (clickedIndex < 0 || clickedIndex >= _rows.Length) return;
            if (selectClickedRow)
            {
                if (_field.MultiSelect)
                {
                    if (!_collection.SelectedItems.Contains(_rows[clickedIndex])) _collection.SelectedItems.Add(_rows[clickedIndex]);
                }
                else _collection.SelectedItem = _rows[clickedIndex];
            }
            var selectedIndexes = _collection.SelectedItems.OfType<MauiListRow>()
                .Select(row => Array.IndexOf(_rows, row)).Where(index => index >= 0).ToArray();
            Dispatch(kind, new { selectedIndexes, clickedIndex });
        }
    }

    private sealed class MauiListRow(string[] cells, System.Text.Json.Nodes.JsonObject data)
    {
        public string[] Cells { get; } = cells;
        public System.Text.Json.Nodes.JsonObject ToJson() => (System.Text.Json.Nodes.JsonObject)data.DeepClone();
    }

    private sealed class SingleChoicePicker : ContentView
    {
        private readonly Picker _picker;
        private FormOption[] _options;
        private bool _updatingSelection;
        public string SelectedValue => _picker.SelectedIndex >= 0 && _picker.SelectedIndex < _options.Length ? _options[_picker.SelectedIndex].Value : string.Empty;
        public SingleChoicePicker(Picker picker, FormOption[] options)
        {
            _picker = picker;
            _options = options;
            _picker.SelectedIndexChanged += (_, _) => { if (!_updatingSelection) SelectionChanged?.Invoke(); };
            Content = picker;
        }
        public event Action? SelectionChanged;
        public void SetSelectedValue(string selected)
        {
            _updatingSelection = true;
            try { _picker.SelectedIndex = Array.FindIndex(_options, option => option.Value.Equals(selected, StringComparison.Ordinal)); }
            finally { _updatingSelection = false; }
        }
        public void SetOptions(FormOption[] options, string selected)
        {
            _updatingSelection = true;
            try
            {
                _options = options;
                _picker.Items.Clear();
                foreach (var option in options) _picker.Items.Add(option.Text);
                _picker.SelectedIndex = Array.FindIndex(options, option => option.Value.Equals(selected, StringComparison.Ordinal));
            }
            finally { _updatingSelection = false; }
        }
    }

    private sealed class SearchChoiceView : VerticalStackLayout, IDisposable
    {
        private readonly Entry _query;
        private readonly Picker _picker;
        private FormOption[] _options;
        private string _selectedValue = string.Empty;
        private CancellationTokenSource? _searchCancellation;
        private bool _updatingOptions;
        private bool _settingSelectionText;
        private bool _disposed;
        public event Func<string, CancellationToken, Task>? SearchRequested;
        public event Action? SelectionChanged;
        public string SelectedValue => _picker.SelectedIndex >= 0 && _picker.SelectedIndex < _options.Length ? _options[_picker.SelectedIndex].Value : _selectedValue.Length > 0 ? _selectedValue : _query.Text ?? string.Empty;
        public void SetPlaceholder(string placeholder)
        {
            _query.Placeholder = placeholder;
            _picker.Title = placeholder;
        }
        public SearchChoiceView(FormField field)
        {
            Spacing = 6;
            _options = field.Options;
            _query = new Entry { AutomationId = field.Name + "__query", Text = FieldText(field), Placeholder = field.Placeholder, IsEnabled = field.Enabled && !field.ReadOnly, IsReadOnly = field.ReadOnly };
            _picker = new Picker { AutomationId = field.Name + "__options", Title = field.Placeholder, IsEnabled = field.Enabled && !field.ReadOnly };
            SetOptions(field.Options, FieldText(field));
            _query.TextChanged += async (_, args) =>
            {
                if (_disposed) return;
                if (_settingSelectionText) return;
                _searchCancellation?.Cancel();
                _searchCancellation?.Dispose();
                _searchCancellation = new CancellationTokenSource();
                var token = _searchCancellation.Token;
                var handler = SearchRequested;
                if (!_updatingOptions)
                {
                    _selectedValue = string.Empty;
                    _picker.SelectedIndex = -1;
                    if (handler is not null) await handler(args.NewTextValue ?? string.Empty, token);
                }
            };
            _picker.SelectedIndexChanged += (_, _) =>
            {
                if (_updatingOptions || _picker.SelectedIndex < 0) return;
                _updatingOptions = true;
                _settingSelectionText = true;
                try { _selectedValue = _options[_picker.SelectedIndex].Value; _query.Text = _options[_picker.SelectedIndex].Text; }
                finally { _settingSelectionText = false; _updatingOptions = false; }
                SelectionChanged?.Invoke();
            };
            Children.Add(_query);
            Children.Add(_picker);
        }
        public void SetOptions(FormOption[] options, string selected)
        {
            _updatingOptions = true;
            _options = options;
            _picker.Items.Clear();
            foreach (var option in options) _picker.Items.Add(option.Text);
            _picker.SelectedIndex = Array.FindIndex(options, option => option.Value.Equals(selected, StringComparison.Ordinal));
            if (_picker.SelectedIndex >= 0) _selectedValue = options[_picker.SelectedIndex].Value;
            else if (!options.Any(option => option.Value.Equals(_selectedValue, StringComparison.Ordinal))) _selectedValue = string.Empty;
            _query.Text = _picker.SelectedIndex >= 0 ? options[_picker.SelectedIndex].Text : selected.Length > 0 ? selected : _query.Text;
            _updatingOptions = false;
        }
        public void SetSelectedValue(string value) { _selectedValue = value; SetOptions(_options, value); }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _searchCancellation?.Cancel();
            _searchCancellation?.Dispose();
            _searchCancellation = null;
        }
    }

    private sealed class ListChoiceView : ContentView
    {
        private readonly List<CheckBox> _checks = [];
        private readonly VerticalStackLayout _layout = new() { Spacing = 6 };
        private FormOption[] _options;
        private readonly bool _multiple;
        private readonly bool _enabled;
        private readonly bool _readOnly;
        private readonly string _fieldName;
        private readonly int _tabIndex;
        private bool _updatingSelection;
        private string _lastNotifiedSelection = string.Empty;
        public event Action? SelectionChanged;
        public string SelectedValue => _checks.Select((check, index) => (check, index)).Where(item => item.check.IsChecked).Select(item => _options[item.index].Value).FirstOrDefault() ?? string.Empty;
        public string[] SelectedValues => _checks.Select((check, index) => (check, index)).Where(item => item.check.IsChecked).Select(item => _options[item.index].Value).ToArray();
        private string SelectionFingerprint() => string.Join("\u001f", SelectedValues);
        private void NotifySelectionChangedIfChanged()
        {
            var selection = SelectionFingerprint();
            if (selection.Equals(_lastNotifiedSelection, StringComparison.Ordinal)) return;
            _lastNotifiedSelection = selection;
            SelectionChanged?.Invoke();
        }
        public void SetOptions(FormOption[] options, IReadOnlySet<string> values)
        {
            var wasUpdatingSelection = _updatingSelection;
            _updatingSelection = true;
            try
            {
            if (!_multiple)
            {
                var firstSelected = options.FirstOrDefault(option => values.Contains(option.Value))?.Value;
                values = firstSelected is null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>([firstSelected], StringComparer.Ordinal);
            }
            _options = options;
            _checks.Clear();
            _layout.Children.Clear();
            foreach (var option in options)
            {
                var index = _checks.Count + 1;
                var check = new CheckBox { IsChecked = values.Contains(option.Value), IsEnabled = _enabled && !_readOnly };
                check.AutomationId = _fieldName + "__option_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                AutomationProperties.SetIsInAccessibleTree(check, true);
                AutomationProperties.SetName(check, option.Text);
                SemanticProperties.SetDescription(check, option.Text);
                _checks.Add(check);
                var optionLabel = new Label { Text = option.Text, VerticalTextAlignment = TextAlignment.Center, AutomationId = check.AutomationId + "__label" };
                AutomationProperties.SetName(optionLabel, option.Text);
                SemanticProperties.SetDescription(optionLabel, option.Text);
                var tapOption = new TapGestureRecognizer();
                tapOption.Tapped += (_, _) => { if (check.IsEnabled) check.IsChecked = !check.IsChecked; };
                optionLabel.GestureRecognizers.Add(tapOption);
                var optionRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 4 };
                Grid.SetColumn(check, 0);
                Grid.SetColumn(optionLabel, 1);
                optionRow.Children.Add(check);
                optionRow.Children.Add(optionLabel);
                _layout.Children.Add(optionRow);
                if (!_multiple) check.CheckedChanged += (_, args) =>
                {
                    if (!args.Value) return;
                    var wasUpdatingSelection = _updatingSelection;
                    _updatingSelection = true;
                    try { for (var index = 0; index < _checks.Count; index++) if (!ReferenceEquals(_checks[index], check)) _checks[index].IsChecked = false; }
                    finally { _updatingSelection = wasUpdatingSelection; }
                };
                check.CheckedChanged += (_, _) => { if (!_updatingSelection) NotifySelectionChangedIfChanged(); };
            }
            }
            finally { _updatingSelection = wasUpdatingSelection; }
            _lastNotifiedSelection = SelectionFingerprint();
        }
        public ListChoiceView(FormField field, bool multiple)
        {
            Content = _layout;
            _options = field.Options;
            _multiple = multiple || field.MultiSelect || field.Type is "MultiListBox" or "MultiSelect";
            _enabled = field.Enabled;
            _readOnly = field.ReadOnly;
            _fieldName = field.Name;
            _tabIndex = field.TabIndex;
            var selected = field.Values.Length > 0 ? field.Values.ToHashSet(StringComparer.Ordinal) : FieldText(field).Split('\u001f', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
            if (!_multiple)
            {
                var firstSelected = _options.FirstOrDefault(option => selected.Contains(option.Value))?.Value;
                selected = firstSelected is null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>([firstSelected], StringComparer.Ordinal);
            }
            foreach (var option in _options)
            {
                var index = _checks.Count + 1;
                var check = new CheckBox { IsChecked = selected.Contains(option.Value), IsEnabled = field.Enabled && !field.ReadOnly };
                check.AutomationId = field.Name + "__option_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                AutomationProperties.SetIsInAccessibleTree(check, true);
                AutomationProperties.SetName(check, option.Text);
                SemanticProperties.SetDescription(check, option.Text);
                _checks.Add(check);
                var optionLabel = new Label { Text = option.Text, VerticalTextAlignment = TextAlignment.Center, AutomationId = check.AutomationId + "__label" };
                AutomationProperties.SetName(optionLabel, option.Text);
                SemanticProperties.SetDescription(optionLabel, option.Text);
                var tapOption = new TapGestureRecognizer();
                tapOption.Tapped += (_, _) => { if (check.IsEnabled) check.IsChecked = !check.IsChecked; };
                optionLabel.GestureRecognizers.Add(tapOption);
                var optionRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 4 };
                Grid.SetColumn(check, 0);
                Grid.SetColumn(optionLabel, 1);
                optionRow.Children.Add(check);
                optionRow.Children.Add(optionLabel);
                _layout.Children.Add(optionRow);
                if (!_multiple) check.CheckedChanged += (_, args) =>
                {
                    if (!args.Value) return;
                    var wasUpdatingSelection = _updatingSelection;
                    _updatingSelection = true;
                    try { for (var index = 0; index < _checks.Count; index++) if (!ReferenceEquals(_checks[index], check)) _checks[index].IsChecked = false; }
                    finally { _updatingSelection = wasUpdatingSelection; }
                };
                check.CheckedChanged += (_, _) => { if (!_updatingSelection) NotifySelectionChangedIfChanged(); };
            }
            _lastNotifiedSelection = SelectionFingerprint();
        }
        public void SetSelectedValue(string value) => SetValues(value.Length == 0 ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>([value], StringComparer.Ordinal));
        public void SetValues(IReadOnlySet<string> values)
        {
            _updatingSelection = true;
            try { for (var index = 0; index < _checks.Count; index++) _checks[index].IsChecked = values.Contains(_options[index].Value); }
            finally { _updatingSelection = false; }
            _lastNotifiedSelection = SelectionFingerprint();
        }
    }

    private sealed class ChoiceGroupView : ContentView
    {
        private readonly List<RadioButton> _radioButtons = [];
        private readonly List<CheckBox> _checks = [];
        private readonly VerticalStackLayout _layout = new() { Spacing = 6 };
        private FormOption[] _options;
        private readonly bool _radio;
        private readonly bool _enabled;
        private readonly bool _readOnly;
        private string _lastNotifiedSelection = string.Empty;
        private bool _updatingSelection;
        private readonly string _fieldName;
        public event Action? SelectionChanged;
        public string SelectedValue => _radio
            ? _radioButtons.Select((button, index) => (button, index)).Where(item => item.button.IsChecked).Select(item => _options[item.index].Value).FirstOrDefault() ?? string.Empty
            : _checks.Select((check, index) => (check, index)).Where(item => item.check.IsChecked).Select(item => _options[item.index].Value).FirstOrDefault() ?? string.Empty;
        public string[] SelectedValues => _radio
            ? _radioButtons.Select((button, index) => (button, index)).Where(item => item.button.IsChecked).Select(item => _options[item.index].Value).ToArray()
            : _checks.Select((check, index) => (check, index)).Where(item => item.check.IsChecked).Select(item => _options[item.index].Value).ToArray();
        private string SelectionFingerprint() => string.Join("\u001f", SelectedValues);
        private void NotifySelectionChangedIfChanged()
        {
            var selection = SelectionFingerprint();
            if (selection.Equals(_lastNotifiedSelection, StringComparison.Ordinal)) return;
            _lastNotifiedSelection = selection;
            SelectionChanged?.Invoke();
        }
        public void SetOptions(FormOption[] options, IReadOnlySet<string> values)
        {
            if (_radio)
            {
                var firstSelected = options.FirstOrDefault(option => values.Contains(option.Value))?.Value;
                values = firstSelected is null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>([firstSelected], StringComparer.Ordinal);
            }
            var optionsChanged = options.Length != _options.Length || options.Where((option, index) =>
                !option.Text.Equals(_options[index].Text, StringComparison.Ordinal) || !option.Value.Equals(_options[index].Value, StringComparison.Ordinal)).Any();
            if (!optionsChanged && (_radio ? _radioButtons.Count : _checks.Count) == options.Length)
            {
                SetValues(values);
                return;
            }
            var wasUpdatingSelection = _updatingSelection;
            _updatingSelection = true;
            try
            {
            _options = options;
            _radioButtons.Clear();
            _checks.Clear();
            _layout.Children.Clear();
            for (var index = 0; index < options.Length; index++) AddOption(options[index], index, values.Contains(options[index].Value));
            }
            finally { _updatingSelection = wasUpdatingSelection; }
            _lastNotifiedSelection = SelectionFingerprint();
        }
        public ChoiceGroupView(FormField field, bool radio)
        {
            Content = _layout;
            _fieldName = field.Name;
            _radio = radio;
            _enabled = field.Enabled;
            _readOnly = field.ReadOnly;
            _options = field.Options;
            var selected = field.Values.Length > 0 ? field.Values.ToHashSet(StringComparer.Ordinal) : FieldText(field).Split('\u001f', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
            if (_radio)
            {
                var firstSelected = _options.FirstOrDefault(option => selected.Contains(option.Value) || option.Value.Equals(FieldText(field), StringComparison.Ordinal))?.Value;
                selected = firstSelected is null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>([firstSelected], StringComparer.Ordinal);
            }
            for (var index = 0; index < _options.Length; index++)
                AddOption(_options[index], index, selected.Contains(_options[index].Value) || _options[index].Value.Equals(FieldText(field), StringComparison.Ordinal));
            _lastNotifiedSelection = SelectionFingerprint();
        }
        private void AddOption(FormOption option, int index, bool selected)
        {
            View choice;
            if (_radio)
            {
                var button = new RadioButton { AutomationId = $"{_fieldName}__option_{index + 1}", Content = option.Text, GroupName = _fieldName, IsChecked = selected, IsEnabled = _enabled && !_readOnly };
                AutomationProperties.SetIsInAccessibleTree(button, true);
                AutomationProperties.SetName(button, option.Text);
                SemanticProperties.SetDescription(button, option.Text);
                _radioButtons.Add(button);
                button.CheckedChanged += (_, _) =>
                {
                    if (!button.IsChecked || _updatingSelection) return;
                    SelectionChanged?.Invoke();
                };
                choice = button;
            }
            else
            {
                var check = new CheckBox { AutomationId = $"{_fieldName}__option_{index + 1}", IsChecked = selected, IsEnabled = _enabled && !_readOnly };
                AutomationProperties.SetIsInAccessibleTree(check, true);
                AutomationProperties.SetName(check, option.Text);
                SemanticProperties.SetDescription(check, option.Text);
                check.CheckedChanged += (_, _) => { if (!_updatingSelection) NotifySelectionChangedIfChanged(); };
                _checks.Add(check);
                choice = check;
            }
            var optionLabel = new Label { Text = option.Text, VerticalTextAlignment = TextAlignment.Center };
            AutomationProperties.SetName(optionLabel, option.Text);
            SemanticProperties.SetDescription(optionLabel, option.Text);
            var tapOption = new TapGestureRecognizer();
            tapOption.Tapped += (_, _) =>
            {
                if (!choice.IsEnabled) return;
                if (_radio) ((RadioButton)choice).IsChecked = true;
                else ((CheckBox)choice).IsChecked = !((CheckBox)choice).IsChecked;
            };
            optionLabel.GestureRecognizers.Add(tapOption);
            var optionRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 4 };
            Grid.SetColumn(choice, 0);
            Grid.SetColumn(optionLabel, 1);
            optionRow.Children.Add(choice);
            optionRow.Children.Add(optionLabel);
            _layout.Children.Add(optionRow);
        }
        public void SetSelectedValue(string value) => SetValues(value.Length == 0 ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>([value], StringComparer.Ordinal));
        public void SetValues(IReadOnlySet<string> values)
        {
            _updatingSelection = true;
            try
            {
                if (_radio)
                {
                    var selected = _options.FirstOrDefault(option => values.Contains(option.Value))?.Value;
                    for (var index = 0; index < _radioButtons.Count; index++) _radioButtons[index].IsChecked = selected is not null && _options[index].Value.Equals(selected, StringComparison.Ordinal);
                }
                else for (var index = 0; index < _checks.Count; index++) _checks[index].IsChecked = values.Contains(_options[index].Value);
            }
            finally { _updatingSelection = false; }
            _lastNotifiedSelection = SelectionFingerprint();
        }
    }

    private static DatePicker CreateDatePicker(FormField field)
    {
        var picker = new DatePicker { IsEnabled = field.Enabled && !field.ReadOnly };
        if (TryParseDate(field.DateMinimum, out var minimum)) picker.MinimumDate = minimum.Date;
        if (TryParseDate(field.DateMaximum, out var maximum)) picker.MaximumDate = maximum.Date;
        var date = TryParseDate(FieldText(field), out var initial) ? initial.Date : DateTime.Today;
        picker.Date = ClampDate(date, picker.MinimumDate, picker.MaximumDate);
        return picker;
    }

    internal static DateTime ClampDate(DateTime value, DateTime? minimum, DateTime? maximum)
    {
        var date = value.Date;
        if (minimum is { } minimumDate && date < minimumDate.Date) date = minimumDate.Date;
        if (maximum is { } maximumDate && date > maximumDate.Date) date = maximumDate.Date;
        return date;
    }

    private sealed class TimeFieldView : ContentView
    {
        private readonly TimePicker _picker = new();
        private TimeSpan? _minimum;
        private TimeSpan? _maximum;
        private bool _normalizing;
        public event Action? ValueChanged;
        public TimeSpan Value => _picker.Time ?? TimeSpan.Zero;
        public TimeFieldView(FormField field)
        {
            _minimum = TimeSpan.TryParse(field.TimeMinimum, System.Globalization.CultureInfo.InvariantCulture, out var minimum) ? minimum : null;
            _maximum = TimeSpan.TryParse(field.TimeMaximum, System.Globalization.CultureInfo.InvariantCulture, out var maximum) ? maximum : null;
            _picker.IsEnabled = field.Enabled && !field.ReadOnly;
            Content = _picker;
            _picker.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName != TimePicker.TimeProperty.PropertyName || _normalizing) return;
                var normalized = Clamp(Value, _minimum, _maximum);
                if (normalized != Value)
                {
                    _normalizing = true;
                    try { _picker.Time = normalized; }
                    finally { _normalizing = false; }
                }
                ValueChanged?.Invoke();
            };
            SetValue(TimeSpan.TryParse(FieldText(field), System.Globalization.CultureInfo.InvariantCulture, out var initial) ? initial : TimeSpan.Zero);
        }
        public void SetValue(TimeSpan value) => _picker.Time = Clamp(value, _minimum, _maximum);
        public void SetMinimum(TimeSpan? minimum)
        {
            _minimum = minimum;
            SetValue(Value);
        }
        public void SetMaximum(TimeSpan? maximum)
        {
            _maximum = maximum;
            SetValue(Value);
        }
        internal static TimeSpan Clamp(TimeSpan value, TimeSpan? minimum, TimeSpan? maximum)
        {
            if (minimum is not null && value < minimum.Value) return minimum.Value;
            if (maximum is not null && value > maximum.Value) return maximum.Value;
            return value;
        }
    }

    private static bool TryParseDate(string value, out DateTime date) => DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out date);

    private static ImageSource? ResolveImageSource(string source, string certificateValidation = "Strict")
    {
        var bytes = ReadImageBytes(source, certificateValidation);
        return ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));
    }

    private static byte[] ReadImageBytes(string source, string certificateValidation = "Strict")
    {
        const int maximumImageBytes = 32 * 1024 * 1024;
        var value = (source ?? string.Empty).Trim();
        if (value.Length == 0) throw new InvalidOperationException("UIForm image source is empty.");
        if (value.Length > 4096) throw new InvalidOperationException("UIForm image source exceeds 4096 characters.");
        if (value.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            var comma = value.IndexOf(',');
            if (comma <= 0 || !value[..comma].Contains(";base64", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("UIForm image supports base64 data:image URLs.");
            var encoded = value[(comma + 1)..];
            var padding = encoded.EndsWith("==", StringComparison.Ordinal) ? 2 : encoded.EndsWith("=", StringComparison.Ordinal) ? 1 : 0;
            if (encoded.Length > ((maximumImageBytes + 2L) / 3L) * 4L || encoded.Length / 4L * 3L - padding > maximumImageBytes)
                throw new InvalidOperationException("UIForm image must contain between 1 byte and 32 MiB.");
            var data = Convert.FromBase64String(encoded);
            ValidateImageSize(data.LongLength);
            return data;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            using var http = CreateImageHttpClient(certificateValidation);
            try
            {
                using var response = http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is > maximumImageBytes)
                    throw new InvalidOperationException("UIForm image must contain between 1 byte and 32 MiB.");
                using var input = response.Content.ReadAsStream();
                using var output = new MemoryStream();
                var buffer = new byte[81920];
                while (true)
                {
                    var read = input.Read(buffer, 0, Math.Min(buffer.Length, maximumImageBytes + 1 - (int)output.Length));
                    if (read == 0) break;
                    if (output.Length + read > maximumImageBytes)
                        throw new InvalidOperationException("UIForm image must contain between 1 byte and 32 MiB.");
                    output.Write(buffer, 0, read);
                }
                ValidateImageSize(output.Length);
                return output.ToArray();
            }
            catch (HttpRequestException ex) { throw new InvalidOperationException("TLS/HTTP image request failed: " + ex.Message, ex); }
        }

        var path = ResolveImagePath(value);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("UIForm image asset was not found.", path);
        EnsureNoLinkedImagePathSegment(Path.GetPathRoot(path)!, path);
        ValidateImageSize(info.Length);
        return File.ReadAllBytes(path);
    }

    private static HttpClient CreateImageHttpClient(string certificateValidation)
    {
        var mode = string.IsNullOrWhiteSpace(certificateValidation) ? "Strict" : certificateValidation.Trim();
        if (!(mode.Equals("Strict", StringComparison.OrdinalIgnoreCase) || mode.Equals("AllowSelfSigned", StringComparison.OrdinalIgnoreCase) || mode.Equals("Insecure", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Image certificate validation must be Strict, AllowSelfSigned, or Insecure.");
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate | System.Net.DecompressionMethods.Brotli,
            ServerCertificateCustomValidationCallback = (_, _, chain, errors) =>
            {
                if (errors == System.Net.Security.SslPolicyErrors.None) return true;
                if (mode.Equals("Insecure", StringComparison.OrdinalIgnoreCase)) return true;
                if (!mode.Equals("AllowSelfSigned", StringComparison.OrdinalIgnoreCase) ||
                    (errors & (System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch | System.Net.Security.SslPolicyErrors.RemoteCertificateNotAvailable)) != 0) return false;
                var statuses = chain?.ChainStatus ?? [];
                return statuses.Length > 0 && statuses.All(status => status.Status is
                    System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.UntrustedRoot or
                    System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.PartialChain or
                    System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.NoError);
            }
        };
        return new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(15) };
    }

    private static string ResolveImagePath(string source)
    {
        if (Path.IsPathRooted(source))
        {
            var rootedPath = Path.GetFullPath(source);
            EnsureNoLinkedImagePathSegment(Path.GetPathRoot(rootedPath)!, rootedPath);
            return rootedPath;
        }
        if (source.Contains("..", StringComparison.Ordinal)) throw new InvalidOperationException("UIForm image relative path may not contain '..'.");
        var normalized = source.Replace('/', Path.DirectorySeparatorChar);
        var appRoot = Path.GetFullPath(AppContext.BaseDirectory);
        var appCandidate = Path.GetFullPath(Path.Combine(appRoot, normalized));
        if (File.Exists(appCandidate))
        {
            EnsureNoLinkedImagePathSegment(appRoot, appCandidate);
            return appCandidate;
        }

        var workingRoot = Path.GetFullPath(Environment.CurrentDirectory);
        var workingCandidate = Path.GetFullPath(Path.Combine(workingRoot, normalized));
        EnsureNoLinkedImagePathSegment(workingRoot, workingCandidate);
        return workingCandidate;
    }

    private static void EnsureNoLinkedImagePathSegment(string rootPath, string path)
    {
        var root = Path.GetFullPath(rootPath);
        var full = Path.GetFullPath(path);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var rootWithSeparator = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootWithSeparator, comparison))
            throw new InvalidOperationException("UIForm image path escapes its allowed root.");
        var current = root;
        foreach (var segment in Path.GetRelativePath(root, full).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo? info = Directory.Exists(current) ? new DirectoryInfo(current) : File.Exists(current) ? new FileInfo(current) : null;
            if (info is not null && (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0))
                throw new InvalidOperationException("UIForm image paths may not traverse symbolic links or reparse points.");
        }
    }

    private static void ValidateImageSize(long length)
    {
        if (length <= 0 || length > 32L * 1024 * 1024)
            throw new InvalidOperationException("UIForm image must contain between 1 byte and 32 MiB.");
    }

    private sealed class DateTimePickerView : VerticalStackLayout
    {
        private readonly DatePicker _date = new() { AutomationId = "DatePicker" };
        private readonly TimePicker _time = new() { AutomationId = "TimePicker" };
        private DateTime? _minimum;
        private DateTime? _maximum;
        private bool _normalizing;
        public event Action? ValueChanged;
        public DateTime Value => ((_date.Date ?? DateTime.Today).Date + ((TimeSpan?)_time.Time ?? TimeSpan.Zero));
        public DateTimePickerView(FormField field)
        {
            var parsed = DateTime.TryParse(FieldText(field), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var dateTime) ? dateTime : DateTime.Now;
            _minimum = TryParseDate(field.DateTimeMinimum, out var minimumDate) ? minimumDate : null;
            _maximum = TryParseDate(field.DateTimeMaximum, out var maximumDate) ? maximumDate : null;
            if (_minimum is not null) _date.MinimumDate = _minimum.Value.Date;
            if (_maximum is not null) _date.MaximumDate = _maximum.Value.Date;
            _date.IsEnabled = field.Enabled && !field.ReadOnly;
            _time.IsEnabled = field.Enabled && !field.ReadOnly;
            Children.Add(_date);
            Children.Add(_time);
            _date.DateSelected += (_, _) =>
            {
                if (_normalizing) return;
                Normalize();
                ValueChanged?.Invoke();
            };
            _time.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName != TimePicker.TimeProperty.PropertyName || _normalizing) return;
                Normalize();
                ValueChanged?.Invoke();
            };
            SetValue(parsed);
        }
        public void SetValue(DateTime value)
        {
            Apply(Clamp(value, _minimum, _maximum));
        }
        public void SetMinimum(DateTime? minimum)
        {
            _minimum = minimum;
            if (_minimum is not null) _date.MinimumDate = _minimum.Value.Date;
            else _date.MinimumDate = DateTime.MinValue;
            SetValue(Value);
        }
        public void SetMaximum(DateTime? maximum)
        {
            _maximum = maximum;
            if (_maximum is not null) _date.MaximumDate = _maximum.Value.Date;
            else _date.MaximumDate = DateTime.MaxValue;
            SetValue(Value);
        }
        private void Normalize()
        {
            if (_normalizing) return;
            var value = Value;
            var clamped = Clamp(value, _minimum, _maximum);
            if (clamped == value) return;
            Apply(clamped);
        }
        private void Apply(DateTime value)
        {
            try
            {
                _normalizing = true;
                _date.Date = value.Date;
                _time.Time = value.TimeOfDay;
            }
            finally { _normalizing = false; }
        }
        internal static DateTime Clamp(DateTime value, DateTime? minimum, DateTime? maximum)
        {
            if (minimum is not null && value < minimum.Value) return minimum.Value;
            if (maximum is not null && value > maximum.Value) return maximum.Value;
            return value;
        }
    }

    private sealed class WeekFieldView : HorizontalStackLayout
    {
        private readonly Entry _year = new() { Keyboard = Keyboard.Numeric, MaxLength = 4, WidthRequest = 88 };
        private readonly Entry _week = new() { Keyboard = Keyboard.Numeric, MaxLength = 2, WidthRequest = 64 };
        private bool _restoring;
        private bool _enabled;
        private bool _readOnly;
        public event Action? ValueChanged;
        public string Value => TryParse(_year.Text, _week.Text, out var year, out var week)
            ? $"{year:0000}-W{week:00}"
            : string.Empty;
        public WeekFieldView(FormField field)
        {
            Spacing = 8;
            var accessibleName = field.AccessibleName.Length > 0 ? field.AccessibleName : field.Label;
            _year.Placeholder = "Year";
            _year.AutomationId = field.Name + "__year";
            AutomationProperties.SetName(_year, accessibleName.Length > 0 ? accessibleName + " year" : "Year");
            _week.Placeholder = "Week";
            _week.AutomationId = field.Name + "__week";
            AutomationProperties.SetName(_week, accessibleName.Length > 0 ? accessibleName + " week" : "Week");
            _enabled = field.Enabled;
            _readOnly = field.ReadOnly;
            Children.Add(_year);
            Children.Add(new Label { Text = "-W", VerticalTextAlignment = TextAlignment.Center });
            Children.Add(_week);
            _year.TextChanged += (_, _) => Changed();
            _week.TextChanged += (_, _) => Changed();
            ApplyEnabled();
            var today = DateTime.Today;
            _year.Text = System.Globalization.ISOWeek.GetYear(today).ToString("0000", System.Globalization.CultureInfo.InvariantCulture);
            _week.Text = System.Globalization.ISOWeek.GetWeekOfYear(today).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
            SetValue(FieldText(field));
        }
        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            ApplyEnabled();
        }
        public void SetReadOnly(bool readOnly)
        {
            _readOnly = readOnly;
            ApplyEnabled();
        }
        private void ApplyEnabled()
        {
            _year.IsEnabled = _week.IsEnabled = _enabled && !_readOnly;
            _year.IsReadOnly = _week.IsReadOnly = _readOnly;
        }
        public void SetValue(string value)
        {
            var parts = value.Split('-');
            var weekText = parts.Length == 2 ? parts[1] : string.Empty;
            if (parts.Length == 2 && weekText.StartsWith("W", StringComparison.OrdinalIgnoreCase)) weekText = weekText[1..];
            if (!TryParse(parts.ElementAtOrDefault(0), weekText, out var year, out var week)) return;
            try
            {
                _restoring = true;
                _year.Text = year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture);
                _week.Text = week.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
            }
            finally { _restoring = false; }
        }
        private void Changed()
        {
            if (!_restoring && Value.Length > 0) ValueChanged?.Invoke();
        }
        private static bool TryParse(string? yearText, string? weekText, out int year, out int week)
        {
            year = week = 0;
            return int.TryParse(yearText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out year) &&
                year is >= 1 and <= 9999 &&
                int.TryParse(weekText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out week) &&
                week >= 1 && week <= System.Globalization.ISOWeek.GetWeeksInYear(year);
        }
    }

    private sealed record FormRequest(string InstanceId, string Title, FormField[] Fields, FormButton[] Buttons, FormGrid[] Grids,
        int GridColumns, double Width, double Height, bool Resizable, bool Centered, int Top, int Left, int Right, int Bottom, bool ShowDefaultButtons, string Background,
        FormTab[] Tabs, string ActiveTab, string TabPlacement, bool ShowValidationErrors, bool ValidationSummary, bool FocusFirstError, bool AnnounceValidationErrors, string InitialFocus, string OnRightClickHandler);
    private sealed record FormTab(string Name, string Label, string Background, string FontColor, string Font, double FontSize, bool Bold,
        string SelectedBackground, string SelectedFontColor, string SelectedFont, double SelectedFontSize, bool SelectedBold);
    private sealed record FormOption(string Text, string Value);
    private sealed record FormField(int RenderIndex, string Name, string Id, string ParentId, string Label, string Type, JsonElement Value, string[] Values, bool Visible, bool Enabled, bool OwnEnabled, FormOption[] Options, string Placeholder, bool Password, bool ReadOnly, bool Required, string RegexPattern, long? MinLength, long? MaxLength, bool MultiSelect, int Row, int Column, int ColumnSpan, int RowSpan, int SiblingIndex, FormOption[] ListColumns, string[] ListRows, int[] SelectedIndexes, bool Sortable, bool FilterEnabled, string IconName, string IconAccessibleName, bool IconAccessibilityHidden, string ImageSource, string ImageAltText, string ImageCertificateValidation, string[] CarouselSources, int CarouselIndex, bool CarouselLoop, int CarouselAutoAdvance, string WebViewSource, string WebViewHtml, string WebViewUserAgent, string WebViewBackground, string MediaSource, bool MediaAutoPlay, bool MediaLoop, bool MediaMuted, string OnPlayHandler, string OnPauseHandler, string OnEndedHandler, string OnErrorHandler, string MonthMinimum, string MonthMaximum, double ProgressValue, bool ProgressIndeterminate, bool ActivityRunning, double RangeValue, double RangeMinimum, double RangeMaximum, double RangeStep, string DateMinimum, string DateMaximum, string TimeMinimum, string TimeMaximum, string DateTimeMinimum, string DateTimeMaximum, string Accept, long MaxFileBytes, bool Multiple, bool HasChangeHandler, bool HasClickHandler, bool HasDoubleClickHandler, bool HasRightClickHandler, bool HasFocusHandler, bool HasBlurHandler, bool HasKeyDownHandler, bool HasKeyUpHandler, string Font, double FontSize, double Width, double Height, double CornerRadius, double Padding, string Background, string Tooltip, string AccessibleName, string AccessibleLive, string AccessibleDescription, string AccessibleHelpText, bool AccessibilityHidden, bool Focusable, bool IsTabStop, int TabIndex, string AccessKey, bool HasSearchHandler, int SearchMinimumCharacters, string DataSourceUrl, bool RemoteSearch, string SearchParameter, string ValueParameter, string ValueMember, string LabelMember, int RemoteSearchMaxResults, string TabName);
    private sealed record FormButton(int RenderIndex, string Name, string Id, string ParentId, string Label, string Result, bool Visible, bool OwnVisible, bool Enabled, bool OwnEnabled, int Row, int Column, int ColumnSpan, int RowSpan, int SiblingIndex, bool HasClickHandler, bool HasDoubleClickHandler, bool HasRightClickHandler, bool HasFocusHandler, bool HasBlurHandler, bool HasKeyDownHandler, bool HasKeyUpHandler, string Font, double FontSize, double Width, double Height, double CornerRadius, bool Focusable, bool IsTabStop, bool AccessibilityHidden, int TabIndex, string HotKey, string AccessibleName, string AccessibleDescription, string AccessibleHelpText, string AccessKey, string TabName);
    private sealed record FormGrid(string Name, string Id, string ParentId, int Columns, bool Enabled, bool OwnEnabled, bool Visible, bool OwnVisible, int Row, int Column, int ColumnSpan, int RowSpan, int SiblingIndex, string Font, double FontSize, double Width, double Height, string Background, double Padding, string TabName);
}
}
""";
}

