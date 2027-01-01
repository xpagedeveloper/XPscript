# UIForm

Desktop UIForms also support an embedded native browser control. See [UIForm WebView](uiform-webview.md).

Create map and document viewer controls as components and attach them with
`form.Add(component)` or `grid.Add(component)`. `UIMap` opens
`https://www.openstreetmap.org/` by default and therefore uses the existing
WebView backend on desktop, server-rendered web and Browser-WASM. Use the
component's `Source` property when a different map URL is required.

`UIDocumentViewer` is WebView-backed in ordinary desktop apps and the MAUI
Windows app. Set `Source` to a URL or app asset path, or to a PDF `Byte()` from
`ReadBytes()` for an inline PDF up to 2 MiB. Set `Html` to display a UTF-8 HTML
string directly. PDF rendering uses the client WebView's built-in PDF support
when available; no additional PDF NuGet package is required. Example:
`document.Source = ReadBytes("assets/report.pdf")` or
`document.Html = "<html><meta charset='utf-8'>...</html>"`. Server-rendered web,
Android and Browser-WASM hosts retain their own component support behavior.

`UIForm` is the shared XPScript form model for desktop, server-rendered web and browser WebAssembly applications. Fields can bind to a `XPJsonObject` or object-root `XPJsonDocument`. The same form definition is rendered by the active UI backend.

## Basic form

```xpscript
Dim data As New XPJsonObject
Dim form As New UIForm("Customer")
Dim result As String

Call form.BindData(data)
Dim nameField As New UIText("name")
nameField.Label = "Name"
Dim emailField As New UIEmail("email")
emailField.Label = "Email"
Dim companyField As New UIText("company")
companyField.Label = "Company"
Call form.Add(nameField)
Call form.Add(emailField)
Call form.Add(companyField)
nameField.Required = True

result = form.ShowDialog()
```

The form title belongs to the top-level form container. On the web it is rendered before the field grid.

Desktop forms keep default and form-level action buttons in a fixed footer.
Buttons attached to a component grid are placed in that grid alongside its
fields.

`UIForm` inherits `Background` from `UIComponent`. Set it to a color such
as `"#E8F0FF"` to change the form surface. A `ShowToast` call uses the active
form's background color on every host, including the separate desktop toast
window.

Every component exposes `Padding` (a uniform number of pixels) and `Background`
(a color string). Set them on a grid, Card, Panel, or ScrollView to style its
surface. Desktop, MAUI Windows, Android, server-rendered web, and Browser-WASM
apply these properties where the host renders that component.

An explicit `UIScrollView` is bounded to 320 pixels on every host and scrolls
its own content vertically and horizontally as needed. Keep long collections
inside one ScrollView when possible; nested ScrollViews are supported, but each
maintains its own bounded scroll area.

## Clearing fields and forcing a refresh

Every UI component with a value has `Clear()`, which removes its current value. Choice controls expose `SetOptions(values)`, `AddOption(text)`, `AddOption(text, value)`, `GetOptionsList()`, `GetOptionsJson()`, and `ClearOptions()`. A string option uses the same text and value. Object options use `tag` for displayed text and `value` for the value stored in the form data. `SetOptions` accepts an XPJson array or an ordinary XPscript array/list containing strings and/or objects with `tag` and `value` properties. `GetOptionsList()` returns the option values; `GetOptionsJson()` returns objects with `text` and `value` properties. `AddOption` ignores an option whose stored value is already present; the existing option and its display text remain unchanged. `SetOptions` rejects duplicate values in the replacement list. `Options` is the available-choice list. `SelectedValue`, `SelectedValues`, and `Values` are read/write properties for the current selection; `Values` is an alias of `SelectedValues`. `SetSelectedValues(values)` assigns the same selection. Assign one value to `SelectedValues` or `Values` on a single-select control, or an array/XPJson array for multi-select controls. Display text is normalized to its corresponding option value. `ClearOptions()` clears all configured options, including cached lookup/autocomplete results, and clears the field's current selection. These methods change the shared AST form model; call `RefreshForm()` when an already displayed form must be rendered again immediately with the new option list.

```xps
Dim country As New UIComboBox("country")
country.Label = "Country"
Call form.Add(country)
Call country.AddOption("SE")
Call country.AddOption("NO")
country.SelectedValue = "SE"
Call country.AddOption("Sweden", "SE")
Dim values As Variant
values = country.GetOptionsList()
Dim optionsJson As XPJsonArray
Set optionsJson = country.GetOptionsJson()
Call country.Clear()
Call country.ClearOptions()
Call country.AddOption("DK")
Call form.RefreshForm()
```

`RefreshForm()` is available through the AST UIForm route on Android, desktop, server-rendered web and browser-WASM. It only re-renders the current model. Android applications can call `ShowDialog()` from the script entry point to wait for `OK`, `Cancel`, or a custom action. Custom actions return the button name passed to `AddButton`; registered handlers run before the result is returned. Submitted field values are applied before a desktop or Android modal call returns. Browser-WASM publishes the result and values through the `xpscript:form-result` event after its handler runs. Server-rendered web returns the button name from the form POST. Use the modeless `Show(False)` path from Android UI callbacks. See the [Android modal form regression](../samples/android-uiform-modal-regression.xps) for a runnable example with validation.

## Shared control appearance

### Tab containers and tab appearance

Use a tab container when a form has tabbed content. `TabPlacement` belongs to
the container, not the form. `VisibleTab` reads the active tab and
`SetVisibleTab(name)` selects one. The object returned by `AddTab` exposes
`Background`, `FontColor`, `Font`, `FontSize`, and `Bold` for the tab header.
Each has a selected-state counterpart: `SelectedBackground`,
`SelectedFontColor`, `SelectedFont`, `SelectedFontSize`, and `SelectedBold`.
These settings are rendered by desktop, Android, server-rendered web, and
Browser-WASM hosts.

```xpscript
Dim form As New UIForm("Settings")
Dim tabs As Variant
Dim generalTab As Variant
Set tabs = form.AddTabContainer("settingsTabs")
Set generalTab = tabs.AddTab("general", "General")
generalTab.Background = "#E8F0FF"
    generalTab.FontColor = "#111111"
generalTab.Font = "Arial"
generalTab.FontSize = 14
generalTab.Bold = True
    generalTab.SelectedBackground = "#3366CC"
    generalTab.SelectedFontColor = "#FFFFFF"
    generalTab.SelectedFontSize = 16
    generalTab.SelectedBold = True
Call tabs.AddTab("advanced", "Advanced")
tabs.TabPlacement = "Bottom"
Call tabs.SetVisibleTab("general")
```

### Component identity and hierarchy

Every UI component exposes a writable `Id`, a read-only `Type`, and a read-only `Parent`. IDs are optional but must be unique within the form. `UIForm.Components` returns all controls registered on the form, while `GetComponentById(id)` returns one component (or `Nothing`) and `GetComponentsByType(type)` returns an array of matching components. A field assigned to a named grid has that grid as its parent; the grid's parent is the form.

Component-first construction is available for the component types listed below.
`form.Add(component)` adds a new component to the form; `grid.Add(component)`
adds it to an explicit grid. Both return `True` on success and `False` when the
component cannot be attached. `Insert(existingId, component)` inserts directly
after a child with the matching ID and returns `False` when the ID is missing.
`UIPanel`, `UICard` and `UIScrollView` also accept children through `Add` and
`Insert`, using the same single-parent move and Boolean return behavior.
An attached component may be moved by adding it to another parent; its identity
is retained and the form registry remains unique. Legacy `Add...Field` factories still exist in the internal compatibility runtime, but are retired from the AST API and cannot be called from XPscript.

Button and field layout is configured on the component object using
`component.Position.Row`, `.Column`, `.ColumnSpan`, and `.RowSpan`. Media
playback time uses the separate `PlaybackPosition` property. Fields expose
enabled/read-only/placeholder/tooltip and buttons expose visible/enabled/style/
icon/image settings on the component object. The corresponding name-based
setters are removed from the AST API. Internal compatibility methods remain in
the generated runtime for existing internal callers, but XPscript code must use
the component-owned properties and methods.

Setting `grid.Enabled = False` disables controls inside that grid while leaving
them visible. Each child retains its own `Enabled` value, so re-enabling the grid
restores the state configured on every child, including children individually
set to disabled.

For reactive web forms, assign a region to its target component and configure
the source component's refresh target:

```xpscript
cityField.RegionId = "cityRegion"
Call countryField.SetRefreshOnChange("cityRegion", "RefreshCities")
```

`SetRefreshOnChange(targetRegion)` may omit the handler name when the target
region is refreshed without a server-side handler. Region IDs and handler names
are validated when assigned. When the source field's change event is dispatched,
the configured handler runs and the action response requests the target region.
Web partial-request transport and region replacement still need host-level AST
verification.

Direct procedure assignment supports `OnClick`, `OnDoubleClick`, `OnRightClick`,
`OnFocus`, `OnBlur`, `OnChange`, `OnKeyDown`, and `OnKeyUp` on fields and
buttons. `UIForm.OnRightClick` receives every right-click within the form,
including clicks on fields and components that do not define a component-level
`OnRightClick`. If a component also defines `OnRightClick`, both the form and
the component handler run. This applies to `UIWebView`, `UIDocumentViewer`,
`UIRichText`, ordinary fields, lists, and buttons. `UICarousel.OnChange` runs after the selected slide changes and passes
the zero-based slide index in `UIEventObject.EventValue`; `CarouselIndex` is
updated before the handler runs. `UIListView` supports pointer, focus and keyboard events; it does not
support `OnChange`. `UIAutoComplete` and `UILookup` also support `OnSearch`. Assign the
name of a `Sub` or `Function`; handlers may have no parameters or one
`UIEventObject` parameter. `EventType` is lowercase and prefixed with `on`:
`onclick`, `ondoubleclick`, `onrightclick`, `onfocus`, `onblur`, `onchange`,
`onkeydown`, `onkeyup`, `onplay`, `onpause`, `onended` or `onerror`. Keyboard
`EventValue` is a
JSON object with the character or key name in `key`, a physical keyboard code
in `code` (for example `KeyK`), and modifier flags. `EventId` is the component
ID when one is set, and is empty when it is not. For ordinary field events,
`EventValue` contains the new field value. A `UIListView` pointer event instead
places the clicked row
object in `EventValue` and exposes the current selection through `SelectedItems`
and the list's `GetSelectedRows()` method. `OnSearch` receives the current
query as `EventValue`; return an XPJsonArray of `{text, value}` options to
replace the suggestions. The shared runtime dispatch and desktop interaction
are covered by focused probes; Android rendered interaction still requires a
local API 36 emulator or device.

For a multi-select field's `OnChange`, `EventValue` is an XPscript array and
`Values` exposes its selected strings as a read-only list. Use `ValueCount` and
`GetValue(index)` for indexed access; the index is zero-based. For example,
`evt.GetValue(0)` returns the first selected option value.

An application can create multiple forms. On mobile, web, and browser-WASM AST targets, `Show` activates the form and hides the other registered forms; the most recently shown form is the top form, and hiding it reveals the previous form. On Windows, Linux, and macOS, each `Show` opens/activates its own window and other forms remain visible.

```xps
Dim form As New UIForm("Example")
Dim grid As UIFormGrid
Set grid = form.AddGrid("main", 2)
Dim nameField As New UIText("name")
nameField.Label = "Name"
nameField.Id = "customer-name"
Call grid.Add(nameField)
nameField.Position.Row = 1
nameField.Position.Column = 1
nameField.Position.ColumnSpan = 2
Print nameField.Parent.Type       ' Grid
Print nameField.Parent.Parent.Type ' UIForm
Print form.GetComponentById("customer-name").Type
```

Container controls can own other components through the same object model. The
child remains in `UIForm.Components`, while `Parent` points to the container.
Only components from the same form may be attached, and cycles are rejected.

```xps
Dim panel As New UIPanel("details")
Dim title As New UIText("title")
panel.Label = "Details"
title.Label = "Title"
Call form.Add(panel)
Call form.Add(title)
If Not panel.Add(title) Then Error 5, "Panel could not add title"
Print title.Parent.Id       ' details
Print panel.Children(0).Id  ' title
```

Appearance properties are read/write and are applied consistently on Windows, Linux, macOS, server-rendered web and browser-WASM. Set defaults on the form before adding controls; a value assigned directly to a field or button overrides the form default.

```xpscript
Dim nameField As New UIText("name")
Dim saveButton As New UIButton("save")
Dim form As New UIForm("Customer")

form.CornerRadius = 12
form.DefaultControlWidth = 320
form.DefaultControlHeight = 48
form.DefaultFont = "Arial"
form.DefaultFontSize = 16

nameField.Label = "Name"
Call form.Add(nameField)
nameField.CornerRadius = 20
nameField.Width = 400
saveButton.Label = "Save"
saveButton.TabIndex = 2
saveButton.HotKey = "Ctrl+S"
saveButton.OnClick = SaveCustomer
Call form.Add(saveButton)
saveButton.Height = 56

Sub SaveCustomer(evt As UIEventObject)
    Print "Save clicked: " & evt.EventId
End Sub
```

`TabIndex` sets the integer priority for keyboard traversal across UI fields and buttons. The lowest eligible value is visited first; values can be assigned in any order and do not need to be consecutive. Equal values retain component order. When inserting a control after another control with the same `TabIndex`, the inserted control follows it in keyboard traversal. Disabled, hidden, non-focusable, and non-tab-stop controls are skipped. `HotKey` on a button assigns a keyboard shortcut chord; for example, `Ctrl+S` activates the same button action as a click. Assign it directly with `saveButton.HotKey = "Ctrl+S"`. `HotKey` differs from `AccessKey`: a hotkey is a chord that invokes the button, while an access key is a single control mnemonic/access key. MAUI Windows forwards field and button access keys to native UI Automation and routes an invoked button access key through the button's normal click handler. See [UIForm accessibility](uiform-accessibility.md) for supported MAUI Windows keys and modifiers.

`UIForm.CornerRadius` is propagated to existing and subsequently added fields and buttons. `DefaultControlWidth`, `DefaultControlHeight`, `DefaultFont` and `DefaultFontSize` work the same way. UI components and `UIButton` expose `CornerRadius`, `Width`, `Height`, `Font` and `FontSize` as read/write properties. Dimensions and font sizes must be greater than 0 and no greater than 10000; `CornerRadius` must be between 0 and 1000. `Nothing` clears an optional dimension or font size.

`UIButton.Result` is the string returned when a button completes a form. It
defaults to the button ID; set it when the application needs a separate result
value. A button with `OnClick` is an event action and leaves the form open.
An unhandled button completes the form and Browser-WASM publishes the result
and current field values in `xpscript:form-result`.

```xpscript
Dim form As New UIForm("Appointment")
Dim save As New UIButton("save")
save.Label = "Save appointment"
save.Result = "appointment-saved"
Call form.Add(save)
```

## Fields

Construct components before attaching them to a form. Use
`UIText`, `UITextArea`, `UINumber`, `UICheckBox`, `UIRadioButton`, `UISwitch`,
`UIDate`, `UIDateTime`, `UITime`, `UIMonth`, `UIColor`, `UIEmail`, `UIUrl`,
`UIPassword`, `UIComboBox`, `UIListBox`, `UIListView`, `UIImage`, `UIWebView`,
and `UIButton` with a name, configure the component, then call
`form.Add(component)` or `grid.Add(component)`. `Add` and `Insert` return a
Boolean. A component belongs to one parent at a time; adding it elsewhere moves
the same instance. Set layout using the component's `Position` object. For
example, `name.Position.Row = 1`, `name.Position.Column = 1`, and
`name.Position.ColumnSpan = 6`. Choice controls configure their values through
`SetOptions`, `AddOption`, and `ClearOptions` directly on the component. The
read/write `SelectedValue` and `SelectedValues` properties control the current
selection. Assign an XPscript array or XPJson array to `SelectedValues` to
restore a saved multi-selection. `Options` is the available-choice list, while
the selected properties represent the current form data.
`Enabled` is a read/write property on every UI component. Setting it to
`False` disables the component without hiding it. A disabled grid disables its
descendants in the rendered UI while preserving each descendant's own
`Enabled` value, so re-enabling the grid restores their individual states.
Form-level field factories such as `AddTextField`, `AddImage`, `AddAudio` and
`AddLookupField` are not part of the AST API. Create a component with `New
<ConcreteComponent>(id)`, configure it, then attach it with `form.Add(component)`
or `grid.Add(component)`. `GetField(name)` remains available for looking up an
already attached component by its binding name.


```xps
Dim form As New UIForm("Appointment")
Dim meeting As New UIDateTime("meeting")
meeting.Label = "Meeting"
Dim name As New UIText("name")
name.Label = "Name"
Call form.Add(meeting)
Call form.Add(name)
```

The constructor surface also includes `UIFile`, `UIMultiSelect`,
`UIMultiListBox`, `UICheckBoxGroup`, `UITel`, `UIWeek`, `UIDecimal`,
`UICurrency`, `UIRichText`, `UIHidden`, `UIIcon`, `UICard`, `UIPanel`,
`UIScrollView`, `UICarousel`, `UISeparator`, `UISpacer`, `UIProgressBar`,
`UIActivityIndicator`, `UIAudio`, `UIVideo`, `UIMap`, `UIDocumentViewer`, and
`UICameraPreview`. Component event
properties currently support click, double-click, right-click, focus, blur,
change, key-down and key-up on fields and buttons. `UIAudio` and `UIVideo` also
support `OnPlay`, `OnPause`, `OnEnded` and `OnError`. A handler can take no
parameters or one `UIEventObject` parameter. Cross-host interaction parity is
still in progress.

`UICameraPreview` has platform-specific capture behavior. Android provides CameraX preview and a sandboxed photo capture method through its native host. The generated `UICameraPreview` API does not expose a capture method yet. Desktop and web use their file input fallbacks.

Construct each control with its concrete component class, configure it, then
attach it using `form.Add(component)` or `grid.Add(component)`. For example:

```xpscript
Dim name As New UIText("name")
name.Label = "Name"
name.Required = True
name.MinLength = 2
name.MaxLength = 100
name.RegexPattern = "^[A-Za-z ]+$"
Call form.Add(name)
```

Configure validation on the component: `Required`, `MinLength` and `MaxLength`
for text, email, URL, telephone and rich-text controls;
`SetNumberRange(minimum, maximum)` for number, range, decimal and currency
controls; and `RegexPattern` for supported text-entry
controls. Form-level field factories are retired from the AST API; construct a
concrete component and attach it with `form.Add(component)` or `grid.Add(component)`.
`Password` is available on `UIText` and `UIPassword`. `SelectionMode` is
available on combo boxes, list boxes, multi-list boxes, radio groups and
checkbox groups. Unsupported component/property combinations are compile-time
errors. `Required` is available on data-entry components except `UIHidden`;
`RegexPattern` is available on text-entry components only.

A field name is also its JSON binding key. Creating or rendering an empty field does not by itself create a missing JSON key. A supplied value creates or updates the key.

## ListBox and MultiListBox

`ListBox` allows one selected option. Its bound value is a scalar string.

```xpscript
Dim country As New UIListBox("country")
country.Label = "Country"
Call country.AddOption("Sweden", "SE")
Call country.AddOption("Norway", "NO")
Call country.AddOption("Denmark", "DK")
Call form.Add(country)
```

`MultiListBox` allows several selected options. Its bound value is a `XPJsonArray` of strings. Use `GetFieldValues(name)` when you want the selected values as a `XPJsonArray` regardless of the current backing value.

```xpscript
Dim data As New XPJsonObject
Dim selected As New XPJsonArray
Dim values As Variant
Dim markets As New UIMultiListBox("markets")

Call selected.Add("SE")
Call selected.Add("DK")
Call data.Set("markets", selected)
Call form.BindData(data)

markets.Label = "Markets"
Call markets.AddOption("SE")
Call markets.AddOption("NO")
Call markets.AddOption("DK")
Call form.Add(markets)

values = markets.SelectedValues
Print CStr(values.Count)
```

`AddOption` and `ClearOptions` work with `UIComboBox`, `UIRadioButton`,
`UIListBox`, `UIMultiListBox`, `UIMultiSelect`, `UICheckBoxGroup`, `UILookup`
and `UIAutoComplete`. `UIListView` uses its JSON rows and `AddColumn` API instead
of choice options. Submitted values are checked against the configured option
list before they are written to bound data. Initial/default values are read
from the form's bound data for every control type that exposes a value.

Configure options on the component object. Its `AddOption(value)`, `ClearOptions()` and read/write `SelectedValue` property keep options and selection attached to that component. Options and values are changed through component properties and methods; there is no form-level named-field setter.

The same ListBox APIs are used on desktop, server-rendered web and browser-wasm. Desktop uses native Avalonia list controls. Server-rendered web uses HTML `select` controls. Browser-wasm uses DOM `select` controls and returns multiple selections as an array.

## Separator and Spacer

Create structural elements as components and attach them like other UI objects. They are not data-entry fields and are never written to bound `XPJsonObject` data.

```xpscript
Dim form As New UIForm("Customer")
Dim name As New UIText("name")
name.Label = "Name"
Dim separator As New UISeparator("details_separator")
Dim email As New UIEmail("email")
email.Label = "Email"
Dim spacer As New UISpacer("actions_spacer")
Call form.Add(name)
Call form.Add(separator)
Call form.Add(email)
Call form.Add(spacer)
```

Separator and Spacer participate in the same grid as normal fields. Give them a name so they can be positioned with the grid API.

```xpscript
Dim form As New UIForm("Customer")
Dim grid As New UIGrid("customer_grid")
Call form.Add(grid)
Call grid.Add(name)
Call grid.Add(separator)
Call grid.Add(email)
Call grid.Add(spacer)
grid.Position.ColumnSpan = 12
name.Position.ColumnSpan = 6
separator.Position.ColumnSpan = 12
email.Position.ColumnSpan = 6
spacer.Position.ColumnSpan = 12
```

Server-rendered web uses a Bootstrap-compatible horizontal rule for Separator and an empty spacing block for Spacer. Desktop and browser-wasm preserve the same structural intent through their UI backends.

## Placeholder and Tooltip

Set `field.Placeholder` for text-entry controls. Supported field types are `TextField`, `TextArea`, `PasswordField`, `EmailField` and `UrlField`.

```xpscript
Dim nameField As New UIText("name")
nameField.Label = "Name"
Call form.Add(nameField)
nameField.Placeholder = "Enter the customer name"
```

Set `field.Tooltip` to add help text to normal data-entry fields.

For `UILookup` and `UIAutoComplete`, set `RemoteSearch = True` to query an HTTP JSON endpoint as the user types. Configure `Source`, `SearchParameter`, `ValueParameter`, `ValueMember`, `LabelMember`, `RemoteSearchMinChars` and `RemoteSearchMaxResults`. The endpoint must return a JSON array of objects. The configured label member is shown in the native picker and the configured value member is stored and submitted. The URL's existing query parameters are preserved; the search parameter and `limit` are added or replaced. On MAUI Windows, requests are debounced and cancelled when superseded or when the form closes. Responses over 1 MiB are rejected. An assigned `OnSearch` handler takes precedence and receives the query through `UIEventObject.EventValue`.

```xpscript
Dim customer As New UILookup("customer")
customer.Label = "Customer"
customer.RemoteSearch = True
customer.Source = "https://example.test/customers"
customer.SearchParameter = "term"
customer.ValueParameter = "key"
customer.ValueMember = "key"
customer.LabelMember = "name"
customer.RemoteSearchMinChars = 2
customer.RemoteSearchMaxResults = 25
Call form.Add(customer)
```

```xpscript
nameField.Tooltip = "The name shown in customer lists"
```

The same metadata is used by all UI backends. Desktop maps placeholder text to the Avalonia `PlaceholderText` property and tooltip text to `ToolTip`. Server-rendered web uses HTML `placeholder` and `title` attributes. Browser-wasm sets the corresponding DOM properties.

Placeholder and tooltip values can be changed from UI event handlers. Reactive updates send the changed metadata with the normal UIForm state response.

Empty text clears an existing placeholder or tooltip. Hint text rejects control characters. Placeholder text is limited to 512 characters and tooltip text to 1024 characters.

## Date and time ranges

UIForm supports range validation for date and time controls. The same rules are enforced by desktop, server-rendered web and browser-wasm.

```xpscript
Dim birthday As New UIDate("birthday")
Dim startTime As New UITime("start_time")
Dim meeting As New UIDateTime("meeting")
Dim billingMonth As New UIMonth("billing_month")
Call form.Add(birthday)
Call form.Add(startTime)
Call form.Add(meeting)
Call form.Add(billingMonth)
Call birthday.SetDateRange(CDate("2020-01-01"), CDate("2030-12-31"))
Call startTime.SetTimeRange(CDate("2026-01-01T08:00:00"), CDate("2026-01-01T18:00:00"))
Call meeting.SetDateTimeRange(CDate("2026-01-01T08:00:00"), CDate("2026-12-31T18:00:00"))
Call billingMonth.SetMonthRange(CDate("2026-01-01"), CDate("2026-12-01"))
```

Each range is configured on its matching field object. `UIDate` provides `SetDateRange`, `UITime` provides `SetTimeRange`, `UIDateTime` provides `SetDateTimeRange`, and `UIMonth` provides `SetMonthRange`. XPscript `Date` values can hold both date and time; `DateTime` is an alias for the same value type. All four setters require `Date`/`DateTime` values and reject strings at compile time. `SetDateRange` compares only the calendar date, `SetTimeRange` only the time of day, `SetDateTimeRange` the complete value, and `SetMonthRange` the year and month. Reading `SelectedValue` or calling `GetFieldValue(name)` for a date, time, datetime, or month field returns an XPscript `Date` value. Web inputs are parsed into that value type on submission, then formatted for display and transport.

UIForm date/time values use a host-neutral, timezone-free local value: `UIDate` is `yyyy-MM-dd`, `UITime` is `HH:mm` (or `HH:mm:ss` when seconds are present), `UIDateTime` is `yyyy-MM-dd'T'HH:mm` (or with `:ss` when seconds are present), and `UIMonth` is `yyyy-MM`. This is a field value format, not a timezone conversion; UIForm does not shift values to UTC or the device timezone. Web controls show their native localized picker UI while preserving these invariant submitted values. Android and desktop controls use platform picker display conventions and serialize the same values. Keyboard layout, spoken accessibility, and device-specific locale presentation depend on the host and still need platform interaction verification.

The minimum value must not be greater than the maximum value. Server-side validation is authoritative. Web and browser-wasm also map the configured limits to native HTML `min` and `max` constraints for immediate client-side feedback.

## Grid layout

The form is the top container. Add a grid with a configurable number of columns:
`AddGridColumns(columns)` creates the form's default grid component and sets its
column count. There is no separate form-level grid-column setter.

```xpscript
Dim grid As Variant
Set grid = form.AddGridColumns(12)
```

`12` is the number of columns in a full row. For explicit placement, set the component's writable `Position` properties. Rows and columns are 1-based; spans must fit in the form or parent grid.

```xpscript
form.GetField("name").Position.Row = 1
form.GetField("name").Position.Column = 1
form.GetField("name").Position.ColumnSpan = 6
form.GetField("email").Position.Row = 1
form.GetField("email").Position.Column = 7
form.GetField("email").Position.ColumnSpan = 6
form.GetField("company").Position.Row = 2
form.GetField("company").Position.Column = 1
form.GetField("company").Position.ColumnSpan = 8
form.GetField("status").Position.Row = 2
form.GetField("status").Position.Column = 9
form.GetField("status").Position.ColumnSpan = 4
```

With a 12-column grid this produces two rows: `name 6 + email 6`, then `company 8 + status 4`. Position is owned by each component, so the same properties work for fields and buttons.

Use `AddNewRow()` only when you want an explicit row break:

```xpscript
form.GetField("name").Position.Row = 1
form.GetField("name").Position.Column = 1
form.GetField("name").Position.ColumnSpan = 4
form.GetField("email").Position.Row = 2
form.GetField("email").Position.Column = 1
form.GetField("email").Position.ColumnSpan = 6
```

The email field starts a new row even though eight columns remained on the previous row.

## Complete web form

```xpscript
[Anonymous]
[Get]
[Post]
Sub Index()
    Dim data As New XPJsonObject
    Dim form As New UIForm("Customer")
    Dim grid As UIFormGrid
    Dim result As String
    Dim name As New UIText("name")
    Dim email As New UIEmail("email")
    Dim company As New UIText("company")
    Dim status As New UIText("status")

    Call form.BindData(data)
    name.Label = "Name"
    email.Label = "Email"
    company.Label = "Company"
    status.Label = "Status"
    name.Required = True
    Call form.Add(name)
    Call form.Add(email)
    Call form.Add(company)
    Call form.Add(status)

    Set grid = form.AddGrid("customer", 12)
    Call grid.Add(name)
    Call grid.Add(email)
    Call grid.Add(company)
    Call grid.Add(status)
    name.Position.Row = 1
    name.Position.Column = 1
    name.Position.ColumnSpan = 6
    email.Position.Row = 1
    email.Position.Column = 7
    email.Position.ColumnSpan = 6
    company.Position.Row = 2
    company.Position.Column = 1
    company.Position.ColumnSpan = 8
    status.Position.Row = 2
    status.Position.Column = 9
    status.Position.ColumnSpan = 4

    result = form.ShowDialog()
    If result = "OK" Then
        Response.ContentType = "application/json; charset=utf-8"
        Response.Write(data.Stringify())
    End If
End Sub
```

## Web rendering

Desktop UIForms support `Top`, `Left`, `Right` and `Bottom` positions in pixels. Each defaults to `-1` (ignored); setting both edges of one axis is rejected. Use `Call form.Center()` to center a form, and `Call form.BringToFront()` to activate and raise it above other UIForm windows.

Web UIForm uses Bootstrap 5.3.8 styling. The runtime loads the Bootstrap stylesheet once per response and applies Bootstrap form, grid and button classes. The title is outside the field grid so explicit field layout cannot move it below the controls.

On GET, `ShowDialog()` renders the form and returns `Pending`. On POST, it reads submitted values, performs form validation, updates the bound data and returns `OK` when accepted.

HTML labels, names, values, placeholders and tooltips are encoded before rendering.

## Desktop rendering

Desktop UIForm uses the same form definition, fields, binding and layout intent. The desktop backend renders native desktop controls instead of Bootstrap HTML. Web-only styling does not change desktop rendering.

## MAUI Windows

Select the separate .NET MAUI Windows host with `xpscript compile app.xps --platform maui-windows` (or `ast-compile`). This does not change ordinary desktop targets, which continue to use `win-x64` or `win-arm64`. The host renders text/password/textarea, checkbox/switch, numeric and range controls, date/time/date-time/month pickers, choice controls, nested grids/panels/scroll regions, buttons, list views, images, audio/video, WebView and the WebView-backed DocumentViewer, progress/activity indicators, separators, spacers, carousel, camera preview, and file selection. Choice options preserve separate display text and returned values; multi-value fields return arrays. Buttons and list clicks use the shared UIForm event dispatcher. Password values stay out of initial host payloads and are submitted only on acceptance. WebView and DocumentViewer support HTTP/HTTPS/about/data URLs, packaged app asset paths, HTML content, navigation, refresh/stop, history, script invocation, print preview/PDF export, cookies, user agent/background, clipboard/edit commands, and adapter information. Cookie reads and clear operations use the current WebView URL; set/delete use the WebView2 profile. WebView rejects other URI schemes and asset traversal. `PlatformHandle` is unsupported because MAUI does not expose a stable native window handle. Audio/video use WebView2 media elements and route playback events through UIForm; interactive media playback and callback checks remain open. Map remains unsupported in MAUI. Native ListView pointer input, file/camera picking, media, WebView navigation, and additional value paths still need Windows interaction coverage; accessibility and styling parity also remain incomplete.

MAUI Windows MultiListBox preserves selections through native `OnChange` callbacks. The Windows interaction regression selects `North` and `West`; the second callback receives both selected values, and submitting the form returns `SelectedValues` as the JSON array `["North","West"]`.

## Platform component support snapshot

This matrix describes the renderers currently present in the repository. “Browser” means both server-rendered web UIForms and Browser-WASM, which share the HTML/JavaScript control renderer. A check means a renderer mapping exists; it does not claim that every interaction has been manually verified on every operating system. Desktop refers to the Avalonia desktop host (Windows, Linux and macOS). Android also uses Avalonia, but has a separate, smaller host.

| Component group | Browser web / WASM | Desktop | Android |
| --- | --- | --- | --- |
| Text input, multiline, checkbox | Yes | Yes | Partial: multiline and checkbox; basic text uses fallback |
| Password, email, URL, hidden, number, decimal, currency, telephone, week | Yes | Partial: password and numeric family have explicit editors; other types may use text fallback | Partial: hidden is preserved on submit; week has an editor; other types may use text fallback |
| Date, time, date-time, month, color | Yes: native HTML color input | Yes: HSV swatches and editable hex value | Partial: HSV swatches and editable hex value; other pickers use text fallback |
| Select, lookup/autocomplete, list and choice groups | Yes | Yes | No dedicated choice editor in the current host |
| Range/slider, progress, activity indicator | Yes | Yes | No dedicated mapping in the current host |
| Icon, separator, spacer, card/panel, scroll view | Yes | Yes | No dedicated mapping in the current host |
| Image, audio, video, camera preview | Yes | Partial: image is available; audio/video use the existing WebView media backend; camera preview is a placeholder button | Yes: image/audio/video/camera preview have host-specific paths |
| WebView, tabs and grid layout | Yes | Partial: WebView and tab handling; grid is primarily field layout | Partial: WebView source/HTML/navigation subset; tabs and named-grid layout are handled by the host |
| File field, rich text, list view, carousel | Yes | Partial: file picker button; rich text falls back to multiline text; other controls vary | No dedicated renderer mapping in the current host |

`UIColor` uses a native HTML color input in server-rendered web and Browser-WASM. Desktop and Android provide an editable `#RRGGBB` text value and an 18-by-8 HSV swatch popup; selecting a swatch updates the editable value. Validation and submitted values use the same `#RRGGBB` format on all hosts. The desktop picker and submitted value are covered by the headless ColorField probe; Android popup interaction still requires an API 36 emulator or device.

`UIIcon` is a display component. A nonempty `AccessibleName` takes precedence over `Label`; server-rendered web exposes that text as the image's accessible name and hides the glyph text from assistive technology. Unlabeled icons are decorative. Desktop and Android render the glyph using the host text style. UIIcon sizing properties and high-contrast behavior are not yet consistent across typed UI hosts.

The Android host constructs dedicated controls for `CheckBox`, `TextArea`, `Video`, `CameraPreview`, `Audio`, `ColorField`, `Image` and embedded `UIListView`; unrecognized field types fall back to `TextBox`. The ListView displays configured row columns, supports single/multiple selection, and dispatches selection, click and double-tap events. The desktop host has explicit editor mappings for the types shown as supported or partial above. Browser rendering is broader and should be checked against the HTML renderer when adding new component types.

The matrix is a source review snapshot, not an exhaustive interaction test report. Android device interaction still requires separate emulator/manual checks.

## Carousel images

Assign a one-dimensional array of XPImage objects to `UICarousel.Source`.
Assignment replaces the slides and resets `CarouselIndex` to zero. The renderer
uses PNG snapshots taken at assignment. Reassign after editing an image.
Invalid entries raise error 13 and leave the previous slides intact.
Browser-WASM displays the slide at `CarouselIndex`. Set `CarouselLoop` to
wrap at either end and `CarouselAutoAdvance` to the interval in milliseconds.
Zero disables automatic advancement.

```xpscript
Dim slides As New UICarousel("slides")
Dim cover As New XPImage(320, 180, "#336699")
Dim detail As New XPImage(320, 180, "#ff9900")
slides.Source = Array(cover, detail)
Call form.Add(slides)
```

## UIListView on web

Use `customers.BindData(rows)` or `customers.Data = rows` to replace the rows.
Both accept an XPJsonArray or a document with an array root and clear the selection.

Create a `UIListView` as a form component, configure its JSON array and columns,
then add it directly to the form or to a grid. `MultiSelect` controls whether
one or several rows can be selected. Click, double-click and right-click
handlers receive a `UIEventObject`; its `EventValue` (also `Item` and
`SelectedItem`) is the clicked row object, even when that click removes it
from the current selection. In a
multi-select list, `GetSelectedRows()` and `GetSelectedValues(fieldName)` return
the complete current selection. The selected row objects are also stored in
the form's JSON data under the list component's name, so they are available
through `form.Data` alongside other component values.
Clearing the selection, disabling multi-select while several rows are selected,
or replacing the row data also updates the form data immediately so it cannot
retain rows from the previous selection. Adding a list component initializes
its form data entry to an empty array before any row is selected.

In Browser-WASM, hold Ctrl or Command while clicking to toggle individual
rows when `MultiSelect` is enabled. `EventValue` identifies the clicked row
and `SelectedItems` contains the resulting selection.

```xpscript
Sub Main()
    Dim form As New UIForm("Customers")
    Dim grid As New UIGrid("results")
    Dim rows As New XPJsonArray
    Dim row As New XPJsonObject
    Dim customers As New UIListView("customers")

    Call row.Set("id", "42")
    Call row.Set("name", "Ada")
    Call rows.Add(row)
    customers.Label = "Customer results"
    customers.Data = rows
    customers.MultiSelect = True
    Call customers.AddColumn("id", "ID")
    Call customers.AddColumn("name", "Name")
    customers.OnClick = CustomerClicked
    customers.OnDoubleClick = CustomerDoubleClicked
    customers.OnRightClick = CustomerRightClicked

    Call form.Add(grid)
    Call grid.Add(customers)
    Call form.Show()
End Sub

Sub CustomerClicked(evt As UIEventObject)
    Print evt.EventValue.Get("name")
End Sub

Sub CustomerDoubleClicked(evt As UIEventObject)
    Print evt.Item.Get("name")
End Sub

Sub CustomerRightClicked(evt As UIEventObject)
    Print evt.SelectedItem.Get("name")
End Sub
```
