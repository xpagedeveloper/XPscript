namespace XPScript.Compiler;

internal static class NativeHttpRuntimeSource
{
    public const string Code = """
internal static class XPScriptNativeHttp
{
    public static XPScriptHttpClient CreateClient() => new();
    public static XPScriptHttpRequest CreateRequest() => new();
}

internal sealed partial class XPScriptHttpClient : IDisposable
{
    private const long DefaultMaxRequestBodyBytes = 8L * 1024 * 1024;
    private const int MaxResponseBodyBytes = 64 * 1024 * 1024;

    private readonly System.Net.Http.HttpClientHandler _handler;
    private readonly System.Net.Http.HttpClient _client;
    private readonly XPScriptTlsValidationState _tls = new();
    private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);
    private TimeSpan _timeout = TimeSpan.FromSeconds(30);
    private long _maxRequestBodyBytes = DefaultMaxRequestBodyBytes;
    private bool _allowPrivateNetwork;
    private bool _disposed;

    public XPScriptHttpClient()
    {
        _handler = new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false };
        // BrowserHttpHandler does not implement the desktop cookie, decompression,
        // or certificate-handler switches. Browser requests are governed by the
        // browser fetch policy and the server-side bridge; keep these settings
        // desktop-only so invoking [ServerSide] from WASM remains supported.
        if (!OperatingSystem.IsBrowser())
        {
            _handler.UseCookies = false;
            _handler.AutomaticDecompression = System.Net.DecompressionMethods.GZip |
                                             System.Net.DecompressionMethods.Deflate |
                                             System.Net.DecompressionMethods.Brotli;
            _handler.ServerCertificateCustomValidationCallback = _tls.Validate;
        }
        _client = new System.Net.Http.HttpClient(_handler, disposeHandler: false)
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan
        };
    }

    public string BasicAuthorization(object? usernameValue, object? passwordValue)
    {
        var username = XPScriptRuntime.CStr(usernameValue);
        var password = XPScriptRuntime.CStr(passwordValue);
        if (username.IndexOfAny(['\r', '\n', '\0']) >= 0 || password.IndexOfAny(['\r', '\n', '\0']) >= 0)
            throw new XPScriptRuntimeException(5, "Basic authentication credentials contain a prohibited control character.");
        if (username.Contains(':')) throw new XPScriptRuntimeException(5, "Basic authentication username cannot contain a colon.");
        return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + password));
    }

    public double Timeout
    {
        get => _timeout.TotalSeconds;
        set
        {
            EnsureNotDisposed();
            if (value <= 0 || double.IsNaN(value) || double.IsInfinity(value))
                throw new XPScriptRuntimeException(5, "HttpClient.Timeout must be a finite value greater than zero.");
            try { _timeout = TimeSpan.FromSeconds(value); }
            catch (OverflowException)
            {
                throw new XPScriptRuntimeException(5, "HttpClient.Timeout is outside the supported range.");
            }
        }
    }

    public double MaxRequestBodyBytes
    {
        get => _maxRequestBodyBytes;
        set
        {
            EnsureNotDisposed();
            if (value <= 0 || double.IsNaN(value) || double.IsInfinity(value) || value > long.MaxValue)
                throw new XPScriptRuntimeException(5, "HttpClient.MaxRequestBodyBytes must be a finite value greater than zero.");
            _maxRequestBodyBytes = checked((long)value);
        }
    }

    public string CertificateValidation
    {
        get => _tls.Mode;
        set => _tls.Mode = value;
    }

    public bool AllowPrivateNetwork
    {
        get => _allowPrivateNetwork;
        set
        {
            EnsureNotDisposed();
            _allowPrivateNetwork = value;
        }
    }

    public void SetHeader(object? nameValue, object? value)
    {
        EnsureNotDisposed();
        var name = ValidateHeaderName(nameValue);
        if (IsTransportOwnedRequestHeader(name))
            throw new XPScriptRuntimeException(5, "HTTP framing and transport headers are managed by the runtime.");
        var text = XPScriptRuntime.CStr(value);
        ValidateHeaderValue(text);
        _headers[name] = text;
    }

    public void RemoveHeader(object? nameValue)
    {
        EnsureNotDisposed();
        _headers.Remove(ValidateHeaderName(nameValue));
    }

    public void ClearHeaders()
    {
        EnsureNotDisposed();
        _headers.Clear();
    }

    public XPScriptHttpResponse Get(object? url) => SendCore(System.Net.Http.HttpMethod.Get, url, null);
    public XPScriptHttpResponse Get(object? url, object? maxResponseBytes) => SendCore(System.Net.Http.HttpMethod.Get, url, null, maxResponseBytes: ToResponseLimit(maxResponseBytes));
    public XPScriptHttpResponse Delete(object? url) => SendCore(System.Net.Http.HttpMethod.Delete, url, null);
    public XPScriptHttpResponse Post(object? url, object? body) => SendCore(System.Net.Http.HttpMethod.Post, url, body);
    public XPScriptHttpResponse Post(object? url, object? body, object? maxResponseBytes) => SendCore(System.Net.Http.HttpMethod.Post, url, body, maxResponseBytes: ToResponseLimit(maxResponseBytes));
    public XPScriptHttpResponse Put(object? url, object? body) => SendCore(System.Net.Http.HttpMethod.Put, url, body);
    public XPScriptHttpResponse Patch(object? url, object? body) => SendCore(System.Net.Http.HttpMethod.Patch, url, body);

    public void SetBearerToken(object? token) => XPScriptHttpCoreHelpers.SetBearerToken(this, token);
    public void SetBasicAuth(object? username, object? password) => XPScriptHttpCoreHelpers.SetBasicAuth(this, username, password);
    public string AddQuery(object? url, object? name, object? value) => XPScriptHttpCoreHelpers.AddQuery(this, url, name, value);
    public XPScriptJsonDocument GetJson(object? url) => XPScriptHttpJsonHelpers.GetJson(this, url);
    public XPScriptHttpResponse PostJson(object? url, object? data) => XPScriptHttpJsonHelpers.PostJson(this, url, data);
    public XPScriptHttpResponse PutJson(object? url, object? data) => XPScriptHttpJsonHelpers.PutJson(this, url, data);
    public XPScriptHttpResponse PatchJson(object? url, object? data) => XPScriptHttpJsonHelpers.PatchJson(this, url, data);
    public XPScriptHttpResponse PostForm(object? url, object? data) => XPScriptHttpJsonHelpers.PostForm(this, url, data);
    public XPScriptHttpResponse Send(object? requestValue)
    {
        EnsureNotDisposed();
        if (requestValue is not XPScriptHttpRequest request)
            throw new XPScriptRuntimeException(5, "HttpClient.Send(request) requires an XPHttpRequest.");
        var methodText = XPScriptRuntime.CStr(request.Method).Trim().ToUpperInvariant();
        if (methodText.Length == 0 || methodText.Any(ch => !IsHttpMethodTokenCharacter(ch)))
            throw new XPScriptRuntimeException(5, "HTTP method contains an invalid character.");
        return SendCore(new System.Net.Http.HttpMethod(methodText), request.Url, request.Body, request.Headers, request.MultipartParts);
    }

    // Generic request entry point exposed as XPHttpClient.Send(method, url [, body]).
    // This lets generated OpenAPI consumers support the complete HTTP method set without
    // reaching into the C# runtime or requiring one native method per verb.
    public XPScriptHttpResponse Send(object? methodValue, object? urlValue, object? bodyValue = null)
    {
        EnsureNotDisposed();
        var methodText = XPScriptRuntime.CStr(methodValue).Trim().ToUpperInvariant();
        if (methodText.Length == 0 || methodText.Any(c => !IsHttpMethodTokenCharacter(c)))
            throw new XPScriptRuntimeException(5, "HTTP method contains an invalid character.");
        return SendCore(new System.Net.Http.HttpMethod(methodText), urlValue, bodyValue, null);
    }

    public XPScriptHttpResponse Send(object? methodValue, object? urlValue, object? bodyValue, object? maxResponseBytes)
    {
        EnsureNotDisposed();
        var methodText = XPScriptRuntime.CStr(methodValue).Trim().ToUpperInvariant();
        if (methodText.Length == 0 || methodText.Any(c => !IsHttpMethodTokenCharacter(c)))
            throw new XPScriptRuntimeException(5, "HTTP method contains an invalid character.");
        return SendCore(new System.Net.Http.HttpMethod(methodText), urlValue, bodyValue, maxResponseBytes: ToResponseLimit(maxResponseBytes));
    }

    // Encodes one URI path segment. Slashes are encoded deliberately so an OpenAPI path
    // parameter can never change the path structure supplied by the specification.
    public string EncodePath(object? value)
    {
        EnsureNotDisposed();
        return Uri.EscapeDataString(XPScriptRuntime.CStr(value));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _client.Dispose();
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }

    private XPScriptHttpResponse SendCore(System.Net.Http.HttpMethod method, object? urlValue, object? bodyValue, IReadOnlyDictionary<string, string>? requestHeaders = null, IReadOnlyList<XPScriptHttpMultipartPart>? multipartParts = null, int? maxResponseBytes = null)
    {
        EnsureNotDisposed();
        _tls.Reset();
        var url = XPScriptRuntime.CStr(urlValue).Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new XPScriptRuntimeException(5, "HTTP URL must be an absolute http:// or https:// URL.");
        ValidateOutboundTarget(uri, _allowPrivateNetwork);

        using var request = new System.Net.Http.HttpRequestMessage(method, uri);
        if (multipartParts is { Count: > 0 })
        {
            if (bodyValue is not null) throw new XPScriptRuntimeException(5, "HTTP request cannot combine Body with multipart fields.");
            var multipart = new System.Net.Http.MultipartFormDataContent();
            long totalBytes = 0;
            foreach (var part in multipartParts)
            {
                System.Net.Http.HttpContent content;
                if (part.FilePath is not null)
                {
                    byte[] bytes;
                    try { bytes = File.ReadAllBytes(part.FilePath); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        multipart.Dispose();
                        throw new XPScriptRuntimeException(5, "Unable to read multipart file: " + ex.Message);
                    }
                    totalBytes = checked(totalBytes + bytes.LongLength);
                    if (totalBytes > _maxRequestBodyBytes) { multipart.Dispose(); throw new XPScriptRuntimeException(5, "HTTP request body exceeds the 8 MiB limit."); }
                    content = new System.Net.Http.ByteArrayContent(bytes);
                    if (!string.IsNullOrWhiteSpace(part.ContentType))
                        content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(part.ContentType);
                    multipart.Add(content, part.Name, Path.GetFileName(part.FilePath));
                }
                else
                {
                    var value = part.Value ?? string.Empty;
                    totalBytes = checked(totalBytes + Encoding.UTF8.GetByteCount(value));
                    if (totalBytes > _maxRequestBodyBytes) { multipart.Dispose(); throw new XPScriptRuntimeException(5, "HTTP request body exceeds the 8 MiB limit."); }
                    content = new System.Net.Http.StringContent(value, Encoding.UTF8);
                    multipart.Add(content, part.Name);
                }
            }
            request.Content = multipart;
        }
        else if (bodyValue is not null)
        {
            var bodyText = XPScriptRuntime.CStr(bodyValue);
            var requestBytes = Encoding.UTF8.GetByteCount(bodyText);
            if (requestBytes > _maxRequestBodyBytes)
                throw new XPScriptRuntimeException(5, "HTTP request body exceeds the 8 MiB limit.");

            request.Content = new System.Net.Http.StringContent(bodyText, Encoding.UTF8);
            var ct = requestHeaders is not null && requestHeaders.TryGetValue("Content-Type", out var requestCt) ? requestCt : (_headers.TryGetValue("Content-Type", out var defaultCt) ? defaultCt : null);
            if (!string.IsNullOrWhiteSpace(ct))
            {
                try { request.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(ct); }
                catch (FormatException)
                {
                    throw new XPScriptRuntimeException(5, "Invalid Content-Type header value.");
                }
            }
        }

        var effectiveHeaders = new Dictionary<string, string>(_headers, StringComparer.OrdinalIgnoreCase);
        if (requestHeaders is not null) foreach (var header in requestHeaders) effectiveHeaders[header.Key] = header.Value;
        foreach (var header in effectiveHeaders)
        {
            if (header.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) continue;
            if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value))
            {
                request.Content ??= new System.Net.Http.StringContent("");
                if (!request.Content.Headers.TryAddWithoutValidation(header.Key, header.Value))
                    throw new XPScriptRuntimeException(5, "HTTP header is not valid for this request.");
            }
        }

        try
        {
            using var timeout = new CancellationTokenSource(_timeout);
            using var response = _client.Send(request, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var bodyBytes = ReadResponseBody(response.Content, timeout.Token, out var bodyEncoding, maxResponseBytes);
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in response.Headers) headers[header.Key] = string.Join(", ", header.Value);
            foreach (var header in response.Content.Headers) headers[header.Key] = string.Join(", ", header.Value);
            return new XPScriptHttpResponse
            {
                StatusCode = (int)response.StatusCode,
                StatusText = response.ReasonPhrase ?? "",
                RawBodyBytes = bodyBytes,
                BodyEncoding = bodyEncoding,
                ContentType = response.Content.Headers.ContentType?.ToString() ?? "",
                ContentDisposition = response.Content.Headers.ContentDisposition?.ToString() ?? "",
                Headers = headers,
                IsSuccess = response.IsSuccessStatusCode
            };
        }
        catch (OperationCanceledException)
        {
            throw new XPScriptRuntimeException(5, "HTTP request timed out.");
        }
        catch (System.Net.Http.HttpRequestException ex)
        {
            if (_tls.LastError.Length > 0) throw _tls.Failure("HTTP request");
            throw new XPScriptRuntimeException(5, "HTTP request failed: " + ex.Message);
        }
        catch (IOException)
        {
            throw new XPScriptRuntimeException(5, "HTTP response could not be read.");
        }
    }

    private static void ValidateOutboundTarget(Uri uri, bool allowPrivateNetwork)
    {
        if (!string.IsNullOrEmpty(uri.UserInfo))
            throw new XPScriptRuntimeException(5, "HTTP URL user information is not permitted.");
        if (uri.HostNameType == UriHostNameType.Unknown || string.IsNullOrWhiteSpace(uri.Host))
            throw new XPScriptRuntimeException(5, "HTTP URL host is invalid.");
        if (allowPrivateNetwork) return;

        System.Net.IPAddress[] addresses;
        if (System.Net.IPAddress.TryParse(uri.Host, out var literal))
        {
            addresses = [literal];
        }
        else
        {
            try { addresses = System.Net.Dns.GetHostAddresses(uri.DnsSafeHost); }
            catch (System.Net.Sockets.SocketException)
            {
                throw new XPScriptRuntimeException(5, "HTTP host could not be resolved.");
            }
        }

        if (addresses.Length == 0)
            throw new XPScriptRuntimeException(5, "HTTP host could not be resolved.");
        if (addresses.Any(IsPrivateOrLocalAddress))
            throw new XPScriptRuntimeException(5, "HTTP target resolves to a private or local network address. Set AllowPrivateNetwork=True only for trusted intranet or local endpoints.");
    }

    private static bool IsPrivateOrLocalAddress(System.Net.IPAddress address)
    {
        if (System.Net.IPAddress.IsLoopback(address)) return true;
        if (address.Equals(System.Net.IPAddress.Any) || address.Equals(System.Net.IPAddress.IPv6Any) ||
            address.Equals(System.Net.IPAddress.None) || address.Equals(System.Net.IPAddress.IPv6None)) return true;

        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return bytes[0] == 0 ||
                   bytes[0] == 10 ||
                   bytes[0] == 127 ||
                   (bytes[0] == 169 && bytes[1] == 254) ||
                   (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
                   (bytes[0] == 192 && bytes[1] == 168) ||
                   (bytes[0] == 100 && bytes[1] is >= 64 and <= 127) ||
                   (bytes[0] == 198 && bytes[1] is 18 or 19) ||
                   bytes[0] >= 224;
        }

        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal ||
                   address.IsIPv6Multicast ||
                   (bytes[0] & 0xfe) == 0xfc ||
                   address.Equals(System.Net.IPAddress.IPv6Loopback);
        }

        return true;
    }

    private static byte[] ReadResponseBody(System.Net.Http.HttpContent content, CancellationToken cancellationToken, out Encoding encoding, int? maxResponseBytes = null)
    {
        var maximum = maxResponseBytes ?? MaxResponseBodyBytes;
        if (content.Headers.ContentLength is long declaredLength && declaredLength > maximum)
            throw new XPScriptRuntimeException(5, ResponseLimitMessage(maxResponseBytes));

        using var stream = content.ReadAsStream(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        var total = 0;

        while (true)
        {
            var read = stream.Read(chunk, 0, chunk.Length);
            cancellationToken.ThrowIfCancellationRequested();
            if (read == 0) break;
            total = checked(total + read);
            if (total > maximum)
                throw new XPScriptRuntimeException(5, ResponseLimitMessage(maxResponseBytes));
            buffer.Write(chunk, 0, read);
        }

        var charset = content.Headers.ContentType?.CharSet;
        encoding = Encoding.UTF8;
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try { encoding = Encoding.GetEncoding(charset.Trim().Trim('\"')); }
            catch (ArgumentException)
            {
                throw new XPScriptRuntimeException(5, "HTTP response specifies an unsupported text charset.");
            }
        }
        return buffer.ToArray();
    }

    private static int ToResponseLimit(object? value)
    {
        var limit = XPScriptRuntime.CInt(value);
        if (limit < 1 || limit > MaxResponseBodyBytes) throw new XPScriptRuntimeException(5, "HTTP response limit must be between 1 byte and 64 MiB.");
        return limit;
    }

    private static string ResponseLimitMessage(int? maxResponseBytes)
        => maxResponseBytes.HasValue ? "HTTP response body exceeds the endpoint response limit." : "HTTP response body exceeds the 64 MiB limit.";

    private void EnsureNotDisposed()
    {
        if (_disposed)
            throw new XPScriptRuntimeException(5, "HttpClient has been disposed.");
    }

    private static string ValidateHeaderName(object? nameValue)
    {
        var name = XPScriptRuntime.CStr(nameValue).Trim();
        if (name.Length == 0)
            throw new XPScriptRuntimeException(5, "HTTP header name cannot be empty.");
        foreach (var c in name)
        {
            if (!IsHeaderTokenCharacter(c))
                throw new XPScriptRuntimeException(5, "HTTP header name contains an invalid character.");
        }
        return name;
    }

    private static void ValidateHeaderValue(string value)
    {
        if (value.IndexOfAny(['\r', '\n', '\0']) >= 0)
            throw new XPScriptRuntimeException(5, "HTTP header value contains a prohibited control character.");
        foreach (var c in value)
        {
            if ((c < 0x20 && c != '\t') || c == 0x7f)
                throw new XPScriptRuntimeException(5, "HTTP header value contains a prohibited control character.");
        }
    }

    private static bool IsTransportOwnedRequestHeader(string name) =>
        name.Equals("Host", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Connection", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Keep-Alive", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Proxy-Connection", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("TE", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Trailer", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Upgrade", StringComparison.OrdinalIgnoreCase);

    private static bool IsHeaderTokenCharacter(char c) =>
        char.IsAsciiLetterOrDigit(c) || c is '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';

    private static bool IsHttpMethodTokenCharacter(char c) => IsHeaderTokenCharacter(c);
}

internal sealed record XPScriptHttpMultipartPart(string Name, string? Value, string? FilePath, string? ContentType);

internal sealed class XPScriptHttpRequest
{
    private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);
    public object? Method { get; set; }
    public object? Url { get; set; }
    public object? Body { get; set; }
    private readonly List<XPScriptHttpMultipartPart> _multipartParts = [];
    public IReadOnlyDictionary<string, string> Headers => _headers;
    public IReadOnlyList<XPScriptHttpMultipartPart> MultipartParts => _multipartParts;

    public void AddMultipartField(object? nameValue, object? value)
    {
        var name = XPScriptRuntime.CStr(nameValue).Trim();
        if (name.Length == 0 || name.IndexOfAny(['\r', '\n', '\0', '"']) >= 0)
            throw new XPScriptRuntimeException(5, "Multipart field name is invalid.");
        _multipartParts.Add(new XPScriptHttpMultipartPart(name, XPScriptRuntime.CStr(value), null, null));
    }

    public void AddMultipartFile(object? nameValue, object? pathValue, object? contentTypeValue = null)
    {
        var name = XPScriptRuntime.CStr(nameValue).Trim();
        var path = XPScriptRuntime.CStr(pathValue).Trim();
        if (name.Length == 0 || name.IndexOfAny(['\r', '\n', '\0', '"']) >= 0)
            throw new XPScriptRuntimeException(5, "Multipart field name is invalid.");
        if (path.Length == 0) throw new XPScriptRuntimeException(5, "Multipart file path cannot be empty.");
        var contentType = contentTypeValue is null ? null : XPScriptRuntime.CStr(contentTypeValue).Trim();
        _multipartParts.Add(new XPScriptHttpMultipartPart(name, null, path, string.IsNullOrWhiteSpace(contentType) ? null : contentType));
    }

    public void SetHeader(object? nameValue, object? value)
    {
        var name = XPScriptRuntime.CStr(nameValue).Trim();
        if (name.Length == 0 || name.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~')))
            throw new XPScriptRuntimeException(5, "HTTP header name contains an invalid character.");
        if (name.Equals("Host", StringComparison.OrdinalIgnoreCase) || name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) || name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
            throw new XPScriptRuntimeException(5, "HTTP framing and transport headers are managed by the runtime.");
        var text = XPScriptRuntime.CStr(value);
        if (text.IndexOfAny(['\r', '\n', '\0']) >= 0) throw new XPScriptRuntimeException(5, "HTTP header value contains a prohibited control character.");
        _headers[name] = text;
    }

    public void SetBearerToken(object? tokenValue)
    {
        var token = XPScriptRuntime.CStr(tokenValue);
        if (token.IndexOfAny(['\r', '\n', '\0']) >= 0) throw new XPScriptRuntimeException(5, "Bearer token contains a prohibited control character.");
        SetHeader("Authorization", "Bearer " + token);
    }

    public void SetAuthorization(object? authorizationValue)
    {
        var authorization = XPScriptRuntime.CStr(authorizationValue);
        if (authorization.IndexOfAny(['\r', '\n', '\0']) >= 0) throw new XPScriptRuntimeException(5, "Authorization value contains a prohibited control character.");
        SetHeader("Authorization", authorization);
    }

    public void SetBasicAuth(object? usernameValue, object? passwordValue)
    {
        var username = XPScriptRuntime.CStr(usernameValue);
        var password = XPScriptRuntime.CStr(passwordValue);
        if (username.IndexOfAny(['\r', '\n', '\0']) >= 0 || password.IndexOfAny(['\r', '\n', '\0']) >= 0)
            throw new XPScriptRuntimeException(5, "Basic authentication credentials contain a prohibited control character.");
        if (username.Contains(':')) throw new XPScriptRuntimeException(5, "Basic authentication username cannot contain a colon.");
        SetHeader("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + password)));
    }
}

internal sealed class XPScriptHttpResponse
{
    private XPScriptHttpPartCollection? _parts;
    private XPScriptHttpFileCollection? _files;

    internal byte[] RawBodyBytes { get; init; } = [];
    internal Encoding BodyEncoding { get; init; } = Encoding.UTF8;
    internal string ContentDisposition { get; init; } = "";

    public int StatusCode { get; init; }
    public string StatusText { get; init; } = "";
    public string Body => BodyEncoding.GetString(RawBodyBytes);
    public long BodyLength => RawBodyBytes.LongLength;
    public string ContentType { get; init; } = "";
    public Dictionary<string, string> Headers { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IsSuccess { get; init; }
    public string FileName => XPScriptHttpMultipart.SafeFileName(XPScriptHttpMultipart.GetDispositionParameter(ContentDisposition, "filename*", "filename"));
    public XPScriptHttpPartCollection Parts => _parts ??= XPScriptHttpMultipart.ParseParts(RawBodyBytes, ContentType, ContentDisposition);
    public int PartCount => Parts.Count;
    public XPScriptHttpPart GetPart(object? indexValue) => Parts.Get(indexValue);
    public XPScriptHttpFileCollection Files => _files ??= new XPScriptHttpFileCollection(Parts.Items.Where(part => part.IsFile));
    public int FileCount => Files.Count;
    public XPScriptHttpPart GetFile(object? indexValue) => Files.Get(indexValue);

    public void SaveBodyToFile(object? pathValue) => XPScriptHttpFileStorage.Save(pathValue, RawBodyBytes);
    public XPScriptJsonDocument Json() => XPScriptHttpCoreHelpers.ResponseJson(this);
}

internal sealed class XPScriptHttpPartCollection
{
    internal List<XPScriptHttpPart> Items { get; }

    public XPScriptHttpPartCollection(IEnumerable<XPScriptHttpPart> parts) => Items = [.. parts];
    public int Count => Items.Count;

    public XPScriptHttpPart Get(object? indexValue)
    {
        var index = XPScriptRuntime.CInt(indexValue);
        if (index < 0 || index >= Items.Count)
            throw new XPScriptRuntimeException(9, "HTTP response part index is out of range.");
        return Items[index];
    }
}

internal sealed class XPScriptHttpFileCollection
{
    private readonly List<XPScriptHttpPart> _files;

    public XPScriptHttpFileCollection(IEnumerable<XPScriptHttpPart> files) => _files = [.. files];
    public int Count => _files.Count;

    public XPScriptHttpPart Get(object? indexValue)
    {
        var index = XPScriptRuntime.CInt(indexValue);
        if (index < 0 || index >= _files.Count)
            throw new XPScriptRuntimeException(9, "HTTP response file index is out of range.");
        return _files[index];
    }
}

internal sealed class XPScriptHttpPart
{
    private readonly byte[] _data;

    public XPScriptHttpPart(string name, string fileName, string contentType, Dictionary<string, string> headers, byte[] data)
    {
        Name = name;
        FileName = fileName;
        ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;
        Headers = headers;
        _data = data;
    }

    public string Name { get; }
    public string FileName { get; }
    public string ContentType { get; }
    public Dictionary<string, string> Headers { get; }
    public long Length => _data.LongLength;
    public bool IsFile => FileName.Length > 0;
    public bool IsText => XPScriptHttpMultipart.IsTextContentType(ContentType);
    public string Body => XPScriptHttpMultipart.DecodeText(_data, ContentType);
    public void SaveToFile(object? pathValue) => XPScriptHttpFileStorage.Save(pathValue, _data);
}

internal static class XPScriptHttpFileStorage
{
    public static void Save(object? pathValue, byte[] data)
    {
        var path = XPScriptRuntime.CStr(pathValue).Trim();
        if (path.Length == 0)
            throw new XPScriptRuntimeException(5, "HTTP file save requires a file path.");

        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new XPScriptRuntimeException(5, "HTTP file save received an invalid file path.");
        }

        try
        {
            if (Directory.Exists(fullPath))
                throw new XPScriptRuntimeException(5, "HTTP file save target must be a file.");
            if (File.Exists(fullPath) && (File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
                throw new XPScriptRuntimeException(5, "HTTP file save refuses symbolic-link or reparse-point targets.");

            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                throw new XPScriptRuntimeException(5, "HTTP file save target directory does not exist.");

            using var stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None);
            stream.Write(data, 0, data.Length);
            stream.Flush(flushToDisk: true);
        }
        catch (XPScriptRuntimeException) { throw; }
        catch (UnauthorizedAccessException)
        {
            throw new XPScriptRuntimeException(70, "Permission denied while saving HTTP response data.");
        }
        catch (IOException)
        {
            throw new XPScriptRuntimeException(75, "Unable to save HTTP response data.");
        }
    }
}

internal static class XPScriptHttpMultipart
{
    private static readonly byte[] HeaderSeparator = [13, 10, 13, 10];

    public static XPScriptHttpPartCollection ParseParts(byte[] body, string contentType, string contentDisposition)
    {
        var parts = new List<XPScriptHttpPart>();
        if (!contentType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
        {
            var fileName = SafeFileName(GetDispositionParameter(contentDisposition, "filename*", "filename"));
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (contentType.Length > 0) headers["Content-Type"] = contentType;
            if (contentDisposition.Length > 0) headers["Content-Disposition"] = contentDisposition;
            parts.Add(new XPScriptHttpPart("", fileName, contentType, headers, [.. body]));
            return new XPScriptHttpPartCollection(parts);
        }

        var boundary = GetMediaTypeParameter(contentType, "boundary");
        if (boundary.Length == 0 || boundary.Length > 200)
            throw new XPScriptRuntimeException(5, "Multipart HTTP response has an invalid boundary.");

        var delimiter = Encoding.ASCII.GetBytes("--" + boundary);
        var prefixedDelimiter = Encoding.ASCII.GetBytes("\r\n--" + boundary);
        var cursor = IndexOf(body, delimiter, 0);
        if (cursor < 0)
            throw new XPScriptRuntimeException(5, "Multipart HTTP response boundary was not found.");

        while (cursor >= 0)
        {
            var afterBoundary = cursor + delimiter.Length;
            if (HasBytes(body, afterBoundary, (byte)'-', (byte)'-')) break;
            if (!HasBytes(body, afterBoundary, 13, 10))
                throw new XPScriptRuntimeException(5, "Multipart HTTP response has malformed boundary framing.");

            var headerStart = afterBoundary + 2;
            var headerEnd = IndexOf(body, HeaderSeparator, headerStart);
            if (headerEnd < 0)
                throw new XPScriptRuntimeException(5, "Multipart HTTP response has malformed part headers.");

            var dataStart = headerEnd + HeaderSeparator.Length;
            var nextMarker = IndexOf(body, prefixedDelimiter, dataStart);
            if (nextMarker < 0)
                throw new XPScriptRuntimeException(5, "Multipart HTTP response is missing a closing boundary.");

            var headerText = Encoding.Latin1.GetString(body, headerStart, headerEnd - headerStart);
            var headers = ParsePartHeaders(headerText);
            headers.TryGetValue("Content-Disposition", out var disposition);
            headers.TryGetValue("Content-Type", out var partContentType);
            var fileName = SafeFileName(GetDispositionParameter(disposition ?? "", "filename*", "filename"));
            var name = GetDispositionParameter(disposition ?? "", "name");
            var length = nextMarker - dataStart;
            var data = new byte[length];
            Buffer.BlockCopy(body, dataStart, data, 0, length);
            parts.Add(new XPScriptHttpPart(name, fileName, partContentType ?? "application/octet-stream", headers, data));

            cursor = nextMarker + 2;
        }

        return new XPScriptHttpPartCollection(parts);
    }

    public static bool IsTextContentType(string contentType)
    {
        var mediaType = contentType.Split(';', 2)[0].Trim();
        return mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/xml", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/javascript", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase);
    }

    public static string DecodeText(byte[] data, string contentType)
    {
        var charset = GetMediaTypeParameter(contentType, "charset");
        var encoding = Encoding.UTF8;
        if (charset.Length > 0)
        {
            try { encoding = Encoding.GetEncoding(charset); }
            catch (ArgumentException) { throw new XPScriptRuntimeException(5, "HTTP response part specifies an unsupported text charset."); }
        }
        return encoding.GetString(data);
    }

    public static string GetMediaTypeParameter(string headerValue, string parameter)
    {
        foreach (var segment in headerValue.Split(';').Skip(1))
        {
            var equals = segment.IndexOf('=');
            if (equals <= 0) continue;
            var name = segment[..equals].Trim();
            if (!name.Equals(parameter, StringComparison.OrdinalIgnoreCase)) continue;
            return Unquote(segment[(equals + 1)..].Trim());
        }
        return "";
    }

    public static string GetDispositionParameter(string headerValue, params string[] parameters)
    {
        foreach (var parameter in parameters)
        {
            foreach (var segment in headerValue.Split(';').Skip(1))
            {
                var equals = segment.IndexOf('=');
                if (equals <= 0) continue;
                var name = segment[..equals].Trim();
                if (!name.Equals(parameter, StringComparison.OrdinalIgnoreCase)) continue;
                var value = Unquote(segment[(equals + 1)..].Trim());
                if (parameter.EndsWith('*'))
                {
                    var marker = value.IndexOf("''", StringComparison.Ordinal);
                    if (marker >= 0) value = value[(marker + 2)..];
                    try { value = Uri.UnescapeDataString(value); } catch (UriFormatException) { return ""; }
                }
                return value;
            }
        }
        return "";
    }

    public static string SafeFileName(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var normalized = value.Replace('\\', '/');
        var name = normalized[(normalized.LastIndexOf('/') + 1)..];
        foreach (var invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
        return name is "." or ".." ? "" : name;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 && value[0] == '\"' && value[^1] == '\"') return value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
        return value;
    }

    private static Dictionary<string, string> ParsePartHeaders(string text)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) throw new XPScriptRuntimeException(5, "Multipart HTTP response contains a malformed header.");
            var name = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            headers[name] = value;
        }
        return headers;
    }

    private static int IndexOf(byte[] source, byte[] pattern, int start)
    {
        if (pattern.Length == 0) return start;
        for (var i = Math.Max(0, start); i <= source.Length - pattern.Length; i++)
        {
            var match = true;
            for (var j = 0; j < pattern.Length; j++) if (source[i + j] != pattern[j]) { match = false; break; }
            if (match) return i;
        }
        return -1;
    }

    private static bool HasBytes(byte[] source, int offset, byte first, byte second) =>
        offset >= 0 && offset + 1 < source.Length && source[offset] == first && source[offset + 1] == second;
}
""";
}
