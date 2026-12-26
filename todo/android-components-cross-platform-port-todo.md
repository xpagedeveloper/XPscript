# Android UIForm-komponenter – cross-platform portnings-TODO

Detta dokument är inventeringen av de UIForm-komponenter och egenskaper som
för närvarande transporteras till Android. Gå igenom varje rad när samma
funktion ska implementeras på Windows, Linux, macOS, server-renderad web och
Browser-WASM.

## Gemensam portningschecklista

För varje komponent:

- [ ] Bekräfta att API:t är plattformsneutralt och dokumenterat.
- [ ] Implementera native Avalonia-stöd på Windows, Linux och macOS.
- [ ] Implementera server-web-stöd eller ett deterministiskt capability/error-svar.
- [ ] Implementera Browser-WASM-stöd eller ett deterministiskt capability/error-svar.
- [ ] Bevara värde-/state-binding, validering och action/event-semantik.
- [ ] Definiera keyboard, touch, focus, accessibility och responsive layout.
- [ ] Lägg till compiler-, runtime-, host- och executable sample-regression.
- [ ] Lägg till FullTest och dokumentation/API-metadata.

## UIForm dialog-resultat och fristående dialoger

- [x] UIForm custom-knappar returnerar knappnamnet som `ShowDialog()`-resultat
  på desktop, Android, server-renderad web och Browser-WASM. Android och desktop
  tillämpar inmatade fältvärden innan resultatet återgår. Browser-WASM publicerar
  resultatet i `xpscript:form-result` efter att knappens event-handler körts.
- [>] Desktop headless UIForm host interaction verifies that an edited field
  value reaches the button callback and the final `ShowDialog` result. Android
  interaction coverage still needs to verify the same handler/result/value flow.
- [x] Browser-WASM generated-module runtime regression verifies a completion button
  with its own `UIButton.Result` publishes `xpscript:form-result` and submitted
  field values, while event-handler buttons do not complete the form. The probe
  passes locally through `--browser-wasm-button-result-only`.
- [x] Browser-WASM rendered Playwright regression clicks `UIButton.Result` and
  checks the published result plus submitted values in
  `browser-wasm-autocomplete-search.cjs`. The Platform FullTest now invokes this
  existing focused Playwright case directly and checks its actual markers.
- [x] Skärp server-web Kestrel-regressionen så den verifierar att POST-svaret
  innehåller exakt `save`-resultat tillsammans med fältvärdena.
- [ ] `ShowDialog(message, ...)`, `MsgBox` och filväljare använder fortfarande
  desktop-dialoghosten; desktop choice dialogs are now owner-modal and block
  until the user chooses. Android UIForm navigation now pushes the visible
  screen and restores that exact screen when the dialog closes, including in
  generated Android hosts.
- [ ] Route standalone `ShowDialog(message, ...)` and `MsgBox` to platform hosts:
  server-web and Browser-WASM should render the same inline dialog controls,
  while Android should present a dialog screen and restore the prior screen.
- [x] Add shared nonblocking `ShowToast` API and platform hosts. WebUI,
  Browser-WASM and Android overlay toasts on the active form; desktop creates
  a separate borderless window for each toast. Every host supports four-corner
  placement, auto-expiry, and an accessible close button.
- [x] Apply the active UIForm background color to the toast surface on every
  platform. Added runtime/UIForm background propagation to desktop, Android,
  server-rendered web and Browser-WASM renderers.
- [ ] Extend Browser-WASM dialog parity coverage beyond UIForm. Current UIForm
  modal rendering is inline in the browser; standalone dialog API parity is
  still open.

### Dialog platform behavior update 2026-11-25

- [x] Desktop standalone choice dialogs now use Avalonia's owner-modal window
  API and wait for the modal result.
- [x] Android form screens now use a push/pop stack instead of rebuilding the
  home view on close, so returning from a dialog restores the prior screen.
- [x] Android Platform FullTest compiler probe checks both reusable and
  generated Android hosts for push/pop restoration.
- [ ] Validate Android navigation on an emulator; local Android API/workload
  UI interaction remains unverified locally.
- [x] Expanded Android UIForm fixture builds and renders through the AST
  Avalonia host. Emulator launch uncovered `CreateNumberField` calling
  `TryGetDecimal` on a string-backed value; the host now checks JSON kind first.
  The local Android component source probe and compiler build pass, and the
  expanded fixture now renders its controls on the emulator. Full field entry
  and submit/result interaction remains open; the fixture's long scroll surface
  requires a dedicated bounded interaction sample.
- [ ] Implement the standalone dialog and nonblocking toast host APIs across
  desktop, server-web, Browser-WASM and Android. (The toast API is complete;
  standalone message/choice/input dialog parity remains.)
- [x] Add a close X and active-form background inheritance to every toast host;
  Playwright now verifies immediate dismissal and matching form/toast colors.
- [x] Run Browser-WASM toast interaction in Chromium and verify the close X
  and form background color on the rendered application.
- [x] Anchor desktop UIForm action buttons to a fixed bottom footer while the
  field content scrolls; keep the same layout behavior for modal and modeless
  desktop forms.

### CI-uppföljning 2026-11-25

- [x] Åtgärda AST-kompilering för UIListView utan UIForm. Den gemensamma
  UIExtension-runtime har nu valfri reflektionsbaserad event-dispatch, så
  UIListView-only Kestrel-appar inte kräver UIForm:s dispatcher.
- [x] Gör desktop AST-livscykelregressionen oberoende av antalet knappar
  genom att välja Avalonia-hostens dedikerade `Close`-knapp.
- [ ] Android AST-körningarna i Platform FullTest och Android UIForm AST
  Emulator valde .NET SDK 11 för det genererade Android-projektet trots att
  jobbet och kompilatorn använder .NET 10. Genererade byggen sätter nu
  `MSBuildSDKsPath` och `MSBUILD_EXE_PATH` till den valda SDK-versionen. Verifiera
  i nästa Android CI-körning om NETSDK1147 är borta; inga paket installerades
  lokalt.

### Lokal verifiering 2026-11-25

- [x] Windows headless AST UIForm-livscykelregression passerar.
- [x] Kestrel UIForm-resultat och UIListView-regressioner passerar.
- [x] Lägg till en upptäckbar Playwright Test-regression för server-renderad
  UIForm. Testet klickar på en egen dialogknapp i Chrome och verifierar både
  `save`-resultatet och de skickade fältvärdena.
- [x] Utöka Playwright-regressionen med inline message-, choice- och
  input-dialoger (text, combo box och listbox multi-select), med egna labels,
  actionknappar, titlar och choice-returvärden. Toasts stöder egen text, normal-
  och warning-typ (röd), stapling i fyra hörn och automatisk timeout.
  Webbdialogerna använder
  Bootstrap body-/textfärger, kortyta, padding och knappgap som server-renderad
  UIForm, med responsiv minsta storlek. Testet verifierar också remote lookup typeahead och att
  manipulerat lookup-ID avvisas. Detta är web-fixturens UI; XPScripts fristående
  `MsgBox`/`ShowDialog`-backend för webben återstår.
- [x] Förvärm manuell Kestrel-fixturs form och lookup-endpoint före READY och
  använd stabilt site-root så persistent compiler-cache återanvänds vid restart.
- [ ] Lokal Android-kompilering hittar Android-workloaden och emulatorn, men
  genererat projekt kräver Android API 36.1. Den lokala SDK:n har API 37.0 och
  API 30; Android-workload eller plattformspaket installerades inte.
- [x] Browser-WASM smokeprojekten har återställda NuGet assets (`--no-restore`
  används för efterföljande körningar; inga paket installerades).
- [x] `playwright test --list` hittar nu UIForm-testfilen. Lokal körning av
  Playwright-regressionerna passerar för custom result, browser dialogs,
  remote lookup typeahead och server-side avvisning av ogiltigt lookup-ID.

## Fält och input-kontroller

### TextField

- [x] Text/password/email/phone/URL Android type mapping exists; email, URL and
  telephone fields request their matching Avalonia virtual keyboard content
  types. Covered by the focused Android source probe. Runtime keyboard behavior
  still needs a device check.
- [x] Textvärde, change-event och read-only state finns i Android hosten och täcks av source probe.
- [x] Placeholder, tooltip och deras reaktiva uppdatering hanteras i Android-hosten och täcks av source probe.
- [x] Desktop Email/URL/password fields apply initial placeholder and tooltip metadata; the local headless lifecycle probe checks the actual Avalonia controls. The modeless lifecycle host now applies tooltip metadata too.
- [x] Android control accessible name follows the field label and reactive label changes; covered by source probe.
- [>] Email/URL/tel virtual keyboard content types and accessible field labels
  are set by the generated host. First-invalid-field focus after rejected
  submit follows `FocusFirstError`; field focusability, tab-stop, hidden
  accessibility view, access key, hot key, tab index, accessible name,
  description/help text, live setting and required state are applied initially
  and after actions. Tab order and device-level semantics remain open.

### TextArea

- [x] `AddTextArea(name, label)` skapar multiline-editor i Android hosten.
- [x] Multiline, startvärde, change-event och read-only state finns i Android hosten och täcks av source probe.
- [x] Desktop applies TextArea configured dimensions, font, multiline state, accessible name/help, focus and tab-stop settings; headless test covers the behavior. Shared web markup and generated Android multiline/accessibility/focus/sizing contracts are covered by the focused cross-host probe. Device-level keyboard behavior remains unverified.

### NumberField

- [x] `AddNumberField(name, label)` / Number, Decimal, Currency type mapping to Android `NumericUpDown`.
- [x] Android AST-host använder `NumericUpDown` för Number/Decimal/Currency med min/max/step, initialvärde och change-event.
- [x] Numeriskt startvärde clampas till min/max; min/max/step och invariant eventvärde täcks av source probe.
- [x] Android reads decimal limits and starting values as `decimal` directly,
  avoiding overflow and precision loss from an intermediate `double`.
- [>] Decimal/Currency now have focused desktop exact-decimal JSON and invalid-input coverage, plus locale-independent browser input-mode coverage. Android source has decimal typed bound/value checks. Full desktop/server/WASM precision, empty optional values and locale behavior still need end-to-end coverage.
- [ ] Locale, keyboard/input mode och binding.

### Date / Time / DateTime ranges

- [x] Desktop and reactive UIForm request paths serialize date, time, datetime
  and month bounds; the focused source probe covers all eight bounds.
- [x] Shared generated form runtime validates required and temporal ranges on
  submit; Android keeps the form open and applies per-field validation errors.
  The focused source probe covers the request, submit response, and host error
  announcement paths.
- [x] Server-web and Browser-WASM temporal pickers apply configured minimum
  and maximum values as native HTML `min`/`max` bounds for date, time,
  datetime and month inputs; permanent Runtime FullTest source probe covers
  both renderers.
- [x] Android generated UIForm host applies native calendar bounds for
  date/datetime and clamps time/month selections to configured limits,
  including after callback state updates. Platform FullTest checks the
  generated host source contract. Device interaction remains unverified; the
  Avalonia time picker has no range properties, so shared submit validation
  remains authoritative for time input.

### RangeField / Slider

- [x] `AddRangeField(name, label)` / `AddSlider(name, label)` type mapping.
- [x] `AddSlider(name, label)` med `Value` och validerad `Step`.
- [x] Minimum, maximum, step, initialt clampat värde och change event täcks av source probe.
- [>] Server-web now renders configured `Step`; a focused runtime fixture verifies `step="0.25"`. Desktop/Android native sliders apply tick/snap. Headless keyboard interaction and screen-reader announcements remain to verify.
- [x] Cross-platform runtime-regression; Android sample/regression finns och
  desktop/Browser-WASM renderar Slider/RangeField.

### CheckBox / Switch

- [x] `AddCheckBox(name, label)` / checkbox type mapping och bool state.
- [x] `AddSwitch(name, label)` med bool-värde och Android-rendering.
- [x] Shared callback state, change event och disabled state hanteras av Android hosten.
- [x] Generated Android checkbox/switch controls use the shared focusable,
  tab-stop and accessible-name/hidden-view contract; covered by the focused
  Runtime FullTest source probe. Keyboard/touch and device-level semantics
  remain unverified.
- [x] Callback updates in generated and standalone Android hosts recompute
  descendant enabled/visible state from each component's own state and its
  ancestor grids, including when a callback changes only a field or button.
  Covered by the focused Runtime FullTest grid and component probes.
- [x] Cross-platform runtime regression now covers shared server-web checkbox/switch rendering, `onchange` boolean values, and unchecked `false`; Android behavior remains covered by the Android probes.

### Select / ListBox / MultiListBox / RadioGroup

- [x] `AddSelect`, `AddListBox`, `AddMultiListBox`, `AddRadioGroup` finns i Android hostens typmappning.
- [x] `AddOption(text, value)`-options visas med text och returnerar värdet; strängoptions använder samma text och värde.
- [x] Single-/multi-selection, valt värde, change event och återställning av callback-värden täcks av Android Compiler Probe.
- [x] Reactive option replacement restores selected scalar and multi values by option value; covered by the Android component event source probe.
- [>] Empty state and accessible empty message are covered by source probes;
  keyboard/touch, focus and virtualization still need runtime verification.

### Date-, time- och färgfält

- [x] `AddDateField`.
- [x] `AddTimeField`.
- [x] `AddDateTimeField`.
- [x] `AddMonthField`.
- [x] `AddColorField`.
- [x] Android date/time/datetime/month/week/color editor mapping, invariant values and change events covered by source probe.
- [>] Desktop DateField now uses `CalendarDatePicker` and applies configured
  minimum/maximum dates and selected value; this is covered by the local
  `DESKTOP_UIFORM_DATE_PICKER_BOUNDS_OK` regression. Both modal and modeless
  desktop UIForms use native date/time controls. The modeless probe covers
  invariant values, change callbacks, DateField/DateTimeField/MonthField bounds,
  and callback value restoration. TimeField has submit-time range validation;
  Avalonia TimePicker has no min/max control API. Other platforms remain open.
- [x] Define a host-neutral local value format and timezone policy for
  Date/Time/DateTime/Month fields; document invariant formats and typed
  `Date` values in `docs/uiform.md`. Native keyboard locale and device-level
  accessibility/locale presentation remain unverified.

### ColorField picker-strategi

- [x] Använd plattformens native color picker när den finns och har stabil API:
  server-web/Browser-WASM använder HTML `input type="color"`.
- [ ] Använd Androids native picker när en kompatibel Android/Avalonia-host
  finns tillgänglig och kan returnera `#RRGGBB` med change-event.
- [ ] Använd desktop-native picker när Avalonia erbjuder en kompatibel control;
  the installed Avalonia version does not include one. Both modal and modeless
  desktop UIForms use the shared 18×8 HSV swatch fallback with editable
  `#RRGGBB` text; modal submit and modeless picker/change behavior are covered
  by `DESKTOP_COLORFIELD_PICKER_SUBMIT_OK` and
  `DESKTOP_UIFORM_LIFECYCLE_COLOR_PICKER_OK`.
- [x] Behåll shared `XPImage.CreateColorMap(width, height)` som fallback för
  hosts utan native picker.
- [x] Öppna fallback-kartan i en större host-overlay och mappa vald ruta till
  `#RRGGBB`; Android and desktop use the same HSV color-map semantics.

### Specialfält

- [>] `AddEmailField` and `AddUrlField` request the matching Android keyboard
  content type. Desktop modeless forms now render these as editable text fields
  with placeholder, max length, and value round-trip coverage in
  `DESKTOP_UIFORM_LIFECYCLE_SPECIAL_TEXT_OK`; desktop keyboard hints and
  end-to-end format validation remain open.
- [>] `AddPasswordField` is masked in Android and both desktop UIForm hosts;
  desktop modeless coverage verifies that the editor is masked while its real
  value round-trips. Reveal policy and platform-specific keyboard/accessibility
  behavior remain open.
- [>] `AddHiddenField` has no editor and preserves its value in Android submit
  and desktop modeless callback state; covered by
  `DESKTOP_UIFORM_LIFECYCLE_HIDDEN_VALUE_OK`. Other hosts remain open.
- [x] Android AST-host renderar WeekField som ISO-år/vecka-editor och bevarar HiddenField vid submit.

- [>] Desktop modeless UIForm now renders ProgressBar values/indeterminate state
  and ActivityIndicator running state, covered by
  `DESKTOP_UIFORM_LIFECYCLE_PROGRESS_OK`; equivalent Android/web behavior remains
  open.

## Layout-, visual- och container-komponenter

### Icon

- [x] `AddIcon(name, icon[, label])` och Android built-in glyph fallback.
- [x] Portabelt glyph/fallback på desktop, server-web och Browser-WASM.
- [x] Server-web icon semantics use `role="img"` with the explicit accessible
  name or component label and hide glyph text from assistive technology.
- [x] Shared `Width` and `Height` are exposed to every constructible typed UI
  component through the strict AST catalog. A focused strict-generation fixture
  checks text, image, button and grid sizing. Browser-WASM now applies those
  dimensions to field wrappers, containers and grid nodes; the focused source
  contract guards these renderer paths. Shared form-host serialization now
  carries grid width, height, font and font size as well. The executable sizing sample is linked
  from API and IntelliSense docs and included in the focused strict-generation
  probe. Local runtime compile is blocked by the unrelated generated
  `XPScript.UI.Android` reference. Desktop/Android focus semantics and
  high-contrast rendering still need platform verification.

### Card / Panel

- [x] `AddCard(name[, label])`.
- [x] `AddPanel(name[, label])`.
- [x] Android nested panel/scroll children and nested grids attach by parent ID; grid attach order is covered by source probe.
- [x] Generated Android grids parented to Card, Panel or ScrollView now attach
  to the corresponding component content instead of the form root; covered by
  the Runtime FullTest Android component source probe.
- [x] Generated Android buttons parented to Card, Panel or ScrollView attach
  to that component's content; grid buttons keep their positioned placement
  and unparented buttons remain in the footer. Covered by the Runtime FullTest
  Android component source probe.
- [ ] Runtime composition and nested-grid layout still need device verification; cross-platform parity remains open.
- [>] Desktop modeless Card/Panel applies component enabled/visible state and
  corner radius, and propagates disabled state through nested ScrollView/grid
  descendants. The bounded lifecycle regression verifies these behaviors.
- [>] Shared UIComponent `Padding` and `Background` are exposed in strict AST
  and rendered on Card/Panel/ScrollView by desktop, Android, server web and
  Browser-WASM. Desktop lifecycle and Browser-WASM generated-module probes
  check actual padding/background/radius; Runtime FullTest checks AST surface
  and host wiring.
- [ ] Border style, theme and responsive layout parity.
- [x] Browser-WASM applies shared component `Font` and `FontSize` to field
  wrappers, containers, grids and action buttons. The strict sizing probe guards
  those renderer paths; the Browser-WASM generated-module smoke remains green.

### ScrollView

- [x] `AddScrollView(name[, label])` med bounded Android-rendering.
- [x] Android parent-ID child composition.
- [x] `UIScrollView.Add` and `Insert` are exposed on strict AST and covered by
  the component construction fixture, including missing-anchor failure and
  child parent identity; Desktop and web host container wiring is required by
  the Runtime FullTest source guard.
- [>] Android, server web and Browser-WASM have explicit 320px ScrollView
  bounds; the Runtime FullTest source probe checks those host definitions. The
  Browser-WASM generated-module probe verifies nested parent attachment and
  bounds, and the desktop lifecycle probe verifies nested component attachment.
  Desktop, Android device-level runtime layout and keyboard/touch/focus/
  accessibility behavior remain open.
- [>] Desktop modal UIForms use a bounded form ScrollViewer; modeless desktop
  UIForms now attach nested ScrollView and positioned grid children inside a
  bounded ScrollViewer. Its lifecycle regression also covers inherited
  enabled state and parent visibility.
  Web explicit ScrollView bounds are covered by the focused cross-host source
  probe. Keyboard/touch/focus/accessibility behavior remains open.

### Tab, Grid, Button och bildinnehåll

- [x] Tab- och named-grid-layout används av Android UIForm.
- [x] Android generated UIForms render tabs, restore the requested active tab,
  and apply callback `activeTab` changes; covered by the Android compiler probe.
- [x] Generated Android nested grids apply their `Position.Row`, `Column`,
  `ColumnSpan` and `RowSpan` within the parent grid; spans and columns are
  clamped to valid parent-grid bounds and covered by the Runtime FullTest
  Android component source probe.
- [x] Parent Android grids create the required rows before attaching nested
  grids, and nested grid positions are clamped to the parent column bounds.
  Covered by the Runtime FullTest Android component source probe.
- [x] Generated Android buttons with a grid parent are placed in that grid
  using their `Position` row, column and spans; buttons without a grid parent
  remain in the action footer. Covered by the Runtime FullTest component probe.
- [ ] Port grid sizing and responsive behavior; verify tab interaction and
  grid layout on an Android device.
- [x] Android generated buttons render icon text and async-loaded image content.
- [ ] Verify button icon/image appearance and interaction on each supported platform.
- [ ] Native image rendering, fallback och source-policy.

## Data-driven kontroll

### ListView

- [x] `AddListView(name[, label])` och Android option-list rendering.
- [x] `AddOption`-baserad selection/change transport.
- [x] XPJsonArray-/XPJsonObject-backed rows; columns render their configured
  properties and initial single/multi selection indexes are restored with
  bounds checks. Focused source contract probe is in Runtime FullTest.
- [x] Item click, selection and reactive empty state are implemented and covered by source probes.
- [x] Android UIForm ListView callback updates replace rendered row data and
  count, honor patched selected indexes (otherwise retain valid selections),
  and update the empty-state message; covered by the Runtime FullTest Android
  ListView source probe.
- [x] Browser-WASM ListView click, double-click and right-click callbacks send
  the clicked row index and current selected indexes. The generated-module
  Runtime FullTest probe also verifies multi-select click toggling.
- [ ] Custom item templates, virtualization, memory limits and cross-platform adapters.

## Media och rich content

### Image / XPImage

- [>] Desktop modal UIForm Image stöder lokala filer, `assets/...`, `data:image`
  and HTTP/HTTPS through the bounded image loader. Modeless desktop UIForm now
  renders data-image sources with accessible names, covered by
  `DESKTOP_UIFORM_LIFECYCLE_IMAGE_OK`; full source-policy parity remains open.
- [>] Desktop local image source resolution now rejects symbolic-link and
  reparse-point components for rooted, app-relative and working-directory paths.
  The focused headless probe includes a nested-link escape assertion, but this
  Windows session lacks permission to create the link, so that assertion was
  skipped locally.
- [x] Desktop remote image downloads enforce the 32 MiB cap while streaming,
  including chunked responses without Content-Length. A focused local probe
  sends an oversized chunked response and verifies early rejection; Platform
  FullTest now runs this regression.
- [x] Desktop data:image sources enforce the same 32 MiB cap before returning
  a source or allocating decoded image bytes. The focused data URL size probe
  is part of Platform FullTest.
- [x] Desktop malformed or unreadable image sources render an accessible
  placeholder containing the field alt text instead of aborting form creation;
  the modeless headless Image probe checks the visible text and accessible name.
- [x] Gemensam kompilatorregel för alla plattformar: literal lokala
  Image/Audio/Video-källor stageas vid kompilering till programmets `assets/`;
  samma källa återanvänder asset-filen, medan en större eller nyare källfil
  ersätter den.
- [x] `UIImage.Source` accepts an in-memory XPImage and stores a PNG snapshot;
  verified by `samples/ui-image-xpimage-source.xps` in Runtime FullTest.
- [x] `assets/...`, `data:image`, HTTP/HTTPS and local files follow the shared
  source policy: ordinary sources are limited to 4,096 characters, image data
  URIs are bounded to the Base64 expansion of a 32 MiB image, and desktop,
  Android and browser-facing sources enforce the same 32 MiB image limit.
  Local paths reject parent traversal and symbolic links/reparse points;
  Android packaged assets are read with `FileAccess.Read` and stay inside an
  application assets root. Compiler, Android source and desktop runtime checks
  cover the policy; the UI component probe and DesktopImageHost probe remain in
  Runtime FullTest.
- [x] Android image load/decode failures show a visible placeholder using the
  image alt text when available and expose the same failure text to accessibility;
  covered by the focused Android source probe.
- [x] Android UIForm image file/network reads run asynchronously; remote bodies
  are streamed with a 32 MiB cap before they can exhaust memory, and image or
  failure content is applied on the UI thread. Covered by the focused source
  probe.
- [x] Android UIForm image bitmaps are disposed when the control detaches;
  a later attach starts a fresh load. Covered by the Runtime FullTest source
  probe.
- [x] Android packaged `assets/...` image paths stay inside an app assets root
  and reject symbolic links/reparse points in every existing path segment.
  The Runtime FullTest source probe checks this guard. Local Android host build
  remains blocked because Android API 36 is not installed (`XA5207`).
- [x] Generated Android UIForm image paths now also reject reparse points for
  rooted and ordinary local sources, with a dedicated source-only Runtime
  FullTest check.
- [ ] Broader decode errors och read-only packaged assets.
- [>] Desktop modeless Audio/Video now use the shared media controls and handle
  local, data and HTTP(S) source forms with path traversal/symlink checks;
  covered by `DESKTOP_UIFORM_LIFECYCLE_MEDIA_OK`. Native playback and media
  callback runtime behavior remain to be verified on supported desktops.
- [>] Desktop modeless FileField and CameraPreview now render picker buttons and
  preserve FileField JSON / CameraPreview path callback values; covered by
  `DESKTOP_UIFORM_LIFECYCLE_FILE_FIELDS_OK`. Native picker interaction and
  platform camera capability remain open.

### Audio

- [x] `AddAudio(name[, label])` och Android Media3-host.
- [x] `Source`, `Play`, `Pause`, `Stop`, `Position`, `Duration`, `Volume`, `AutoPlay`,
  `Loop`, `Muted`, `PlaybackRate` och playback events i shared API.
- [>] Desktop host renders Audio/Video through the existing Avalonia WebView
  backend on Windows/Linux/macOS; native media commands and lifecycle remain.
- [ ] Evaluate LibVLCSharp (LGPL-2.1-or-later; Windows/Linux/macOS support) as
  the simplest complete player backend.
- [ ] Evaluate GStreamer (LGPL; native multiplatform pipeline) when packaging
  and deployment control is more important than a small integration.
- [ ] Evaluate FFMediaToolkit (MIT wrapper), remembering that its separately
  supplied FFmpeg binaries/codecs retain their own LGPL/GPL licensing.
- [ ] Select and document one backend, native library packaging, codec policy,
  notices and license obligations before implementing playback.
- [ ] Optimize for the smallest deployment: prefer Windows Media Foundation,
  macOS AVFoundation and the installed Linux media service before bundling a
  full player runtime.
- [ ] Keep the shared `DesktopMediaAdapter` platform-neutral while selecting
  native backends per OS: Media Foundation on Windows, AVFoundation on macOS
  and system GStreamer on Linux.
- [ ] Measure published size in MB for each backend and record the result,
  including native dependencies, codecs, notices and optional feature packs.
- [ ] Use LibVLC/FFmpeg/GStreamer bundled runtimes only when native APIs cannot
  satisfy the required formats or playback features.
- [x] Server-web/WASM grundrendering med HTML `<audio>`.
- [ ] Background/resume, disposal, source policy och error semantics.

### Video

- [x] `AddVideo(name[, label])` och Android Media3/ExoPlayer-host.
- [x] `Source`-validering för assets och URI-scheman.
- [x] Playback properties/actions/events och Android compiler/CI regression.
- [>] Desktop playback rendering via the existing Avalonia WebView backend;
  native media commands and lifecycle remain.
- [ ] Keep the selected backend behind the desktop media adapter; do not expose
  LibVLC, GStreamer or FFmpeg types through shared XPScript UIForm APIs.
- [x] Server-web/WASM grundrendering med HTML `<video>`.
- [ ] Source policy, fullscreen, resize/aspect ratio, lifecycle och errors.

### Carousel

- [x] `AddCarousel(name, sources...)` med Android ViewPager2-host.
- [x] Index, loop, auto-advance, indicators och source normalization.
- [>] Desktop WebView bridge rendering and change event are implemented and covered
  by the focused local desktop bridge probe. Browser-WASM rendering and the
  zero-based `OnChange` index dispatch are implemented and covered by the focused
  generated-module Node probe. Server-web HTML rendering, non-looping slide
  navigation/boundary behavior and `OnChange` callback delivery are covered by
  the focused local Playwright smoke. Generated Android
  UIForms now render a swipeable carousel with indicators, previous/next buttons,
  keyboard navigation, loop/boundary handling, optional auto-advance, selected
  index callback dispatch, and callback-state index restoration. The Android
  compiler source probe covers these host contracts. Runtime interaction still
  needs an Android emulator.
- [x] Generated Android host supports swipe, keyboard, programmatic index, and
  current-item event dispatch. Mouse navigation uses the same pointer swipe path.
- [ ] Verify Android carousel interaction on an emulator.

### WebView

- [x] `AddWebView(name[, label])` finns i desktop, Android, server-web och WASM renderers.
- [x] Android navigation allows HTTP(S), app asset paths, and `about:blank`; rejects other absolute URI schemes including `javascript:` and arbitrary local files.
- [ ] Navigation policy parity, HTML/script trust model, permissions, lifecycle and unsupported behavior across hosts.

## Status- och aktivitetskontroller

### ProgressBar / ActivityIndicator

- [x] `AddProgressBar` med `Value` och `IsIndeterminate`.
- [x] `AddActivityIndicator` med `IsRunning`.
- [x] Desktop DTO carries progress value, indeterminate mode and activity running state; server-web and Browser-WASM render native progress indicators with accessible labels and reduced-motion-aware activity animation.
- [x] Android progress/activity accessible name follows the field label and reactive updates.
- [>] Browser-WASM activity animation honors `prefers-reduced-motion` and remains active with normal motion; both modes are covered by the Platform FullTest Playwright smoke. Desktop and Android system reduced-motion policies and runtime verification remain open.

## Device- och framtida rich-content-kontroller

### CameraPreview

- [x] `AddCameraPreview(name[, label])` och Android unavailable-state fallback.
- [x] Android CameraX preview, runtime permission gate, activity lifecycle binding,
  sandboxed photo capture method and native control disposal; compiler source
  probe and local Android host build pass.
- [ ] Public capture is still missing: expose a platform-neutral field method,
  return the captured path through `SelectedValue`/`OnChange`, and test Android
  permission prompt, capture, background/resume and privacy behavior on emulator.
- [x] Desktop file-picker fallback for image capture.
- [x] Server-web/WASM HTML camera/upload input with `accept="image/*"` and
  `capture="environment"`.

### Map

- [ ] `AddMap` med center, zoom, markers och marker-click event.
- [ ] Location/GPS abstraction utan Android-typer i shared API.
- [ ] Provider, license, network, privacy och unsupported-platform policy.
- [x] `AddMap` creates a `Map` component type instead of a `WebView`.
- [x] Android, desktop and server-web UIForms display explicit capability
  messages instead of silently rendering a WebView or text input.
- [x] Browser-WASM displays an accessible status capability message instead
  of treating `Map` as a text field; the generated-module Windows regression
  requires `BROWSER_WASM_MAP_DOCUMENT_VIEWER_CAPABILITY_OK`.

### DocumentViewer / PDF

- [ ] Portable source/API och security policy.
- [ ] Android, desktop, server-web och WASM rendering eller capability error.
- [ ] Navigation, zoom, lifecycle, download/cache och accessibility.
- [x] `AddDocumentViewer` creates a `DocumentViewer` component type instead of a
  `WebView`.
- [x] Android, desktop and server-web UIForms display explicit capability
  messages instead of silently rendering a WebView or text input.
- [x] Browser-WASM displays an accessible status capability message instead
  of treating `DocumentViewer` as a text field; the generated-module Windows
  regression requires `BROWSER_WASM_DOCUMENT_VIEWER_CAPABILITY_OK`.

## Android-specifika leveranskontroller

- [x] Android compiler-generated host stödjer komponenterna ovan där de är markerade.
- [x] Android UIForm host stödjer Avalonia native controls där de är markerade.
- [x] Android CI bygger relevanta APK-regressioner.
- [ ] Kör hela regressionen på API 30 x86_64 emulator i GitHub Actions.
- [ ] Lägg till fysisk Android-telefon som valbar smoke-testmiljö.
- [ ] Dokumentera Media3, ViewPager2 och övriga tredjepartslicenser.
- [ ] Markera en komponent som klar först när API, implementation, policy,
  accessibility och regression finns på varje stödd plattform.

