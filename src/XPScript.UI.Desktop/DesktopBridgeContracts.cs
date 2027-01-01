using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;

namespace XPScript.UI.Desktop;

public sealed record DesktopFormField(
    string Name,
    string Label,
    string Type,
    bool Required,
    string? Value,
    int? MinLength,
    int? MaxLength,
    decimal? Minimum,
    decimal? Maximum,
    IReadOnlyList<DesktopFormOption> Options)
{
    public string Id { get; init; } = string.Empty;
    public string ParentId { get; init; } = string.Empty;
    public int LayoutRow { get; init; }
    public int LayoutColumn { get; init; }
    public int ColumnSpan { get; init; } = 1;
    public int RowSpan { get; init; } = 1;
    public int SiblingIndex { get; init; }
    public int ComponentOrder { get; init; }
    public string RegionId { get; init; } = string.Empty;
    public string RefreshTargetRegion { get; init; } = string.Empty;
    public string RefreshHandler { get; init; } = string.Empty;
    public string OnChangeHandler { get; init; } = string.Empty;
    public bool ChangeCallback { get; init; }
    public IReadOnlyList<string> Values { get; init; } = Array.Empty<string>();
    public string OnSearchHandler { get; init; } = string.Empty;
    public string OnClick { get; init; } = string.Empty;
    public string OnDoubleClick { get; init; } = string.Empty;
    public string OnRightClick { get; init; } = string.Empty;
    public string OnFocus { get; init; } = string.Empty;
    public string OnBlur { get; init; } = string.Empty;
    public string OnKeyDown { get; init; } = string.Empty;
    public string OnKeyUp { get; init; } = string.Empty;
    public string OnPlay { get; init; } = string.Empty;
    public string OnPause { get; init; } = string.Empty;
    public string OnEnded { get; init; } = string.Empty;
    public string OnError { get; init; } = string.Empty;
    public bool Visible { get; init; } = true;
    public bool Enabled { get; init; } = true;
    public bool ReadOnly { get; init; }
    public double CornerRadius { get; init; }
    public double Padding { get; init; }
    public string Background { get; init; } = string.Empty;
    public double? Width { get; init; }
    public double? Height { get; init; }
    public string Font { get; init; } = string.Empty;
    public double? FontSize { get; init; }
    public string Placeholder { get; init; } = string.Empty;
    public string Tooltip { get; init; } = string.Empty;
    public string Accept { get; init; } = string.Empty;
    public long MaxFileBytes { get; init; } = 8L * 1024 * 1024;
    public bool Multiple { get; init; }
    public bool Password { get; init; }
    public IReadOnlyList<string> ListViewColumns { get; init; } = Array.Empty<string>();
    public IReadOnlyList<JsonElement> ListViewRows { get; init; } = Array.Empty<JsonElement>();
    public bool MultiSelect { get; init; }
    public string TabName { get; init; } = string.Empty;
    public string GridName { get; init; } = string.Empty;
    public string RegexPattern { get; init; } = string.Empty;
    public string DateMinimum { get; init; } = string.Empty;
    public string DateMaximum { get; init; } = string.Empty;
    public string TimeMinimum { get; init; } = string.Empty;
    public string TimeMaximum { get; init; } = string.Empty;
    public string DateTimeMinimum { get; init; } = string.Empty;
    public string DateTimeMaximum { get; init; } = string.Empty;
    public string MonthMinimum { get; init; } = string.Empty;
    public string MonthMaximum { get; init; } = string.Empty;
    public string ImageSource { get; init; } = string.Empty;
    public string ImageAltText { get; init; } = string.Empty;
    public string ImageCertificateValidation { get; init; } = "Strict";
    public string Source { get; init; } = string.Empty;
    public string Icon { get; init; } = string.Empty;
    public bool IsDisplayOnly { get; init; }
    public string WebViewSource { get; init; } = "about:blank";
    public string WebViewHtml { get; init; } = string.Empty;
    public string WebViewUserAgent { get; init; } = string.Empty;
    public string WebViewBackground { get; init; } = string.Empty;
    public IReadOnlyList<string> CarouselSources { get; init; } = Array.Empty<string>();
    public int CarouselIndex { get; init; }
    public bool CarouselLoop { get; init; }
    public int? CarouselAutoAdvance { get; init; }
    public string AccessibleName { get; init; } = string.Empty;
    public string AccessibleDescription { get; init; } = string.Empty;
    public string AccessibleHelpText { get; init; } = string.Empty;
    public string AccessibleLive { get; init; } = "Off";
    public bool AccessibilityHidden { get; init; }
    public bool Focusable { get; init; } = true;
    public bool IsTabStop { get; init; } = true;
    public int? TabIndex { get; init; }
    public string AccessKey { get; init; } = string.Empty;
    public string HotKey { get; init; } = string.Empty;
    public string ValidationError { get; init; } = string.Empty;
    public string SchemaValidationError { get; init; } = string.Empty;
    public double? Step { get; init; }
    public double? ProgressValue { get; init; }
    // These fields are omitted/null for non-progress controls because the shared
    // bridge serializes them as nullable values. Keep the contract nullable so
    // desktop deserialization accepts the same payload emitted by the compiler.
    public bool? ProgressIndeterminate { get; init; }
    public bool? ActivityRunning { get; init; }
}

public sealed record DesktopFormOption(string Tag, string Value);

public sealed record DesktopFormButton(
    string Name,
    string Label,
    string Style,
    int LayoutRow,
    int LayoutColumn,
    int ColumnSpan,
    int RowSpan,
    bool Visible,
    bool Enabled)
{
    public int? TabIndex { get; init; }
    public string HotKey { get; init; } = string.Empty;
    public string Result { get; init; } = string.Empty;
    public string Id { get; init; } = string.Empty;
    public string ParentId { get; init; } = string.Empty;
    public int SiblingIndex { get; init; }
    public int ComponentOrder { get; init; }
    public string OnClick { get; init; } = string.Empty;
    public string OnDoubleClick { get; init; } = string.Empty;
    public string OnRightClick { get; init; } = string.Empty;
    public string OnFocus { get; init; } = string.Empty;
    public string OnBlur { get; init; } = string.Empty;
    public string OnKeyDown { get; init; } = string.Empty;
    public string OnKeyUp { get; init; } = string.Empty;
    public double CornerRadius { get; init; }
    public double? Width { get; init; }
    public double? Height { get; init; }
    public string Font { get; init; } = string.Empty;
    public double? FontSize { get; init; }
}

public sealed record DesktopFormTab(string Name, string Label, string Background = "", string FontColor = "", string Font = "", double FontSize = 16, bool Bold = false, string SelectedBackground = "", string SelectedFontColor = "", string SelectedFont = "", double SelectedFontSize = 16, bool SelectedBold = false);
public sealed record DesktopFormGrid(string Name, int Columns, string TabName)
{
    public string Id { get; init; } = string.Empty;
    public string ParentId { get; init; } = string.Empty;
    public int LayoutRow { get; init; }
    public int LayoutColumn { get; init; }
    public int ColumnSpan { get; init; } = 1;
    public int RowSpan { get; init; } = 1;
    public int SiblingIndex { get; init; }
    public bool Enabled { get; init; } = true;
    public bool Visible { get; init; } = true;
    public double? Width { get; init; }
    public double? Height { get; init; }
    public string Font { get; init; } = string.Empty;
    public double? FontSize { get; init; }
}

public sealed record DesktopFormRequest(
    string Title,
    int? Width,
    int? Height,
    bool Resizable,
    IReadOnlyList<DesktopFormField> Fields)
{
    public int Top { get; init; } = -1;
    public int Left { get; init; } = -1;
    public int Right { get; init; } = -1;
    public int Bottom { get; init; } = -1;
    public bool Center { get; init; }
    public string Theme { get; init; } = "System";
    public string Background { get; init; } = string.Empty;
    public string BootText { get; init; } = string.Empty;
    public string BootImage { get; init; } = string.Empty;
    public string OnRightClick { get; init; } = string.Empty;
    public bool ShowValidationErrors { get; init; } = true;
    public bool HasValidationSchema { get; init; }
    public bool ShowDefaultButtons { get; init; } = true;
    public double? DefaultButtonCornerRadius { get; init; }
    public int GridColumns { get; init; } = 1;
    public IReadOnlyList<DesktopFormButton> Buttons { get; init; } = Array.Empty<DesktopFormButton>();
    public IReadOnlyList<DesktopFormTab> Tabs { get; init; } = Array.Empty<DesktopFormTab>();
    public IReadOnlyList<DesktopFormGrid> Grids { get; init; } = Array.Empty<DesktopFormGrid>();
    public string ActiveTab { get; init; } = string.Empty;
    public string TabPlacement { get; init; } = "Top";
    public string ApplicationTitle { get; init; } = string.Empty;
    public string ApplicationIcon { get; init; } = string.Empty;
    public string InstanceId { get; init; } = string.Empty;
    public string InitialFocus { get; init; } = string.Empty;
    public bool ValidationSummary { get; init; } = true;
    public bool FocusFirstError { get; init; } = true;
    public bool AnnounceValidationErrors { get; init; } = true;
    public string Announcement { get; init; } = string.Empty;
    public string AnnouncementPriority { get; init; } = "Polite";
}

public sealed record DesktopFormResult(
    string Result,
    IReadOnlyDictionary<string, JsonElement> Values);

public static class XpsUIDesktopRuntimeBridge
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static bool IsSupportedPlatform() =>
        OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    public static DesktopFormRequest ParseRequest(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var request = JsonSerializer.Deserialize<DesktopFormRequest>(json, JsonOptions)
            ?? throw new InvalidOperationException("Desktop UIForm request is empty.");

        DesktopAccessibilityHost.ConfigureDefaultButtons(request.InstanceId, request.ShowDefaultButtons);

        var fields = request.Fields.Select(field => field.Type switch
        {
            "Separator" => field with
            {
                Type = "RadioGroup",
                Label = "────────────────────────────────────────",
                Required = false,
                ReadOnly = true,
                Options = Array.Empty<DesktopFormOption>()
            },
            "Spacer" => field with
            {
                Type = "RadioGroup",
                Label = string.Empty,
                Required = false,
                ReadOnly = true,
                Options = Array.Empty<DesktopFormOption>()
            },
            "Image" => field with
            {
                Type = "WebView",
                Label = string.Empty,
                Required = false,
                ReadOnly = true,
                WebViewSource = "about:blank",
                WebViewHtml = "<html><body style=\"margin:0;display:flex;align-items:center;justify-content:center;background:transparent\"><img src=\"" + System.Net.WebUtility.HtmlEncode(DesktopImageHost.ToWebSource(field.ImageSource, field.ImageCertificateValidation)) + "\" alt=\"" + System.Net.WebUtility.HtmlEncode(field.ImageAltText) + "\" style=\"max-width:100%;max-height:100%;object-fit:contain\"></body></html>"
            },
            "Carousel" => field with
            {
                Type = "WebView",
                Label = string.Empty,
                Required = false,
                ReadOnly = true,
                WebViewSource = "about:blank",
                WebViewHtml = CreateCarouselHtml(field)
            },
            _ => field
        }).ToArray();

        return request with { Fields = fields };
    }

    private static string CreateCarouselHtml(DesktopFormField field)
    {
        var sources = field.CarouselSources.Count == 0
            ? "<div style=\"padding:1rem\">No carousel items</div>"
            : string.Join("", field.CarouselSources.Select((source, index) =>
                "<img class=\"slide\" src=\"" + System.Net.WebUtility.HtmlEncode(DesktopImageHost.ToWebSource(source, "Strict")) + "\" style=\"display:" + (index == field.CarouselIndex ? "block" : "none") + ";max-width:100%;max-height:100%;object-fit:contain\" alt=\"" + System.Net.WebUtility.HtmlEncode(field.Label.Length > 0 ? field.Label : field.Name) + "\">"));
        var interval = field.CarouselAutoAdvance is int milliseconds && milliseconds > 0 ? milliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture) : "0";
        var loop = field.CarouselLoop ? "true" : "false";
        var fieldName = System.Text.Json.JsonSerializer.Serialize(field.Name);
        var eventScript = field.OnChangeHandler.Length == 0 ? string.Empty : "window.invokeCSharpAction(JSON.stringify({kind:'xps-carousel',field:" + fieldName + ",index:i}));";
        return "<html><body style=\"margin:0;display:flex;align-items:center;justify-content:center;background:transparent\"><div id=\"carousel\" style=\"width:100%;height:100%;text-align:center\">" + sources + "<button onclick=\"move(-1)\">‹</button><button onclick=\"move(1)\">›</button></div><script>let i=" + field.CarouselIndex + ", slides=[...document.querySelectorAll('.slide')], loop=" + loop + ";function move(d){if(!slides.length)return;let n=i+d;if(n<0)n=loop?slides.length-1:0;if(n>=slides.length)n=loop?0:slides.length-1;if(n===i)return;slides[i].style.display='none';i=n;slides[i].style.display='block';" + eventScript + "}let ms=" + interval + ";if(ms>0)setInterval(()=>move(1),ms);</script></body></html>";
    }

    internal static void ApplyTheme(string theme)
    {
        if (!IsSupportedPlatform()) return;

        var variant = theme.Trim().ToLowerInvariant() switch
        {
            "" or "system" => ThemeVariant.Default,
            "light" => ThemeVariant.Light,
            "dark" => ThemeVariant.Dark,
            _ => throw new InvalidOperationException("Desktop UIForm theme must be System, Light, or Dark.")
        };

        DesktopApplicationHost.EnsureStarted();
        Dispatcher.UIThread.Invoke(() =>
        {
            if (Application.Current is not null)
                Application.Current.RequestedThemeVariant = variant;
        });
    }

    public static string SerializeResult(DesktopFormResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return JsonSerializer.Serialize(result, JsonOptions);
    }
}
