# UI component events

## Goal

Use component-owned event properties that refer directly to XPscript `Sub` or
`Function` procedures. Remove the old string-based UIForm callback registration
methods after migrating their callers.

## Current implementation

- [x] Restore component-first accessibility runtime compilation. Accessibility
  state and validation APIs live in the shared component runtime; the
  postprocessor adds renderer metadata. A dedicated XPscript runtime fixture
  checks field accessibility properties, validation error arrays, initial
  focus intent and announcements. Runtime FullTest requires its
  `UI_ACCESSIBILITY_RUNTIME_OK` marker. A generated desktop UIForm headless
  probe verifies `form.Focus("name")` reaches the native editor.

- [x] Fields/buttons expose direct handler assignment for click, double-click,
  right-click, focus, blur, change, key-down and key-up.
- [x] Validate handler names and supported no-argument/one-event-object
  signatures at compile time.
- [x] A handler may have zero parameters or one `UIEventObject` parameter. The
  The permanent Runtime FullTest executes both supported handler shapes through
  the shared dispatcher: a parameterless `Sub` runs once, an `UIEventObject`
  handler reads its payload, and a two-parameter handler is rejected by strict
  AST binding.
  event object exposes `EventId` (component Id, or empty if unset), `EventType`
  (normalized lowercase event name), and `EventValue` (Variant: key/character
  for keyboard events, new value for changes, Empty when not applicable).
  Multi-select `OnChange` exposes its selected strings through `Values`,
  `ValueCount` and zero-based `GetValue(index)`. The strict AST event fixture
  reads both `SCI` and `ART`, and the local Browser-WASM Playwright smoke reads
  the same values through the callback. Runtime FullTest requires the exact
  browser marker; both focused Windows probes pass.
- [x] Guard button click payload routing on Android: assigned `OnClick` uses the `click:<id>` direct-handler token, while an unhandled result button keeps the `button:<id>` form-submission route with editor and hidden values. `AndroidCompilerProbe` now asserts the editor/hidden payload construction and handler-dependent token; Windows probe passes.
- [x] Migrate active legacy callback samples to `UIButton.OnClick`; the
  Browser-WASM guide now documents direct component events. The component click
  token is dispatched as `click:<id>` and yields
  `UIEventObject.EventType = "onclick"`; desktop and compiler-generated Android
  hosts select that token when `OnClick` is set and retain the result-button
  route when it is not. Strict AST compile and dispatcher assertions pass on
  Windows. Legacy runtime callback methods remain until host-specific behavior
  is verified and compatibility removal is safe.

## Component-first construction and placement

- [x] Local Chrome exercised the WASM carousel helper with canvas PNGs.
  Initial slide, navigation, loop, disabled state and auto-advance passed.
  Windows packaged WASM smoke passed PNG decoding and carousel navigation
  with canvas images, tab styling, selecting Norway by label and passing NO
  to the city refresh handler, and the server-side button round trip.
  No Android device was attached. Pixel_5 uses excluded API 30.
- [x] Windows AST runtime verified UICarousel.Source with Array(), a declared
  XPImage array, image readback, and error 13 preserving previous slides.
- [x] Local Chrome with the server web event script and mocked POST captured
  row click, Ctrl-click, double-click, right-click and numeric key payloads.
  A disabled ancestor suppressed the row click. Full host integration remains open.

- [x] Remove name-based field, media and button constructors from the strict
  AST surface. Migrate executable all-controls, lookup, asset, Android and
  desktop-scaffold examples to concrete component objects. A focused strict
  AST probe compiles the component constructor fixture and rejects
  `UIForm.AddTextField`; compiler and CLI builds plus UI property smoke passed
  on Windows. The generated runtime still uses `XPScriptUIField` internally.
- [x] Move image source, alt text and certificate-validation settings onto
  `UIImage` properties and remove form-level image setter injection. The
  focused strict component-construction fixture covers these properties.
- [x] Remove name-based field visibility and event registration from the AST
  surface. Component `Visible` and direct event properties remain the supported
  API; the UI catalog regression guard rejects the old setter names.
- [x] Retire form-level `AddTab` and `SetActiveTab` from the AST surface.
  Create/select tabs through the `UITabContainer` returned by
  `form.AddTabContainer(name)`; strict AST probes reject both form-level calls.
- [x] Reject the legacy `UIFormField` type in strict AST binding and add its
  focused negative compile case to the existing local Runtime FullTest gate.
  Public XPscript should declare `UIComponent` or a concrete component type.
  A repository audit found no remaining active sample or documentation use;
  only the intentional negative compile fixture references the retired type.

- [x] Create fields/buttons/grids as UI component objects before attaching them.
- [x] Audit APIs that target a named field, button, tab, grid, media control,
  or other UI component. The strict AST surface and active samples/docs use
  component-owned properties and methods; the shared runtime retains some
  unreachable compatibility methods behind the strict compiler surface.
  Field region and grid ownership setters, image/media source settings, tab
  selection, choice options and required/length/regex validation are component
  owned. Removed `SetRequired`, `SetLength` and `SetRegexValidation` from the
  strict AST surface; demos and cheatsheet use component properties. Range
  methods are exposed only on matching number/date/time/month controls, and
  date ranges require Date/DateTime arguments at compile time. Focused AST
  negative tests cover retired setters, wrong component types and string date
  ranges. `Password` and `SelectionMode` are limited to supported types, and
  text length bounds are limited to text-entry components. `Required` is
  rejected for hidden fields and `RegexPattern` is limited to text-entry
  controls. Choice-only `Options`, `SelectedValues` and option methods are
  limited to choice components. Both XPscript array and XPJsonArray assignment
  to `SelectedValues` now have an explicit focused runtime assertion; the
  component-construction FullTest requires
  `AST_UI_COMPONENT_JSON_SELECTED_VALUES_OK`. The same fixture binds form data
  before creating/adding a choice component and verifies that the pre-bound
  selected value is hydrated; FullTest requires
  `AST_UI_COMPONENT_PREBOUND_VALUE_OK`. Replacing a single- or multi-choice
  options list now clears removed selections from bound form JSON and retains
  only valid selected values; the focused component probe asserts the exact
  post-replacement multi-selection. Runtime FullTest requires
  `AST_UI_COMPONENT_OPTIONS_REPLACEMENT_OK`. Choice values are also reconciled
  when data is bound before or after component attachment. Single-choice
  display text normalizes to its option value and invalid values are cleared;
  multi-choice values normalize, filter invalid entries and deduplicate.
  The focused Windows component probe passes both lifecycle orders; Runtime
  FullTest requires `AST_UI_COMPONENT_OPTIONS_LIFECYCLE_RECONCILIATION_OK`.
  `AddOption` also reconciles bound values immediately; the focused probe
  verifies that adding an option normalizes a matching pre-bound label.
  Runtime FullTest requires `AST_UI_COMPONENT_ADD_OPTION_RECONCILIATION_OK`.
  Duplicate `AddOption` values remain ignored while preserving the original
  option label; `SetOptions` continues to reject duplicate replacement values.
  Focused component probe and Runtime FullTest require
  `AST_UI_COMPONENT_ADD_OPTION_DUPLICATE_STABLE_OK`.
  Choice controls now expose `.Values` and `SetSelectedValues(values)` as
  discoverable type-ahead symbols for each supported choice type. The
  `CompilerMachineInterfaceProbe` verifies aliases, selection APIs and option
  methods are present in the compiler-owned symbol catalog; the IntelliSense
  API reference lists the same surface and passes its validator.
  The read/write `Values` alias and `SetSelectedValues(values)` method now use
  the same normalization and bound-JSON path as `SelectedValues`; the focused
  runtime fixture verifies both forms, and Runtime FullTest requires
  `AST_UI_COMPONENT_VALUES_ALIAS_OK`.
  `UIListView` uses its row/column and selection
  API, not choice options; focused negative cases now reject ListView option
  methods and properties. Ordinary `SelectedValue` remains available for
  scalar field values. Focused negative cases reject misuse while choice and
  ListView runtime checks remain green. The ListView dispatcher regression
  also verifies normalized focus and key-down events, component ID, and
  key/code/modifier payload; Runtime FullTest requires
  `AST_UI_LISTVIEW_FOCUS_KEY_EVENTS_OK`. Generic and media event properties
  now come only from the scoped AST catalog instead of import-time or base
  declarations that exposed every event on every component. Negative fixtures
  reject `UIImage.OnPlay`, `UIImage.OnChange` and `UISeparator.OnClick` while
  supported interactive and media events remain catalogued. `ReadOnly` is
  scoped to editable data-entry controls and rejected for `UIImage`; the
  positive component fixture still compiles read-only text controls.
  Autocomplete callbacks now use the component-owned `OnSearch`
  property with direct procedure assignment; the
  legacy `SetAutoCompleteProvider` call is rejected by strict AST binding and
  has focused positive/negative coverage. The focused Runtime FullTest probe
  executes choice assignment from `XPJsonArray`, XPscript arrays and `Array()`,
  including `{tag, value}` objects. It reads values from `GetOptionsList` and
  `{text, value}` entries from `GetOptionsJson`, verifies single and multiple
  selected-value round trips, checks duplicate-option rejection, and confirms
  that `ClearOptions` clears both getters plus single and multi selected values in the bound form JSON.
  The AST event catalog no longer exposes generic interaction events on hidden
  fields, which have no rendered interaction surface; a focused strict-AST
  negative fixture and the Runtime FullTest gate verify `UIHidden.OnChange` is
  rejected.
  Keep setters on `UIForm` for form properties. The strict AST construction
  probe rejects legacy component APIs and checks key retired runtime setters;
  the broader catalogue guard confirms name-targeted setters are absent from
  the public surface. This audit does not claim that all internal compatibility
  methods have been deleted.
- [x] Add direct constructible component classes for structural elements
  (`UISeparator`, `UISpacer`) and migrate their `UIForm.AddSeparator` /
  `AddSpacer` factory callers. The factory methods were removed from the AST
  catalog and runtime injection; documentation now uses direct components.
- [x] Migrate `ui-form-structural-elements.xps` regular and structural fields
  to component construction and component-owned `Position`.
- [x] Move field enabled/read-only/placeholder/tooltip and button
  visible/enabled/style/icon/image settings to the component object. The strict
  AST surface retires the name-targeted setters; internal compatibility runtime
  methods remain for internal callers and are not part of the XPscript API.
- [x] Expose `Enabled` and `Visible` as shared read/write properties on
  `UIComponent`. A disabled component remains visible. Disabling a grid gates
  its rendered descendants without overwriting their own `Enabled` values, so
  re-enabling the grid restores each child's configured state.
- [x] Move upload accept types, byte limit and multi-file choice to `UIFile`
  component properties and `SetFileOptions`; migrate the additional-fields
  executable sample while keeping the legacy form helper during migration.
- [x] Desktop `UIFile` picker now honors `Multiple`, filters extension-based
  `Accept` values, validates MIME/extension `Accept` and byte limits after
  selection, and stores the shared Base64 JSON value shape. The focused desktop
  project build and Runtime FullTest source probe cover this route; native
  picker interaction still requires a manual desktop run.
- [x] Android `UIFile` picker now honors `Accept`, `MaxFileBytes` and
  `Multiple`, reads provider streams with a hard byte cap, and sends validated
  Base64 JSON file objects into the shared UIForm state path. The generated APK
  compiled locally, the Runtime FullTest Android source lane passes, and the
  focused file-value runtime fixture passes. Device picker interaction remains
  unverified.
- [x] Align text length validation with telephone/rich-text fields and numeric
  range validation with decimal/currency controls; document the supported types.
- [x] Packaged Browser-WASM on Windows Chrome verified nested-grid disable,
  restore, hidden children, locally disabled children and a list callback
  while the grid remained disabled. See WASM_GRID_RESTORE_OK.
- [x] Server web HTML from the compiled grid fixture was rendered in local
  Chrome. All four controls remained visible. Re-enabling details restored
  amount and nested email while password and nested save stayed disabled.
  AST_UI_WEB_GRID_STATE_OK guards the generated grid and button attributes.
  The isolated `--grid-only` server-web Playwright regression now also checks inherited enabled/visible behavior and restoration: `SERVER_WEB_GRID_INHERITED_STATE_OK`. The Windows local test passed with the callback patch preserving child-owned values.
- [x] Verify inherited grid enabled/visible behavior on desktop through rendered
  interaction. `tests/ast-compile-probe/DesktopGridProbe.cs` renders nested controls in
  a disabled outer grid and verifies both text fields remain visible while disabled,
  the save button is disabled, and re-enabling restores each child's own enabled
  setting. The existing local DesktopGridProbe FullTest gate requires
  `DESKTOP_GRID_RESTORE_OK`. Android rendered interaction remains open pending
  a supported API 36+ device or emulator.
  Parent-chain state is now emitted by the desktop bridge and server web
  renderer, Android grids and child controls resolve parent state, and native
  desktop/Android containers apply inherited state. The focused Avalonia probe
  verifies nested-grid placement and enabled-state restoration on desktop,
  plus UIListView row selection dispatching one callback with selected indexes.
  The XPscript runtime fixture now asserts that disabling a grid preserves
  each child's own Enabled and Visible values; Runtime FullTest executes this
  fixture (`UI_GRID_ENABLED_OWN_STATE_OK`, Windows `runtime-objects` passed
  2026-12-20). The fixture now also moves a populated nested grid between
  enabled and disabled parents, verifying descendants keep their own `Enabled`
  values while effective state follows the current parent. Rendered desktop
  behavior passed `DESKTOP_GRID_RESTORE_OK` in
  that run, and browser behavior has its own Playwright grid interaction probe.
  Desktop callback patches now recompute each field and custom button's
  effective enabled state from its own setting and the current enabled state
  of every parent grid. The rendered desktop probe starts with a disabled grid,
  invokes a child button callback that enables the grid, then verifies that the
  enabled child and button restore while the child configured disabled remains
  disabled. Local `--desktop-grid-only --debug` passes
  `DESKTOP_GRID_CALLBACK_STATE_OK`; Runtime FullTest requires that marker.
  Field-only and button-only callback patches also rerun the inheritance
  calculation, so a child's `Enabled` patch cannot bypass a disabled ancestor
  grid. A second rendered fixture verifies this and Runtime FullTest requires
  `DESKTOP_GRID_FIELD_PATCH_INHERITANCE_OK`.
  The shared UI event dispatcher now accepts `UICarousel.OnChange`, updates the
  selected zero-based `CarouselIndex` before invoking the component handler,
  returns the index in action-state JSON, and rejects out-of-range values. The
  focused event fixture passes `AST_UI_CAROUSEL_ONCHANGE_OK`; Runtime FullTest
  requires it. Host controls still need to send carousel navigation changes.
  The desktop WebView carousel now reports changed indices through a restricted
  `xps-carousel` message carrying the exact component name and bounded integer
  index. Desktop dispatch invokes the shared `OnChange` handler and the shared
  event probe validates accepted and rejected bridge messages. The desktop
  FullTest probe requires `DESKTOP_CAROUSEL_EVENT_BRIDGE_OK`.
  Android source checks pass, but rendered Android interaction remains open
  until a supported emulator/device is available.
  The Android compiler probe now guards callback option replacement before
  restoring returned checkbox-group arrays and scalar radio values. The local
  probe passes (`ANDROID-COMPILER-PROBE=OK`); this is generated-host source
  evidence only, not a rendered-device result.
  The generated Android callback-state probe now also asserts that choice
  options are replaced before returned values are restored, including both
  checkbox-group arrays and scalar radio-group selection. The local
  `AndroidCompilerProbe` passes (`ANDROID-COMPILER-PROBE=OK`); rendered device
  interaction remains open.
  Runtime FullTest source guards cover Android ancestor enabled and visibility
  propagation; an Android rendered interaction check remains open.
  The generated Android host now also recalculates field and button enabled
  and visible state from each component's own value plus its current grid
  ancestor chain after callback patches. Its source probe requires both
  initial and updated ancestor-state paths; AndroidCompilerProbe and the
  focused Android event source probe pass locally.
  The generated Android UI host previously sent autocomplete text edits only
  through `change:<component>`, so `UIAutoComplete.OnSearch` and `UILookup.OnSearch`
  could not reach the shared search dispatcher. Android now uses
  `search:<component>` when `onSearchHandler` is configured and then dispatches
  a separate change event when `OnChange` is also assigned. The focused Android
  source probe passes `AST_ANDROID_AUTOCOMPLETE_SEARCH_ROUTE_OK`; this is
  generated-source evidence, not rendered Android device verification. The
  standalone Android host has the same separate search/change token routing
  and is guarded by the same source probe. The Android manual UI sample now
  includes a UIAutoComplete with both handlers and query/event logging; the
  AndroidCompilerProbe requires those sample markers and passes. The sample
  compiled to a signed Android APK with `--debug`. This verifies compilation,
  not rendered device interaction. A standalone `XPScript.UI.Android` project
  API 36.1 Android host build now succeeds; rendered device interaction remains
  open.
  The standalone Android `AndroidFormHost` was still discarding the callback's
  returned action-state JSON. It now applies callback field values, choice
  options and selections, ListView row/selection updates, grid inherited
  enabled/visible state and button state. The focused Windows source probe
  requires this route and passes (`AST_ANDROID_STANDALONE_CALLBACK_STATE_OK`).
  The native Android project now builds against installed API 36.1; rendered
  device interaction remains unverified.
  The bridge request now also serializes `ownEnabled` and `ownVisible` for
  fields and buttons. The standalone Android host uses these values to
  recompute effective state through grid ancestors, preserving a child's own
  setting when a parent grid is toggled.
- [x] Move field, button and grid placement to the writable component
  `Position` object. Column spans validate against the component's parent.
  Component `Position` and explicit grid ownership have focused compile/runtime
  coverage. `AddNewRow` remains as an explicit grid convenience.
- [x] Move field region assignment and refresh configuration onto the field
  component. AST no longer exposes name-based `SetFieldRegion` or form-level
  `SetRefreshOnChange`; samples use `field.RegionId` and
  `field.SetRefreshOnChange`. Earlier checks covered a change handler with
  explicit `OnChange`; they did not cover refresh-only change-listener wiring.
  The combined smoke now verifies the refresh-only handler and target option
  replacement in a real browser; `.github/scripts/run-fulltests.ps1` requires
  `WASM_BACKEND_PARTIAL_REFRESH_OK`.
- [x] Remove `SetFieldGrid` and `GridName` from the AST surface. Components are
  placed by `form.Add(component)` or `grid.Add(component)`, so the parent tree
  is the placement source of truth.
- [x] Migrate active browser, Android and media samples away from the
  name-based grid `SetFieldPosition` helper; component-owned `Position` now
  drives layout for fields, buttons and grids. A focused catalog/runtime guard
  prevents retired field-name placement and region APIs from returning.
- [x] Expose `Position` on the shared component base so fields, buttons and
  grids use the same row/column/span object. Media playback uses the separate
  `PlaybackPosition` property.
- [x] `form.Add(component)` attaches directly to the form's default grid and
  returns `True` only when attachment succeeds; return `False` for a rejected
  attachment.
- [x] Allow one or more explicit grids on a form and add components to a grid;
  grid `Add(component)` returns `True` only when attachment succeeds.
- [x] `Insert(existingId, component)` places a component immediately after the
  matching component and returns `False` when `existingId` is not found.
- [x] Reject invalid ownership, duplicate IDs, and parent cycles without
  attaching the component; report failure as `False` consistently.
- [x] Each component stores one parent reference and one sibling position. A
  successful `Add` or `Insert` removes it from its previous parent and moves
  that same instance; components are never duplicated in the tree. Recompute
  sibling positions after a move and keep the form component registry unique.
  The executable construction sample now moves a button from a nested grid to
  a second top-level grid and asserts old/new parent child order plus stable
  `GetComponentById` identity (`UI_COMPONENT_CROSS_PARENT_MOVE_OK`), required by
  the Runtime FullTest gate. It also exercises cross-parent `Insert` in both
  directions, checks anchor order and registry identity, and verifies all four
  `Position` values survive repeated moves (`UI_COMPONENT_CROSS_PARENT_INSERT_OK`).
  It also moves a populated nested grid between form grids and verifies its
  child hierarchy, descendant field lookup, and registry identities survive
  (`UI_COMPONENT_POPULATED_GRID_MOVE_OK`), required by the Runtime FullTest gate.
  A detached panel can now accept a child before either is attached to a form;
  attaching the panel registers the whole descendant tree. The sample verifies
  parent links, component identity, and `GetField` lookup
  (`UI_COMPONENT_DETACHED_CONTAINER_ATTACH_OK`), also required by Runtime
  FullTest. Before attaching a detached subtree, the form now validates owner,
  ID, field-name, and button-name conflicts across the whole subtree so a
  rejected attachment cannot partially mutate the form. A duplicate field-name
  fixture verifies atomic rejection (`UI_COMPONENT_DETACHED_CONFLICT_REJECTED_OK`).
  A second fixture verifies duplicate component IDs inside the detached subtree
  are rejected without partial registration
  (`UI_COMPONENT_DETACHED_DUPLICATE_ID_REJECTED_OK`).
  A detached container also rejects a form-owned component without changing its
  original parent or form lookup (`UI_COMPONENT_DETACHED_OWNER_REJECTED_OK`).
- [x] Verify component choice data across `UIForm.BindData` replacement. The
  focused options fixture now binds an existing single and multi-choice
  component to a second XPJsonObject, checks the hydrated values, and verifies
  later selections write into that newly bound object. The Runtime FullTest
  gate requires `AST_UI_COMPONENT_REBOUND_VALUES_OK`.
- [x] Verify scalar data controls write through to bound JSON, read replacement
  data after `BindData`, and continue writing to the replacement object. The
  focused options fixture covers text, checkbox, and decimal controls; Runtime
  FullTest requires `AST_UI_COMPONENT_TEXT_JSON_PERSISTENCE_OK` and
  `AST_UI_COMPONENT_SCALAR_JSON_PERSISTENCE_OK`.
- [x] Verify `UIDateTime.SelectedValue` retains the XPscript `DATE` value after
  `BindData` replacement, formats to the expected ISO value, and writes updates
  to the replacement JSON object using the XPscript DATE JSON wrapper. The
  focused options fixture and Runtime FullTest require
  `AST_UI_COMPONENT_DATETIME_JSON_PERSISTENCE_OK`.
- [x] Serialize and render the component tree and grid placement consistently
  for browser and desktop hosts. Desktop nested-grid/button placement has a
  focused Avalonia probe; the server HTML renderer serializes nested-grid and
  button row/column/span values and the runtime probe checks the emitted
  attributes. Browser-WASM server-side smoke verifies nested grid, field, and
  button parent/position in the DOM, and callback state merges grid enabled
  values so descendants restore their own state after re-enabling. Android
  source serialization is guarded separately; rendered Android interaction
  remains open below.

### Backend evidence matrix

| Event family | Server web | Browser-WASM | Avalonia desktop | Android |
| --- | --- | --- | --- | --- |
| Button click and callback payload | Rendered Playwright: event type, id, value, no-submit | Rendered Playwright: direct click | Native Avalonia probe: direct button dispatch | Generated-source probe only; no rendered device run |
| Field change and choice values | Rendered Playwright: scalar, radio and checkbox-group values | Rendered Playwright: field and choice-group values | Native Avalonia probe: combo, list and radio values | Generated-source probe: editor and choice value paths |
| Focus and keyboard payload | Rendered Playwright: field and list focus/key events | Rendered Playwright: field and list key/modifier payloads | Native Avalonia probe: list key/modifier payloads | Generated-source probe: registrations and serialized key/modifier data |
| Grid inherited enabled/visible state | Rendered Playwright: child field/button disabled, restored and callback after restore | Rendered Playwright: nested callback patch hides children | Native Avalonia probe: nested state restore | Generated-source/Android build only; rendered interaction unverified |
| Media events | No rendered playback event evidence recorded | No rendered playback event evidence recorded | Generated HTML/message validation plus shared dispatcher state; WebView playback delivery unverified | Generated-source wiring only; device playback unverified |
| Search/autocomplete | Rendered Playwright: OnSearch options then independent OnChange | Generated-module Node event dispatch: `search:<name>` plus remote `change:<name>` routing | Native desktop autocomplete probe | Generated-source probe only |
| Right-click and double-click | Rendered Playwright: button and list row | Rendered Playwright: list row | Native Avalonia probe: button/list routes | Generated-source probe only; touch/mouse interaction unverified |

Evidence is limited to the modes named in each cell. “Generated-source probe” and
“contract probe” do not count as rendered interaction. Remaining high-value work
is rendered Android interaction on a supported device and actual media playback
event delivery on each host. Media event dispatch now verifies play, pause,
ended and error state updates using millisecond position/duration payloads;
desktop HTML conversion from browser seconds to milliseconds and message
validation are covered without claiming actual playback. Browser-WASM local `OnSearch` dispatch now has generated-module
  A focused Windows Playwright run of `tests/WebBrowserWasmBrowserSmoke` passed on 2026-12-22: it rendered the form, dispatched `UIAutoComplete.OnSearch`, verified returned display text and value, then dispatched `OnChange` independently and confirmed later callback rerender preserved multi-select values. Markers: `WASM_BROWSER_AUTOCOMPLETE_ON_SEARCH_OK`, `WASM_BROWSER_AUTOCOMPLETE_ON_CHANGE_VERIFIED`, `WASM_BROWSER_CALLBACK_PRESERVES_MULTISELECT_OK`.
Node coverage; it still lacks a rendered browser interaction check.
## Event coverage to add

- [x] Pointer: `OnClick`, `OnDoubleClick`, `OnRightClick` on fields and buttons.
- [x] Focus: `OnFocus`, `OnBlur` on fields and buttons.
- [x] Keyboard: `OnKeyDown`, `OnKeyUp` with key/code and modifier payloads.
- [x] Value: `OnChange` on editable fields with existing change events.
- [x] Media: `OnPlay`, `OnPause`, `OnEnded`, `OnError` as `UIAudio` and
  `UIVideo` component properties; direct handlers may accept a
  `UIEventObject`.
- [x] Audit event applicability per component and backend. The strict AST now
  exposes generic pointer/focus/keyboard/change events only on declared
  interactive data-entry controls, UIListView and UIButton; media events stay
  on UIAudio/UIVideo, and OnSearch stays on UIAutoComplete/UILookup. Hidden,
  layout and passive display components no longer receive inherited generic
  events. The binder and generated AST member list now share one allowlist.
  Focused negative compile cases reject hidden click/change, grid click,
  WebView focus, progress click and card keydown. The component ownership probe
  and event dispatcher probe pass locally, including choice, ListView, button
  and media dispatch. `UIFile.OnChange` remains rejected because it has no
  cross-platform value-change contract; picker selection uses its explicit
  flow. Rendered Android interaction and a full event applicability matrix
  remain open as a renderer/platform audit. The local Windows Runtime FullTest gate now requires each of
  these applicability markers from `--ui-event-setter-retired-only`.
  `UIFile.OnChange` is now rejected because the picker does not have a
  cross-platform value-change event contract; file selection still uses the
  component's explicit picker flow.
  Server-rendered UIFile uploads now have a focused multipart bridge regression
  for canonical Base64 metadata and byte length, max-byte rejection, single vs.
  multiple count, and Accept filtering. Runtime FullTest requires
  `AST_UIFILE_WEB_UPLOAD_VALIDATION_OK`; the local Windows probe passes.
  The current list still needs a backend-by-backend audit for controls whose
  declared events have no rendered source (notably hidden input, some choice
  controls, and focus/keyboard events on passive components). Add negative AST
  cases only after the supported behavior is decided and implemented; current
  negative coverage rejects image media/change/read-only events and separator
  click. Removed stale `UIListView.OnChange` from the generated strict AST and
  machine-readable compiler catalog. A focused check verifies the supported
  UIListView event catalog and rejects `OnChange` in strict compilation; the
  Windows Runtime FullTest runs that check.
  Added a strict positive AST applicability fixture covering generic editable,
  button and ListView events, audio/video lifecycle events, and separate
  autocomplete/lookup search plus change handlers. The focused probe passed and
  is now required by Runtime FullTest; rendered Android behavior remains open.
- [x] Verify event names and payloads on Avalonia desktop, server-rendered web
  and Browser-WASM. Desktop shared dispatch is covered by
  the focused Windows probe; Android compilation needs SDK API 36 on this
  machine (the Android host source guard now covers click token selection and
  modal lifetime). Browser-WASM AST generation now skips the desktop-only
  lifecycle postprocessor and passes direct-button source generation; full
  browser interaction remains to verify. The generated Android host now wires
  click, double-click, right-click, focus, blur and keyboard events on
  non-editor components that declare them, serializes key/modifier data, and
  applies callback state patches. The focused Windows Android source probe
  checks each event registration, component-ID dispatch, non-key and keyboard
  payload construction, modifier serialization, and callback-state application;
  rendered Android interaction still needs a
  supported API 36 device/emulator. Browser keyboard dispatch now sends the
  same `{key, code, altKey, ctrlKey, shiftKey, metaKey}` event value as desktop
  and Android; the focused component-event source probe guards the payload.
  Android choice controls now dispatch `ChoiceItem.Value` for ComboBox and
  single/multiple ListBox selections instead of the rendered option object or
  label. Android choice `OnChange` now uses that same `GetEditorValue` path,
  so callbacks receive the configured value too. The generated Android host
  now parses initial `{text, value}` choices, restores selected choice values,
  and renders choice text for Select, ListBox, multi-select and RadioGroup.
  RadioGroup and CheckBoxGroup child controls dispatch their component-owned
  interaction events using the selected value; focused source probes guard
  these routes and `AndroidCompilerProbe` guards choice extraction. Device
  interaction remains to verify the generated host behavior. Android
  UIListView now also
  wires declared focus, blur, keydown and keyup handlers on its ListBox host;
  the focused Android event-source probe asserts each route and passes locally.
  A focused source probe caught and fixed suppression of multi-choice `OnChange`: Android now exempts fields with `changeCallback=true` from the generic `hasChangeHandler=false` suppression. The probe verifies the generated bridge contract and exact suppression predicate; the local command passes with `AST_ANDROID_MULTI_CHOICE_CHANGE_CALLBACK_OK`.
  The same source probe now executes a three-case suppression truth table (specialized multi-choice callback, no callback, and ordinary scalar handler) and emits `AST_ANDROID_CHANGE_HANDLER_SUPPRESSION_TRUTH_TABLE_OK`; Runtime FullTest requires this marker.
  Editable Android ComboBox text changes for `UIAutoComplete` and `UILookup`
  now have an explicit `AndroidCompilerProbe` assertion for `OnSearch` query
  dispatch; the local probe passes.
  Desktop UIListView now forwards declared focus, blur, keydown and keyup
  through the shared dispatcher while keeping row pointer events separate. The
  local Avalonia probe verifies keydown and keyup plus key/modifier payloads
  and passes. The dispatcher regression also exercises UIComboBox, UIListBox
  and UIRadioButton `OnChange` handlers with their selected values and IDs.
  The local Windows `--desktop-grid-only` probe was rerun during the event
  parity audit and passed `DESKTOP_LISTVIEW_EVENT_OK`,
  `DESKTOP_CHOICE_GROUP_EVENT_OK`, `DESKTOP_AUTOCOMPLETE_PROVIDER_OK`,
  `DESKTOP_PANEL_COMPOSITION_OK`, and `DESKTOP_GRID_RESTORE_OK`. This confirms
  the desktop `OnSearch` route dispatches the typed query with the dedicated
  `search:<component>` token and applies returned text/value options. The
  focused Avalonia probe asserts that exact token; the existing Runtime FullTest
  requires `DESKTOP_AUTOCOMPLETE_PROVIDER_OK`. Server-rendered browser coverage
  verifies `OnSearch` end-to-end: callback options update the datalist through
  the input element's native `list` reference. The focused Windows Playwright
  mode now verifies both search-option replacement and a subsequent independent
  `OnChange` callback. The Windows probe passes
  `SERVER_WEB_ON_SEARCH_OPTIONS_OK` and
  `SERVER_WEB_ON_SEARCH_ONCHANGE_INDEPENDENT_OK`; both are required by the
  permanent FullTest.
  Browser-WASM's generated module previously omitted the local `OnSearch`
  route; only remote lookup fields had a `change:` listener. The generated
  module now dispatches `search:<name>` for `OnSearch` and leaves data-source
  lookups on `change:<name>`. A checked-in Node fixture exercises the generated
  module and the existing Runtime FullTest AST gate requires both search and
  remote-change markers. The focused Windows gate passes. Full packaged browser
  smoke remains unavailable while `tests/WebBrowserWasmBrowserSmoke/Program.cs`
  has a syntax error (`CS1513`, missing `}`); its dirty content was preserved.
  The desktop event audit found that `UIAudio` and `UIVideo` were rendered in a
  WebView without forwarding the declared media events. Desktop media HTML now
  posts `play`, `pause`, `ended` and `error` messages through Avalonia's
  WebMessage bridge using the shared `position`, `duration` and `isPlaying`
  payload properties. The host checks message kind, field ID, event name and
  configured handler before dispatch. The focused Avalonia probe verifies the
  generated audio/video message contract and rejects malformed, mismatched and
  unsupported messages; the Windows Runtime FullTest requires
  `DESKTOP_MEDIA_EVENT_DOCUMENT_OK`. Native playback-driven WebView delivery is
  still unverified in this environment.
  The desktop callback state patch also rebuilt checkbox and radio options
  without retaining the parent component's enabled state. New child choices
  now inherit the editor's own enabled setting, and `DESKTOP_CHOICE_ENABLED_PATCH_OK`
  verifies replacement options remain selected and disabled. Runtime FullTest
  requires this marker.
  The generated Android component pointer handler stringified multi-value
  arrays, so a click handler on a checkbox group could receive a type name
  instead of selected option values. `DispatchComponentEvent` now serializes
  array values as JSON, matching Android `OnChange` payloads; the Android
  compiler probe checks this path and passes locally.
  The Android event callback state audit found and fixed a button visibility
  regression: the dynamic state patch applied ancestor grid visibility, then
  overwrote it with the button's own visibility. The redundant assignment is
  removed, and `AndroidCompilerProbe` now guards both ancestor-aware button
  visibility and enabled state and rejects the overwrite. The focused local
  probe passes (`ANDROID-COMPILER-PROBE=OK`).
  The backend payload audit then found two mismatches in the standalone
  `src/XPScript.UI.Android/AndroidFormHost.cs`: keyboard events used
  `Key.ToString()` for both `key` and `code`, and UIListView selection changes
  were incorrectly reported as `OnClick` without a clicked row. Android now
  uses `KeySymbol` plus the same physical-key DOM code mapping as desktop and
  the generated Android host. ListView click/double-click/right-click now use
  pointer hit testing and preserve `clickedIndex` alongside selected indexes;
  selection-only changes no longer invoke `OnClick`. Both the Android
  component-event source probe and `AndroidCompilerProbe` pass on Windows. A
  The API 36.1 Android host project now builds locally with zero warnings and
  errors; rendered Android interaction remains open.
  The same standalone-host audit found missing `OnChange` wiring for Android
  ToggleSwitch, UIComboBox, choice UIListBox, UIRadioGroup and
  UICheckBoxGroup. These controls now dispatch through `GetEditorValue`, which
  returns configured choice values and serializes multi-select values using
  the host's existing event transport. Focused source guards in both Android
  probes cover each route and pass locally. Rendered Android change behavior
  remains unverified without the required SDK/device.
  The strict-AST audit also confirmed these choice components expose pointer
  handlers. The standalone Android host now routes click and double-click
  from choice ListBoxes and radio/check option controls through the owning
  component's selected-value payload; the Android source probes require these
  routes. Both focused Android probes pass. Right-click is available on these
  controls through the existing generic holding handler, but rendered pointer
  and selection behavior still needs device verification.
  A payload audit found standalone Android `Trigger` converted multi-select
  arrays with `Convert.ToString`, losing the selected values as a type name.
  It now JSON-serializes arrays while retaining invariant scalar conversion.
  The focused event-dispatch probe checks the `SCI`/`ART` JSON representation,
  and Android component source plus compiler probes pass. Physical Android
  callback delivery remains unverified without a supported SDK/device.
  Server-rendered browser event payloads had a scalar/group mismatch: every
  checkbox callback serialized `FormData.getAll`, so a single `UICheckBox`
  produced an array instead of a Boolean. Checkbox-group containers now carry
  explicit group metadata; scalar checkbox callbacks send `true`/`false`, while
  grouped callbacks retain the selected-value array. The focused combined
  Playwright smoke emits `SERVER_WEB_SCALAR_CHECKBOX_EVENT_OK` and retains the
  existing WASM group-array, right-click, ListView and button markers. The
  server-only fixture now also exercises scalar `UIRadioButton` values and
  two sequential `UICheckBoxGroup` changes. Its first run exposed that the
  handler read index 1 before the second selection; the fixture now handles
  zero, one or two values. The added choice callbacks overwrite shared result
  controls, so the existing right-click check now runs before those callbacks.
  The focused `--server-only` Playwright run passes scalar checkbox, radio,
  group arrays, right-click cancellation, ListView events and button behavior.
  This is the first verified unchanged pass for the server checkbox-group
  marker; keep it enabled and count this as pass one.
  Server callback state now also restores `UIRadioButton.SelectedValue` and
  `UICheckBoxGroup.SelectedValues` in rendered controls. A focused handler
  changes radio and group selections on the server; Playwright verifies both
  returned states in the DOM (`SERVER_WEB_CHOICE_STATE_PATCH_OK`). The same
  callback now replaces the radio and checkbox-group option lists, and the
  browser rebuilds the group controls from returned `{tag,value}` pairs before
  restoring selection. Playwright verifies removed and added values, updated
  labels and selected state. The local Runtime FullTest early server-only gate
  requires this marker. The Avalonia desktop probe now covers the same
  checkbox-group option replacement, label and selection patch behavior, and
  the local Runtime FullTest requires `DESKTOP_CHOICE_STATE_PATCH_OK`.
  The shared web renderer had a related callback-state gap. Field and button
  patches directly changed DOM state without retaining their own values for
  nested-grid recomputation, and initially hidden buttons were omitted from the
  DOM so they could not be shown by a callback. Fields and buttons now carry
  own enabled/visible state, hidden buttons remain rendered, and callback
  patches recompute effective state through nested grids. The focused grid
  source/runtime probe passes (`AST_UI_GRID_ENABLED_INHERITANCE_SOURCE_OK`).
  Server-rendered `ReadOnly` choices now have a separate Playwright fixture
  route and an active FullTest marker. Its first run showed that direct script
  mutation of a disabled checkbox can still change its checked state. The
  delegated event dispatcher now rejects controls under a read-only field, and
  the isolated Windows Playwright mode (`--readonly-only`) passed
  `SERVER_WEB_READONLY_CHOICE_OK` on 2026-12-20. The combined server event
  smoke has an intermittent scalar-checkbox callback timeout before reaching
  this route; on a succeeding run the route passed when included inline. The
  dedicated gate runs read-only behavior independently. The standalone-mode
  marker is required by the dedicated `--readonly-only` FullTest invocation.
  A forged POST check is
  still unverified; the current probe covers rendered read-only state and
  browser event suppression only. The dedicated test passed again on
  2026-12-22.
  The combined local Playwright fixture now verifies Browser-WASM callbacks
  hide nested fields and buttons when the parent grid is both disabled and
  hidden (`WASM_GRID_CALLBACK_STATE_OK`). It also found that server-rendered
  callback patches called `updateComponentState` without defining it; the
  shared event script now defines the same effective-state recomputation before
  applying updates. The combined smoke passed locally, including the existing
  server web event markers. The focused assertion remains enabled in the
  permanent Platform FullTest.
  Browser-WASM UIListView now routes focus and keyboard events through the
  shared dispatcher without replacing keyboard JSON with the selected row.
  The local Playwright smoke verifies `OnFocus`, `OnKeyDown` and `OnKeyUp`
  (`k`/`KeyK`) with Ctrl/Shift modifier payloads, and verifies that row click
  delivers `onclick`, the component id and the clicked row object. The
  permanent Platform FullTest requires both markers. Android rendered
  interaction remains open. Browser-WASM direct UIButton handlers now suppress
  the fallback button-result action; the Playwright smoke verifies exactly one
  `OnClick` callback and no form result event, and Platform FullTest requires
  `WASM_DIRECT_BUTTON_EVENT_OK`. The Android host now also wires UIButton
  double-click, right-click/hold, focus, blur and keyboard handlers through the
  shared component dispatcher. Focused source-contract checks in both the AST
  and Android compiler probes cover each route; rendered Android verification
  remains open. Generic pointer, focus and keyboard handlers are now wired for
  Android editable controls as well, excluding UIListView's specialized
  row-aware pointer route; both focused source probes assert this distinction.
  Browser-WASM editable field pointer/focus handlers now send the current field
  value, matching desktop and server web. The local Playwright smoke asserts
  `OnFocus` and `OnClick` receive `CLIENT`; Platform FullTest requires
  `WASM_FIELD_EVENT_VALUE_OK`. The same smoke now verifies editable-field
  `OnKeyDown` and `OnKeyUp` as structured `{key, code, ...modifiers}` event
  objects; Platform FullTest requires `WASM_FIELD_KEY_EVENTS_OK`.
  Multi-select `OnChange` now passes selected values as a native XPscript
  array in `UIEventObject.EventValue`, matching the control's `Values`
  semantics. The focused AST dispatcher probe and local Browser-WASM Playwright
  smoke both verify `SCI` and `ART` arrive as an `ARRAY`; the smoke also checks
  `ValueCount` and zero-based `GetValue(index)` access from the callback.
  Platform FullTest requires both choice-group event markers. `UIEventObject`
  now exposes the existing runtime `Values`, `ValueCount`, and `GetValue`
  members in strict AST and machine-readable catalogs, with API and programming
  skill documentation.
  A parity audit found desktop was sending delimiter-joined text for multi
  choice changes. Desktop now sends JSON arrays for MultiListBox and
  CheckBoxGroup, and the shared dispatcher accepts JSON arrays while retaining
  delimiter compatibility for existing hosts. Generated Android multi-value
  choice change events now serialize selected values as JSON arrays too; the
  Android bridge also carries the direct `onChange` property expected by its
  no-handler suppression path and registers checkbox groups for that path.
  The Avalonia probe now verifies desktop checkbox-group callback values and
  the Runtime FullTest gate requires `DESKTOP_CHOICE_GROUP_EVENT_OK`. The
  focused runtime dispatcher, Android source-contract probe, and rendered
  Avalonia probes pass locally. The
  server-rendered web event script now sends checkbox-group selections as JSON
  arrays. Server-rendered scalar event dispatch and returned state patches now
  pass in a real browser: `UIText.OnClick` receives `onclick`, component id and
  current value, and the callback's updated field value is applied to the DOM.
  The same server-rendered Playwright fixture now verifies key-down and key-up
  event objects (`key`, `code` and modifiers) and change events with the
  submitted field value.
  The local Playwright smoke emits `SERVER_WEB_COMPONENT_EVENT_OK`, required by
  Platform FullTest; `SERVER_WEB_EVENT_PAYLOADS_OK` guards the key and change
  payloads. It also exposed and fixed direct `UIButton.OnClick` falling through
  to native form submission: callback buttons now prevent the default submit,
  and Playwright verifies the handler runs exactly once without navigation via
  `SERVER_WEB_BUTTON_NO_SUBMIT_OK`. This exposed and fixed scalar, checkbox,
  component-state, grid and button patch application in the shared
  server-rendered event script.
  The same local browser smoke confirms `OnRightClick` cancels the native
  context menu and updates the callback state via
  `SERVER_WEB_RIGHT_CLICK_CANCEL_OK`; Platform FullTest now requires this
  marker as well.
  Browser-WASM callbacks are covered by the local Playwright
  smoke; that suite also verifies field focus, blur, click, key payloads,
  ListView focus/keys/click, choice-group multi-selection, direct button click,
  partial refresh and the server-side callback round trip.
  The shared local web smoke now has a `--server-only` mode that uses the
  server-rendered UI page as its default document, avoiding WASM publish when
  checking server event behavior. Platform FullTest invokes this focused mode
  before the broader Browser-WASM smoke. The mode passes locally for click,
  key/change payloads, right-click cancellation and button no-submit. A real
  server-rendered UIListView fixture now also verifies row click,
  bubbling `dblclick`, and right-click callbacks expose the clicked row through
  `UIEventObject.EventValue`. (The double-click uses direct DOM event dispatch
  to isolate the delegated renderer route.) That check found and fixed the browser renderer's
  row-token lookup (`rowclick`/`rowdoubleclick`/`rowrightclick`); the focused
  mode emits `SERVER_WEB_LISTVIEW_ROW_EVENTS_OK`.
  A focused Windows Playwright run now changes `UIMultiListBox`, verifies its `OnChange` receives both selected values through `UIEventObject.ValueCount`/`GetValue`, and confirms both remain selected after callback rerender. Marker: `WASM_BROWSER_MULTISELECT_ON_CHANGE_VALUES_OK`; the existing Browser-WASM FullTest gate requires it.
  Server-rendered UIListView focus/key behavior now passes in the focused
  Playwright smoke: rows with focus or key handlers are focusable, and focus,
  blur, keydown and keyup callbacks carry the expected row ID and key/code
  payloads. The same run verifies row click, double-click and right-click.
  The shared event map now has row-specific focus and key tokens as well as
  pointer tokens. The focused `--server-only` smoke initially returned after `SERVER_WEB_COMPONENT_EVENT_OK`, skipping the markers required by FullTest. Removed that early return; the focused mode now passes `SERVER_WEB_COMPONENT_EVENT_OK`, `SERVER_WEB_RIGHT_CLICK_CANCEL_OK`, `SERVER_WEB_SCALAR_CHECKBOX_EVENT_OK`, `SERVER_WEB_RADIO_EVENT_VALUE_OK`, `SERVER_WEB_CHECKBOX_GROUP_EVENT_VALUES_OK`, `SERVER_WEB_CHOICE_STATE_PATCH_OK`, `SERVER_WEB_LISTVIEW_ROW_EVENTS_OK`, `SERVER_WEB_BUTTON_NO_SUBMIT_OK` and `SERVER_WEB_EVENT_PAYLOADS_OK`. The focused `--server-only` smoke passes all ListView events,
  UIButton no-submit and payload assertions. Marker:
  `SERVER_WEB_LISTVIEW_ROW_EVENTS_OK`.
- [x] Keep event names, handler signature and payload semantics identical on
  Android, desktop, server web and WASM; backend-specific wiring may differ
  only below that shared contract. The shared dispatcher, desktop rendered
  probe, server-rendered Playwright smoke, Browser-WASM smoke and Android
  compiler/source probes assert normalized event names, handler payload shape,
  keys/modifiers, selected rows, and pointer row identity. Rendered Android
  behavior and cross-host gesture timing/cancellation remain open in the
  separate device-only item below. The
  executable dispatcher fixture now passes a browser-shaped `keydown` payload
  and verifies `UIEventObject.EventId`, `EventType`, key/code and all modifier
  booleans. `docs/uiform.md` documents the current event-specific names:
  generic, button, list pointer and media handlers use normalized `on...`
  event names. Browser ListView
  row events now preserve `clickedIndex` separately from `selectedIndexes`, so
  a click that deselects a row still reports that clicked row in `EventValue`;
  the dispatcher regression covers this case. The focused `--ui-component-events-only --debug` probe passed and emitted `AST_UI_LISTVIEW_CLICKED_ROW_PRESERVED_OK`. Android ListView tap and double-tap
  listeners now register only when `OnClick` or `OnDoubleClick` is assigned,
  matching desktop and avoiding dispatch of unregistered handlers. The focused
  Android event source probe passes with both guards; Runtime FullTest requires
  its marker, and AndroidCompilerProbe passes locally. Desktop and generated Android
  ListView handlers preserve the changed row from selection events and use
  Avalonia visual hit-testing for click and double-click. Android touch
  Android UIListView no-row pointer events preserve `clickedIndex = -1` instead
  of substituting the last selected row as a false click; the Android
  source/compiler probe guards this contract.
  The shared UIForm dispatcher now preserves that distinction for every
  ListView host: pointer `EventValue` is the row under the pointer or Nothing
  when no row was hit, while `SelectedItems` still reports current selection.
  The focused `--ui-list-view-events-only --debug` regression verifies both
  the no-row case and explicit clicked-row payloads; Platform FullTest requires
  `AST_UI_LISTVIEW_NO_ROW_CLICK_PRESERVED_OK`.
  right-click uses `HoldingRoutedEventArgs.Position` to hit-test the touched
  row, then sends it through the same `clickedIndex` payload. Desktop runtime
  and Android source/compiler probes pass; rendered Android interaction remains
  unverified without a supported local device/emulator. Keyboard payloads now
  use Avalonia `KeySymbol` for `key`
  and a physical-key code for `code` on desktop and Android; letters map to
  DOM names such as `KeyK`. Desktop rendered UIListView keydown/up verifies
  `k`/`KeyK` and all four modifier flags (`altKey`, `ctrlKey`, `shiftKey`,
  `metaKey`). The focused shared-dispatcher fixture passes all four flags through
  `UIEventObject.EventValue`; the Android generated-source probe separately
  requires its serializer to emit the same JSON property names and all four
  modifier expressions. Runtime FullTest requires both markers. Rendered Android
  modifier delivery remains unverified. The shared dispatcher now normalizes every
  media `EventType` to its `on...` property name; the event regression asserts
  `onchange`, `onkeydown`, list pointer names and media names. Rendered host
  routes still need an all-backend integration check for the same names.
  Standalone Android ListView had no focus/blur/key handlers despite exposing
  these events; it now routes them through the shared `Trigger` serializer so
  key name/code and all modifier fields reach `UIEventObject.EventValue`. The
  Android source probe and Runtime FullTest gate require
  `AST_ANDROID_STANDALONE_LISTVIEW_KEY_EVENTS_OK`.
  The Avalonia desktop ListView probe also asserts that `keydown` is delivered
  before `keyup`, while selection-only keyboard changes do not fire `OnClick`;
  focused `--desktop-grid-only --debug` passed with `DESKTOP_LISTVIEW_EVENT_OK`.
  The same rendered probe now selects two rows and checks that both indexes are
  retained in selection and blur payloads; it passed without compiler warnings.
  Standalone Android UIForm component `OnClick` now dispatches on Avalonia's
  completed `TappedEvent`, matching the generated Android host instead of
  firing on pointer-down. `AST_ANDROID_CLICK_COMPLETED_TAP_OK` guards this
  contract in Runtime FullTest; the focused Android source probe and
  `AndroidCompilerProbe` pass. The Android project itself could not build in
  this environment because API 36 `android.jar` is not installed.
  Right-click gesture behavior still differs by platform: Android uses a
  completed long hold, desktop uses secondary-button release, and web cancels
  the browser context menu. Desktop standalone UIListView now dispatches
  `OnRightClick` on secondary-button release and hit-tests the pointer row,
  matching desktop UIForm and avoiding the previous use of the selected row.
  The desktop host source is guarded by the focused `--desktop-grid-only`
  probe. Server-rendered Playwright now asserts that the
  cancelable contextmenu is already prevented during the same synchronous
  bubbling event, before the async handler result updates the form; the focused
  `--server-only` smoke passes this assertion and all event markers. Matching
  event names and payload shape are covered; cross-host gesture timing/order
  remains open. On 2026-12-20 the
  Android host and generated UIForm sample both built against API 36.1, and the
  component event source probes passed. The API 36.1 APK build is covered by
  local Runtime FullTest when that platform is installed. No supported
  emulator/device is connected, so rendered Android interaction remains open.
  A later focused API 36.1 Android host rebuild found stale compile failures in
  `AndroidFormHost.cs` (missing `Avalonia.VisualTree` and two `out var` names
  shadowing button state dictionaries); both were fixed, and the host project
  now builds with zero warnings/errors. On 2026-12-27 the manual Android UIForm
  sample compiled with `--debug` to a signed APK against API 36.1. The strict
  AST option surface was also fixed to expose both `UIAutoComplete.AddOption`
  overloads, and its executable component probe passes. No supported runtime
  target is available: the connected emulator is API 30 and the API 37 image
  directory is empty.
- [ ] Verify rendered Android events on a supported API 36+ device/emulator and
  complete cross-host event ordering/cancellation parity. Right-click currently
  uses a long hold on Android, secondary-button release on desktop, and browser
  context-menu cancellation on web; compare these behaviors with explicit
  host-level assertions. Browser-WASM now asserts synchronous cancellation and
  exactly one `OnRightClick` callback for both `UIButton` and `UIListView` rows
  (`WASM_DIRECT_BUTTON_RIGHT_CLICK_CANCEL_OK`,
  `WASM_LISTVIEW_RIGHT_CLICK_CANCEL_OK`). The UIListView case has a focused
  `--events-only` Playwright mode and runs independently in Platform FullTest.
  Server-rendered UIListView right-click also asserts synchronous cancellation
  and callback payload. Desktop standalone UIListView now verifies the pointer
  row is dispatched despite a different selected row, and that empty-space
  right-click does not dispatch; its marker is required by Runtime FullTest.
  Windows focused server, Browser-WASM, and desktop event probes pass. Android
  host compilation, signed APK compilation and SDK-independent event probes
  pass, but rendered interaction and cross-host gesture timing remain open
  until a supported API 36+ device/emulator is available.
- [x] Define `UIEventObject` in compiler API catalog and programming skill.
- [x] Add an executable sample with parameterless and event-object handlers,
  and a focused dispatcher regression in runtime-objects FullTest.
- [x] Add interaction coverage for attach/default-grid/explicit-grid/insertion
  ordering on renderer hosts. The compiler probe checks grid ownership,
  lookup and child order, and the Avalonia host probe verifies rendered sibling
  order across fields and buttons in a nested explicit grid.
- [x] Strengthen `samples/ui-image-xpimage-source.xps` to compare the complete
  PNG data URL before and after modifying the original XPImage. The focused
  Windows run passes, proving the source is snapshotted rather than lazily read.
- [x] Compile-check `UIImage.Source = XPImage` in the strict component fixture
  and guard PNG encoding plus renderer source transport. The focused component
  construction probe and the executable Windows image snapshot sample pass.
  The image sample was recompiled with `--debug` and run as a separate process
  from `out/ui-image-xpimage-source-recheck`; it passed with
  `UI_IMAGE_XPIMAGE_SOURCE_OK`.
  The permanent `runtime-objects` FullTest also checks the XPImage surface
  declaration, PNG snapshot encoding, desktop/browser source transport, and
  executes the snapshot sample on Windows.
- [x] Keep `samples/ui-image-xpimage-source.xps` active in the Runtime FullTest. Its existing pass-count notes were inconsistent, so the count is reset rather than used to disable coverage. On 2026-12-22, a focused `--debug` compile and local run passed (`UI_IMAGE_XPIMAGE_SOURCE_OK`), followed by the UI component construction probe (`AST_UIFORM_COMPONENT_CONSTRUCTION_OK`).
- [x] Align the strict AST `UIWebView` surface with its documented runtime
  properties and methods. `tests/ast-compile-probe/ui-webview-component-surface.xps`
  compile-checks the documented API without requiring a native WebView, and
  the permanent Windows `runtime-objects` FullTest compiles it with debug
  diagnostics.
- [x] Extend the strict all-controls fixture to assign two `XPImage` instances
  to `UICarousel.Source` and verify `SourceCount`. The focused component
  construction probe now requires this fixture assertion and passes locally.
- [x] Add executable regression coverage to the appropriate FullTest and
  platform interaction samples where physical UI is required. The Windows
  Runtime and Platform FullTests now require component construction, event
  dispatcher, server-rendered Playwright, Browser-WASM, desktop Avalonia, and
  Android source/compiler contract markers. Rendered Android remains listed
  separately below because it requires a supported local device/emulator.

## UIListView component migration

- [x] Component BindData uses the Data setter. Windows SQLite sample passed
  with shared edits and hidden column preservation. Focused component event
  probe passed after rebinding selected rows, including the AST route audit.

- [x] Resolve the API/runtime split between standalone and component-first
  `UIListView`: strict AST supports the form/grid component route. The legacy
  standalone `ShowDialog` runtime path and its old callback sample methods are
  not exposed on the strict AST surface. Migrated the core, event, web and
  desktop samples and CLI checks to the implemented component API; API and
  IntelliSense docs now state the strict-AST boundary instead of advertising
  unbound standalone methods. Audited remaining `AstUiListViewSupport`
  declarations against runtime source and removed callback, row-action and
  row-removal APIs without implementations. The strict construction probe
  guards the rejected standalone dialog and retired member set. Interactive
  sample compilation and headless row/selection runtime coverage pass.
- [x] Move the form `UIListView` into the component tree; preserve row data,
  multi-select, selected-row getters, and component `Position`/`Parent`.
- [x] Wire list row selection, click, double-click and right-click callbacks
  through the desktop and server web form renderers; dispatch selected row and
  selected items to the XPscript event handler. Desktop UIListView selection,
  click-token and selected-index payload behavior is covered in the Avalonia
  native control probe. The generated Android host now also dispatches
  UIListView right-click through Avalonia's completed holding gesture and
  hit-tests the holding position to send the touched row, and applies callback
  state patches; SDK-independent source guards cover these paths. Generic
  Android component dispatch shares the field-change reentrancy
  guard so reactive patches cannot recursively fire change handlers.
- [x] Packaged Browser-WASM Chrome smoke verified the clicked XPJson row,
  Ctrl-click with two selected items, right-click and double-click callbacks.
  The local server-rendered Playwright grid fixture puts a UIButton inside the grid, disables/hides and restores the grid, then verifies the child button is disabled/enabled with its parent and asserts `onclick`, its component id, and button value in the callback. Windows focused `--grid-only` passes `SERVER_WEB_GRID_CHILD_EVENT_OK` and `SERVER_WEB_GRID_INHERITED_STATE_OK`; permanent Platform FullTest requires both. Programmatic `.click()` on a disabled button is not used as a suppression assertion because browsers dispatch synthetic clicks from that API regardless of disabled state.
- [ ] Verify rendered interaction on Android. The Android host now builds
  against API 36.1 with zero warnings/errors, and its source/compiler probes
  require event routes, key normalization, all four modifier fields, list row
  payloads and callback state updates. The API 36.1 manual UIForm APK publish
  was started locally but stopped after becoming silent without diagnostics,
  so it is unverified. The only installed AVD is Pixel_5 on API 30, which the
  UI test policy excludes; no API 36+ system image or physical device is
  available. Rendered Android interaction remains open until a supported
  emulator or device is available.
- [x] Add a focused executable regression for component attachment,
  multi-selection, click/double-click/right-click dispatch, and selected row
  persistence in form JSON data. Verified with the Windows AST probe.
- [x] Keep `UIListView` selection and form JSON data synchronized when clearing
  selection, reducing from multi-select to single-select, or replacing row
  data. The focused Windows AST probe verifies the form data is empty after
  these transitions; the permanent Runtime FullTest requires
  `AST_UI_LISTVIEW_SELECTION_DATA_SYNC_OK`.
- [x] Extend the focused UI component-event regression to dispatch a choice
  component `OnChange` handler and assert `UIEventObject.EventType`, `EventId`
  and selected `EventValue`. The local Windows component-event probe passes;
  the local FullTest gate now requires its marker.
- [x] Verify choice `OnChange` through an actual Browser-WASM combo box in the
  local Playwright smoke. The event object reported `change:eventCountry:NO`,
  and the separate combo-box `OnChange` path passed. The refresh-only handler
  is covered separately below by `WASM_BACKEND_PARTIAL_REFRESH_OK`.
- [x] Exercise `UIAudio.OnPlay`, `OnPause`, `OnEnded` and `OnError` through the
  UIForm dispatcher and assert each `UIEventObject.EventType`, `EventId`, media
  event payload, and shared millisecond playback position/duration state. The
  desktop probe also asserts conversion of HTML media seconds to milliseconds
  and validates malformed/unauthorized message rejection. Focused Windows
  component-event and desktop probes pass; Runtime and Platform FullTests
  require their markers. Real playback timing/delivery remains a separate
  platform interaction check.
- [x] Fix Browser-WASM `UIAutoComplete.OnSearch`: the callback rerender used an
  undefined `targetRoot` and created a duplicate datalist with the same id,
  which also replaced other form controls. The handler now uses the current
  form root, updates the existing datalist in place, and preserves unrelated
  field values. The generated-module AST probe and local Browser-WASM Playwright
  smoke pass (`WASM_BROWSER_AUTOCOMPLETE_ON_SEARCH_OK`, `WASM_BROWSER_TEXT_OK`,
  `WASM_BROWSER_BUTTON_OK`). The existing `runtime-objects` FullTest already
  runs this browser smoke and requires its markers.
- [x] Wire Browser-WASM field `OnChange` from the serialized `onChange` bridge
  property; the renderer was checking the un-emitted `onChangeHandler` name.
  Preserve current field values around callback rerenders so another field's
  edits survive either lookup callback. The local Playwright smoke now asserts
  `UIAutoComplete.OnSearch` and the independent `UIAutoComplete.OnChange`
  payload (`onchange|selected-value`), then confirms text input and button
  behavior. The focused AST probe guards the emitted handler condition, and the
  permanent runtime-objects gate requires the new Browser-WASM change marker.
  A second Playwright callback pass changes autocomplete text and asserts that
  two selected `UIMultiListBox` values survive the resulting form rerender;
  `WASM_BROWSER_CALLBACK_PRESERVES_MULTISELECT_OK` is required by that gate.

- [x] Fix Browser-WASM `SetRefreshOnChange`: the server bridge postprocessor
  patched an obsolete change-listener expression, so `hasChangeHandler` was
  ignored by the current browser renderer. Updated the transform to match the
  live `MainJs` condition. The focused combined Browser-WASM and server-rendered
  Playwright smoke passes, including `WASM_BACKEND_PARTIAL_REFRESH_OK` and all
  server UI event markers. The focused regression remains enabled in the
  permanent Platform FullTest.

- [x] Finish UIGrid shared width, height, font and font-size rendering across
  server web, Browser-WASM, desktop and Android. Grid typography is applied to
  descendant controls on native hosts and as inherited CSS on web hosts;
  callback state patches retain grid dimensions and typography. The focused UI
  sizing gate requires `AST_UI_GRID_TYPOGRAPHY_CROSS_HOST_OK`, and desktop grid
  runtime checks configured dimensions and font values. Windows compiler,
  desktop grid probe and Android API 36 APK compilation passed. Android device
  rendering remains part of the existing emulator/device verification TODO.







