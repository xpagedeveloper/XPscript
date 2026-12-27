using System.Net.Http;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace XPScript.UI.Desktop;

internal static class DesktopImageHost
{
    private const int MaximumImageBytes = 32 * 1024 * 1024;
    private static HttpClient CreateHttpClient(string certificateValidation)
    {
        var mode = string.IsNullOrWhiteSpace(certificateValidation) ? "Strict" : certificateValidation.Trim();
        if (!(mode.Equals("Strict", StringComparison.OrdinalIgnoreCase) || mode.Equals("AllowSelfSigned", StringComparison.OrdinalIgnoreCase) || mode.Equals("Insecure", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Image certificate validation must be Strict, AllowSelfSigned, or Insecure.");
        string tlsError = string.Empty;
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip |
                                     System.Net.DecompressionMethods.Deflate |
                                     System.Net.DecompressionMethods.Brotli,
            ServerCertificateCustomValidationCallback = (request, certificate, chain, errors) =>
            {
                if (errors == System.Net.Security.SslPolicyErrors.None) return true;
                var details = new List<string>();
                if ((errors & System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch) != 0) details.Add("certificate hostname mismatch");
                if ((errors & System.Net.Security.SslPolicyErrors.RemoteCertificateNotAvailable) != 0) details.Add("server certificate missing");
                var statuses = chain?.ChainStatus ?? [];
                foreach (var status in statuses) details.Add(status.StatusInformation.Trim().Length > 0 ? status.StatusInformation.Trim() : status.Status.ToString());
                tlsError = details.Count > 0 ? string.Join("; ", details) : "certificate is not trusted";
                if (mode.Equals("Insecure", StringComparison.OrdinalIgnoreCase)) return true;
                if (mode.Equals("AllowSelfSigned", StringComparison.OrdinalIgnoreCase))
                    return (errors & (System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch | System.Net.Security.SslPolicyErrors.RemoteCertificateNotAvailable)) == 0 &&
                           statuses.Length > 0 && statuses.All(x => x.Status is System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.UntrustedRoot or System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.PartialChain or System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.NoError);
                return false;
            }
        };
        var client = new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(15) };
        return client;
    }

    public static Control Create(string source, string altText)
    {
        try
        {
            var bytes = ReadImageBytes(source);
            using var stream = new MemoryStream(bytes, writable: false);
            var bitmap = new Bitmap(stream);
            var image = new Image
            {
                Source = bitmap,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                MaxHeight = 720
            };
            image.DetachedFromVisualTree += (_, _) => bitmap.Dispose();
            if (!string.IsNullOrWhiteSpace(altText)) AutomationProperties.SetName(image, altText);
            return image;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidOperationException or FormatException or ArgumentException or NotSupportedException)
        {
            var accessibleName = string.IsNullOrWhiteSpace(altText) ? "Image unavailable." : altText + " (image unavailable)";
            var placeholder = new Border
            {
                MinHeight = 96,
                Padding = new Thickness(12),
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = accessibleName,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                }
            };
            AutomationProperties.SetName(placeholder, accessibleName);
            return placeholder;
        }
    }

    public static string ToWebSource(string source, string certificateValidation = "Strict")
    {
        var value = (source ?? string.Empty).Trim();
        if (value.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            _ = ReadImageBytes(value);
            return value;
        }
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            using var http = CreateHttpClient(certificateValidation);
            try
            {
                var remoteBytes = ReadBoundedResponse(http, uri);
                var remoteMime = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() switch
                {
                    ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp", ".bmp" => "image/bmp", ".svg" => "image/svg+xml", _ => "application/octet-stream"
                };
                return "data:" + remoteMime + ";base64," + Convert.ToBase64String(remoteBytes);
            }
            catch (HttpRequestException ex) { throw new InvalidOperationException("TLS/HTTP image request failed: " + ex.Message, ex); }
        }

        var path = ResolveLocalPath(value);
        var bytes = ReadImageBytes(path);
        var mime = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            ".svg" => "image/svg+xml",
            _ => "application/octet-stream"
        };
        return "data:" + mime + ";base64," + Convert.ToBase64String(bytes);
    }

    private static byte[] ReadImageBytes(string source)
    {
        var value = (source ?? string.Empty).Trim();
        if (value.Length == 0) throw new InvalidOperationException("UIForm image source is empty.");

        if (value.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            var comma = value.IndexOf(',');
            if (comma <= 0 || !value[..comma].Contains(";base64", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("UIForm desktop Image supports base64 data:image URLs.");
            var encoded = value[(comma + 1)..];
            var maximumEncodedLength = ((MaximumImageBytes + 2L) / 3L) * 4L;
            var padding = encoded.EndsWith("==", StringComparison.Ordinal) ? 2 : encoded.EndsWith("=", StringComparison.Ordinal) ? 1 : 0;
            if (encoded.Length > maximumEncodedLength || encoded.Length / 4L * 3L - padding > MaximumImageBytes)
                throw new InvalidOperationException("UIForm image must contain between 1 byte and 32 MiB.");
            var bytes = Convert.FromBase64String(encoded);
            ValidateSize(bytes.LongLength);
            return bytes;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            using var http = CreateHttpClient("Strict");
            return ReadBoundedResponse(http, uri);
        }

        var path = ResolveLocalPath(value);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("UIForm image asset was not found.", path);
        if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("UIForm image assets may not resolve through symbolic links or reparse points.");
        ValidateSize(info.Length);
        return File.ReadAllBytes(path);
    }

    private static string ResolveLocalPath(string value)
    {
        if (Path.IsPathRooted(value))
        {
            var rootedPath = Path.GetFullPath(value);
            EnsureNoLinkedPathSegment(Path.GetPathRoot(rootedPath)!, rootedPath);
            return rootedPath;
        }
        if (value.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm image relative path may not contain '..'.");

        var normalized = value.Replace('/', Path.DirectorySeparatorChar);
        var appCandidate = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, normalized));
        if (File.Exists(appCandidate))
        {
            EnsureNoLinkedPathSegment(AppContext.BaseDirectory, appCandidate);
            return appCandidate;
        }

        var workingCandidate = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, normalized));
        EnsureNoLinkedPathSegment(Environment.CurrentDirectory, workingCandidate);
        return workingCandidate;
    }

    private static void EnsureNoLinkedPathSegment(string rootPath, string fullPath)
    {
        var root = Path.GetFullPath(rootPath);
        var full = Path.GetFullPath(fullPath);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var rootWithSeparator = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootWithSeparator, comparison))
            throw new InvalidOperationException("UIForm image path escapes its allowed root.");

        var relative = Path.GetRelativePath(root, full);
        var current = root;
        foreach (var segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo? info = Directory.Exists(current) ? new DirectoryInfo(current) : File.Exists(current) ? new FileInfo(current) : null;
            if (info is null || (info.LinkTarget is null && (info.Attributes & FileAttributes.ReparsePoint) == 0)) continue;

            throw new InvalidOperationException("UIForm image paths may not traverse symbolic links or reparse points.");
        }
    }

    private static void ValidateSize(long length)
    {
        if (length <= 0 || length > MaximumImageBytes)
            throw new InvalidOperationException("UIForm image must contain between 1 byte and 32 MiB.");
    }

    private static byte[] ReadBoundedResponse(HttpClient http, Uri uri)
    {
        using var response = http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > MaximumImageBytes)
            throw new InvalidOperationException("UIForm image must contain between 1 byte and 32 MiB.");

        using var input = response.Content.ReadAsStream();
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var read = input.Read(buffer, 0, Math.Min(buffer.Length, MaximumImageBytes + 1 - (int)output.Length));
            if (read == 0) break;
            if (output.Length + read > MaximumImageBytes)
                throw new InvalidOperationException("UIForm image must contain between 1 byte and 32 MiB.");
            output.Write(buffer, 0, read);
        }

        ValidateSize(output.Length);
        return output.ToArray();
    }
}
