# UIForm accessibility

UIForm includes its accessibility, focus and validation runtime as part of the standard UIForm surface on desktop, server-rendered web and browser WebAssembly. This keeps one consistent metadata contract for ordinary fields, media controls, validation and focus behavior across all UIForm hosts.

Shared UI component properties: `AccessibleName`, `AccessibleDescription`, `AccessibleHelpText`, `AccessibleLive`, `AccessibilityHidden`, `Focusable`, `IsTabStop`, `TabIndex`, `HasFocus`, `AccessKey`, and `HotKey`. These rules apply to ordinary desktop UIForms as well as MAUI. `TabIndex` is an integer priority for Tab and Shift+Tab navigation across fields and buttons: the lowest eligible value is visited first, so values may be assigned in any order and need not be consecutive. For equal values, controls keep their component insertion order; inserting a control after another control with the same `TabIndex` puts it after that control in traversal too. Disabled, hidden, non-focusable, or non-tab-stop controls are skipped. Example:

```xpscript
nameField.TabIndex = 30
saveButton.TabIndex = 10
cancelButton.TabIndex = 20
```

Tab order is Save, Cancel, Name. The order can differ from the order those objects were added when their `TabIndex` values differ. Assign a shortcut directly to a button:

```xpscript
Dim saveButton As New UIButton("save")
saveButton.Label = "Save"
saveButton.HotKey = "Ctrl+S"
Call form.Add(saveButton)
```

`HotKey` is a `+`-separated modifier chord followed by one key name. Modifiers are `Ctrl` or `Control`, `Alt`, and `Shift`; examples include `Ctrl+S`, `Control+Shift+F2`, and `Alt+Enter`. On MAUI Windows, key names must be names from the Windows virtual-key enum (for example `A`, `F2`, `Enter`, `Escape`, `Space`, or `Left`). Unsupported modifier combinations or key names are ignored by that host. `Meta`/`Cmd`/`Win` are supported by the desktop host where available, but are not supported by the current MAUI Windows accelerator mapping.

`HotKey` and `AccessKey` are different. `HotKey` is a keyboard shortcut chord that activates its assigned button, usually with modifiers (for example `Ctrl+S`). `AccessKey` is one key associated with a control as an access or mnemonic key; it does not define a modifier chord. MAUI Windows forwards access keys to native UI Automation and routes an invoked button access key through the button's normal click handler.

Field function: `Focus()`.

Form API: `InitialFocus`, `FocusedField`, `Focus(name)`, `FocusFirst()`, `FocusFirstInvalid()`, `FocusNext()`, `FocusPrevious()`, `ValidationErrors`, `HasValidationErrors`, `GetValidationErrors`, `ValidationSummary`, `FocusFirstError`, `AnnounceValidationErrors`, and `Announce(message[, priority])`. Manual errors belong to a field: `field.SetValidationError(message)` and `field.ClearValidationError()`.

Desktop maps metadata to Avalonia Automation properties, native focus/tab navigation and `DataValidationErrors`. Button shortcuts are handled by the shared Avalonia desktop host on Windows, Linux and macOS.

Server-rendered web maps the same model to HTML accessibility primitives:

- visible field labels use native `label for` associations
- `AccessibleName` becomes `aria-label`
- `AccessibleDescription` and `AccessibleHelpText` are emitted as associated help text through `aria-describedby`
- validation errors use `aria-invalid`, per-field alert text and an optional linked validation summary
- `ValidationSummary` renders a summary with links to each invalid field
- `FocusFirstError` makes the first invalid focusable field the initial focus target when no explicit `InitialFocus` is set
- `AnnounceValidationErrors` controls whether the summary is exposed as an assertive live alert
- `AccessibleLive` and `Announce()` map to ARIA live regions
- `AccessibilityHidden`, `Focusable`, `IsTabStop`, `TabIndex`, `InitialFocus` and `AccessKey` are reflected in HTML focus/accessibility attributes
- built-in OK/Cancel controls are grouped as form actions
- `Image` uses its alt text and is non-focusable by default
- `WebView` uses an accessible iframe title and participates in the configured focus order

Browser WebAssembly uses the same metadata contract in the client-side renderer.

On MAUI Windows, `AccessibleLive = "Polite"` and `AccessibleLive = "Assertive"` set the corresponding WinUI live-region priority. `UIForm.Announce(message[, priority])` uses the requested `Polite` or `Assertive` priority as well; unsupported or omitted values default to `Polite`. Native screen-reader delivery still depends on Windows accessibility settings and needs interactive verification.

Built-in labels remain the accessible-name default. Use `AccessibleName` only when the visible label is insufficient. For `Image`, provide meaningful alt text when the image conveys information; use an empty alt text for decorative images.
