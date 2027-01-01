# UIForm WebView

Desktop UIForms can embed a native browser control on Windows, Linux and macOS with `AddWebView`.

Properties: `Source`, `Html`, `UserAgent`, `Background`, `CanGoBack`, `CanGoForward`, `AdapterInfo`, `PlatformHandle`.

Functions: `Navigate`, `NavigateToString`, `InvokeScript`, `GoBack`, `GoForward`, `Refresh`, `Stop`, `ShowPrintUI`, `PrintToPdf`, `Copy`, `Cut`, `Paste`, `SelectAll`, `Undo`, `Redo`, `GetCookies`, `SetCookie`, `DeleteCookie`, `ClearCookies`.

Live functions require the form to be visible. Configure `Source`, `Html`, `UserAgent` and `Background` before `Show` or `ShowDialog`.

Windows uses WebView2. macOS uses WKWebView. Linux uses WPE WebKit or WebKitGTK and requires the corresponding system runtime. Printing/PDF and edit command support depend on the platform adapter. Browser-WASM UIForms do not use NativeWebView.

`UIDocumentViewer.Source` accepts HTTP/HTTPS/about/data URLs and local files.
Relative file paths resolve under the application directory; absolute local
paths are also accepted. Parent-directory traversal and symbolic-link/reparse
point paths are rejected. `UIDocumentViewer.Html` takes precedence when set.
Ordinary `UIWebView` keeps its app-local asset path policy.

## .NET MAUI Windows

The `--platform maui-windows` host supports `Source`, `Html`, `UserAgent`,
`Background`, `CanGoBack`, `CanGoForward`, `Navigate`, `NavigateToString`,
`InvokeScript`, `GoBack`, `GoForward`, `Refresh`, `Stop`, `ShowPrintUI`,
`PrintToPdf`, `Copy`, `Cut`, `Paste`, `SelectAll`, `Undo`, `Redo`, `GetCookies`,
`SetCookie`, `DeleteCookie`, and `ClearCookies`.
`PrintToPdf` writes to the supplied path. Cookie reads and clearing are scoped
to the current WebView URL; setting and deleting use the WebView2 profile and
the shared name/domain/path arguments. `AdapterInfo` returns `WebView2 (MAUI
Windows)`. `PlatformHandle` is not available from the MAUI WebView wrapper.
Right-clicks on `UIWebView` and `UIDocumentViewer` are delivered to
`UIForm.OnRightClick`; a component-level `OnRightClick` also runs when set.

`UIDocumentViewer` also supports `ShowPrintUI()` and `PrintToPdf(path)` on
desktop and MAUI Windows. These methods print the document currently loaded by
the viewer; `PrintToPdf` writes the generated PDF to the supplied path.
