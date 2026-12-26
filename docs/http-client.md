# HTTP client

XPScript includes a native `XPHttpClient` for outgoing HTTP and REST calls.

## AST compilation

User-class Get/Set properties can declare XPHttpClient, XPHttpRequest, XPHttpResponse, XPHttpPart, XPHttpFile, XPHttpPartCollection and XPHttpFileCollection, including scalar Optional/ByRef indexes. Getters retain their native types for chained calls and member access. Setters receive snapshot references, even when their incoming parameter is ByRef; object changes remain shared but replacing that parameter does not replace the caller's variable. Unassigned results start as Nothing. Properties neither clone nor automatically dispose clients: explicitly call Dispose when the shared client is no longer needed, and do not use any alias afterward. TLS, private-network and read-only-member guards are unchanged. The distinct static XPHttpPart/XPHttpFile names do not gain an implicit conversion; GetFile returns XPHttpPart, and an existing Variant runtime cast can bridge a value when an XPHttpFile declaration is needed. Object-valued indexes and automatic class destruction remain separate migration work.

`http-reference-properties.xps` runs against the existing probe's isolated HTTP/TLS and multipart endpoints. `http-property-signature-only.xps` verifies all seven getter families without creating clients or making requests. Run `dotnet run --project tests/AstHttpRuntimeProbe -c Release -- . --accessors-only` for the focused accessor regression. The full probe runs this first, then preserves normal/AST HTTP/TLS parity and unused-runtime checks. The property fixture itself remains AST capability coverage: normal compilation still rejects its Optional wrapper with XPS1012.

`XPHttpClient`, `XPHttpRequest`, `XPHttpResponse` and the response part/file types bind directly to the existing HTTP runtime in AST. Native metadata supplies real overloads, typed results and writable/read-only properties. ByVal shares a reference; ByRef can replace it. Dispose clients explicitly when finished. JSON/authentication helpers delegate to the shared helpers used by normal compilation, not a second implementation.

The Notes HTTP compatibility request type is also available as `XPNotesHTTPRequest`. This XP-prefixed name is distinct from native `XPHttpRequest`; `NotesHTTPRequest` remains supported as the compatibility spelling. The two names use the same compatibility runtime.

AST uses the same TLS validator as normal compilation: `CertificateValidation` defaults to `Strict`. `AllowSelfSigned` is an explicit opt-in and still rejects hostname mismatches and expired certificates; `Insecure` deliberately disables certificate checks and must not be used for untrusted endpoints. Private/local destinations remain blocked unless the client explicitly enables `AllowPrivateNetwork`. Header injection/framing, URL, timeout and body-size checks are unchanged. Fractional timeout values remain fractional.

HTTP and TLS code is included only when HTTP objects are used; strings/comments do not activate it, and ordinary variables named `http` are not substituted with stubs. HTTP needs no external NuGet addon. `GetAsync`, `DeleteAsync`, `PostAsync`, `PutAsync`, `PatchAsync`, `LoadForm`, `SaveForm` and `PutForm` compile through the AST path and use the same native async/UIForm helper runtimes as normal compilation.

`tests/AstHttpRuntimeProbe` compiles and executes the same fixture through AST and normal compilation against isolated local HTTP/TLS endpoints. It checks status/error responses, JSON, headers, request/reference semantics, redirects, private-network restrictions, body limits, timeouts, real certificate rejection and unused-runtime exclusion. This is permanent Language/Runtime FullTest coverage; MCP verifies matching compilation and mapped diagnostics.

## Basic requests

```xpscript
Dim http As New XPHttpClient
Dim response As XPHttpResponse

Set response = http.Get("https://api.example.com/customers/42")
Set response = http.Post("https://api.example.com/customers", "body")
Set response = http.Put("https://api.example.com/customers/42", "body")
Set response = http.Patch("https://api.example.com/customers/42", "body")
Set response = http.Delete("https://api.example.com/customers/42")
```

For APIs that use other HTTP methods, `Send` is the generic entry point:

```xpscript
Set response = http.Send("HEAD", "https://api.example.com/health")
Set response = http.Send("OPTIONS", "https://api.example.com/customers")
Set response = http.Send("POST", "https://api.example.com/customers", body)
```

`Send(method, url [, body])` validates the HTTP method and uses the same timeout, header, network and response limits as the verb-specific methods.

`XPHttpResponse` exposes `StatusCode`, `StatusText`, `Body`, `BodyLength`, `ContentType`, `Headers`, `IsSuccess`, multipart/file helpers and `SaveBodyToFile`.

## JSON requests

Use the JSON helpers when calling REST services.

```xpscript
Dim http As New XPHttpClient
Dim response As XPHttpResponse
Dim data As New XPJsonObject

Call data.Set("name", "Fredrik")
Call data.Set("enabled", True)

Set response = http.PostJson("https://api.example.com/customers", data)
```

Available helpers:

- `http.GetJson(url)` returns a `XPJsonDocument` and requires a successful HTTP status.
- `http.PostJson(url, data)` sends JSON and returns `XPHttpResponse`.
- `http.PutJson(url, data)` sends JSON with PUT.
- `http.PatchJson(url, data)` sends JSON with PATCH.
- `response.Json()` parses the response body and returns a `XPJsonDocument`.

The JSON write helpers set `Content-Type` to `application/json; charset=utf-8`.

## Query and path parameters

Use `AddQuery` instead of concatenating untrusted values into a URL.

```xpscript
Dim url As String
url = http.AddQuery("https://api.example.com/search", "q", "hello world")
```

The parameter name and value are URL encoded. For a value that occupies one URL path segment, use `EncodePath`:

```xpscript
url = "https://api.example.com/customers/" & http.EncodePath(customerId)
```

`EncodePath` deliberately encodes `/` in the value so the value cannot change the path structure.

## Form encoded requests

`PostForm` sends a JSON object as `application/x-www-form-urlencoded`.

```xpscript
Dim data As New XPJsonObject
Dim response As XPHttpResponse

Call data.Set("name", "Fredrik")
Call data.Set("country", "SE")

Set response = http.PostForm("https://api.example.com/form", data)
```

`PostForm` accepts scalar form values. Nested JSON arrays or objects are rejected.

## UIForm data loading

`UIForm` data is already stored as a JSON object. `LoadForm` combines an HTTP GET, JSON parse and `UIForm.BindData` operation.

```xpscript
Dim http As New XPHttpClient
Dim form As New UIForm("Customer")

Call http.LoadForm(form, "https://api.example.com/customers/42")

Dim name As New UIText("name")
Dim email As New UIEmail("email")
Call form.Add(name)
Call form.Add(email)
```

The endpoint must return a successful HTTP status and a JSON object.

## UIForm data saving

`SaveForm` posts `form.Data` as JSON.

```xpscript
Dim response As XPHttpResponse
Set response = http.SaveForm(form, "https://api.example.com/customers/42")

If Not response.IsSuccess Then
    Print "Save failed: " & CStr(response.StatusCode)
End If
```

For APIs that update records with PUT, use `PutForm`:

```xpscript
Set response = http.PutForm(form, "https://api.example.com/customers/42")
```

This makes the normal load/edit/save flow:

```xpscript
Dim http As New XPHttpClient
Dim form As New UIForm("Customer")
Dim response As XPHttpResponse

Call http.LoadForm(form, "https://api.example.com/customers/42")

Dim name As New UIText("name")
Dim email As New UIEmail("email")
Call form.Add(name)
Call form.Add(email)

If form.ShowDialog() = "OK" Then
    Set response = http.PutForm(form, "https://api.example.com/customers/42")
End If
```

## Headers and authentication

Headers configured on an `XPHttpClient` are reused by subsequent requests from that client:

```xpscript
http.Timeout = 30
Call http.SetHeader("Accept", "application/json")
```

For bearer authentication, use the dedicated helper instead of constructing the `Authorization` header manually:

```xpscript
Call http.SetBearerToken(token)
Set response = http.Get(url)
```

For HTTP Basic authentication, pass the username and password as clear text to the client API:

```xpscript
Call http.SetBasicAuth("api-user", "api-password")
Set response = http.Get(url)
```

`SetBasicAuth` creates the required `username:password` UTF-8 value and Base64-encodes it before setting the `Authorization: Basic ...` header. The separator colon is always present, so username-only (`"user", ""`) and password-only (`"", "password"`) credentials are supported. A username containing `:` is rejected because the first colon is the Basic authentication username/password separator. A password may contain colons.

Calling `SetBearerToken` or `SetBasicAuth` replaces the current `Authorization` header. Headers can be removed with `RemoveHeader(name)` or all cleared with `ClearHeaders()`.

## Private and local endpoints

Private, loopback, link-local and other non-public network destinations are blocked by default. If an application intentionally calls a trusted local service or intranet API, opt in on that client instance:

```xpscript
Dim http As New XPHttpClient
http.AllowPrivateNetwork = True
Set response = http.Get("http://127.0.0.1:8080/health")
```

Only enable `AllowPrivateNetwork` when the destination is trusted and application-controlled. Keep it disabled when any part of the destination URL can come from request data or other untrusted input.

## Security and limits

Outgoing URLs must be absolute `http://` or `https://` URLs. URL user information is rejected. By default the native client resolves destinations before sending and rejects loopback, unspecified, link-local, private, carrier-grade NAT, benchmark and multicast/reserved network addresses. `AllowPrivateNetwork = True` explicitly disables that destination restriction for trusted intranet or local endpoints. The native client does not automatically follow redirects. Request bodies are limited to 8 MiB and response bodies to 64 MiB. Header names and values are validated to prevent malformed or injected headers.
