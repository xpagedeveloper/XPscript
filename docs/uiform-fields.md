# Extended UIForm fields

XPScript UIForm supports additional data-entry fields for web and desktop applications.

Value-bearing UI components support `Clear()`. Text, email, URL, telephone
and rich-text components support `MinLength` and `MaxLength`. Number, range,
decimal and currency components support `Minimum`, `Maximum` and
`SetNumberRange`. Choice components (`UIComboBox`, `UIRadioButton`, `UIListBox`,
`UIMultiListBox`, `UIMultiSelect`, `UICheckBoxGroup`, `UILookup` and
`UIAutoComplete`) support `ClearOptions()` and `AddOption(value)`.
`UIListView` uses JSON row data and columns instead of choice options. Use
`form.RefreshForm()` after changing a displayed form when the new state must be
visible immediately. Construct controls with their concrete classes and attach
them using `form.Add(component)` or `grid.Add(component)`.

## FileField

```xpscript
Dim attachment As New UIFile("attachment")
attachment.Label = "Attachment"
Call attachment.SetFileOptions(".pdf,image/*", 8388608, True)
Call form.Add(attachment)
```

On web forms this uses multipart/form-data. A single file is stored in `form.Data` as a JSON object. With `multiple=True`, the value is a JSON array. Each uploaded file contains:

```json
{
  "fileName": "document.pdf",
  "contentType": "application/pdf",
  "length": 12345,
  "base64": "..."
}
```

The configured per-file maximum is enforced before the value is exposed to the form. The supported maximum configuration is 64 MiB per file. On web/WASM this is an HTML upload field; on Windows desktop and MAUI Windows it is a native file-picker button that reads the selected file and returns the same validated JSON file object. `CameraPreview` is the picker control that returns a selected image path. Android remains capability-dependent until the picker result is connected to the generated UI host.

Assign `UIFile.OnChange` to a procedure name to handle a successful native selection. The handler runs after all selected files pass the `Accept` and `MaxFileBytes` checks and the field value has been updated. `EventValue` contains the selected file object, or an array of file objects when `Multiple = True`. Cancelled selections and rejected files do not dispatch `OnChange`.

`UIFile.SetFiles(files)` accepts an XPscript array or `XPJsonArray` containing objects with `fileName`, `contentType` and `base64`. It validates Base64, the configured `MaxFileBytes`, `Accept` and `Multiple` settings, then stores the same JSON object used by web uploads. With `Multiple = False`, `SelectedValue` is the file object (or an empty string when cleared); with `Multiple = True`, it is an array of file objects. `length` is computed from decoded bytes and is not accepted from caller input.

## MultiSelect

```xpscript
Dim roles As New UIMultiSelect("roles")
roles.Label = "Roles"
Call roles.AddOption("admin")
Call roles.AddOption("editor")
Call form.Add(roles)
```

The stored value is a `XPJsonArray`.

## CheckBoxGroup

```xpscript
Dim features As New UICheckBoxGroup("features")
features.Label = "Features"
Call features.AddOption("api")
Call features.AddOption("reports")
Call form.Add(features)
```

The web renderer uses a checkbox for each option. The stored value is a `XPJsonArray`.

## TelField

```xpscript
Dim phone As New UITel("phone")
phone.Label = "Phone"
phone.MinLength = 0
phone.MaxLength = 64
Call form.Add(phone)
```

The web renderer uses `input type="tel"`. XPScript does not impose one global phone-number format.

## WeekField

```xpscript
Dim week As New UIWeek("week")
week.Label = "Week"
Call form.Add(week)
```

Values use ISO week form such as `2026-W34` and are validated before they are stored.

## DecimalField

```xpscript
Dim amount As New UIDecimal("amount")
amount.Label = "Amount"
Call amount.SetNumberRange(-1000000, 1000000)
Call form.Add(amount)
```

The value is parsed using invariant decimal syntax and stored as a numeric JSON value.

## CurrencyField

```xpscript
Dim price As New UICurrency("price")
price.Label = "Price"
price.CurrencyCode = "SEK"
Call price.SetNumberRange(0, 1000000)
Call form.Add(price)
```

The currency code is display metadata. The stored value is numeric. Currency codes must contain three ASCII letters.

## RichTextField

```xpscript
Dim description As New UIRichText("description")
description.Label = "Description"
description.MinLength = 0
description.MaxLength = 100000
Call form.Add(description)
```

On the web, RichTextField stores HTML and is rendered with TinyMCE 7. Desktop falls back to a multiline text editor.

TinyMCE can use Tiny Cloud or a locally hosted TinyMCE installation. Configuration is read from `xpscript-ui.json` in the current application directory or beside the executable.

Tiny Cloud, default configuration:

```json
{
  "tinyMce": {
    "mode": "cloud",
    "scriptUrl": "https://cdn.tiny.cloud/1/no-api-key/tinymce/7/tinymce.min.js"
  }
}
```

`scriptUrl` may be omitted in cloud mode. XPScript then uses the default Tiny Cloud URL above. A Tiny Cloud API-key URL can be supplied instead.

Local/self-hosted TinyMCE:

```json
{
  "tinyMce": {
    "mode": "local",
    "scriptUrl": "/assets/tinymce/tinymce.min.js"
  }
}
```

The local URL must be an application-relative path beginning with `/`, or an absolute HTTPS URL. The application is responsible for actually serving the configured local TinyMCE files.

Environment variables override the JSON file. This is useful for IIS, containers and deployment pipelines:

```text
XPSCRIPT_TINYMCE_MODE=local
XPSCRIPT_TINYMCE_SCRIPT_URL=/assets/tinymce/tinymce.min.js
```

Allowed modes are `cloud` and `local`. Local mode requires a script URL. Invalid modes or URLs fail explicitly instead of silently falling back to another source.

Rich-text HTML is application data. Treat it as untrusted HTML when rendering it outside the editor. Apply an allow-list HTML sanitizer before placing stored HTML into pages where arbitrary HTML execution would be unsafe.

## UILookup

LookupField loads its options from an HTTP endpoint. This is useful when the lookup data comes from an XPS file that in turn reads Supabase, Domino REST, or another REST API.

Static lookup mode loads the option array when the form is created. Configure
the endpoint and field names on the component:

```xpscript
Dim customer As New UILookup("customerId")
customer.Label = "Customer"
customer.Source = "https://app.example.com/api/customer-options.xps"
customer.ValueMember = "id"
customer.LabelMember = "name"
Call form.Add(customer)
```

The endpoint must return a JSON array:

```json
[
  { "id": "c1", "name": "Customer One" },
  { "id": "c2", "name": "Customer Two" }
]
```

`ValueMember` and `LabelMember` select the JSON properties used as the stored
value and display label. Their defaults are `value` and `label`.

```xpscript
Dim customer As New UILookup("customerId")
customer.Label = "Customer"
customer.Source = url
Call form.Add(customer)
```

Lookup endpoints must use an absolute HTTP or HTTPS URL. Static mode accepts up to 5000 option rows. The web renderer uses a select control. Desktop currently uses its existing select control.

### Server-side lookup search

For large datasets, set `RemoteSearch = True`. XPScript then does not preload
the endpoint. The browser requests matching rows as the user types.

```xpscript
Dim customer As New UILookup("customerId")
customer.Label = "Customer"
customer.Source = "https://app.example.com/api/customer-options.xps"
customer.ValueMember = "id"
customer.LabelMember = "name"
customer.RemoteSearch = True
customer.SearchParameter = "q"
customer.ValueParameter = "value"
customer.RemoteSearchMinChars = 2
customer.RemoteSearchMaxResults = 25
Call form.Add(customer)
```

The browser searches with requests such as:

```text
GET /api/customer-options.xps?q=fred&limit=25
```

When the form is submitted, XPScript validates the selected value against the backend instead of trusting a value posted by the browser:

```text
GET /api/customer-options.xps?value=c123&limit=2
```

The endpoint must therefore support both the configured search parameter and exact-value parameter. The `limit` parameter is a requested upper bound. The endpoint should enforce its own maximum as well.

The server-side search endpoint returns the same JSON-array format as static lookup mode. Server-side search is intended primarily for same-origin XPS endpoints. Cross-origin endpoints must allow the browser request through CORS.

## UIAutoComplete

`UIAutoComplete` uses the same JSON endpoint contract as `UILookup`:

```xpscript
Dim product As New UIAutoComplete("productId")
product.Label = "Product"
product.Source = "https://app.example.com/api/product-options.xps"
product.ValueMember = "id"
product.LabelMember = "name"
Call form.Add(product)
```

Static mode uses an HTML datalist. The selected/stored value is the value property, not the display label. Desktop currently maps AutoCompleteField to the existing select control.

Server-side autocomplete uses the same component-owned remote-search settings:

```xpscript
Dim product As New UIAutoComplete("productId")
product.Label = "Product"
product.Source = "https://app.example.com/api/product-options.xps"
product.ValueMember = "id"
product.LabelMember = "name"
product.RemoteSearch = True
product.SearchParameter = "q"
product.ValueParameter = "value"
product.RemoteSearchMinChars = 3
product.RemoteSearchMaxResults = 20
Call form.Add(product)
```

The web renderer performs a debounced search after the configured minimum number of characters. The visible label and stored value remain separate. The posted value is validated server-side using the exact-value lookup before it is accepted.

For a local provider on WASM, Android or desktop, register a function that receives the current type-ahead text and returns an `XPJsonArray` of option values:

```xpscript
Dim product As New UIAutoComplete("product")
product.Label = "Product"
product.Source = "https://unused.local/provider"
Call form.Add(product)
product.OnSearch = FindProducts

Function FindProducts(query As String) As XPJsonArray
    Dim result As New XPJsonArray
    Call result.Add(query & " result")
    Set FindProducts = result
End Function
```

The provider is called on each change event with the text currently typed. Its returned list replaces the field options and is sent back to the control. This local provider can also be used with `LookupField`; remote endpoint search remains available for server-rendered web and WASM forms.

## Example XPS lookup endpoint

The endpoint can use any existing XPScript database or HTTP client. For server-side mode, inspect `Request.Query` and apply the filter to the backend instead of loading the complete table.

Conceptually, the endpoint should implement these two request forms:

```text
?q=search text&limit=25
?value=exact-id&limit=2
```

It should then return the same JSON array:

```json
[
  { "id": "c1", "name": "Customer One" }
]
```

The implementation can use `XPHttpDbSupabase`, `XPHttpDbDominoRest` or `XPHttpClient`. Keep authentication and authorization on the lookup endpoint. Do not expose database service credentials to browser code.

## Dirty tracking

All stored field values participate in normal UIForm dirty tracking. Changes appear through:

```xpscript
form.IsDirty
form.DirtyFields
```

If a value is restored to its clean baseline, its field name is removed from `DirtyFields`.
