# XPscript programming skill

For a .NET MAUI Windows UIForm build, select the isolated destination with `xpscript ast-compile app.xps --platform maui-windows`. The current MAUI Windows host renders text/password/textarea, checkbox/switch, numeric and range controls, date/time/date-time/month/week/color pickers, choice controls, nested grids/panels/scroll regions/tabs, buttons, list views, images, audio/video, WebView and the WebView-backed document viewer, progress/activity indicators, separators, spacers, carousel, camera preview, and file selection. WebView and document viewer support navigation, history, script, print preview/PDF, cookies, user agent/background, clipboard/edit commands, and adapter information. Map remains an explicit unsupported capability. Native interaction evidence is incomplete for list and choice selection, file/camera pickers, media playback, WebView/document rendering, and many UI value/event paths. Some desktop styling/accessibility behavior also remains incomplete. Ordinary Windows desktop builds continue to use their existing target.

Use this skill when writing, reviewing, explaining, or modifying XPscript (`.xps`) programs.

For UI button keyboard shortcuts, set `UIButton.HotKey` directly, for example `saveButton.HotKey = "Ctrl+S"`. `HotKey` is a modifier chord that invokes the button action; `AccessKey` is a single access/mnemonic key and is not the same. MAUI Windows forwards field and button access keys to native UI Automation and routes an invoked button access key through the button's normal click handler. Use a `+`-separated chord with a supported modifier (`Ctrl`/`Control`, `Alt`, or `Shift`) and a Windows virtual-key name on MAUI Windows, such as `S`, `F2`, `Enter`, or `Escape`. MAUI Windows does not currently map Meta/Cmd/Win modifiers.

For UI keyboard traversal, assign integer `TabIndex` priorities to fields and buttons. Lower values are visited first; values can be sparse or assigned out of add order. Equal values keep component order; inserting an item after a tied item places it next in that tie group. Hidden, disabled, non-focusable and non-tab-stop controls are skipped.

For form-wide right-click handling, assign `form.OnRightClick = HandleRightClick`. The handler receives right-clicks from all fields and UI components, including `UIWebView`, `UIDocumentViewer`, and rich-text fields. A component's own `OnRightClick` handler runs in addition to the form handler.

For live accessibility updates on MAUI Windows, set `AccessibleLive` to `"Polite"` or `"Assertive"`. `UIForm.Announce(message[, priority])` accepts the same priorities and defaults to `"Polite"` for omitted or unsupported values. Native screen-reader delivery should be verified with Windows accessibility tools.

For `UIDocumentViewer`, set `Source` to a URL or app asset path, or assign a PDF `Byte()` from `ReadBytes()` (up to 2 MiB). Set `Html` to display a UTF-8 HTML string directly in the WebView-backed component. On desktop and MAUI Windows, call `ShowPrintUI()` to open native printing or `PrintToPdf(path)` to write the currently loaded document to a PDF file.

`UIGrid` inherits shared `UIComponent` properties such as `Padding` and `Background`. Assign `grid.Background = "#E8F0FF"` or `grid.Padding = 8` to style its surface and inner spacing.

## Goal

Produce idiomatic XPscript that matches the repository's current compiler/runtime behavior. Prefer repository documentation and samples over assumptions based on VB, LotusScript, PowerShell, PHP, C#, or other similar languages.

## Source of truth

For UI forms, component-first construction uses names without a `Field`
suffix where the type is a field control, including `UIText`, `UINumber`,
`UIDate`, `UIDateTime`, `UITime`, `UIMonth`, `UIColor`, `UIEmail`, `UIUrl`,
`UIPassword`, `UIComboBox`, `UIListBox`, `UIListView`, `UIImage`, `UIWebView`,
`UIFile`, `UIMultiSelect`, `UICheckBoxGroup`, `UITel`, `UIRichText`,
`UISeparator`, `UISpacer`, `UIProgressBar`, `UIActivityIndicator`, `UIAudio`,
`UIVideo`, `UIMap`, `UIDocumentViewer`, and `UICameraPreview`. Configure each
component and attach it with `form.Add(component)`
or `grid.Add(component)`. `Add` and `Insert` return Boolean success values.
Container components such as `UIPanel`, `UICard` and `UIScrollView` also accept
children with `Add` and `Insert`.
Use the component's `Position` object for row, column and span layout.
Declare controls with their concrete component type or the shared `UIComponent`
base type; `UIFormField` is retired. Form-level field factory methods are retired from
the AST API; construct a concrete component and attach it with `form.Add` or
`grid.Add`. `form.GetField(name)` remains a compatibility lookup
for existing fields.
`UIText.Password = True` masks displayed input while the component retains the
real selected value. Assign event handlers directly with component properties
such as `nameField.OnChange = NameChanged` or `saveButton.OnClick = Save`; a
handler takes no arguments or one `UIEventObject` argument. For a button, set
`Label` and `OnClick`, then attach it with `form.Add(button)`. See `docs/uiform.md`
for supported events, payloads, component types and executable samples.

`Enabled` is a read/write property on UI components. A disabled grid disables
its descendants in the rendered form but leaves them visible. Each descendant
keeps its own `Enabled` value; enabling the grid again restores those individual
settings, including controls that were already disabled.
`TabIndex` is available on fields and buttons for keyboard traversal order.
Assign a button's `HotKey` to a modifier chord such as `"Ctrl+S"` to activate
its normal click action in Windows, Linux and macOS desktop apps.
`Width` and `Height` are optional positive pixel dimensions on constructible UI
components. Leave them unset to use the host's default sizing.

Set mandatory validation with `field.Required = True` and text validation with
`field.RegexPattern = "^[A-Z]+$"`. Assign an empty string to `RegexPattern` to
clear the rule. See `docs/uiform-regex-validation.md` for supported text
components and validation behavior.

For UI refresh configuration, set `targetComponent.RegionId` and call
`sourceComponent.SetRefreshOnChange(targetRegion [, handlerName])`. This
configures component metadata; verify host-specific partial-refresh behavior
against `docs/uiform.md` before relying on it in a web application.

Assign an array of XPImage objects to `UICarousel.Source`, for example
`slides.Source = Array(cover, detail)`. Reassign after editing the images.
Assign an XPImage object to `UIImage.Source` to use an in-memory image; the
component stores a PNG snapshot. File paths and supported media URLs remain
valid string values for `UIImage.Source`.

`UIFile.SetFiles(files)` accepts an XPscript array or `XPJsonArray` of objects
with `fileName`, `contentType` and `base64`. The component validates the
decoded byte length against `MaxFileBytes`, and validates `Accept` and
`Multiple`; it stores `length` from the decoded bytes. `SelectedValue` is one
file object when `Multiple = False` and an array when `Multiple = True`.

`UIListView` is supported by strict AST as a component attached to a UIForm.
Use `list.BindData(rows)` or assign the array to
`list.Data`; both reset selection. Add columns with `AddColumn(name, label)`,
configure `MultiSelect`, assign component handlers directly
(`list.OnClick = ListClicked`), then attach with `form.Add(list)` or
`grid.Add(list)`. These handlers accept no parameter or one `UIEventObject`
parameter. The event object provides the selected row in `EventValue`, `Item`
or `SelectedItem`; use `GetSelectedRows()` and `GetSelectedValues(fieldName)`
for all selected rows or values. Call `form.ShowDialog()` to render
the form component.

For UIForm events, handlers may also receive one `UIEventObject` parameter.
Ordinary field changes put the new field value in `EventValue`; keyboard events
put a JSON object with `key`, `code`, and modifier flags there. UIListView row
pointer events put the clicked row object in `EventValue` and expose the
resulting selection through `SelectedItems` and `GetSelectedRows()`. Keyboard
events put the character or key name in `key`, physical key code in `code`
(for example `KeyK`), and modifier flags in the JSON `EventValue`. `EventId`
is the component ID, or an empty string when no ID was assigned. `EventType`
is lowercase and prefixed with `on`, such as `onclick`, `onchange`, `onkeydown`,
or `onplay`. `UIAutoComplete` and `UILookup` support
`OnSearch`; return an XPJsonArray of `{text, value}` options to replace the
suggestions.

For native MAUI Windows remote search without an `OnSearch` procedure, set
`RemoteSearch = True` and configure `Source`, `SearchParameter`,
`ValueParameter`, `ValueMember`, `LabelMember`, `RemoteSearchMinChars` and
`RemoteSearchMaxResults`. The endpoint returns a JSON array of objects. The
configured label is displayed; the configured value is stored and submitted.
Existing URL query parameters are preserved and `limit` is sent with the
configured maximum. Requests are debounced and cancelled when superseded or
when the form closes. Responses larger than 1 MiB are rejected. An assigned
`OnSearch` procedure takes precedence over direct HTTP lookup.

For a choice component, `SelectedValues` and `Values` read or replace the
current selection; `SetSelectedValues(values)` assigns it. `Values` aliases
`SelectedValues`. Multi-select components accept an XPscript array or XPJson
array. For a multi-select field's `OnChange`, `EventValue` is an XPscript
array. Read the selected strings with `evt.Values`, `evt.ValueCount`, or the
zero-based `evt.GetValue(index)` method.

The legacy runtime contains a standalone list dialog path, but its
`SetOnSelectCallback`, `SetOnDoubleClickCallback` and `ShowDialog` members are
not exposed on the current strict AST surface. Do not write new standalone
list-dialog code against these unbound methods. See
`samples/ui-list-view-events.xps` for direct component event assignment and
`samples/ui-list-view-core.xps` for the component data API.

When syntax or behavior is uncertain, consult these files in this order:

1. `docs/language-reference.md` — language syntax and built-ins.
2. `docs/api-reference.md` — runtime objects and higher-level APIs.
3. `docs/forall-iteration.md` — the common `ForAll` iterable contract.
4. `docs/file-io-reference.md` — filesystem and file I/O.
5. Feature references such as `docs/native-xml.md`, `docs/notes-mime-entity.md`, `docs/regex.md`, `docs/sqlite.md` and `docs/mssql.md`.
6. `samples/*.xps` and `demo/**/*.xps` — executable examples.
7. Compiler/runtime implementation only when documentation is ambiguous.

Do not invent a built-in or class member because it exists in a related language.

For regular expressions, use `RegexValidate(source, pattern)` for a Boolean
match check and `RegexMatch(source, pattern)` for the full matched strings as
an array. See `docs/regex.md` for limits and error behavior.

Use `LenB`, `InstrB`, `LeftB`, `RightB` and `MidB` when positions and counts
refer to encoded bytes. `InstrB(text, search)` starts at byte 1;
`InstrB(start, text, search)` uses a one-based byte start. These functions use
UTF-8 by default. Put `Option Charset "latin-1"`, `Option Charset
"iso-8859-1"`, or `Option Charset "windows-1252"` in a source file to select
its source decoding and runtime byte/text-file encoding. Other supported .NET
code-page names work too. UTF-8, UTF-16, and UTF-32 BOMs are recognized and
take precedence only when decoding source bytes. An explicit `Option Charset`
still controls runtime byte operations such as `LenB` and text-file encoding.
Each included file uses its own directive or BOM for source decoding. Invalid bytes produce a source-encoding
diagnostic. Byte slicing can divide a multibyte character; choose boundaries
that match the selected encoding. See the string built-in entries in
`docs/language-reference.md`.

On Android, call `UIForm.ShowDialog()` from the script entry point to wait for `OK` or `Cancel`. Read submitted fields after `OK`. From an Android UI callback, use `Show(False)` for a modeless form.

Use `ShowToast(message [, kind [, position [, durationSeconds]]])` for a
nonblocking notification. `kind` is `Normal` or `Warning`; `position` is
`TopLeft`, `TopRight`, `BottomLeft` or `BottomRight`; duration defaults to
5 seconds and is limited to 1–30 seconds. The toast includes a close button.
WebUI, Browser-WASM and Android overlay the current form; desktop opens a
separate borderless window at the requested screen corner.

Use a receiver to call a class member that shares a built-in name. For example, `item.JsonParse()` calls the class method and uses its Optional defaults. The unqualified `JsonParse(text)` can resolve to the global parser.

For `XPImage`, assign a file path or base64 data URI to `image.Src` to load it; check `IsLoaded` and `LoadError` for the result. `XPImage.Load(source)` returns an image or raises an error. Information properties such as `Width` are read-only; `Src` is writable. See `docs/xpimage/index.md`.

Enum members may share names with runtime values such as `Application` and `Body`. Qualify the enum constant with its enum type, for example `ReservedValueScope.Application`, to select that member.

Use `[JsonName("json-property")]` immediately before a class field to control
its JSON property name for `JsonStringify` and `XPJsonDocument.ToObject`. See
the class section of `docs/language-reference.md` and
`samples/native-json-regression.xps`.

When a declared class has a field and method with the same name, `item.JsonParse` accesses the field and `item.JsonParse(...)` calls the method. Use `Me.JsonParse` to access the field from within the same-named function.

The normal CLI `compile` and `run` commands use the AST compiler. Use `ast-compile` or `ast-run` to make that selection explicit. The legacy command aliases `legacy-compile`, `compilev1`, `legacy-run` and `runv1` are disabled.

Combine source files with `Include "path.xps"`. Absolute paths are accepted; otherwise the path is relative to the file containing the directive. A bare filename means that file's directory, and `../` may appear one or more times at the start to move up directories. Prefer relative paths for cross-platform projects. `[Compile:folder]` is unsupported.

## Core language model

XPscript identifiers are case-insensitive and the language is VB/LotusScript-like, but it has its own runtime and compatibility rules. String matching with `Like` is case-sensitive by default; `Option Compare NoCase` switches it to case-insensitive matching. `Like` patterns support `*`, `?`, `#`, and bracket character classes, including negated classes such as `[!0-9]`.

Use apostrophe comments or a line-start `Rem` comment (followed by whitespace or end-of-line). The current AST compiler supports both. The independent pre-migration 0.9.3 source baseline rejects `Rem`; the packaged executable labelled 0.9.3 is AST-routed and does not prove legacy support. See the comments section in `docs/language-reference.md`.

Integer size literals support case-insensitive `kb`, `mb`, and `gb` suffixes. They use powers of 1024 and produce a `Long` (`100mb` is `104857600`); decimal values and overflowing results are invalid. Use the documented language reference as the source of truth.

`DefBool`, `DefByte`, `DefCur`, `DefDbl`, `DefInt`, `DefLng`, `DefSng`, `DefStr` and `DefVar` set the default type for matching local, `Static` and array declarations, function results and native declarations when `As` is omitted. Untyped scalar procedure parameters remain Variant-compatible under the default-ByRef calling convention. For example, `DefInt A-C` makes an untyped `Dim Amount` and `Static Apple` Integer values. Explicit `As Type` declarations take precedence. Compiler regression fixtures cover locals, `Static` storage, arrays, function results, module/class parameter compatibility and native declarations.

Exponentiation (`^`) accepts `Integer`/`Long` and floating-point operand combinations and returns `Double`.

`Integer` and `Long` arithmetic uses 64-bit values, including native API values whose CLR type is `Int32` but whose XPscript surface type is `Integer` or `Long`. See the arithmetic entry in `docs/language-reference.md`.

`TypeName` reports the runtime representation: integral literals and `Integer`/`Long` locals stored as 64-bit values report `LONG`, including an `Integer` local defaulted by `DefInt`; `CInt(value)` returns a 32-bit value and reports `INTEGER`. See the [TypeName regression](../../tests/ast-compile-probe/typename-64bit-runtime.xps).

Use `Fix(number)` to truncate toward zero; it differs from `Int(number)` for negative fractions. `Round(number [, places])` returns a Double, rounds exact midpoint ties to the nearest even digit, converts fractional `places` to an integer, and accepts negative `places` to round left of the decimal point. `Weekday(date [, firstDay])` returns 1–7 relative to a first day numbered Sunday=1 through Saturday=7; the default is 1, and `Weekday(Null)` returns `Null`. `Sqr(number)` requires a nonnegative value and raises a runtime error for negative input. `Rnd()` returns a `Single`; `Rnd(0)` repeats the latest generated value, and a negative argument reseeds the generator. `Randomize seed` makes the sequence repeatable on the same platform; `Randomize` without a seed uses `Timer` (a `Single` count of seconds since midnight rounded to hundredths). See the [LotusScript Randomize reference](https://help.hcl-software.com/dom_designer/14.5.1/basic/LSAZ_RANDOMIZE_STATEMENT.html) and [Timer reference](https://help.hcl-software.com/dom_designer/14.5.0/basic/LSAZ_TIMER_FUNCTION.html). `Str(number)` prefixes nonnegative values with a space. `Asc(text)` returns the first character code and raises a runtime error for `NULL` or empty input. XPscript `Date` values can hold both date and time; `DateTime` is an alias for the same value type. `CDate(...)`, `Date()`, and `Now()` return this value, and `TypeName` reports `DATE`. See `docs/date-time.md` and `samples/reference-runtime-batch2.xps`, `samples/reference-runtime-batch3.xps`, `samples/reference-runtime-batch5.xps`, `tests/ast-compile-probe/date-parts-next.xps` and the `sqr-negative-error`, `asc-empty-error` and `asc-null-error` regression fixtures for built-in examples and invalid input behavior.

Multiline string literals use `{...}` or `|...|`. Double the closing delimiter to include it in the value. Embedded line breaks are always LF (`Chr(10)`), independent of whether the `.xps` file uses CRLF or LF. See `samples/multiline-string-literals.xps`.

Prefer explicit declarations in generated programs:

```xpscript
Option Declare

Sub Main()
    Dim message As String
    message = "Hello from XPscript"
    Print message
End Sub
```

Inside a procedure, declare multiple locals with comma-separated declarators
and give each its own type, for example `Dim name As String, enabled As
Boolean`. Each local `Dim` declarator may also have its own initializer. See
`samples/local-multiple-declarations.xps` for an executable example.

At module scope, Notes object fields can keep typed storage when initialized
with an explicit-argument constructor such as
`Dim session As New NotesSession("notes.ini")`, or from a factory call or
member/property expression returning that same Notes type, for example
`Dim name As NotesName = session.CreateName("CN=Module/OU=AST/O=Example")` or
`Dim userName As NotesName = session.UserNameObject`.
The initializer runs before the entry procedure and a mismatched return type is
diagnosed. Parameterless `As New NotesSession()` retains compatibility storage
because runtime autodetection can return the Notes Nothing sentinel. See
`tests/ast-compile-probe/notes-session-identity.xps`.

An explicitly declared `Variant` can receive dynamic member calls such as
`parsed.Stringify()` even with `Option Declare`; undeclared variable names
remain subject to `Option Declare`. See `docs/language-reference.md` and
`tests/ast-compile-probe/json-reference.xps`.

Use `Sub ... End Sub` for procedures without a result and `Function ... End Function` for value-returning procedures.

Use `Exit Do` to leave the nearest enclosing `Do`/`Loop`, `Exit For` to leave the nearest enclosing numeric `For` loop, and `Exit ForAll` to leave the nearest enclosing `ForAll`, including when any statement is inside a nested loop. See the executable regressions under `tests/ast-compile-probe/exit-do*.xps`, `exit-for*.xps`, and `exit-forall*.xps`, plus the loop entries in `docs/language-reference.md`.

Procedure parameters default to `ByRef`. Passing writable storage aliases the caller's value; passing an expression uses temporary storage and does not copy changes back. Declare `ByVal` when the procedure should receive a value copy. See `docs/language-reference.md` and `samples/function-not-byref-regression.xps`.

`Type` declarations have value-copy semantics: `target = source` and passing a Type to a `ByVal` parameter copy its fields, nested Types, and array fields. Use `Class` and `Set` when shared object identity is intended. See `samples/type-value-copy.xps`, `samples/type-nested-value-copy.xps`, `samples/module-nested-type-value-copy.xps`, and `samples/type-byval-copy.xps`.

Functions return values by assigning to the function name:

Use `Static name As Type` inside a procedure when a local must retain its value across calls. The current compiler supports scalar storage, initializer-free arrays, Lists, Variant, Object and user-class references. `Static item As Object` starts as Nothing; use `Set item = New Object()` to create it once and retain it across calls. Strings begin empty and numeric/Boolean values begin at zero/false. Scalar explicit initializers are supported; complete initializer semantics remain pending. See `docs/ast-csharp-emitter.md`. This concerns procedure locals; classes and class members remain instance-based.

That assignment stores the current result and execution continues. `Exit Function` returns the stored result immediately; reaching `End Function` also returns it. Do not treat assigning the function name as an early return.

```xpscript
Function Add(a As Integer, b As Integer) As Integer
    Add = a + b
End Function
```

Optional parameters are supported:

For the experimental `ast-compile` path, omitted trailing Optional parameters execute real procedure bodies with fresh storage for omitted ByRef defaults. Explicit empty argument slots and complete constant/default validation remain pending; see `docs/ast-csharp-emitter.md`. Do not assume full Optional compatibility from this experimental subset.

```xpscript
Function Greeting(name As String, Optional prefix As String = "Hello") As String
    Greeting = prefix & " " & name
End Function
```

Use block control flow unless a repository sample proves a shorter form is supported:

`GoTo label` targets a case-insensitive label in the same Sub or Function. The AST compiler supports top-level `GoSub label` / `Return` blocks, sequential GoSubs, nested control-flow calls, loop calls and error handling inside extracted helpers, including `On Error GoTo` with `Resume label`. Prefer a Sub or Function for new code. See `docs/ast-gosub-lowering.md` and the executable GoSub fixtures in `tests/ast-compile-probe`.

`ForAll` supports XPJsonArray values as well as XPscript arrays, Lists, filesystem/database collections and classes with an `Iterator()` function. The JSON runtime regression verifies JSON-array iteration; see `docs/forall-iteration.md`.

For a declared List, `ForAll alias In values` exposes a writable element alias: assignment to the alias updates the List, and `ListTag(alias)` returns its tag. Prefer different alias names in nested loops for compatibility with published 0.9.3. The current compiler covers typed List declarations without initializers, alias reads/writes, tags, iteration snapshots and ByRef copy-back through supported procedure/method calls. The complete List API remains tracked separately. See `docs/forall-iteration.md` and `tests/ast-compile-probe/forall-list-alias.xps`.

Use `IsElement(values(tag))` to test for a List tag before reading its value. The current compiler supports declared and dynamically supplied Lists, returns False for a missing tag, and evaluates the tag expression once. See the executable List membership regressions for argument validation behavior.

Current compiler supports Sub and Function calls with matching typed ByRef List elements or ForAll aliases. It evaluates each List/tag once in argument order and passes a writable reference to the element, so repeated arguments for the same List element share one alias. `list-byref-copyback.xps`, `list-byref-multiple.xps`, `list-byref-shared-alias-runtime.xps` and `forall-list-byref*.xps` cover List ByRef mutations. Named Function wrappers also support forwarding ordinary ByRef parameters. Declare List parameters as `ByVal values List As Long` or `ByRef values List As Long`: ByVal shares the List object, while ByRef also allows replacing the caller's List reference. Functions can return Lists through `As Variant`; initialize a typed List with that result, for example `Dim values List As Long = MakeValues()`. IsElement accepts one keyed List access and checks dynamically supplied Lists without reading a missing element.

Current compiler procedures and class methods accept writable scalar and indexed Get/Let properties as ByRef arguments. Each receiver and index is evaluated once, and the accessor value is copied back after a successful call; a call that raises an error does not copy the property value back. Side-effecting receivers are supported. Read-only properties are rejected, and duplicate stable property locations share one alias. See `tests/ast-compile-probe/byref-property-next.xps` and `tests/ast-compile-probe/byref-indexed-property-next.xps`.

Use `Erase values(tag)` to remove one List entry or `Erase values` to clear all entries. Current compiler supports these forms for declared Lists, including safe removal of a missing tag and removals during ForAll snapshot iteration. Fixed and dynamic declared arrays support Erase across ranks, preserving bounds and element defaults; multidimensional Erase is covered by `tests/ast-compile-probe/multidimensional-erase-runtime.xps`. See also `tests/ast-compile-probe/redim-array.xps`.

A dynamic array keeps the rank established by its first `ReDim` even after `Erase`. A later `ReDim` may change its bounds, but must keep the same number of dimensions. See `tests/ast-compile-probe/dynamic-redim-rank-after-erase-error.xps` for the rank-change rejection case.

```xpscript
If value > 0 Then
    Print "positive"
ElseIf value < 0 Then
    Print "negative"
Else
    Print "zero"
End If
```

Rich-text navigator sections can be kept as `NotesRichTextSection` values for
checked title and expanded-state reads:

```xpscript
Dim section As NotesRichTextSection
Set section = navigator.GetFirstElement(4)
Print section.Title
Print section.IsExpanded
Dim barColor As NotesColorObject
Set barColor = section.BarColor
Print barColor.NotesColor
Dim titleStyle As NotesRichTextStyle
Set titleStyle = section.TitleStyle
Print titleStyle.FontSize
Call section.Recycle()
```

Rich-text table metadata can be read through a typed `NotesRichTextTable`:

```xpscript
Dim table As NotesRichTextTable
Set table = navigator.GetFirstElement(1)
Print table.RowCount
Print table.ColumnCount
Print table.RightToLeft
Call table.Recycle()
```

Rich-text navigator search and clone results can stay typed:

```xpscript
Dim navigator As NotesRichTextNavigator
Dim navigatorCopy As NotesRichTextNavigator
Set navigator = richText.CreateNavigator()
If navigator.FindFirstElement(navigator.RTELEM_TYPE_SECTION) Then
    Call navigator.SetCharOffset(0)
End If
Set navigatorCopy = navigator.Clone()
Call navigatorCopy.Recycle()
Call navigator.Recycle()
```

Create a typed rich-text range from a navigator position:

```xpscript
Dim richRange As NotesRichTextRange
Set richRange = richText.CreateRange()
If navigator.FindFirstElement(3) Then
    Call richRange.SetBegin(navigator)
    Call richRange.SetEnd(navigator)
    Print richRange.TextRun
End If
Call richRange.Recycle()
```

Paragraph styles keep tab results typed:

```xpscript
Dim paragraphStyle As NotesRichTextParagraphStyle
Dim tab As NotesRichTextTab
Set paragraphStyle = session.CreateRichTextParagraphStyle()
paragraphStyle.Alignment = 1
paragraphStyle.LeftMargin = 1440
Set tab = paragraphStyle.SetTab(1440, 0)
Print tab.Position
Call tab.Recycle()
Call paragraphStyle.Recycle()
```

## Classes and object lifetime

AST constructors accept `ByVal values List As Long` or `ByRef values List As Box`, including implicit ByRef and trailing Optional Lists. ByVal shares elements but replacing the parameter stays local; ByRef can replace the caller's List slot, with duplicate aliases and writes preserved on errors. Pass the exact declared element type: Lists are not covariant. Omitted Lists default to Nothing, with fresh omitted ByRef slots; a factory returning Variant can provide a fresh typed List and later defaults may read it. Lists do not own their images/objects; typed image field stores clone as usual. Class-method List forms also have focused runtime coverage. See `class-constructor-list.xps`, `image-constructor-list.xps` and the typed List constructor contract.

AST constructors accept Variant, XPImage, array and JSON/XML/CSV/spreadsheet/HTTP references in the supported required and Optional ByVal/ByRef forms. ByVal is a snapshot but native mutations are shared; ByRef must receive exact-type writable storage and changes remain visible on failure. Omitted native references start as Nothing, omitted Variant as Empty, with fresh omitted ByRef cells and sequential dependent defaults. An explicit `Nothing` default is valid for Variant parameters. Variant-held images remain borrowed; Delete/failure only clears the instance's owned typed image fields. Dispose HTTP clients explicitly. See `class-constructor-native.xps`, `class-constructor-variant.xps` and the image constructor fixtures.

Current compiler supports multiple `Sub New` signatures, including Optional parameters and Parent.New forwarding. Use distinct parameter types/modes; parameter names/default values do not distinguish signatures. ByRef requires exact-type writable storage. Identity and more specific reference conversions win; equivalent matches prefer fewer omitted arguments. Ambiguous calls are errors, not declaration-order choices. See `class-constructor-overloads.xps` and the constructor overload contract in `docs/ast-csharp-emitter.md`.

Current compiler constructors accept Optional ByRef Object/user-class parameters, including implicit ByRef. `Sub New(Optional value As Box = New Box())` gets fresh typed omitted storage; no initializer means Nothing. A later default may read/mutate earlier references. Supplied exact-type locals/parameters/fields, initializer-free typed module references, array/List elements and writable List ForAll aliases stay live through replacement and errors; ByVal is a snapshot. Array bounds and concrete class types are preserved. Do not infer writable array ForAll aliases or ordinary List-call alias changes. Borrowed/default user objects keep their own image fields until explicitly cleaned. See `class-constructor-optional-refref.xps`, `class-constructor-reference-storage.xps` and `image-constructor-optional-refref.xps`.

Current compiler supports `Sub New(Optional ByVal value As Box = New Box())` and Optional ByVal Object references. Omit a trailing suffix with `New Record()` / `Parent.New()`; no initializer means Nothing. Defaults run once in order before bodies, can read earlier parameters/module routines and create fresh objects per call, but cannot read instance state or later parameters. Use explicit ByVal: Optional ByRef references are also supported as described above. Clearing a parameter stays local, while object mutations are shared. Default-created user objects and their image fields are not automatically owned or Deleted; retain their owners for explicit cleanup. Required scalar/reference ByRef parameters may precede these defaults. See `class-constructor-optional-reference.xps`, `image-constructor-optional-reference.xps` and the Optional reference constructor contract.

Current compiler supports required `Sub New(ByRef value As Box)` or `As Object`, including implicit ByRef. Pass an exact-type writable local/parameter/user-class field, not a New expression, accessor, Variant or differently declared ancestor/subclass/Object slot. A correctly declared variable holding Nothing is valid. `New Record(value)` / `Parent.New(value)` can replace or clear the caller's reference; passing the same slot twice preserves live aliases, even on error. Required references can precede scalar Optional parameters. A child's ByVal reference forwarded to a ByRef base remains only a child snapshot. Replacement does not Delete old or replacement objects or their images; retain old owners for explicit cleanup. Initialized compatibility module storage remains deferred. See `class-constructor-reference-byref.xps` and `image-constructor-reference-byref.xps`; this behavior extends beyond the published 0.9.3 baseline, while ordinary method/module signatures are covered separately.

Current compiler constructors accept required `ByVal value As Object` or `ByVal value As Box` for a declared user class. Call `New Record(box)` or `Call Parent.New(box)`. Object mutations are shared, but replacing the parameter with Nothing does not replace the caller's reference. User-class upcasts, Nothing and existing Variant conversions are supported; unrelated classes/downcasts and statically scalar Object arguments are invalid. Required reference parameters can precede scalar Optional parameters, whose defaults can read earlier reference members. Use Set for reference assignment. The input object is borrowed, including its XPImage fields; construction failure/Delete must not dispose it. Class-method object signatures are also covered by their dedicated regressions. See `class-constructor-reference.xps` and `image-constructor-reference.xps`.

Current compiler supports `Sub New(Optional ByRef value As Long = 1)` and implicit ByRef `Optional value As Long = 1`. `New Record()` gives fresh omitted storage; `New Record(value)` aliases exact-type writable caller storage. Later defaults may mutate earlier omitted/supplied references; repeated calls never share omitted cells. Required parameters may precede the Optional suffix, and ByRef/ByVal may mix. The same applies to Parent.New and implicit all-Optional bases. Omit a trailing suffix, not empty slots; use explicit ByVal for snapshots. Default errors reach the caller before body entry and preserve old targets while retaining supplied reference writes. These Optional ByRef rules extend beyond the published 0.9.3 baseline. See `class-constructor-optional-byref.xps`, `constructor-optional-byref-zero.xps` and `image-constructor-optional-byref.xps`.

Current compiler also allows required scalar ByRef parameters followed by Optional ByVal: `Sub New(ByRef seed As Long, Optional ByVal extra As Long = NextValue(seed))`. Use `New Record(seed)` or `Call Parent.New(seed)`. Defaults execute once after supplied arguments and can read/change earlier required references; duplicate aliases and writes survive default errors. Supplied ByVal values remain snapshots. Optional ByRef (including implicit ByRef) is also supported as described above. See `class-constructor-mixed.xps`, `image-constructor-mixed.xps` and the mixed-constructor contract in `docs/ast-csharp-emitter.md`.

Current compiler supports required scalar ByRef constructors: `Sub New(ByRef seed As Long)` and `Dim item As New Record(seed)`. Required parameters without a modifier are also ByRef. Supply exact-type writable storage: locals, parameters, user-class fields, typed initializer-free Private/Public module scalars or typed array/List elements/ForAll aliases. Duplicate arguments share the same location, with once-only ordered receiver/index/tag evaluation; changes survive errors in constructors/base arguments. Parent.New forwards references directly; passing a child's ByVal parameter by reference changes only that child's snapshot. Failed construction preserves an old target and cleans image fields/locals without user Delete. Do not pass literals/accessor results or assume type coercion for ByRef. These constructor semantics extend beyond the published 0.9.3 baseline. See `class-constructor-byref.xps`, `image-constructor-byref.xps` and the AST constructor contract.

Current compiler supports trailing Optional scalar ByVal constructor parameters: `Sub New(ByVal seed As Long, Optional ByVal label As String = "default")`, called with `New Record(4)` or `Call Parent.New(4)`. Omit a trailing suffix, not explicit empty slots. Defaults run once in order after supplied arguments, before bodies, and may read earlier parameters/module routines, not Me, fields, self/later parameters or locals. Missing scalar defaults are zero/False/empty String. An all-Optional base can be called implicitly. Handle default errors in the caller, not the not-yet-entered constructor body; an old target survives. Image-owning routines called by defaults keep ordinary local cleanup. Optional omission extends beyond the published 0.9.3 baseline. See `class-constructor-optional.xps`, `image-constructor-optional.xps` and the Optional constructor contract in `docs/ast-csharp-emitter.md`.

Current compiler also supports scalar ByVal constructors with required or trailing Optional parameters in derived classes. Put `Call Parent.New(...)` first in a derived Sub New when passing base arguments; otherwise the base must have an accessible parameterless constructor. Forwarding arguments can use constructor parameters/module routines, not Me, fields or body locals. Late/nested/duplicate Parent.New and root-class use are invalid; private base constructors remain inaccessible. Base bodies run before derived bodies, once, and bodies support own private fields and inherited public helpers/fields. A failure cleans typed image fields at all completed levels without user Delete and preserves an existing target. Ordinary derived methods/accessors remain deferred. See `class-constructor-derived.xps` and `image-constructor-derived.xps`.

Current compiler supports root-class `Sub New(ByVal value As Long)` (or parameterless New), with required or trailing Optional scalar ByRef/ByVal parameters. Write `Dim item As New Record(4)` or `Set item = New Record(4)` to construct it; plain `Dim item As Record` starts as Nothing. Unmodified required constructor parameters are ByRef; these references can precede trailing Optional ByVal parameters. Me, private helper calls, Exit Sub and On Error work in the body. On construction failure typed image fields are cleaned without calling user Delete, and a previous assignment target survives. Successful objects still need explicit Delete/field cleanup. See the root-constructor contract in `docs/ast-csharp-emitter.md` and `class-constructor.xps`/`image-constructor.xps`.

Current compiler supports one parameterless `Sub Delete()` per class, including private declarations and derived classes. Use `Delete item` explicitly: the most-derived body runs first, its typed image fields are cleared, then the base chain runs automatically, even after Exit Sub or an error. Do not add Parent.Delete forwarding. Each class's body runs at most once per instance, including re-entry and surviving aliases. Derived bodies can use their own private fields and inherited public fields/properties/helpers, including Me/With and scalar ByRef; base-private members remain inaccessible. Ordinary methods/accessors declared in derived classes are still deferred. Caller storage is cleared and images are recycled even on error. Standard finally precedence applies: a later base error replaces an earlier derived error. Other AST aliases still reference the object; do not assume LSRef alias invalidation or reuse deleted objects. GC/scope-exit cleanup remains pending. See `class-destructor-derived.xps`, `class-destructor-derived-parity.xps`, `image-destructor-derived.xps` and `docs/ast-csharp-emitter.md`.

AST indexed Get/Let also accepts matching typed array/List elements and List ForAll aliases as ByRef indexes, for example `counter.Item(values(0))`. Passing the same element twice preserves one shared location; mutations remain visible when the accessor raises an error. Each receiver/index/tag is evaluated once in order. Declared fixed/dynamic/multidimensional arrays and non-zero lower bounds are supported. A missing List tag or out-of-range array subscript fails before later arguments execute. If an entry is erased and recreated after its reference is captured, the old reference remains detached; it does not recreate the deleted entry by copy-back. This is indexed-accessor support, not a promise of shared aliases in all ordinary procedure call wrappers.

Typed AST module storage currently supports Boolean, Byte, String, Integer/Long and Single/Double/Currency. Date and other module types are not yet supported as indexed ByRef targets.

For AST indexed properties, an explicit `ByRef index As Long` can alias a matching scalar local, parameter, user-class field or scalar module variable declared with Private/Public without an initializer. Module scalars start at zero/False/empty String. Qualified fields such as `holder.Index` and implicit With field access are supported. Getter and setter declarations must use the same index mode. Changes are visible in the caller, including when the accessor raises an error; passing the same field or variable to two indexes preserves one shared location. Pass writable storage, not a literal or accessor-backed property. Initialized/reference-type module targets remain unsupported as indexed ByRef storage. ByVal and unmodified indexes retain snapshot behavior.

AST scalar module variables declared with `Dim`, `Public` or `Private` may use `= expression`. Initializers run once in declaration order before the entry procedure and may call module functions declared later. Keep the result compatible with the declared type; supported scalar call, name, unary and binary expressions retain typed storage, and incompatible function results are diagnosed. This extends beyond the preserved 0.9.3 compiler; see `samples/module-initializer-function-call.xps`. Initialized fields are not thereby eligible as indexed ByRef storage.

Current compiler supports scalar indexed Get/Let: `store.Item(index) = value` and `Print store.Item(index)`, including multiple typed indexes, internal access and With. Trailing Optional indexes can be omitted, including `store.Item()` when all are Optional. The setter's final incoming-value parameter remains required. Paired accessors must agree on index types, modes and Optional positions. Defaults run once, left to right at accessor entry, after supplied arguments and setter RHS; they may read instance members and earlier indexes. Omitted ByRef defaults get fresh storage; supplied ByRef locations remain aliases. Missing scalar defaults use zero/False/empty String. Use parentheses for an all-Optional indexed call. Explicit empty argument slots, accessor-backed ByRef locations, other native-family accessors and derived accessor bodies remain deferred. Private/read-only/write-only restrictions are enforced. See `indexed-optional-runtime.xps` and `docs/ast-csharp-emitter.md`.

Current compiler executes scalar Property Get/Let and Object/user-class Property Get/Set, including indexed reference values. Get returns the stored property-name result after the entire body runs; an unassigned reference result is Nothing. Parameterless `Property Let Name As String` exposes the incoming value as `Name`; parameterless `Property Set Name As Box` exposes the incoming reference the same way. Use `Set store.Item(index) = value` for Set accessors and ordinary assignment for Let; wrong modes and scalar/incompatible class values are diagnosed. Getter types are preserved, allowing `store.Item(index).Value`. Supplied ByRef scalar indexes remain aliases; the assigned value is a snapshot reference, so replacing an incoming ByRef value parameter does not replace the source variable. Object mutation remains shared. Read-only/write-only and private accessor permissions are enforced. Typed JSON/XML/CSV/spreadsheet/HTTP reference accessors and snapshot-owned XPImage accessors are supported; other native families, derived accessor bodies and complete lifecycle dispatch remain deferred. See `indexed-object-runtime.xps` and `docs/ast-csharp-emitter.md`.

Current compiler executes scalar typed instance Sub/Function bodies, private sibling calls, Me, recursion and scalar ByRef, preserving per-instance fields and parameter shadowing. Initialize class objects with parameterless New as supported; String fields start empty. Names are case-insensitive. Private fields and methods are not externally accessible. Object, array and List method signatures have focused runtime coverage; Optional/Static method-local storage and method bodies authored in derived classes remain deferred. Accessor and lifecycle limits are documented separately. See docs/ast-csharp-emitter.md and class-methods-native.xps fixtures.

For current compiler procedure and class-method calls, a named Variant-backed caller slot passed ByRef to an XPscript parameter uses a typed temporary and copies back on return or error. Duplicate arguments share one temporary. Archive and ArchiveEntry cover matching and differing generated CLR representations. See `class-method-archive-next.xps`.

`Dim value As Object` inside a procedure starts as Nothing on every call. `Static value As Object` starts as Nothing once and keeps its reference between calls. Neither declaration creates an object; use `Set value = New Object()` explicitly.

Current compiler also supports `Dim value As Object = New Object()` and `Static value As Object = New Object()`. Dim executes the initializer each time the declaration is reached; Static executes it once at the first reached declaration, using that call's parameters and earlier locals. Clearing a Static reference does not rerun its initializer. To recreate an object after clearing it, use `Static value As Object` without an initializer and `If value Is Nothing Then` with an explicit Set. Recursive initialization and simultaneous first calls are not covered by the current contract.

All XPscript classes are instance-based. Create class objects with `New`.

```xpscript
p = New Path("src/test/data.json")
```

Do not model classes as global singletons or static namespaces when writing XPscript. This is important for APIs such as XPDB and XPAI because multiple independent instances must be able to exist at the same time.

Example pattern:

```xpscript
Dim first As Variant
Dim second As Variant

first = New SomeClass(...)
second = New SomeClass(...)
```

Each instance must keep its own state.

For class inheritance, use `Class Child Extend ParentType`. When a child constructor must initialize a base class that requires constructor arguments, put `Call Parent.New(...)` first in the child `Sub New`. Do not invent C#-style `: base(...)` syntax in XPscript.

Current compiler supports implicit user-class reference upcasts through direct/transitive ancestry in supported value assignments, initializers, properties and ByVal calls. A property declared As Root can store a Leaf instance when Leaf Extends Root; the reference still shares identity and mutations. This does not make ByRef parameters covariant: pass an exact declared type to ByRef parameters, and do not assume array/List covariance. Implicit downcasts and sibling conversions remain invalid. Unknown bases and inheritance cycles are diagnosed early. Ordinary method/accessor bodies authored in derived classes, advanced constructor signatures and complete lifecycle dispatch remain deferred in AST; do not infer full inheritance migration from reference conversion support. See `inherited-reference-runtime.xps` and `docs/ast-csharp-emitter.md`.


When using XPDB or XPAI, follow the exact constructor/member names shown by the current database/AI docs and samples. Never infer those signatures from older examples or another language.

For XPAi structured output, prefer defining the desired result shape as an XPscript class and passing an instance to `SetResultClass` when the contract maps naturally to a class. Both `SetResultClass` and `SetJsonSchema` accept optional name and strict arguments; supplied values update `JsonSchemaName` and `JsonSchemaStrict`, while omitted values preserve the current settings. Public fields and public readable properties form the generated schema; private backing state is excluded. Use `SystemPrompt` and `UserPrompt` for the common two-part prompt shape. Use `SetJsonSchema` for an explicit schema; it accepts `XPJsonSchema` directly as well as `XPJsonObject` or `XPJsonDocument` with an object root. `ResponseJsonSchema` gets a defensive `XPJsonDocument` clone of the configured schema and can also replace it. Prefer `XPJsonSchema` over hand-building raw JSON when XPscript's schema API can express the required contract. See `docs/xpai-structured-output.md` and `samples/xpai-structured-output.xps`.

For `XPAi.StreamCallback`, declare a module callback with the streamed chunk as its first `ByVal String` parameter, followed by one parameter per supplied context value. The call accepts zero or more context values; see `docs/ai.md` and `samples/xpai.xps`.

## Native JSON in current compiler

AST properties may use XPJsonDocument, XPJsonObject, XPJsonArray, XPJsonElement and XPXml reference types as Get results and Set incoming values, including indexed accessors with scalar Optional/ByRef indexes. Use `Set store.Current = value`; getter member chains keep their native type. References and mutations are shared, while replacing the setter's incoming parameter does not replace the caller's variable. XML element-to-node conversion is allowed for values, not ordinary ByRef storage. Do not generalize shared-reference Get/Set to XPImage: image Get factories transfer ownership, while image Set uses snapshot-owned field storage. See `native-reference-properties.xps`, `native-reference-signatures.xps` and `docs/ast-csharp-emitter.md`.

Use `New XPJsonObject` or `New XPJsonArray`, and `XPJsonDocument.Parse(text)` or `JsonParse`/`JsonDecode` to read JSON. Obtain an object or array from a document using `document.Root.AsObject()` or `document.Root.AsArray()`. Use `Get`, `Set`, `Add`, `Remove`/`RemoveAt`, `Contains` and `Count` as documented in `docs/api-reference.md`. JSON arrays support `ForAll`. `JsonEncode` and `JsonStringify` use the shared native serializer; invalid JSON and array indexes raise XPscript errors. JSON references can be typed parameters and function results, including ByRef replacement. `Dim value As New XPJsonObject` constructs the object; `Dim value As XPJsonObject` starts as Nothing.

## Native XML

The XML API also compiles directly through AST using the existing native runtime, with no XML NuGet addon. XML code is emitted only on actual use; `XmlEscape` alone does not include the DOM/DTD engine. Typed XML parameters/results, Static references and ByRef replacement are supported. ByVal shares the object; `LoadXml` mutates that document and remains visible through existing aliases. `XPXmlElement` can flow into a ByVal `XPXmlNode` parameter. XML nodes containing elements support runtime-checked element operations; other node kinds raise error 13. Use documented native methods, not arbitrary dynamic members. Both `Call .Method(...)` and `.Method(...)` work inside With.

Use the native XML classes documented in `docs/native-xml.md`; do not infer MSXML, browser DOM, or .NET `XPXmlDocument` members that XPscript does not expose.

Create documents with `New XPXmlDocument`, parse with `XPXmlDocument.Parse`, `XmlParse`, or a constructor string, and replace an existing document with `LoadXml`:

```xpscript
Dim doc As New XPXmlDocument
Dim root As XPXmlElement

Set root = doc.AddRoot("people")
Call root.SetAttribute("version", 1)
Call root.AddElement("person", "Alice")
```

Use `XPXmlNode` navigation for `Parent`, `OwnerDocument`, `FirstChild`, `LastChild`, `PreviousSibling`, `NextSibling`, `ChildNodes`, `Clone`, `InsertBefore`, `InsertAfter`, `ReplaceWith`, `Remove` and `Delete`.

Use `XPXmlElement` for element-specific operations such as `AddElement`, `PrependElement`, `AppendChild`, `PrependChild`, `GetElement`, `GetElements`, `GetDescendants`, `RemoveElement`, `RemoveElements`, `RemoveChildren`, `RemoveAll`, `SetAttribute`, `GetAttributeNode`, `RemoveAttribute` and `RemoveAllAttributes`.

Attributes are first-class objects:

```xpscript
Dim attr As XPXmlAttribute
Set attr = root.GetAttributeNode("version")
attr.Value = "2"
Call attr.Delete()
```

`XPXmlNodeCollection`, `XPXmlAttributeCollection` and `XPXmlValidationErrorCollection` support `ForAll`. XML collection indexes are zero-based.

Normal XML parsing prohibits DTD processing and external entity resolution. Do not weaken that boundary. Internal DTD validation is available through `ValidateDTD`/`IsValidDTD`, but external `SYSTEM` and `PUBLIC` identifiers remain unsupported.

## Native Notes/Domino

For native Notes/Domino code, use `docs/notes-c-api.md` as the primary object-model reference and `docs/notes-mime-entity.md` for MIME. Do not infer undocumented LotusScript compatibility merely because a method has the same name.

Notes objects require the native Notes runtime and are server-side capabilities. Do
not execute them directly in browser WebAssembly; place Notes operations in
`[ServerSide]` procedures so the generated server companion executes them. A
core-only Notes declaration may compile without MIME dependencies, but that does
not make native Notes execution available in the browser.

Only `NotesSession` is constructed with `New`. Obtain databases, views, documents, items, names, date/time values, MIME entities, collections and agent results from their owning Notes objects.

Keep database directories typed as `NotesDBDirectory` after
`session.GetDbDirectory(server)` so enumeration, `OpenDatabase`, parent/name,
and recycle calls bind against the Notes API; see
`samples/notes-dbdirectory-runtime-test.xps`.

Keep view-navigation results typed: use `NotesViewNavigator`,
`NotesViewEntryCollection`, and `NotesViewEntry` for results returned by
`NotesView` and the entry collection. This enables checked member binding and
typed recycle handling; see `samples/notes-view-navigator-entry-extended-surface.xps`.

Treat each `view.Columns` result as a `NotesViewColumn` to get checked access
to column metadata and flags. Recycle the column when finished; see
`samples/notes-view-extended-surface.xps`.

Keep database design-note collections typed as `NotesNoteCollection` after
`db.CreateNoteCollection(...)`; call `BuildCollection()` before iterating its
Note IDs. See `samples/notes-note-collection-surface.xps`.

When a Notes factory result initializes a local, declare its concrete type in
the initializer, for example `Dim name As NotesName = session.CreateName(...)`.
This keeps member checks and recycle behavior typed; see
`tests/ast-compile-probe/notes-session-identity.xps`.

For `NotesMail`, use the typed factory result so property names and value types are checked by the compiler:

```xpscript
Dim session As NotesSession
Dim mail As NotesMail
Set session = New NotesSession()
Set mail = session.CreateMail()
mail.Subject = "Status"
Print mail.Subject
Call mail.Recycle()
Call session.Recycle()
```

When using rich-text paragraph tabs, declare the returned tab with its Notes
type to get checked property access and lifecycle handling. The paragraph style
is currently dynamically bound:

```xpscript
Dim paragraphStyle As Variant
Dim tab As NotesRichTextTab
Set tab = paragraphStyle.SetTab(1440, 0)
Print tab.Position
Print tab.Type
Call tab.Recycle()
```

Declare document links returned by a rich-text navigator as
`NotesRichTextDocLink` to get checked metadata property access:

```xpscript
Dim link As NotesRichTextDocLink
Print link.DbReplicaID
Print link.DocUNID
Print link.DisplayComment
Call link.Recycle()
```

`NotesRichTextItem.GetEmbeddedObject(name)` returns a `NotesEmbeddedObject` or
Nothing. Declare the result with that type to check its metadata and extraction
members:

```xpscript
Dim embedded As NotesEmbeddedObject
Set embedded = richText.GetEmbeddedObject("attachment.bin")
If Not embedded Is Nothing Then
    Print embedded.Name
    Print embedded.FileSize
    Call embedded.ExtractFile("attachment.bin")
    Call embedded.Recycle()
End If
```

Use the documented `NotesConst` members such as `NotesConst.All` for note-class masks instead of hard-coding the numeric values.

Use `New NotesSession()` for platform autodetection. On Windows it resolves the HCL Notes/Domino installer registry entries for the program directory, then the shared runtime resolves `notes.ini` and its `Directory=` data path. You can also pass a `notes.ini` path as the first argument: `New NotesSession(notesIni)` reads `NotesProgram` to locate the native runtime, and `New NotesSession(notesIni, idPassword)` also supplies the ID password. With a runtime-directory first argument, the existing forms remain `New NotesSession(runtimeDirectory, notesIni)` and `New NotesSession(runtimeDirectory, notesIni, idPassword)`.

Use `session.PingServer(serverName)` to ask the native Notes C API whether a Domino server responds. It returns `True` for reachable, busy, or restricted servers, and `False` for a blank name or other ping failures. See `samples/notes-ping-server-runtime-test.xps`.

`NotesSession.EffectiveUserName` returns the active native session user name, and `NotesSession.UserNameObject` creates a `NotesName` wrapper for that value. Recycle the returned `NotesName` when it is no longer needed.

Run agents through `db.GetAgent(name)`. Use `agent.Run()` for a local run, `agent.RunWithDocumentContext(document)` to supply an open document, or `agent.RunOnServer([noteId])` to use the native server-run API. For `Run()` and `RunOnServer()`, the no-argument call forwards an empty string; explicitly passing `""` has the same effect as omitting the parameter. A local database follows LotusScript behavior and runs locally. `RunOnServer` returns the native status code; remote agent output goes to the Domino log, while `ReturnMessage` captures output only from the local C API run. Recycle the agent afterwards. `NotesDatabase.RunAgent` and `NotesAgentResult` were removed; do not generate those obsolete forms.

Use `item.Values = Array("one", "two")` for a Notes text list; homogeneous numeric and NotesDateTime arrays are also supported through AST and legacy. Mixed-type arrays raise error 13. Empty arrays write empty text. See `samples/notes-item-array-runtime-test.xps`.

Rich-text numeric properties such as `style.FontSize` accept ordinary XPscript numeric values through Variant references. Overflow is checked before assignment; retain the existing property value after handling an overflow error. See `samples/notes-richtext-numeric-setters-runtime-test.xps`.

`NotesDocument.Save()` is a void native save that raises failures. Boolean overloads are also available:

```xpscript
If Not doc.Save(True, False, True) Then
    Error 5, "Document was not saved"
End If
```

For these overloads, `force` applies native force-update behavior. `markRead=True` marks the successfully saved document read for the current Notes user. `createResponse` is currently accepted for compatibility but does not create a conflict response document; do not write code that depends on that side effect.

View key lookup supports scalar keys and one-dimensional arrays. An array key targets successive sorted columns. Arrays containing numeric values or `NotesDateTime` use native `NIFFindByKey`; text-only arrays use the managed comparison path. Use the documented `exactMatch` overload rather than inventing a different search mode.

`NotesName` exposes canonical/abbreviated forms, hierarchical components, RFC821/RFC822 address fields and comments. `NotesDateTime` supports wildcard date/time values, `SetNow`, adjustments, `TimeDifference`/`TimeDifferenceDouble`, and `ConvertToZone`. Do not call `TimeDifference` with wildcard date/time values.

## Notes MIME

NotesStream relative file paths remain based on the application's initial working directory after Notes initialization. Use `stream.Open(path, "readonly")` for read-only file access; `Close()` closes a file without recycling the stream. See `samples/notes-stream-runtime-test.xps`.

For DXL, declare factory results as `NotesDXLImporter` or `NotesDXLExporter`. Obtain them from `session.CreateDXLImporter()` / `CreateDXLExporter()` so the compiler checks their API and lifecycle. Call `importer.Import(path, database)` with an open NotesDatabase. Read `Log` after import/export or a handled error; repeated reads leave the object alive. Recycle it explicitly when finished. See `samples/notes-dxl-import-export-surface.xps` and `samples/notes-dxl-log-runtime-test.xps`.

Use `NotesMIMEEntity` only with the currently documented native MIME subset in `docs/notes-mime-entity.md`.

Set `NotesSession.ConvertMIME = False` before opening documents whose MIME `Body` must remain a native MIME item. The current document-level native MIME implementation supports the `Body` item only.

For root content mutation, create or open the root entity, write content to a `NotesStream`, rewind the stream, and call `SetContentFromText` or `SetContentFromBytes` with an explicit content type and charset when text encoding matters:

```xpscript
Dim stream As NotesStream
Dim mime As NotesMIMEEntity

Set mime = doc.CreateMIMEEntity("Body")
Set stream = session.CreateStream()
stream.Charset = "UTF-8"
Call stream.WriteText("Hello")
stream.Position = 0
Call mime.SetContentFromText(stream, "text/plain; charset=UTF-8", 1725)
```

Root content readback supports `ContentAsText`, `GetContentAsText`, `GetContentAsBytes`, and `GetEntityAsText`. Use `ContentAsText` for decoded root text. Use the stream methods when callers need `NotesStream` output. Use `GetEntityAsText` only when the complete root RFC822 entity including headers is needed.

For a normal `multipart/mixed` message, call `CreateChildEntity()` on the root. The first call promotes a non-multipart root to `multipart/mixed`. Multipart child entities can create nested children as well. Root, direct-child and nested entities support the documented content read/write, navigation, header and parameter surfaces. `CreateChildEntity(nextSibling)` requires `nextSibling` to share the same parent.

Use encoding `1727` for a base64 attachment and set `Content-Disposition` explicitly:

```xpscript
Dim attachment As NotesMIMEEntity
Dim disposition As NotesMIMEHeader

Set attachment = mime.CreateChildEntity()
stream.Position = 0
Call attachment.SetContentFromBytes(stream, "application/octet-stream; name=""file.pdf""", 1727)
Set disposition = attachment.CreateHeader("Content-Disposition")
Call disposition.SetHeaderVal("attachment; filename=""file.pdf""")
```

For real binary attachments, load the binary bytes into the `NotesStream`, rewind it, then use `SetContentFromBytes`. Do not pre-base64 the stream when using encoding `1727`; XPscript performs the MIME base64 transfer encoding.

Root, direct-child and nested `GetNthHeader(name, occurrence)` support standard content headers and arbitrary header names; occurrence is one-based. `NotesMIMEHeader.GetParamVal` and `SetParamVal` support MIME parameters such as `name`, `charset`, and `filename`. Values resolve through native MIME-directory state and serialized entity headers, so callers can read and update transfer encodings, dispositions and nested custom headers after mutation and directory reopen. `Headers`, `HeaderObjects`, `GetSomeHeaders`, `GetHeaders` and `RemoveHeaders` are part of the documented header surface. `InputStream`, `GetInputStream`, `Reader`, `Preamble`, `EncodeContent` and `DecodeContent` are also available as documented. `CloseMIMEEntities`, save, and document recycle invalidate MIME directory-backed entity handles. The wrapper performing a successful supported MIME mutation is rebound to the corresponding native entity so metadata can be read immediately.

## HTTP client security

AST user-class properties support Get/Set with XPHttpClient, XPHttpRequest, XPHttpResponse, XPHttpPart, XPHttpFile, XPHttpPartCollection and XPHttpFileCollection. Use Set for reference assignment. Typed getter chains call the real native API; scalar Optional/ByRef indexes keep their usual aliases, and replacing the incoming setter parameter does not replace the caller's reference. Reference results default to Nothing. Clients are shared, not cloned or automatically disposed by accessors: Dispose explicitly after all users are finished, and never use any alias afterward. Security/read-only guards remain active. GetFile returns XPHttpPart; the distinct static XPHttpFile name needs an existing Variant runtime cast when bridging that value, not a new implicit Part-to-File conversion. Do not use HTTP references as indexes or apply HTTP shared-reference ownership to XPImage. See `http-reference-properties.xps`, `http-property-signature-only.xps` and `docs/http-client.md`.

Native HTTP client/request/response APIs compile through the AST pipeline and use the shared secure transport/TLS runtime. `CertificateValidation` defaults to `Strict`; `AllowSelfSigned` is only for deliberately trusted self-signed endpoints and still validates hostname and expiry. Keep `Insecure` out of production code. Fractional `Timeout` values are supported. ByVal shares HTTP references; ByRef can replace them. Call `Dispose()` when a client is no longer needed. HTTP code is included only on actual use without external NuGet addons. Async callbacks and HTTP/UIForm helpers retain compatibility transformations until migrated. See `docs/http-client.md`.

`XPHttpClient` blocks private and local network destinations by default. Leave this protection enabled when a URL may contain request data or other untrusted input.

For a trusted application-controlled intranet or local endpoint, opt in on that client instance:

```xpscript
Dim http As New XPHttpClient
http.AllowPrivateNetwork = True
Set response = http.Get("http://127.0.0.1:8080/health")
```

Do not enable `AllowPrivateNetwork` merely to make a user-supplied URL work. Request framing and transport headers such as `Host`, `Content-Length`, and `Transfer-Encoding` are runtime-managed and must not be set with `SetHeader`.

## Arrays, Lists, and ForAll

XPscript arrays use XPscript array semantics and support helpers such as `Array`, `ReDim`, `LBound`, `UBound`, `Join`, `Explode`, and array helper functions documented in the language reference.

At module scope, `Dim values() As Long` declares a private dynamic array; allocate its bounds with `ReDim values(...)`. See the executable [module-array regression](../../tests/ast-compile-probe/module-array-default-private-next.xps).

The compiler supports ranked whole-array parameters (`values()` / `values(,)`) in procedures, class methods and constructors. Ranks 1–8 preserve element type, bounds and ByRef replacement; ranks above eight and combined array/List declarations are rejected. See `array-parameter-runtime-next.xps`, `method-array-runtime-next.xps`, constructor array regressions and `docs/ast-csharp-emitter.md#array-parameter-signatures`.

AST fixed bounds accept signed constants (`Dim values(-3 To -1) As Long`). Variant sharing and matching typed-array assignments preserve physical bounds and shared element mutations; ask LBound/UBound after replacement rather than assuming the original declaration's bounds. Typed Variant array conversion requires exact element type/rank and leaves an old target unchanged on error. String arrays and Erase retain empty-string defaults, including nonzero/multidimensional bounds. These storage rules do not enable whole-array constructor parameters.

`ForAll` is the single first-class iteration model for supported iterable values. Use the same syntax for one-dimensional and multidimensional arrays, Lists, JSON arrays/enumerables, XML collections, database row/result collections, filesystem arrays, other runtime enumerable values, and XPscript classes that expose an iterator.

```xpscript
files = Files("src", "*.xps", True)

ForAll file In files
    Print file
End ForAll
```

One-dimensional arrays yield one scalar element per iteration. A multidimensional array yields one row array per first-dimension index; the remaining dimensions become columns flattened in row-major order. Use a `Variant` loop variable for each row. When a collection expression is a `Variant`, arrays of any rank use those array rules, while a non-array value is visited once as a single item. A `Variant` containing a JSON array is iterated as an array.

Lists retain their tag/value alias semantics under `ForAll`. Do not treat an XPscript List as an ordinary array when code relies on `ListTag`, `IsElement`, or keyed list access.

A user class can participate in `ForAll` by exposing a public parameterless `Iterator()` function that returns another supported iterable value:

```xpscript
Class Words
    Public Function Iterator() As Variant
        Iterator = Array("one", "two", "three")
    End Function
End Class

Sub Main()
    Dim words As Words
    Set words = New Words()

    ForAll word In words
        Print word
    End ForAll
End Sub
```

`Iterator()` must not return the object itself. Do not invent collection-specific loop constructs when the runtime value can integrate with `ForAll`.

Do not redeclare the `ForAll` iteration alias immediately before the loop unless a current sample specifically requires it.

## Filesystem APIs

Prefer modern convenience functions for new code unless compatibility with legacy `Dir()` behavior is specifically required.

### Existence and type

```xpscript
If IsFile("config.json") Then
    Print "file"
End If

If IsDir("data") Then
    Print "directory"
End If
```

Existing compatibility functions may include `FileExists` and `DirExists`; prefer `IsFile`/`IsDir` when the distinction between file and directory matters.

### Dir

```xpscript
name = Dir("data/*")
name = Dir("data/*", 1)      ' files only
name = Dir("data/*", 2)      ' directories only
name = Dir("data/*", 3)      ' recursive files, default maxDepth 3
name = Dir("data/*", 3, 1)   ' recursive files, max one level down
```

`Dir()` with no arguments continues the current enumeration. `.` and `..` are always excluded. Recursive mode is bounded: default depth is `3`, valid depth is `0..32`, and link/reparse directories are not traversed.

Prefer `Files()` or `Directories()` when stateful `Dir()` continuation is unnecessary:

```xpscript
files = Files("src", "*.xps", True)
dirs = Directories("src")
```

These return XPscript arrays suitable for `ForAll`.

### FileInfo

```xpscript
info = FileInfo("archive.zip")

Print info.Name
Print info.FullPath
Print info.Extension
Print info.Length
Print info.Created
Print info.Modified
Print info.Accessed
Print info.IsFile
Print info.IsDirectory
Print info.IsLink
Print info.Attributes
```

### File hashes and equality

```xpscript
hash = FileHash("archive.zip")
hash = FileHash("archive.zip", "SHA256")
hash = FileHash("archive.zip", "SHA384")
hash = FileHash("archive.zip", "SHA512")
```

SHA256 is the default. SHA1 and MD5 may exist for legacy compatibility; do not recommend them for security-sensitive integrity checks.

```xpscript
If FileEquals("a.bin", "b.bin") Then
    Print "same content"
End If
```

### CopyFile and MoveFile

Both return Boolean. The optional action defaults to `1`.

```xpscript
ok = CopyFile("a.bin", "b.bin")
ok = CopyFile("a.bin", "b.bin", 2)
ok = MoveFile("b.bin", "archive/b.bin", 3)
```

Actions:

- `1` = fail if the target exists.
- `2` = overwrite the target.
- `3` = skip if the target exists.

A successful transfer returns `True`; a failed/skipped transfer returns `False` according to the documented policy. Legacy `FileCopy` remains available for compatibility.

### Whole-file text I/O

```xpscript
content = ReadFile("config.json")
content = ReadFile("config.json", "utf-8")

WriteFile "config.json", content
WriteFile "config.json", content, "utf-8"
AppendFile "app.log", "done"
```

Reads and file metadata/hash/equality operations raise a runtime error when their required file is missing. Writes, appends, line/byte output, and copy/move destinations raise a runtime error when the destination directory is missing; create the directory explicitly before writing.

Supported charset names include `utf-8`, UTF-16 variants, ISO encodings, and code-page names supported by the runtime encoding provider. UTF-8 is the normal default.

For sequential text files that need an explicit encoding, use `Open path For Input|Output|Append As #file Charset "utf-8"`; optional `Encoding "base64"` enables base64 transfer encoding. See `docs/file-io-reference.md` and `samples/file-io-extensions.xps`.

### Lines

```xpscript
lines = ReadLines("users.txt")
WriteLines "copy.txt", lines

ForAll line In lines
    Print line
End ForAll
```

### Bytes

```xpscript
data = ReadBytes("image.png")
WriteBytes "copy.png", data
```

Use these instead of handle-based binary I/O when the whole file comfortably fits in memory. Use `Open`/`Get`/`Put` for streaming, random access, locking, or very large files.

## Path class

`Path` is an instance class. The stored path is supplied once in the constructor.

```xpscript
p = New Path("src/test/data.json")

Print p.FileName()
Print p.FileNameWithoutExtension()
Print p.Extension()
Print p.Directory()
Print p.Root()
Print p.Normalize()
Print p.Absolute()
Print p.Relative("src/test/archive.json")
Print p.ChangeExtension(".xml")
Print p.IsAbsolute()
Print p.Exists()
Print p.Combine("child.txt")
```

Do not write static forms such as `Path.Absolute(path)` unless the language documentation explicitly adds such an API in the future.

`ChangeExtension()` returns the changed path string; it does not rename a file.

## GetFileAttr

`GetFileAttr(path)` returns a bit mask. Test attributes with bitwise `And`.

```xpscript
If (GetFileAttr(fullPath) And 16) <> 0 Then
    Print "directory"
End If
```

Common bits include `ReadOnly=1`, `Hidden=2`, `System=4`, `Directory=16`, `Archive=32`, `Normal=128`, `Temporary=256`, `SparseFile=512`, `ReparsePoint=1024`, `Compressed=2048`, `Offline=4096`, `NotContentIndexed=8192`, and `Encrypted=16384`.

Windows exposes native Windows attributes. On macOS/Linux XPscript synthesizes `Hidden=2` for names beginning with `.`; other bits depend on what the runtime/filesystem exposes. Do not assume Windows-only metadata exists on Unix-like systems.

## Process execution

Use `ShellExecute` when XPscript code needs to wait for a child process, inspect its exit code, or capture stdout/stderr. Pass arguments as an XPscript array/list rather than concatenating a command string.

```xpscript
Dim args(1) As String
Dim result As Variant

args(0) = "--version"
args(1) = "--verbose"
Set result = ShellExecute("tool", args)

If result.ExitCode = 0 Then
    Print result.Output
Else
    Print result.Error
End If
```

`ShellExecute(executable, arguments [, timeoutMilliseconds])` returns an `XPShellResult` with `ExitCode`, `Output`, `Error`, and `TimedOut`. Timeout `0` waits indefinitely. A timed-out process tree is terminated and returns `TimedOut=True` and `ExitCode=-1`. Non-zero child exit codes are normal results. Missing/unstartable executables raise an XPscript runtime error. Prefer this structured API over command-string concatenation whenever values can vary.

## Error handling

Use XPscript error handling, not C#/Java exception syntax:

```xpscript
On Error GoTo Handler

content = ReadFile("config.json")
Exit Sub

Handler:
Print "Error " & CStr(Err) & ": " & Error$
```

Use `On Error Resume Next` only when the program intentionally handles an expected failure immediately afterward.

Experimental `ast-compile` supports `On Error Resume Next`, `On Error GoTo label`, `On Error number GoTo label`, `On Error GoTo 0`, `Resume`, `Resume Next` and `Resume label`. A numbered handler catches only its matching error number; the unnumbered `On Error GoTo label` is the fallback for other errors. Handling applies after activation in the current procedure. `Resume` retries the failing statement; repair its cause first. `Resume Next` continues after that statement, including a failing procedure call. `Resume label` continues at a label in the same procedure. A failure in an active handler propagates to the caller; `Resume` without a handled error fails at runtime. CLI and MCP share this compilation path.

## Cross-platform rules

Configure UIForm choice controls through the component object. Use `SetOptions` with an XPJson array or XPscript array/list of strings and objects containing `tag` and `value`; `tag` is displayed and `value` is stored. `AddOption(text)` sets both to the same string, while `AddOption(text, value)` separates them. `GetOptionsList()` returns values, `GetOptionsJson()` returns `{text, value}` objects, and `ClearOptions()` clears choices and that component's selection. See `docs/uiform.md` for the supported controls and platform behavior.

`SelectedValue` and `SelectedValues` are read/write properties for the current selection. Assign an XPscript array or XPJson array to `SelectedValues` to restore a saved multi-selection. `Options` contains available choices, separate from the current selected value(s).

Every UI component has a read/write `Enabled` property. `component.Enabled = False` disables it while it remains visible. Setting a grid's `Enabled` to False disables its descendants in the rendered UI while preserving their own `Enabled` properties; setting the grid back to True restores each child's individual enabled state.

Place components by ownership: use `form.Add(component)` for the form's default
grid or `grid.Add(component)` for an explicit layout grid. Set
`component.Position.Row`, `.Column`, `.ColumnSpan`, and `.RowSpan` on the
component itself. Give a refresh target a `RegionId`, then configure a source
component with `SetRefreshOnChange(targetRegion, handlerName)` when it needs a
refresh callback. Do not use field-name grid/region setters.

Configure upload controls on the `UIFile` component: `Accept`, `MaxFileBytes` (1 byte through 64 MiB), and `Multiple` are read/write properties. `SetFileOptions(accept, maxBytes, multiple)` sets them together.

`MinLength` and `MaxLength` support text, email, URL, telephone and rich-text fields. `SetNumberRange(minimum, maximum)` supports number, range, decimal and currency fields.

For tabbed forms, create a `form.AddTabContainer(name)`, add tabs to that
container, and set `container.TabPlacement` to `Top` or `Bottom`. The returned
tab supports `Background`, `FontColor`, `Font`, `FontSize`, and `Bold`, plus
`SelectedBackground`, `SelectedFontColor`, `SelectedFont`, `SelectedFontSize`,
and `SelectedBold` for the active tab state; use
`VisibleTab`/`SetVisibleTab` for selection. This API is shared by desktop,
Android, server-rendered web, and Browser-WASM.

The compiler uses shared runtime implementations for `CStr`, `CInt`, `CLng`, `CDbl`, `CBool`, byte/single/currency/date conversions, printing, Null/Empty, string helpers and `Environ`. `CCur` returns a Currency value rounded to four decimal places and raises an error outside the Currency range. Currency values also support assignment from integral numeric values and mixed integral arithmetic and comparisons; floating-point values require an explicit conversion such as `CCur`. `CInt` checks the Integer range; overflow can be handled with ordinary XPscript `On Error` handling. `XPScriptRuntime` is internal generated support, not a user-facing XPscript object.

XPscript targets Windows, Linux, and macOS. When writing portable programs:

- Prefer `Path` operations over manual separator manipulation when paths are non-trivial.
- Do not assume drive letters outside Windows.
- Do not assume filesystem case sensitivity is the same on every OS.
- Treat symlinks/reparse points carefully in recursive traversal.
- Use documented charset names instead of platform-default text encodings.
- Avoid hard-coded Windows paths in examples intended to be portable.

## LLM coding workflow

When asked to write an XPscript program:

1. Identify whether the request needs plain language syntax, a runtime class, filesystem I/O, database access, AI, UI, web APIs, XML, or native interop.
2. Read the relevant current reference/sample if any API name or signature is uncertain.
3. Prefer `Option Declare` and explicit types where practical.
4. Instantiate every class with `New`; preserve independent per-instance state.
5. Prefer modern convenience APIs (`Files`, `ReadFile`, `FileInfo`, `Path`, etc.) over legacy/stateful APIs unless compatibility is requested.
6. Use XPscript arrays/Lists rather than CLR/.NET collection assumptions.
7. Use `ForAll` as the common loop for supported iterable values; do not create type-specific loop models.
8. Keep code cross-platform unless the user explicitly requests one OS.
9. Do not silently invent unsupported overloads, properties, or optional arguments.
10. If modifying the language or runtime, add/update an executable `.xps` regression sample and documentation in the same change.
11. If the change affects how an LLM should write XPscript, update this skill in the same PR.

## Verification checklist

When consuming generated OpenAPI models, copy type names from the generated
declarations. Do not Pascalize schema keys yourself. Server generation preserves
valid keys such as `clear_actor_limits` and maps converted names consistently
across `$ref` uses. See `docs/rest-api.md` for generation and initial import.
Generated model array fields use `XPJsonArray`; do not replace them with
`Public items() As Model`, which the CLI class parser does not support.
Copy enum member names from the generated declaration too; collisions can add
an enum-name prefix or numeric suffix.

Before presenting code as valid XPscript, check:

- Every variable required by `Option Declare` is declared.
- Every class construction uses `New`.
- Optional arguments match documented signatures.
- `ForAll` uses supported iterable types; multidimensional arrays yield rows, and non-array Variants yield one item.
- Iterable user classes expose public parameterless `Iterator()` returning another iterable.
- Function return values use XPscript semantics.
- File/directory recursion is bounded where appropriate.
- Path behavior is portable where the program claims to be portable.
- Charset names are explicit when encoding matters.
- XML code uses the documented native DOM API rather than assumed MSXML/browser/.NET members.
- XML parsing keeps DTD/external-entity resolution disabled outside the bounded internal-DTD validation API.
- The code does not confuse legacy `FileCopy` with Boolean `CopyFile`.
- The code does not use static `Path.*` calls for the instance-based `Path` class.

## Maintenance rule

This file is a living LLM contract for XPscript. Any PR that changes user-visible language syntax, built-ins, runtime classes, constructors, object lifecycle, function signatures, filesystem behavior, database/AI/XML APIs, iteration behavior, or recommended idioms should review and update this file in the same PR when the change affects code generation guidance.

Keep this skill concise and operational. Link to authoritative docs for exhaustive reference instead of duplicating the entire language manual.


## Structured web logging

Application is built in: do not create it with New. Use Application.ArgCount and Application.Args(index) for arguments; bare Application.Args returns an independent one-dimensional snapshot. The property is read-only; indexes outside the process arguments raise error 9. Use Application.NewLine for platform line endings. Application.State and Process/Session/Request.State preserve their separate scopes. With Application and With Application.State are supported. Debug is activated by --appdebug/--debug; Log/Audit require the web host and Secrets requires Application.Id plus the OS credential store. Linux Registry.User respects an absolute XDG_CONFIG_HOME, otherwise ~/.config. Literal Application.Executable metadata goes through the existing build/packaging backend. See docs/application-reference.md.

Web hosts always emit protected JSONL access, security and error logs. Use `Application.Log.Trace/Debug/Info/Warning/Error/Critical(eventName, message [, attributes])` for application events and `Application.Audit.Write(eventName, message [, attributes])` for security/audit events. The optional attributes value must be an `XPJsonObject`. Never place credentials, tokens, cookies, session identifiers, personal data or request bodies in log messages or attributes. The runtime rejects sensitive attribute names and reserves protocol fields. Log directories must remain outside the web root. See `docs/web-logging.md` and `samples/application-web-logging.xps`.

For targeted web troubleshooting, set `Application.Log.CaptureExchange = True` only in the affected request. It writes a redacted, 256 KiB-per-body exchange record. Use the automatic hashed `session.id` to group requests from one browser or client and `request.id` for one request. Never log the raw `XPSLOGID` cookie.


## Native declarations

Native declarations use `Declare Function Name Lib "library" [Unicode] [Alias "entry"] (...) As Type` or `Declare Sub Name Lib "library" [Unicode] [Alias "entry"] (...)`. `Unicode` and `Alias` may appear in either order. Native parameters must be explicitly `ByVal`; use the OS and architecture library/alias selectors when a platform exports a different symbol. See `docs/native-interop-reference.md` and `samples/native-unicode-declaration.xps`.

## Native CSV in AST

AST user properties can declare XPCsvDocument, CSV header/row/column collection/item types, XPSpreadsheet, XPWorksheet, XPCell and XPRange as Get results and Set values. Use `Set store.Csv = csv` or `Set store.Book(index) = book`; native member chains stay typed and share mutations. Scalar Optional/ByRef indexes retain aliases and incoming setter references are snapshots, even on error. Unassigned results are Nothing. FromBytes still requires a document variable, not `store.Csv.FromBytes(...)`: read the property into a local, call FromBytes, then Set the property to that replacement. Prior aliases keep the old document. XPImage uses snapshot-owned field storage instead of shared-reference storage. See `tabular-reference-properties.xps`, `tabular-reference-signatures.xps` and `docs/ast-csharp-emitter.md`.

`XPCsvDocument` and its header/row/column types use the shared native CSV engine in AST. ByVal shares the document; ByRef and `FromBytes` can replace the reference. `FromBytes` leaves existing aliases pointing to the previous document. Use `Load`, `Save` or `SaveFile` for encoded files, and `Get`/`Set` or row indexes for cells. CSV implementation code is selected only on use; `CsvEscape` alone does not include document/file runtime. CSV-to-spreadsheet interop compiles directly through AST using the shared helpers. See `docs/native-csv.md` and `tests/ast-compile-probe/csv-*.xps`.

`XPSpreadsheet`, `XPWorksheet`, `XPCell` and `XPRange` compile directly through AST without external packages. Construct the workbook only; obtain worksheets/cells/ranges from its methods. ByVal shares references and ByRef can replace them; worksheet Name/Index are read-only (use RenameWorksheet). XLSX relative paths are script-relative. External/unmarked workbooks cannot be overwritten; SaveAsSimple explicitly converts them. Formulas are stored, not evaluated. Range.Values currently returns a rank-one LSArray; use LBound/UBound and ForAll. Use csv.ToSpreadsheet, sheet.ToCsv or XPCsvDocument.FromWorksheet for native conversion. Only actual use includes the relevant engines. See `docs/xpspreadsheet.md`.

For XPSpreadsheet in `browser-wasm`, work with workbook bytes through `ToBytes()` and `FromBytes(data)`. File-path operations raise a runtime error.

## XPImage

In current compiler, `Delete owner` releases typed XPImage fields, including private and inherited fields, through the existing Delete chain. It clears the named caller variable; other aliases still see the object but its image fields are Nothing. Source images copied into fields and borrowed Variant fields remain untouched. Repeated Delete is safe. Use `Set backing = Nothing` for early field release or Delete the owner when finished. Merely leaving scope or assigning owner Nothing does not invoke cleanup; GC finalizers are not enabled. See `image-field-delete.xps`.

AST Property Set supports XPImage with snapshot-owned typed fields. A setter can use `Set backing = incoming` where backing is declared As XPImage: storage receives an independent clone. ByVal incoming values clone at entry; ByRef incoming values borrow a reference snapshot. Replacing or clearing the ByRef parameter cannot replace/recycle the caller's variable, but explicit mutation or Recycle still affects the shared source. Replacing a field recycles the old field image; Nothing clears it and failed cloning preserves its old value. Clear fields with `Set backing = Nothing` for early release, or Delete their owner when finished; GC/scope-exit cleanup is not implemented. Variant fields are not owned image storage. Getters exposing retained backing images must return `backing.Clone()` (guard Nothing); capture returned getters in typed locals. See `image-property-set.xps` and the XPImage documentation. Do not apply the ordinary shared-reference native property contract to images.

AST supports XPImage Property Get factories with scalar Optional/ByRef indexes. Capture the owning result in a typed local, for example `Dim picture As XPImage = factory.Fresh`; do not discard it in a member chain. Returned images survive accessor exit; unused locals, replaced results and failed results are recycled by the existing image scope. An unassigned getter returns Nothing. There is no automatic getter clone: Clone explicitly before returning a borrowed field/static image when the original owner must keep it. XPImage Property Set uses snapshot-owned typed fields; GC/scope-exit cleanup is not added; do not treat image getters as shared-reference Get/Set. See `image-property-get.xps`, `image-property-signature-only.xps` and `docs/xpimage/index.md`.

XPImage also compiles directly through AST, without legacy fallback. `Dim image As New XPImage(...)` retains its constructor arguments; member names are case-insensitive and information properties are read-only. ByVal parameters clone the image; ByRef can replace it. AST recycles local images on normal, early and exceptional exits, while preserving returned images, including Variant returns. Static images survive across calls. Use `Recycle()` for explicit disposal; do not keep a borrowed alias to a procedure-local image after that procedure exits. Image dependencies/native assets and notices are included only when image support is used.

Use `XPImage` for cross-platform raster creation and processing. Construct images with `New XPImage(width, height [, background])`, or use the documented file/byte/base64 loaders. Editing methods mutate the current image unless documented otherwise; `Clone()` creates independent mutable state and `Difference(other)` returns a new image. Use `ChangeGamma(value)` to modify gamma and the read-only `Gamma` property to inspect it. `Compare(other)` returns normalized RMS difference from 0 through 100 and is not a literal percentage of changed pixels. `Statistics()` and `Histogram([maxColors])` return XPJson values and describe pixel/channel data, not semantic objects. Keep Magick.NET types out of XPscript code. See `docs/xpimage/index.md` and `docs/api-reference.md`; the executable regression is `samples/xpimage-runtime.xps`.

Initialized `XPImage` and native JSON module variables are typed ByRef storage in the current compiler. Other initialized compatibility-module forms remain deferred.

Derived public methods and properties dispatch virtually through base-typed references in the current compiler, including scalar and indexed getter/setter accessors. Keep base and derived accessor signatures compatible.

Class methods may call a sibling or inherited Function returning a declared user class and access the returned object's members directly, for example `MakeValue().Value` or `Me.MakeValue().Value`. The declared return type is preserved. See `class-method-typed-sibling-return-next.xps`.

For REST error responses, use `Response.Problem(status, title, detail)` or `Response.problem(status, title, detail)`. The status can be a literal, Integer or Long variable and must be 400–599. Invalid or overflowing status values are rejected before the response is changed. Response helpers write to the active response and are called as statements. See `docs/rest-api.md` and `samples/web-rest-api.xps`.

In an AST web route, store `Request.FileFirst(name)` in a `Variant` and check `Is Nothing` before calling `Bytes()` or `Text()` on the upload. Pass `Request.Files()` directly to `ForAll` for all uploads or `Request.Files(name)` for one form field; assigning the collection to a `Variant` applies the single-item rule for non-array Variants. See `docs/web.md`.
UIForm controls also share a component model on every platform: set a unique `Id`, read `Type`, and traverse `Parent`. Use `form.Components`, `form.GetComponentById(id)`, and `form.GetComponentsByType(type)` to inspect the control tree. A field placed in a named grid has that grid as `Parent`, and the grid's parent is the form.
