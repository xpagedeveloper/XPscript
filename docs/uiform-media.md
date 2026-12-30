# UIForm media controls, app assets and default buttons

UIForm supports non-data media controls alongside normal bound fields.

## Application assets

UIForm applications use an `assets/` directory beside the root `.xps` source file for images and other application resources.

```text
myapp/
  main.xps
  assets/
    logo.png
    banner.jpg
    icons/
      save.png
```

A UIForm compile or `xpscript run` automatically creates the sibling `assets/` directory when it does not already exist. UIForm compilation performed through the web and browser-WASM compiler paths does the same.

Use portable forward-slash paths in XPscript. Construct an `UIImage`, set its
`Source` to an asset path or an `XPImage` object, set `ImageAltText`, then attach it:

```xpscript
Dim logo As New UIImage("logo")
logo.Source = "assets/logo.png"
logo.ImageAltText = "Company logo"
Call form.Add(logo)
```

Relative media paths may not escape the application asset root with `..`. Asset packaging also rejects symbolic links and reparse points.
Android UIForm reads of `assets/...` also stay inside the app assets directory
and reject symbolic links/reparse points in the path. Explicit absolute local
image paths remain available to the Android host.

### Desktop compile

By default, desktop compilation keeps resources as normal files. If the executable is written to a different output directory, the compiler copies `assets/` recursively next to the executable.

```text
xpscript compile main.xps -o publish/myapp
```

produces an application layout containing:

```text
publish/
  myapp
  assets/
    logo.png
```

Use `--embed-assets` to include the `assets/` tree in the compiled desktop application instead:

```text
xpscript compile main.xps -o publish/myapp --embed-assets
```

Embedded resources are materialized into `assets/` beside the executable when the application starts, so XPscript source code continues to use the same `assets/...` paths. The total embedded asset payload is limited to 64 MiB.

### Browser WebAssembly

For browser-WASM UIForms, the compiler copies `assets/` into the persisted browser application bundle. The asset tree is included in the bundle fingerprint, so changing an image invalidates the cached browser-WASM application.

### Server-rendered web

Server-rendered UIForms can reference the same `assets/...` paths. Kestrel exposes only the application `/assets/...` resource route by default. This does not enable unrestricted static-file access to the rest of the web root. Normal static-file behavior remains controlled separately by the existing static-files option.

## Image

Create an `UIImage` component, set its `Source` and `ImageAltText`, then add it
to the form or a grid.

```xpscript
Dim form As New UIForm("Media")
Dim logo As New UIImage("logo")
logo.Source = "assets/logo.png"
logo.ImageAltText = "Company logo"
Call form.Add(logo)
```

The image participates in the UIForm component tree. Add it to a grid and set its component-owned `Position` properties.

```xpscript
Dim grid As UIGrid
Set grid = form.AddGrid("media", 12)
Dim logo As New UIImage("logo")
logo.Source = "assets/logo.png"
logo.ImageAltText = "Company logo"
Call grid.Add(logo)
logo.Position.Row = 1
logo.Position.Column = 1
logo.Position.ColumnSpan = 4
```

An in-memory image can also be used as the source. It is encoded as a PNG data
URL when assigned:

```xpscript
Dim logoImage As New XPImage(320, 120, "#336699")
Dim logo As New UIImage("logo")
logo.Source = logoImage
Call form.Add(logo)
```
The assigned image is snapshotted as PNG. [ui-image-xpimage-source.xps](../samples/ui-image-xpimage-source.xps)
is the executable regression for this behavior.

Image fields are presentation-only. They are not written to bound JSON data.

The image source and alternative text can be changed after creation:

```xpscript
logo.Source = "assets/new-logo.png"
logo.ImageAltText = "Updated company logo"
```

Server-rendered web and browser WebAssembly render Image as an HTML `img` element. Desktop and MAUI Windows resolve local app assets from the executable directory first and the `xpscript run` working directory second. HTTP(S) and base64 `data:image/...` sources are also supported. Local files, HTTP responses and decoded image data are limited to 32 MiB; image data URI text is bounded to the Base64 expansion of that byte limit plus its header. Ordinary paths and URLs remain limited to 4,096 characters. Local paths cannot traverse parent segments or symbolic links/reparse points. `ImageCertificateValidation` applies to MAUI Windows remote image fetches, using `Strict` by default, with the same explicit `AllowSelfSigned` and `Insecure` modes as the other image hosts. Android reads packaged `assets/...` files with read-only file access and checks that every existing path segment stays inside an application assets directory.

## WebView

Desktop uses the native WebView backend. Server-rendered web and browser WebAssembly render the same UIForm WebView field as an HTML `iframe`.

```xpscript
Dim browser As New UIWebView("preview")
browser.Label = "Preview"
browser.Source = "https://example.com"
Call form.Add(browser)
```

If `Html` is supplied, web backends render it through `iframe.srcdoc`. Otherwise `Source` is used as the iframe URL.

On Android, `Source` accepts HTTP/HTTPS URLs, app asset paths, and `about:blank`.
Other URI schemes and arbitrary local file paths are rejected. `Html` is
caller-supplied content and should be treated as trusted application input.

The .NET MAUI Windows destination accepts HTTP/HTTPS, `about:`, and `data:` URLs,
plus relative application asset paths that stay under the executable directory.
It supports initial `Source`/`Html`, `Navigate`, `NavigateToString`, `Refresh`,
`Stop`, `GoBack`, `GoForward`, `CanGoBack`, `CanGoForward`, `InvokeScript`,
`UserAgent`, `Background`, and `ShowPrintUI`. Other URI schemes and paths
containing parent segments are rejected. PDF export uses WebView2 and writes to
the supplied path. Cookie reads and clear operations use the current WebView
URL; set/delete require the shared name/domain/path arguments. Cookie changes
use the WebView2 profile. Clipboard editing, adapter info, and the native
platform handle are not yet implemented by the MAUI host.

On MAUI Windows, `InvokeScript` returns a string representation of the
JavaScript result: strings are returned without JSON quotes, booleans as
`true` or `false`, numbers and objects as JSON text, and `null` as an empty
string.

Create a `UIVideo` component with a YouTube embed URL in `Source` to show a YouTube player on desktop, web, WASM and mobile. Set `RunOnLoad = True` to request autoplay; browser/device autoplay policies still apply.

`PlaybackPosition` and `Duration` use milliseconds on every host. Media event
`EventValue.position` and `EventValue.duration` use the same unit; unavailable
durations are represented as `Null` where the host can report that state.

Audio and video sources accept HTTP/HTTPS URLs, packaged application asset paths,
and matching `data:audio/...` or `data:video/...` URLs. Data media sources are
limited to 32 MiB. Image data URLs remain limited to `data:image/...`. The
MAUI Windows destination uses WebView2 media elements for Audio and Video and
dispatches play, pause, ended, and error events through the UIForm callback
dispatcher. Interactive MAUI playback and event callback verification is still
pending.

## Default OK and Cancel buttons

`ShowDefaultButtons` controls the built-in OK and Cancel buttons. The default is `True`.

```xpscript
form.ShowDefaultButtons = False
```

Custom buttons created with the UIForm button APIs are independent of this property.

When the built-in buttons are visible:

- `OK` validates the form and commits submitted field changes to the object or object-root JSON document supplied with `BindData`.
- `Cancel` does not commit submitted changes.
- If no JSON object or document has been bound, there is no external data object to update.
- Image and WebView controls are presentation-only and are never written to bound JSON data.

These rules apply consistently to desktop, server-rendered web and browser WebAssembly UIForms.
