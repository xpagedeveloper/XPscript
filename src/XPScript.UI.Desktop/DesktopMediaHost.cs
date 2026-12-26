using Avalonia.Controls;

namespace XPScript.UI.Desktop;

internal static class DesktopMediaHost
{
    internal static bool TryReadCarouselEvent(string? body, string expectedFieldName, int slideCount, out int selectedIndex)
    {
        selectedIndex = -1;
        if (string.IsNullOrWhiteSpace(body) || slideCount < 1) return false;
        try
        {
            using var message = System.Text.Json.JsonDocument.Parse(body);
            var root = message.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object ||
                !root.TryGetProperty("kind", out var kind) || kind.ValueKind != System.Text.Json.JsonValueKind.String || kind.GetString() != "xps-carousel" ||
                !root.TryGetProperty("field", out var fieldName) || fieldName.ValueKind != System.Text.Json.JsonValueKind.String || fieldName.GetString() != expectedFieldName ||
                !root.TryGetProperty("index", out var index) || !index.TryGetInt32(out selectedIndex) ||
                selectedIndex < 0 || selectedIndex >= slideCount) return false;
            return true;
        }
        catch (System.Text.Json.JsonException) { return false; }
    }

    internal static bool TryReadEvent(string? body, string expectedFieldName, out string eventName, out string eventValue)
    {
        eventName = string.Empty;
        eventValue = string.Empty;
        if (string.IsNullOrWhiteSpace(body)) return false;
        try
        {
            using var message = System.Text.Json.JsonDocument.Parse(body);
            var root = message.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object ||
                !root.TryGetProperty("kind", out var kind) || kind.ValueKind != System.Text.Json.JsonValueKind.String || kind.GetString() != "xps-media" ||
                !root.TryGetProperty("field", out var fieldName) || fieldName.ValueKind != System.Text.Json.JsonValueKind.String || fieldName.GetString() != expectedFieldName ||
                !root.TryGetProperty("event", out var eventType) || eventType.ValueKind != System.Text.Json.JsonValueKind.String ||
                !root.TryGetProperty("value", out var value)) return false;
            eventName = eventType.GetString() ?? string.Empty;
            if (eventName is not ("play" or "pause" or "ended" or "error")) return false;
            eventValue = value.GetRawText();
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    internal static string BuildHtmlWithSource(string type, string webSource, string label, string fieldName)
    {
        var tag = type.Equals("Video", StringComparison.OrdinalIgnoreCase) ? "video" : "audio";
        var encodedSource = System.Net.WebUtility.HtmlEncode(webSource);
        var encodedLabel = System.Net.WebUtility.HtmlEncode(label.Length > 0 ? label : fieldName);
        var encodedName = System.Text.Json.JsonSerializer.Serialize(fieldName);
        return $"<html><body style=\"margin:0;background:transparent;display:flex;align-items:center;justify-content:center\"><{tag} controls playsinline preload=\"metadata\" aria-label=\"{encodedLabel}\" style=\"max-width:100%;width:100%;max-height:100%;\" src=\"{encodedSource}\"></{tag}><script>(()=>{{const media=document.querySelector('{tag}');const field={encodedName};for(const type of ['play','pause','ended','error'])media.addEventListener(type,()=>{{const duration=Number.isFinite(media.duration)?Math.round(media.duration*1000):null;const value=type==='error'?{{message:media.error?.message||'Media playback error.',position:Math.round(media.currentTime*1000),duration,isPlaying:!media.paused}}:{{position:Math.round(media.currentTime*1000),duration,isPlaying:!media.paused}};window.invokeCSharpAction(JSON.stringify({{kind:'xps-media',field,event:type,value}}));}});}})();</script></body></html>";
    }

    internal static NativeWebView Create(string instanceId, DesktopFormField field)
    {
        var source = ResolveMediaSource(field.Source);
        var html = BuildHtmlWithSource(field.Type, source, field.Label, field.Name);
        return DesktopWebViewHost.Create(instanceId, field.Name, "about:blank", html, string.Empty, string.Empty);
    }

    private static string ResolveMediaSource(string source)
    {
        var value = (source ?? string.Empty).Trim();
        if (value.Length == 0) throw new InvalidOperationException("UIForm media source is empty.");
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https") return uri.AbsoluteUri;
        if (Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Scheme == "data" &&
            (uri.AbsolutePath.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) || uri.AbsolutePath.StartsWith("video/", StringComparison.OrdinalIgnoreCase))) return value;
        var path = value.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) ? value : value;
        if (!Path.IsPathRooted(path))
        {
            if (path.Contains("..", StringComparison.Ordinal)) throw new InvalidOperationException("UIForm media relative path may not contain '..'.");
            path = Path.Combine(AppContext.BaseDirectory, path.Replace('/', Path.DirectorySeparatorChar));
        }
        path = Path.GetFullPath(path);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("UIForm media asset was not found.", path);
        if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("UIForm media assets may not resolve through symbolic links or reparse points.");
        return new Uri(path).AbsoluteUri;
    }
}
