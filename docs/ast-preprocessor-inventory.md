# AST preprocessor inventory

Internal, dependency-free parser, binder, runtime and CLI/MCP parity checks use
Windows coverage. Focused Linux/macOS jobs are reserved for behavior that
depends on platform-specific or external dependencies, such as native ABI
loading against each system C library.

`AstCompiler.CompileAsync` is the compiler route used by normal CLI and
source-oriented MCP operations. It expands source directives with a physical
source map, parses XPscript into syntax nodes, binds those nodes and emits C#
from the bound representation. Pre-parse Include/Use expansion is intentional:
it loads and orders physical source files while retaining provenance. The
former `NotesRuntimePreprocessor`, `ManagedAssemblyReferencePreprocessor`,
`ServerSideMetadataPreprocessor`, and `SourcePreprocessorPipeline` have been
deleted. Their former responsibilities are now handled by parsed declarations,
bound expressions/statements, runtime selection, or host-specific generated
source adaptation. The historical name `Preprocessor` on validators such as
`ReservedIdentifierPreprocessor` does not mean they rewrite source.

## Source preparation before parsing

The current pipeline in `AstCompiler.CompileAsync` performs these groups of
operations before `DeclarationParser`:

- expands `Include` and `Use`, retaining the physical-file source map;
- diagnoses selected invalid declarations; `Type` declarations are lowered
  from parsed `TypeDeclarationSyntax` nodes after parsing, and empty `Dim`
  declarations are diagnosed from `StatementParser` token spans. `DefType`
  syntax is represented by `DefTypeDeclarationSyntax`; `DefTypeMap` supplies
  defaults to local declarations, function results and native declaration
  signatures. Untyped scalar procedure parameters remain Variant-compatible
  under the default-ByRef calling convention, matching the pre-migration
  compiler. Range errors are reported by `DeclarationParser`;
- collects managed/native references and JSON metadata; native `Declare`
  declarations are parsed into `NativeDeclareDeclarationSyntax`, their target
  library/alias options are selected from the syntax nodes, and the nodes are
  retained in the compilation unit for symbol binding and wrapper emission;
- collects Notes, Archive, database, image, and other runtime requirements from
  syntax/type references; Notes member signatures and module/local storage are
  bound from parsed declarations. Archive capability checks consume parsed
  declarations and statement sequence state; source text is retained for
  diagnostic rendering. The Archive/ArchiveEntry gate selects checks from
  ordered physical source-package syntax nodes, and included-file regressions
  confirm real use activates the runtime while comment/string-only mentions do
  not;
- converts selected file/binary-I/O statements,
  `$`-suffixed built-ins and a small number of host
  attributes into AST-recognized forms or explicit AST runtime calls.

The remaining audit is not a blanket claim that regex or string replacement is
still rewriting XPscript source. The compiler tree contains regex/string
operations for generated C#, HTML, JavaScript, runtime values, diagnostics and
filesystem paths; those are outside source-parser ownership unless they inspect
XPscript input before parsing. `docs/ast-regex-rewrite-inventory.md` classifies
the active source-sensitive cases and exclusions. Remaining Notes Variant
rows below are behavioral compatibility and host-runtime evidence gaps; they
are not evidence that the deleted Notes source transform remains active.
XPImage runtime selection uses parsed identifier, call and type-reference
syntax through `AstRuntimeFeatureSupport`; `AstImageSupport` derives the public
callable catalog from the runtime declaration and binds constructor/method
overloads. The XPImage runtime fixtures cover construction and file/base64
loading. The source-shape audit found no active XPscript rewrite specific to
XPImage. Broader XPImage behavioral compatibility remains in the runtime/API
inventory. Preserve comments/strings, source spans, evaluation order and
CLI/MCP behavior whenever a future source rewrite is found. Generated C#, HTML,
JavaScript and platform/runtime adapters remain a separate host-code inventory;
their existence alone does not make an XPscript source rewrite active.

The audit has also identified remaining source-driven gates beyond the
object-specific rewrite passes. `ReservedIdentifierPreprocessor.Validate`
now checks parsed declarations before persistent cache lookup; the focused
Windows syntax probe, all eight restricted-scope CLI/MCP diagnostic fixtures,
and the allowed class-member/user-type-field runtime fixture pass. The fixture
uses the supported `Error` statement for its failure assertions.
`NothingComparisonValidator` now inspects parsed equality/inequality nodes
instead of scanning source lines. It retains the `XPS1002` code, source span,
and structured properties while correctly distinguishing `= Nothing` in a
module initializer from an invalid comparison. The existing machine-interface
probe passes, and a one-off CLI runtime plus MCP compile check covers the module
initializer case.

`XPJsonSchema.Parse` and `XPJsonSchema.FromJson` are owned by the parsed
`CallExpressionSyntax` binding rule in `ExpressionBinder.BindCall`, with their
native static target recorded on the bound `FunctionSymbol`. Removed the
redundant XPJsonSchema-specific call rewrite from `BoundExpressionEmitter`;
the normal bound native-target emission now produces the call. The dependency
probe asserts the generated `XPScriptJsonSchema.Parse` target, the AST compiler
probe passes, and the focused XPJsonSchema CLI/MCP runtime fixture passes. This
closes that duplicate post-binding rewrite only; the wider pre-parser and
generated-source transformation inventories remain open.
`DeclarationParser` now represents module-global field declarators and Enum
headers/members, allowing AST reserved-name validation, enum value emission and
runtime-feature selection to consume syntax nodes without synthetic-procedure
or raw enum-body extraction.
`AstCompiler` parses class/type declarations before semantic binding. The
line-scanning `SourceTypeValidator` has been removed. `ExpressionBinder` now
reports `XPS2002` for user-procedure arity mismatches and `XPS2003` for an
unambiguous user-procedure argument-type mismatch, using parsed call and
parameter nodes. Optional forwarding signatures supply the accepted arity
range; parameter names and structured diagnostic properties come from syntax.
A focused Windows probe passed a clean Release build and compared CLI/MCP code,
locations, and structured properties for required and optional arity plus a
typed argument mismatch. A diagnostic parity run against the preserved
pre-migration compiler also passed for root and included-file arity/type errors,
including matching code, category, message, physical file, line, and column.
That run found and fixed an include remapping heuristic that matched names from
diagnostic messages and could move a call-site type error onto an included
procedure declaration. Argument-count diagnostics now retain the legacy
column-one location/category, and expected type names come from parameter
syntax (for example, `Integer`, not CLR `Int64`). Optional omission validates
through AST CLI and MCP. The legacy optional fixture reaches a later generated
source `CS1504` lookup failure in this environment, so its legacy execution is
not counted as passed. The broader compatibility audit remains open.
`ClassOverloadValidator` now consumes parsed class nodes for member conflicts
and override signatures. Its field/property conflict, method/property override
and transitive-inheritance CLI fixtures pass on Windows, including matching
`XPS2007` diagnostics. Parent visibility now resolves parsed `Parent.Member`
accesses against parsed base-class members; the Windows CLI fixtures pass for
private and missing members, retaining `XPS2009` at the member source span.
Duplicate-signature collection and overload-call resolution now read parsed
class/procedure, parameter, call and argument nodes. Argument type checks use
literal/name/call syntax instead of scanning source text. Focused Windows AST
CLI and MCP probes preserve `XPS2006` duplicate declarations, `XPS2004`
no-match and `XPS2005` ambiguity diagnostics, including source lines. The
class-overload validator no longer scans source lines for XPscript constructs.
Its removed-SAX rejection, Android XPImage restriction, Notes runtime gate, and
unsupported-object guard now inspect parsed identifier tokens, including
retained top-level statements; rejection diagnostics use the selected token span.
`AstSpreadsheetSupport` and `AstCsvSupport` no longer keep unused string/regex
runtime-selection overloads; the compiler emitter uses their syntax-only paths.
The public `RuntimeFeatures.Detect(string)` entry point now delegates to
`DetectAst`, preserving its API while removing the duplicate source scanner.
`BrowserWasmServerBridgePlan` derives runtime flags from the parsed extracted procedure bodies. `RuntimeFeatures.Ui` includes the shared UI runtime when parsed dialog or toast APIs are used; comments and string literals alone do not select it. The focused Windows binding probe verifies both cases, and the desktop dialog CLI/MCP compile fixture caught a missing `XPScriptUI` type that was fixed by selecting the shared UI runtime. `AstCompiler` detects Archive/ArchiveEntry use from parsed type-reference nodes, including top-level statements, before invoking `ArchiveCapabilityValidator`; comments and literals do not activate the validator or Archive runtime. `ArchiveCapabilityValidator` now reads module field declarations, including `As New Archive(...)`, and top-level executable statements from syntax nodes. Source-line scanning and reparsing have been
removed. Parsed class spans exclude class headers and fields. Class-field
Archive state comes from parsed fields and constructor assignments; direct
`If`/`ElseIf`/`Else` branches are merged when every reachable path agrees on
the mode, and password assignment is conservatively merged across paths. The
focused Windows validation now rejects an unsupported RAR write after matching
extended Archive construction in both conditional branches. Loops, `Select`,
`With`, helper-mediated assignments and divergent constructor outcomes remain
unknown to the validator. Multiple constructors whose Archive field modes
agree now preserve that mode; password configuration merges conservatively
across constructors. The historical compiler does not support Archive class
fields, so this is AST capability validation rather than legacy parity.
`AstHttpSupport` now selects the optional async and UI-form HTTP
runtimes from parsed identifier and member-call nodes; its source-regex runtime
selection path has been removed. The former Notes declaration/lifecycle/member
transform is deleted. Uninitialized typed Notes module fields and
declaration-form `As New NotesSession` fields now stay as parsed declarations
and use AST module storage/member binding; other initialized module fields,
constructor/lifecycle expansions and Variant-backed member fallbacks remain
in the active audit.
Supported typed `NotesRichTextItem`, `NotesMail`, `NotesRichTextTab`,
`NotesRichTextDocLink`, `NotesEmbeddedObject` and `NotesRichTextSection` locals
now remain typed through AST binding. The NotesMail slice imports its generated
runtime signatures and exercises `CreateMail`, `Subject`, typed replacement and
`Recycle`; the NotesRichTextTab slice covers `SetTab`, `Position`, `Type` and
recycling, NotesRichTextDocLink covers metadata properties and recycling, and
NotesEmbeddedObject covers rich-text factory results, metadata, extraction and
recycling. The identity fixture and `NotesFullRuntimeSurfaceAudit` cover these
paths, including the Section `Title` and `IsExpanded` properties and typed
`BarColor.NotesColor` and `TitleStyle` access through their helper types.
`NotesRichTextTable` is also retained as a typed local; the identity fixture
and surface audit cover dimensions, direction, style and recycle.
Typed `NotesRichTextNavigator` locals bind element/string search, constants,
clone and recycle without dynamic member fallback.
Typed `NotesRichTextRange` locals bind range creation, boundaries, text/style,
clone and lifecycle operations without dynamic member fallback.
Typed `NotesRichTextParagraphStyle` locals bind numeric properties, tab methods
and lifecycle operations without dynamic member fallback.
The bound assignment emitter evaluates a replacement once, recycles the prior
reference, and stores the new value for supported typed Notes local targets;
`NotesFullRuntimeSurfaceAudit` verifies those typed cases. Module fields with
non-null initializers outside the supported `Nothing`/`Null`/`Empty` forms,
along with Notes types outside the imported typed runtime surface, still lower
to Variant. Variant `Set` assignments use ordinary dynamic assignment and do
not have the deleted preprocessor fallback. Their Notes object ownership,
Nothing-sentinel conversion, aliasing and recycling behavior remain open runtime
compatibility work, requiring local Windows Notes/Domino evidence before any
semantic behavior is claimed.

Notes database/document `Size` is an explicit compatibility exception to the
JSON/XML collection convention: it continues to return the existing C API
storage-byte value for LotusScript compatibility. `SizeBytes` remains the
explicitly named byte-count property on those Notes objects. `Size` item-count
semantics apply to XPJson and XPXml only; the local Windows Notes surface audit
asserts both Notes `Size` and `SizeBytes` implementations.

The unused legacy `UIExtensionDesktopPostProcessor.Transform` composite was
removed after a production and test caller audit found no invocations. AST
compilation already installs its UIForm model, lifecycle, field, callback, and
web transforms directly. The shared modal bridge installer remains because
`AstCompiler` calls it for desktop and Android generation; it now returns
unchanged output when the bridge is already present. The Windows
`AstBindingProbe` applies it twice and verifies identical output. This cleanup
removes the duplicate composite path; it does not close the separate active
generated-source adapter audit.

The unused `usesNameFile` regex in `AstCompiler` was removed after confirming
its local result had no consumers. `Name ... As ...` source syntax is already
parsed and bound directly; this deletion removes dead feature detection and
does not change runtime selection.

The unused-output `GeneralSyntaxPreprocessor` and its `DefaultVisibility`
rewriter were removed. `AstCompiler` had discarded the rewritten text; the
only required behavior was the empty-`Dim` diagnostic, now owned by
`StatementParser`. `ReservedIdentifierPreprocessor` is now a validator and no
longer returns or rewrites source.

`AiToolCallbackValidator` now runs after declaration and statement parsing.
It gets module procedure names and parameter counts from the compilation unit
and finds `.AddFunction(...)` invocations from lexer tokens, so matching text
inside comments and string literals is ignored. Callback diagnostics point to
the callback-name literal. The `ai-tool-callback-lexical-next.xps` regression
checks CLI and MCP compilation/runtime with misleading string/comment examples;
the callback-arity diagnostic fixture checks matching CLI/MCP source spans.
This removes the callback validator's raw-source procedure and invocation
scanners; other source validators and compatibility transforms remain open.

The unreferenced `TextIoCompatibilityPreprocessor` was deleted after searching
the production tree for callers. Its file-I/O, console-I/O, and text-helper
rewrites were not part of the AST pipeline; parsed file statements and normal
bound calls remain the active implementation.

The unreferenced `OperatorArrayCompatibilityPreprocessor` was also deleted
after confirming it had no callers outside its own file. Its logical,
comparison, `Not`, `Is`, string-delimiter, and line-continuation rewrites were
not part of the active AST pipeline; `Lexer`, `ExpressionParser`, and binder
logic own those forms.

`NotesDocumentSendWarningPreprocessor` was replaced with
`NotesDocumentSendWarningAnalyzer`, which examines parsed declaration and call
nodes before a cached artifact can return. This keeps the `Send(True)` warning
available even when strict validation stops on another unsupported Notes
member first. CLI validation reports the warning on stderr and MCP validation
returns it in `warnings`; both retain the same strict `XPS2009` diagnostic.
The protocol regression checks both routes. This is diagnostic analysis, not a
source rewrite.

The removed `NotesView.GetFirstDocumentByKey` check now examines parsed calls
in Notes source and reports `XPS2009` at the member token. The
`notes-view-renamed-method-error.xps` diagnostic probe compares CLI and MCP
code, line and column. This avoids rejecting the old method name when it only
appears in a comment or string. The line-scanning rejection was removed from
`NotesRuntimePreprocessor`.

`NotesConst.Member`, `SEARCH_DEPTH` and `SEARCH_BREADTH` are resolved by `ExpressionBinder` as AST constants; their former textual replacement has been removed. The `notes-const-ast.xps` fixture verifies member and bare constant forms through the focused CLI/MCP probe. The Notes source transformer was subsequently deleted; the following table tracks remaining AST compatibility evidence rather than active source rewrites.

### Notes AST migration evidence and remaining compatibility gaps

Current-state correction (2026-12-17): `NotesRuntimePreprocessor.cs` has been deleted from the product tree. The table below records former responsibilities and outstanding parity evidence; historical references to the deleted implementation do not describe active source rewriting. The local Windows Notes FullTest passed on 2026-12-17, including the strengthened Variant generated-source ownership assertions; configured live Domino behavior remains unverified.

The remaining checks compare AST-owned behavior through CLI/MCP fixtures and,
for host-dependent behavior, the local Windows Notes FullTest.

| Former behavior | Current AST owner | Existing evidence | Remaining evidence or compatibility work |
| --- | --- | --- | --- |
| Notes declaration storage, `As New`, and initializer expansion | Declaration parser, `StatementBinder`, `AstModuleFieldSupport` | `NotesFullRuntimeSurfaceAudit`; `notes-session-identity.xps`; `notes-session-constructor-forms.xps` | Expand shape-by-shape CLI/MCP parity coverage for supported local and module initializer forms and diagnostics; local Notes FullTest for host initialization. |
| Variant-backed `Set` replacement and object lifecycle | Ordinary bound Variant assignment; typed Notes targets use the Notes-specific `BoundStatementEmitter` path | Typed behavior: `NotesFullRuntimeSurfaceAudit`; `notes-session-identity.xps`; local Windows Notes FullTest. Variant compiler emission: `notes-variant-set-nothing.xps` generated-source audit confirms Set target and Is Nothing use dynamic/object-identity lowering. | Determine and test LotusScript-compatible aliasing, factory result, replacement recycling, `Nothing`, and `Recycle` behavior for Variant-held Notes objects on configured local Windows Notes/Domino. Generated-source shape is not runtime ownership proof. |
| `NotesItem.Values`, `NotesDocument.GetItemValue`, and indexed item reads | `ExpressionBinder.TryBindNotesValueCall`, generated Notes runtime members, and normal Variant dynamic dispatch | Typed paths in `notes-session-identity.xps`; `notes-variant-document-value-read.xps`; `NotesFullRuntimeSurfaceAudit`; local Windows Notes FullTest. The focused source audit asserts Variant receiver calls remain dynamic in AST-emitted C#. | Typed reads bind through AST; explicit `Variant` receivers preserve ordinary dynamic member/index dispatch. The bounded Variant document/item read fixture passes CLI/MCP validation and compile parity. Complete runtime value, nesting, evaluation-order and configured Windows Notes/Domino integration evidence before claiming Variant read parity. |
| Nothing-returning Notes member normalization | Bound typed Notes member result and Nothing/object-reference runtime helpers; Variant receivers use dynamic dispatch | `notes-session-identity.xps`; typed missing-document Windows Notes run; surface audit. The AST-only `notes-variant-set-nothing.xps` source audit asserts Variant Is Nothing uses object-identity lowering. The 2026-12-16 Notes FullTest confirms compile/surface parity only. | Verify runtime result conversion for typed and Variant receivers, comparisons and nesting through configured local Windows Notes/Domino, plus CLI/MCP diagnostic/source-map parity. Variant source shape alone does not prove Domino sentinel conversion. |

These are separate compatibility evidence slices: passing a typed Notes compile
fixture does not establish Variant or host runtime behavior. The broad Notes
FullTest is local Windows-only by project policy; dependency-free parsing and
CLI/MCP parity remain covered by the Language FullTest across its configured
platforms. The removed transform has no active preprocessing work; the evidence
gaps in these rows remain open.

The active `AstCompiler` Notes runtime gate reads parsed identifier tokens, so Notes names found only in comments or strings do not inject the runtime. The `notes-runtime-text-only-next.xps` generated-source fixture checks runtime omission and literal preservation; the focused MCP probe also checks unchanged CLI/MCP runtime output. The unused `NotesRuntimeFeatures.Detect(string)` source scanner and its call/comment-scanning helpers were removed after confirming there were no production or test callers. `AstNotesRuntimeSurfaceSupport` imports overload-expanded signatures from generated runtime classes into the AST symbol table, preserving C# `ref`/`out` modifiers. `NotesFullRuntimeSurfaceAudit` verifies core runtime members and typed NotesStream storage/member binding. The client-free `notes-session-core-next.xps` fixture passes CLI/MCP execution, and `notes-session-identity.xps` exercises typed surfaces and lifecycle syntax through CLI/MCP compile parity, including NotesDateTime `IsValidDate`/`SetNow`, NotesAgent `Name`/`Trigger`, typed `Values`/`GetItemValue` reads and Nothing-returning member normalization. The Notes FullTest passed locally in the 2026-12-15 working-tree run; actual Notes API runtime remains host-dependent. A broader typed expansion previously caused native `int`/AST `long` mismatches in the DXL FullTest, so unsupported initializer/type shapes must not be changed without targeted coverage. Other initialized module fields, constructor forms beyond covered cases, Variant-backed Notes value behavior, and Variant-backed Notes `Set` ownership and `Nothing` normalization remain open evidence work.

Application UI and executable metadata are now selected from parsed assignment nodes. The AST compiler emits build markers from literal right-hand-side values, including assignments in top-level statements. The compilation snapshot reuses the parsed unit to stage `Application.Icon` dependencies; it no longer runs `ApplicationObjectPreprocessor` or rewrites XPscript source for metadata. `ApplicationUiMetadataProbe` covers icon metadata, missing/empty icons, and Windows executable output; its focused Windows wrapper run passed. `AstApplicationRuntimeProbe` verifies icon dependency inclusion and ignores comment/string-only mentions; its focused Windows run passed. Both probes are wired into XP Runtime FullTest, which passed on Windows on 2026-12-05 with both Application checkpoints green. The Language FullTest also passed on Windows, including CLI/MCP runtime-feature selection. The wider pre-parse pass audit remains open.

Follow-up for Notes module initializers: a typed module field initialized by an
explicit-argument `As New NotesSession(...)`, a Notes factory call, or a
member/property expression remains syntax for binding and keeps typed storage
when the result exactly matches the declared Notes type. Parameterless
`As New NotesSession()` retains compatibility storage because runtime
autodetection can return the Notes Nothing sentinel. Mismatches are reported as
XPS2001. `notes-session-identity.xps` covers CLI/MCP compile parity, and the
Notes surface audit checks explicit and parameterless generated fields and
initializers. Other initialized field forms remain part of the migration audit.

Typed Notes module fields are removed from the dynamic document/item tracking
sets used by the legacy `GetItemValue`/`Values` source rewrite. The rewrite
continues to cover Variant-backed fields, while typed module reads remain
parsed syntax for AST binding. The Notes surface audit checks the preprocessor
boundary, and `notes-session-identity.xps` compiles both module-level indexed
read forms through CLI and MCP. The local Windows Notes FullTest passed with
this coverage.

`NotesViewNavigator`, `NotesViewEntry`, and `NotesViewEntryCollection` are now
included in the generated-signature typed Notes surface. Their typed storage,
member binding, and recycle calls are covered by the Notes identity compile
probe and the strict Notes runtime surface audit. The executable view
navigation sample declares all three with their Notes types; Variant-backed
receivers retain the compatibility rewrite.

`NotesNoteCollection` joins the generated-signature typed Notes surface. Its
existing design-note selection and Note ID iteration sample is included in the
strict surface audit, which checks its public members and asserts concrete
generated storage.

`NotesDBDirectory` now uses typed local storage and generated-signature AST
binding. The existing Windows runtime sample exercises all directory members,
and the strict audit checks the full surface and concrete generated type.

`NotesViewColumn` now uses typed local storage for values returned by
`NotesView.Columns`. The compile-only view sample covers all 45 public
properties, and the strict audit verifies the generated CLR type and complete
member surface.

Initialized local Notes declarations remain parsed for AST binding. The
identity fixture checks a `NotesName` initialized from
`NotesSession.CreateName` and another initialized from
`NotesSession.UserNameObject`; the strict audit asserts concrete generated
storage for both factory and member initializers.
The full Notes session runtime sample also initializes `NotesName` directly
from `UserNameObject`, verifies the value, and recycles it; the local Windows
run passed.
The initializer diagnostic fixtures also check that assigning the `String`
result of `NotesSession.UserName` to `NotesName` is rejected as `XPS2001` at
the initializer expression, with CLI and MCP source locations matching.

`NotesDXLImporter` and `NotesDXLExporter` are also included in the generated-
signature typed Notes surface. Their existing DXL import/export sample already
exercises the full declared API and lifecycle; the strict audit now asserts
that both locals retain concrete generated runtime storage. Variant-backed
receivers retain the compatibility rewrite.

Typed AST binding for Notes methods/properties that may return Nothing leaves
the nullable result unnormalized until a typed `Set` assignment checks it.
Wrapping the result in `NormalizeObjectResult` first caused a cast of the
Nothing sentinel to the declared Notes type. The Notes surface audit checks the
generated module call/property form. A Windows external Notes run now verifies
that a missing typed `GetDocumentByKey` result compares as Nothing; a temporary
`testform` document in `server1/srvtestxp.nsf` was found by navigating the
`test` view and removed after the check. The dynamic Variant normalization path
remains in place.

A further source-tree audit found and removed 17 unreferenced `*Preprocessor`
classes with no production or test callers. They were not registered with the
configurable `SourcePreprocessorPipeline`; its built-in factory explicitly
constructs only `identity` and `replace`. The compiler build is the dependency
check for this dead-code cleanup. Active runtime surfaces and AST binders were
left intact.

The same audit removed six more unreferenced preprocessors for Attachment
collections, indexed properties, Native CSV and Notes embedded objects, MIME
types and session detection. Graphify and source-reference checks found no
callers; active CSV and Notes runtime implementation remains in its own AST
support/runtime files.

`NotesComputeWithFormByRefCallPostProcessor` was also unreferenced and has been
removed. The Notes runtime already defines a `ComputeWithForm` overload with a
`ref object?` failed-fields parameter; the AST symbol importer preserves that
modifier, and the Notes FullTest compiles the corresponding runtime sample.
This deleted generated-C# text scanner is not an active source-preparation or
emission path.

Repeated `ByVal`/`ByRef` parameter modifiers are now rejected by
`DeclarationParser.ParseParameters` from parsed header tokens. The former
line-oriented regex check in `AstCompiler` was removed. The existing
`core-unsupported-parameter-error.xps` sample preserves XPS1012, the malformed
parameter span, and `foundToken`/`expectedConstruct` metadata through CLI and
MCP validation in Language FullTest. This dependency-free diagnostic does not
need a focused Linux/macOS run. This removes only the duplicate-modifier
scanner, not the remaining pre-parser source transformations listed below.

Native `Declare` is now parsed as structured syntax, including continuation
lines, parameters, return type, Unicode mode, and OS/architecture-specific
library and alias options. The AST compiler selects target values, rejects
unsupported `ByRef` marshalling at the parameter span, packages local native
libraries from mapped declaration locations, and emits wrappers from typed
parameter nodes. The regex platform and interop preprocessors and the generated
C# regex wrapper rewriter were removed. Native runtime support is injected only
when an application-local library is declared. A focused staging regression
caught and fixed missing runtime injection; Windows parser/target matrix,
system ABI, and application-local staging probes pass. The deterministic
compatibility runner matches the system ABI fixture against pre-migration
0.9.3 on Windows, and Language FullTest compares CLI/MCP diagnostics and runs
the same ABI fixture through MCP. Linux/macOS native runtime behavior remains
covered by AST Focused Compatibility run
[46668544273](https://github.com/xpagedeveloper/XPscript/actions/runs/46668544273),
which executed the CLI and CLI/MCP ABI probes against Linux `libc` and macOS
`libSystem`. The focused workflow now runs only this dependency-specific
coverage on those operating systems.

Multiline `{...}` and `|...|` literals are now represented by `StringToken`
values directly in `Lexer`; doubled closing delimiters are handled in the
lexer, and embedded line endings are normalized to LF to match pre-migration
runtime output on Windows. Original token text and source spans retain physical
line endings. `multiline-string-literals.xps` now matches the independent
pre-migration compiler on Windows through both exact runtime output and the
focused MCP probe; lexer assertions ensure CRLF and LF source produce the same
value. The lexer emits `XPS1012` with the
opening delimiter and expected closing delimiter for unterminated literals.
`MultilineStringPreprocessor` was removed. The existing multiline sample is
covered through CLI and MCP runtime execution, and the unterminated sample is
covered through matching CLI/MCP diagnostics.

XML constructor validation now belongs to `ExpressionBinder.BindNew`. It
preserves `XPS1008`/`XPS1009`, constructor metadata, and source-token locations
for missing `XPXmlElement` arguments and forbidden `New XPXmlNode`. The AST
compiler no longer runs the XML source transformer, including through the
HTTP/JSON wrapper chain; the obsolete `NativeXmlPreprocessor` was deleted.
Focused CLI/MCP diagnostic fixtures cover both constructor cases.

The `NativeHttpJsonPreprocessor` call from `AstCompiler` only existed to run
missing-constructor-argument checks; its transformed source was discarded.
Those checks now run in `ExpressionBinder.BindNew` with the original
`XPS1012` messages and token locations. The unused preprocessor was removed.
The focused `native-http-json-missing-constructor-argument-error.xps` probe
compares the CLI and MCP code, line and column. This removes that discarded
pre-parse validation path, but does not complete the broader compatibility
inventory for HTTP/JSON runtime behavior.

Expression-form `New NotesSession(...)` is lowered by
`ExpressionBinder.BindNew` to the already-declared `XPScriptNotes.CreateSession`
overloads; `NotesRuntimePreprocessor` no longer rewrites this expression form.
`NotesFullRuntimeSurfaceAudit` asserts that preprocessing retains it for the
parser. Declaration-form `Dim session As New NotesSession(...)` is now retained
for the parser as well. `StatementBinder` gives that NotesSession construction
the same Variant local semantics as before. `NotesRuntimePreprocessor` now
recognizes typed Notes `Dim` and `As New` declarations from
`DimStatementSyntax`/module-field nodes, then uses that syntax-derived metadata
for subsequent lifecycle/member rewrites. Module-field selection uses the
parsed declarator span directly, independent of source whitespace after `Dim`.
Its early-use gate also checks parsed identifiers against the known Notes type
catalog, so Notes names appearing only in comments or strings return the exact
original source without line-ending normalization.
Standalone `Recycle()` calls are recognized from `CallStatementSyntax` or
`ExpressionStatementSyntax`, including top-level statements parsed directly
when no procedure owns them. For the eight typed Notes local types, the call
remains syntax for AST binding; `StatementBinder` resolves the imported native
member and `BoundStatementEmitter` emits recycle-and-clear behavior for child
objects while preserving NotesSession lifetime behavior. Variant-backed locals
use ordinary dynamic dispatch; their Notes-specific ownership behavior remains
unverified and is tracked in the table above.
`NotesSession.ConvertMIME` assignments remain parsed assignment syntax and bind through the imported typed runtime property. The former Variant fallback rewrite was unreachable: Notes runtime preprocessing is selected by parsed Notes type references, and a Variant receiver with no declared Notes type is not a supported Notes session value. Removed `TryGetConvertMimeAssignment`, the `SetConvertMIME` AST symbol/runtime helper, and strengthened `NotesFullRuntimeSurfaceAudit` to compile the assignment with dynamic members disabled and assert typed storage plus direct property emission. The wider Notes source rewrite audit remains open.
Notes `Set` assignments are parsed as `SetStatementSyntax`. For the ten typed
local types, the assignment remains syntax for the binder; the emitter
evaluates the value once, recycles the previous reference, and maps the Notes
`Nothing` sentinel to a typed null. Variant assignments use ordinary dynamic
assignment; no Variant compatibility helper sequence remains after deletion of
the Notes source transform.
`NotesFullRuntimeSurfaceAudit` verifies typed `Set Nothing` preservation and
the identity fixture covers typed replacement and recycle through CLI/MCP
compile parity. Typed local Nothing-returning Notes methods and properties now
remain syntax through preprocessing and bind against the generated runtime
surface. Their nullable results stay nullable through typed assignments, while
the emitter handles `Is Nothing` before any typed conversion. The audit verifies
the preprocessing boundary, the identity fixture compiles through CLI/MCP, and
the Windows Notes FullTest passed on 2026-12-09. Variant-backed Nothing
normalization is an unresolved runtime behavior question, not a compatibility
rewrite. Non-`New` initializers on
supported typed Notes locals now remain as parsed declarations for binder type
checking and typed storage emission. The rich-text surface sample initializes a
`NotesRichTextItem` from `CreateRichTextItem`, and its diagnostic runner checks
the generated C# declaration; Notes FullTest runs that diagnostic on Windows
and macOS. `ExpressionBinder.TryBindNotesValueCall` owns typed Notes item/document reads in statements and assignment right sides, including nested `Values` calls and indexed `GetItemValue` expressions. The Notes surface audit confirms explicit `As Variant` item/document receivers remain unchanged because the rewrite is selected from declared Notes types; this does not assert compatible runtime behavior for Variant-held Notes objects. That former fallback has been removed. Explicit `Variant` receivers now retain normal dynamic member and index dispatch; the current compiler emits those calls through bound AST lowering. Runtime semantics with actual Notes values remain unverified. `ConvertMIME` now binds as a typed property assignment; its unreachable compatibility rewrite has been removed. The existing
`notes-session-ast-first-slice.xps` compiled successfully through the AST CLI;
its runtime remains part of the manual Domino integration gate.
`NotesFullRuntimeSurfaceAudit` asserts that the declaration, following
`GetDatabase` call and `Recycle` call survive or are normalized as expected. A
focused parity probe compares CLI/MCP `XPS2009` diagnostics for an unsupported
NotesView member, and successful CLI/MCP compilation for a source containing
the supported NotesSession member call.
Historical migration note: the source transform described above was later deleted; current gaps are documented in the table at the start of this section. The existing
`notes-session-constructor-forms.xps` case is checked by CLI validation and MCP
validation/compilation in Language FullTest; it is compile-only because
executing NotesSession initialization requires a configured Notes/Domino host.
Earlier focused Linux/macOS runs also checked this case, but it does not need
separate cross-platform coverage. Other Notes-specific source transformations
remain open audit work.

Notes variable `Is Nothing` and `Is Not Nothing` expressions are no longer
rewritten as text by `NotesRuntimePreprocessor`. The normal parsed binary
expression binder/emitter uses `LSObjectIdentityRuntime`, which recognizes the
`ILSObjectReference` Nothing sentinel used by Notes values. The core-only
`notes-session-core-next.xps` fixture verifies an uninitialized Notes variable
at runtime without initializing a Notes/Domino client; the focused MCP probe
validates through CLI and MCP, compiles through MCP, and runs its generated
artifact. Notes FullTest retains the existing CLI run and now runs this parity
probe too. `NotesFullRuntimeSurfaceAudit` asserts that the preprocessor leaves
the identity expression intact. Other Notes-specific source transformations
remain open audit work.

`NotesRuntimePreprocessor` now obtains multiline `StringToken` spans from the
lexer and leaves physical lines wholly inside those literals untouched. The
core-only `notes-session-core-next.xps` regression contains a line that looks
like `Dim fake As NotesItem` inside a multiline value; before the fix that line
was rewritten and the runtime assertion failed. The fixture now passes through
direct CLI generation/execution and the focused MCP validation/compile/runtime
probe without a Notes client. This closes the multiline literal corruption
case. A follow-up mixed-line regression exposed the same issue for inline
strings such as `"document.GetItemValue(field)"`: the Notes document-item
rewrite altered the literal even though it shared a physical line with code.
The preprocessor now masks lexer-identified string spans during each physical
line rewrite and restores the original text afterward. The regression passes
through direct CLI generation/execution, MCP validation/compile/runtime, and
`NotesFullRuntimeSurfaceAudit` on Windows. AST Focused Compatibility run
[46649728021](https://github.com/xpagedeveloper/XPscript/actions/runs/46649728021)
also passed its updated Notes fixture on Linux and macOS. The fixture is
dependency-free, so future verification remains in Windows FullTest. The
remaining Notes/API rows identify compatibility behavior that needs individual
audit and parity evidence; they do not establish that active source rewrites
remain.

Line continuation is no longer one of those text rewrites. `Lexer` consumes the
continuation marker and following newline directly, and `DeclarationParser`
passes a physical newline when scanning individual declaration-boundary lines
so a valid trailing marker is not mistaken for an invalid token. The dedicated
`SourceLineContinuationPreprocessor` was removed. `ast-lexer` asserts both the
logical token sequence and the physical span of a token on the continued line;
the AST CLI fixture compiles and runs with output `3`.

Colon-separated statements are now parsed from `ColonToken` by
`StatementParser`; `AstCompiler` no longer runs `StatementSeparatorPreprocessor`
or rewrites source lines to express inline `If`/`Else`. The parser retains the
original token spans and handles labels, multiple inline branch statements,
`For` bodies, block `If` headers, and inline `ElseIf` branches separated by a
colon. The focused CLI and MCP runtime regression `colon-statements-next.xps`
also verifies colons inside strings/comments remain content; the existing
inline `Kill` and `if-layouts.xps` probes pass without the pre-parser rewrite.
Empty segments between separators now produce an AST `XPS1012` diagnostic at
the offending colon, with matching CLI/MCP line and column verified by
`colon-empty-statement-error.xps`. This closes the colon-separator rewrite
only; other listed source transformations remain open migration work.

Compound assignment is represented on `AssignmentStatementSyntax` and lowered
by `StatementBinder` to the corresponding binary expression. Postfix `++` and
`--` are represented by `IncrementStatementSyntax` and bound to the increment
runtime; Byte operands retain the checked Byte overload through an explicit
`CByte` call. The source rewrite was removed. The existing
parser now reports malformed increment forms from token spans with the same
XPS1003 diagnostic. The parser reports malformed compound-assignment shape as
XPS1004; the binder checks known target types and reports the same code from
the operator span. Both source-scanning validators have been removed.
`samples/increment-compound-operators.xps`
exercises all six compound operators, single evaluation of the right-hand side,
and increment/decrement runtime behavior through CLI and MCP. The invalid
string/numeric fixture retains matching CLI/MCP XPS1004 diagnostics.

`Error$` and `Format$` no longer use global source/generated-source replacement.
The expression binder resolves these unqualified function aliases to `Error`
and `Format`, leaving matching text inside string literals unchanged. The
`dollar-function-aliases-next.xps` executable regression covers both calls and
string preservation, and the MCP protocol probe compares validation and runtime
output with the CLI route.

`Sleep 1` is represented as a call expression directly by `StatementParser`;
the `AstCompiler` regex rewrite that inserted parentheses has been removed.
`MkDir path` was already parsed as a runtime statement, so its equivalent
parenthesis-inserting rewrite was redundant and has also been removed. Focused
runtime and source-column regressions verify both forms without rewriting
source text. `Reset`, `Stop`, `ChDrive` and `ChDir` are now routed from their
parsed runtime-statement nodes to AST runtime helpers in the binder; four
line-oriented regex rewrites are removed. The shared CLI/MCP fixture exercises
`ChDir` and `Stop`, while the AST CLI corpus already covers `Reset` and
`ChDrive`. `Seek #file, position` now binds from `SeekStatementSyntax` to the
AST file runtime directly; its regex rewrite is removed and the binary file
position fixture is included in CLI/MCP runtime parity coverage.
`Open path For mode As #file` and `Close [#file]` now bind their existing
syntax nodes to the AST file runtime, removing two additional pre-parser
rewrites. The existing file-position and source-column fixtures exercise these
forms. `Print #file, value` also binds from `FileOutputStatementSyntax` without
a text rewrite; its existing file-case and source-column fixtures are included
in CLI/MCP runtime coverage. `Line Input #file, variable` now binds from
`FileInputStatementSyntax` to `AstLineInput` through an AST assignment, removing
its source regex; the file-text runtime fixture exercises Print, Open, Close
and Line Input together.
`Put #file, position, value` and `Get #file, position, variable` now bind
from the parsed runtime statement directly to AST calls/assignments, removing
their two line-based rewrites. The existing typed binary round-trip fixture
continues to cover value typing and copy-back.
`Lock #file, start To end` and `Unlock` now bind the parsed runtime statement
arguments to their AST byte-range helpers; their regex rewrite is removed and
the existing lock behavior and source-column fixtures cover the change.
`Kill path` now binds through the runtime statement node (including inline If
forms), `FileCopy source, destination` maps in binding, and `Name old As new`
binds from `RenameFileStatementSyntax`. These three regex rewrites are removed;
the file-copy and Kill source-column fixtures cover them, and
`inline-kill-next.xps` verifies the `If ... Then Kill` form at runtime.
`Input$(count, #file)` now retains the `#file` marker as a file-number syntax
node and binds directly to `AstInputChars`; its source rewrite is removed.

Backslash-escaped and doubled quotes are both consumed directly by `Lexer`.
The separate `EscapedQuotePreprocessor` was removed; its XPS1001 accidental
string-break diagnostic is now emitted from the closing-quote token span with
the same `foundToken` and `expectedConstruct` metadata. The existing invalid
quote sample passes the focused CLI/MCP diagnostic probe at the same location,
and `samples/escaped-quotes.xps` runs both valid spellings through the AST
compiler. Multiline strings are also parsed from `StringToken` values directly
by the lexer; the former source normalizer is removed as described above.

Archive member binding already uses the parsed names and source-derived
`AstArchiveSupport` surface. Two legacy regex loops that rewrote each known
Archive/ArchiveEntry member to the same identifier (with declaration casing)
were redundant and could mutate matching text inside string literals. Those
loops are removed. The permanent Archive suite now checks the literal
`ARCHIVE.Path` survives unchanged through AST CLI and MCP compile/runtime.
All supported `New Archive`/`As New Archive` constructor forms now bind from
`NewExpressionSyntax` directly to the existing standard or extended runtime
factory. A lexer-token scan selects extended runtime/dependency inclusion for
the `True` form without rewriting XPscript source. Archive CLI/MCP regressions
cover no-argument, byte-backed, `False`, and extended-memory TAR constructors.
`GetFirstEntry`/`GetNextEntry` are native instance methods on both the
file-backed and memory Archive runtime types, and `ArchiveEntry.IsFile`/
`IsFolder` are runtime properties. AST `ForAll` assigns Archive entry
collections the `ArchiveEntry` element type. These APIs now bind directly with
no source rewrite; `archive-iterator.xps` verifies mixed-case access and
properties plus `Set` assignment through CLI and MCP. `ArchiveObjectPreprocessor`
has been removed. The AST compiler invokes `ArchiveCapabilityValidator` without
changing the source; `ArchiveEntry.IsDirectory` rejection is an AST binding
diagnostic. `DeclarationParser` retains unowned module-level statements as
syntax nodes, including colon-separated and explicitly continued statements.
`ArchiveCapabilityValidator` now consumes the compilation unit already parsed
by `AstCompiler`; its state walk is driven by parsed declaration/statement
events and no longer reparses or scans XPscript source lines. Source text is
used only to render diagnostics. It reads procedure bodies, module fields,
class fields, and top-level statements from parsed syntax. A single
unconditional class constructor can seed field mode and
password state for other methods. Identical known modes across multiple
constructors also seed method state; differing modes remain unknown.
Conditional and nested branches inside a uniquely resolved, zero-argument class `Sub` helper are analyzed and merged; the focused Archive probe covers a constructor calling such a helper whose branches agree on ZIP mode, then verifies password rejection from another method. Helpers with arguments, ambiguous/recursive resolution, unsupported loops/`Select`/`With`, and divergent constructor outcomes remain unknown. The focused Archive probe covers
continued and colon-separated module statements, class-field password
rejection, and protected writes across methods, alongside existing CLI/MCP
diagnostics and source-line assertions. Multiline top-level control-flow
blocks are still parsed as separate source statements rather than one nested
statement tree.
The separate extended-runtime feature gate no longer lexes raw source for
`New Archive(..., True)`: it checks parsed `NewExpressionSyntax` nodes through
the shared `SyntaxNodeTraversal`. `archive-api-text-literals.xps` puts that
construct in both a string and a comment, and `ArchiveCapabilityProbe` asserts
that neither injects the extended runtime. This keeps runtime selection tied
to parsed code and is covered by the permanent Platform FullTest on Windows.
Capability state is isolated per procedure while module-level Archive state
remains shared. Procedure parameters and local declarations shadow matching
module names, preventing a parameter from inheriting a module Archive's format
mode or a local Archive from inheriting another procedure's password state.
Procedure parameter names are read from the complete logical header, including
explicit `_` continuation lines, so multiline signatures receive the same
scope treatment.
`ArchiveCapabilityProbe` verifies the compile result through both CLI and MCP,
and the permanent Platform FullTest runs it on Windows. Earlier focused runs
also checked it on Linux and macOS; no separate cross-platform run is needed
for this dependency-free behavior. The validator now uses `StatementParser`
and `NewExpressionSyntax` to recognize
`Dim ... As New Archive(...)`, typed Archive declarations, and `Set`/assignment
construction, then reads constructor arguments from expression nodes. Boolean
constructor options are classified from the `TrueKeyword`/`FalseKeyword` token.
The focused probe covers ZIP-only and extended constructors, scope shadowing,
continued and colon-separated declarations, and CLI/MCP diagnostics. Archive
`Password`, `IsEncrypted`, `Create`, and mutation checks now use parsed member
accesses and calls, including expressions nested in `Print` and single-line
`If` statements. Procedure bodies are now read from the same parsed
`Sub`/`Function`/property/constructor syntax used to discover their spans;
nested statements and `ElseIf` conditions are visited by source span, so body
validation no longer joins lines, strips comments, splits colon statements or
parses each body line a second time. `ArchiveCapabilityProbe` covers the
`ElseIf archive.IsEncrypted` diagnostic and password-protected mutation inside
a multiline `If`, including MCP source lines. Module-level Archive declarations
now use `ModuleFieldDeclaratorSyntax`, including `As New Archive(...)`
constructor arguments; unowned module-level executable lines are retained as
statement syntax. Top-level multiline block `If` statements are now sliced as
one input to `StatementParser`, retained as nested syntax, and their parser
diagnostics are propagated to the compilation unit. Nested block `If`
boundaries are tracked so the archive validator can inspect statements inside
the block by their actual source lines. The focused archive probe covers a
module-level Archive password assignment inside a multiline `If`.
The parser groups top-level multiline `If`, `Select Case`, `For`, `ForAll`,
`Do`, `While`, and `With` blocks; the probe exercises nested `If`, `For`,
`Select Case`, `ForAll`, `Do`, `While`, and `With` Archive assignments.
Conditional/indirect class-field flows remain open. The probe runs in the
permanent Platform FullTest.

`NetworkToolsObjectPreprocessor` has also been removed. `AstNetworkToolsSupport`
imports members from the base and Phase 2 runtime surface, including generated
properties from positional record results. `NetworkTools` construction,
declared result types, member calls and `Set` assignments now bind directly
through AST. Platform FullTest runs the local NetworkTools smoke programs
through CLI, and MCP executes `networktools-local-safe.xps` with the same
success marker. Runtime feature detection also uses identifier tokens from the
parsed compilation unit instead of a raw-source regex, so matching words in
comments and string literals do not trigger unnecessary runtime injection.
`AstBindingProbe` covers comment/string false positives and constructor/result
type positives in the Windows Language FullTest.
The traversal also ignores convenience getters that can throw for a valid
syntax shape (an empty `If` branch); the focused XPImage accessor fixture block
passes after that regression fix.
Database attachment runtime detection likewise reads parsed member-call nodes
instead of searching source text; its comment/string false-positive and real
call cases are in `AstBindingProbe`, while `database-attachments-next.xps`
executes through both CLI and MCP. `CompilerMcpProtocolProbe` exposes a
database-attachment-only mode for focused runtime verification.
Notes compatibility warnings and removed-member diagnostics now run directly
against the already parsed syntax tree instead of using source-text gates and
parsing a second time. `AstBindingProbe` confirms the `NotesDocument.Send(True)`
warning remains present and Notes names in strings/comments do not produce it.
JSON schema runtime selection and UI form schema call detection now also use
parsed identifier and member-call nodes rather than source regex/object scans;
the dependency-free binder probe covers false-positive and positive references.
The final generated-source fallback for appending the JSON Schema provider also
uses the parsed XPscript package instead of matching generated C# names. The AST
compiler probe verifies that real schema use includes the provider and that
names appearing only in comments/strings do not. Release build, the complete AST
compiler probe, XPJsonSchema CLI execution, and focused CLI/MCP runtime parity
pass after removing the generated-C# regex selector.
UI dialog runtime inclusion now uses parsed identifier tokens rather than a
source regex; its comment/string false-positive and real-call cases are also
covered by `AstBindingProbe`.
The remaining main-emitter object runtime selection for XPImage, Application
subfeatures, SQLite, MySQL, SQL Server, Supabase, HTTP databases and Notes HTTP
compatibility now also consumes the parsed compilation unit. Application
namespace selection uses parsed qualified member-access nodes. `AstBindingProbe`
checks that strings/comments do not select these providers, that declarations
and real member accesses do, and that generated output includes the
Application.Crypto, XPImage and SQLite runtime bodies. The focused probe passes
on Windows; the wider CLI/MCP and cross-platform runtime audit remains open.
SystemInventory runtime-provider inclusion likewise uses parsed identifier
tokens; the existing server-host warning still checks source annotations to
identify web execution context. Runtime-feature flags and CSV/spreadsheet
runtime snippets in the main AST compiler now use parsed types, calls,
identifier nodes and module-field declarators. Module-array declarations now
retain their array marker, element type and dimension tokens in syntax nodes;
`AstCompiler` uses those nodes for array storage and rank selection instead of
re-discovering the declarations with a source regex. The `samples/module-arrays.xps`
CLI runtime sample and the dynamic module-array regression both pass on Windows.
Module-field discovery and symbol registration now use parser nodes as well;
module initializer expressions are now parsed from tokens into expression
nodes, and the supported literal, `Nothing`, `New`, `DateNumber`, `DateValue`
and `TimeValue` shapes are classified and emitted from those nodes. Direct
Date fields also support `TimeNumber`, `DateValue`, `TimeValue` and `Date()`
initializers; the combined Windows CLI regression passes. The initialized
user-class DateValue/TimeValue regressions pass on Windows as well. The
module initializer sample now validates and runs through both CLI and MCP with
typed `Long`/`String` storage for function-call and dependent arithmetic
initializers. Incompatible function results produce matching `XPS2001` CLI/MCP
diagnostics at the initializer span. Other initializer compatibility shapes
and ByRef/storage behavior still need a complete parity audit. Module-level
`Const` declarations now retain their
identifier, optional type and value in `ApplicationConstDeclarationSyntax`;
`AstCompiler` emits constants from those nodes, and the module/local constant
runtime samples pass on Windows. The broader initializer classification and
parity audit remains open. Browser-WASM
bridge feature detection now parses each extracted procedure body as AST
syntax, including `Application.Crypto`, rather than scanning its text. The AST
binding probe and the bounded Windows WebBrowserWasmSmoke passed on 2026-12-05
with .NET SDK 10.0.404 and the installed `wasm-tools` workload; the smoke
covered seven bridge app roots. An earlier publish attempt failed to resolve
`System.Runtime.InteropServices.RuntimeInformation.wasm`, but that failure did
not recur in the later passing run. CLI runtime
selection passes for the combined CSV, spreadsheet and JSON-schema fixture;
the focused Windows MCP runtime fixture and the full
`CompilerMcpProtocolProbe` also pass when `XPSCRIPT_TEMP_ROOT` is the wrapper's
unique directory under `temptest/sessions`. The extra nested
`mcp-focused-runtime-<GUID>` level previously produced XPS7006. Compiler ACL
hardening remains enabled. The harness adjustment is currently local and
uncommitted per the user's instruction not to commit tests. The
`tests/ast-compile-probe/runtime-feature-selection.xps` exercises generated
CSV, spreadsheet and JSON-schema providers together through CLI and MCP
compilation/runtime paths.

`SystemInventoryObjectPreprocessor` has been removed as well. AST binding maps
`New SystemInventory` to the existing factory and imports its typed member
surface; the server-host warning remains a compile-time check, and the web
postprocessor still rejects browser-client use. The local SystemInventory
sample passes through CLI and MCP with the same success marker.

The unreferenced `StringConcatenationPreprocessor` was deleted after checking
the production tree for callers. Variant concatenation is handled by the
existing AST expression binder based on bound operand types; this dead class
was not part of the current `AstCompiler` pipeline and therefore did not
represent active AST behavior.

`ReDim` now parses into `ReDimStatementSyntax` and binds its bounds and
`Preserve` flag directly to the dynamic-array runtime helper. The removed
pre-parser rewrite also used to change `Dim values() As T` into a rank-specific
declaration when a later `ReDim` had multiple dimensions; dynamic arrays now
use `System.Array` storage independent of their initial rank. CLI runtime
fixtures cover one- and multidimensional resizing, `Preserve`, and `Option
Base`; the MCP compatibility probe now checks both validation and runtime
parity for representative cases. `ReDim` also retains module-array rank
information and binds dynamic arrays stored in module fields and Type-array
fields through their respective runtime helpers.

`Option Base` is represented by `OptionBaseDeclarationSyntax` and remains in
the parsed source. The parser supplies its value to fixed `Dim` bounds and
`ReDim`; Type fixed-array bounds use the same parsed value during AST lowering.
The old `AstCompiler` regex that removed the declaration and rewrote local
bounds is gone. CLI and MCP regressions cover local, multidimensional, module
and Type-array bounds plus source locations.

`Option Compare NoCase` is likewise retained as `OptionCompareDeclarationSyntax`;
the emitter no longer scans the expanded source with a directive regex. The
Windows `AstBindingProbe` checks string/comment exclusion, parsed declaration
shape and the emitted case-insensitive comparison flag.

Assignments between declared `Type` values are now lowered by the AST binder
to a generated deep-copy helper. The helper clones nested Type instances and
`LSArray` fields while preserving their bounds; ordinary class references and
`Set` assignments keep reference semantics. `type-nested-value-copy.xps` and
`module-nested-type-value-copy.xps` check that later scalar, nested-Type, and
array mutations do not alter local or module-level copies, including
self-assignment, through CLI and MCP runtime probes. The unused regex-based
`UdtValueSemanticsPreprocessor` has been removed. The declaration parser builds
`TypeDeclarationSyntax` nodes with field types, array-bound tokens, and source
spans. Production `AstCompiler` lowers these nodes directly to class syntax
after parsing; it no longer invokes `TypeDeclarationPreprocessor`. The AST
lowering preserves scalar and nested Type fields, dynamic and fixed arrays
(including multidimensional bounds), `Option Base`, automatic initialization,
and deep-copy value semantics. `type-array-member-index.xps`,
`type-array-fixed-multidimensional.xps`, `type-array-redim-option-base.xps`,
`type-nested-value-copy.xps`, `module-nested-type-value-copy.xps`, and
`type-byval-copy.xps` pass focused AST runtime and MCP runtime probes. The
Language FullTest runs the parser probe, including missing-`End Type`
diagnostics, and the AST CLI compatibility probe includes the runtime fixtures.
Windows comparison against independent pre-migration source `394720a6` found
that the reference aliases Type assignments (`SECOND=:0` rather than the
documented copied value `Alice:40`) and lets a Type `ByVal` mutation change the
caller (`11` rather than `10`). It also rejects Type-array member indexing and
member `ReDim` with XPS1012. The first two are AST fixes to the documented
value-copy contract; the array operations are documented AST extensions. These
cases are classified by `tests/ast-compat/run-ast-compat.ps1`; broader Type
declaration and bounds comparisons remain open in the migration TODO.

The unused `LegacyPrintFormattingPreprocessor`,
`LegacySelectedCompatibilityPreprocessor`, and their unreferenced selected
compatibility/hash runtime sources were deleted after verifying there were no
production callers. AST Print formatting remains in the AST parser/emitter;
its runtime helper is now named `AstPrintFormattingRuntimeSource` and emits
`XPScriptPrintFormattingRuntime`, making clear that this is AST runtime support,
not a legacy compilation route. Callback validation is driven by the parsed
compilation unit and lexer tokens, so comments and string literals cannot be
mistaken for registrations.

## Generated-source postprocessing

Generated-source transforms still attach debugger `#line` directives and
source markers, add required shared runtime snippets, and adapt selected
UIForm, AI and platform output. They do not parse XPscript or invoke a legacy
transpiler. Their source-text assumptions and target-specific behavior require
focused regression coverage when changed.

The Notes agent runtime no longer generates the removed public
`NotesDatabase.RunAgent` wrapper or `NotesAgentResult` class and then deletes
them from generated source. Those obsolete members have been removed from the
Notes runtime source itself. The remaining agent postprocessor handles native
agent-not-found status and generated delegate deduplication; its C API
`RunAgent` call remains necessary for `NotesAgent.Run`, `RunOnServer`, and
document-context execution. `NotesFullRuntimeSurfaceAudit` asserts that the
obsolete public surface is absent and that the supported `NotesAgent` methods
bind. The local Windows Notes FullTest passed after this cleanup.

The AST debugger gap is closed for the established debugger contract:
`DebuggerCoreProbe` executes an AST-generated application and verifies root and
included-file locations, breakpoints, stepping, direct scalar history,
completion and runtime-error locations. Member/index mutation history is not
part of the previous debugger contract and is an explicit exclusion, not an
open migration blocker.

`DateComparisonValidator` no longer scans procedure lines before parsing.
`ExpressionBinder` now validates comparisons from bound operand types and
reports XPS1007 at the comparison operator, including arrays and user types.
The new `date-comparison-invalid-next.xps` diagnostic regression checks CLI/MCP
identity in Language FullTest; `samples/date-comparisons-invalid.xps` remains
covered by the machine interface probe. Earlier focused Linux/macOS runs also
passed this fixture, but it is dependency-free and does not need separate
cross-platform coverage. This removes one source-text validation pass.

The legacy parser/transpiler entry points and aliases are removed from the
current product tree. A pinned pre-migration source revision may still be
built in an isolated compatibility test; it is not shipped or selected by
normal compilation. See the
[syntax/runtime compatibility matrix](ast-supported-syntax-compatibility-matrix.md)
for the still-open published-compiler and CLI/MCP comparison work.
REST parameter binding annotations `[FromBody]`, `[FromQuery]`, `[FromRoute]`,
`[FromHeader]` and `[FromCookie]` (including explicit header/cookie-name forms) are retained as
`ParameterAttributeSyntax` children of `ParameterSyntax`. `AstCompiler` no
longer erases these annotations before `DeclarationParser`; the web host still
owns their request-binding semantics. The Language FullTest parser probe checks
the syntax nodes and source spans, while the permanent CLI/MCP regression
checks validation, compilation and execution. Earlier focused Linux/macOS runs
also covered this parser case; no separate cross-platform run is needed for
this dependency-free behavior. This migrates parser representation for these
attributes; it does not complete REST runtime compatibility coverage.


2026-12-15: Global class and procedure signatures now come from the ordered
physical source-package AST. A permanent executable regression calls an included
function from the root entry point and verifies its result. Procedure bodies and
emitted source still use the expanded compatibility input, so physical body spans
and full multi-file binding/emission remain open.

## Regex/replace migration scope

The user requires all regex/replace processors that rewrite XPscript source to
move to syntax parsing, binding, or lowering. Audit processors by input domain:
XPscript source rewrites are DoD blockers until AST-owned; generated C# host
integration, HTML/UI output shaping, diagnostic/source normalization, and
runtime string/path `Replace` behavior are separate concerns and must not be
mechanically treated as XPscript parser rewrites.

Initial audit (2026-12-15): `DeclarationParser` is the primary remaining parser
owner. Declaration recognition and `DefType` range recognition must operate on
lexer tokens and produce declaration syntax with diagnostics, rather than
matching XPscript source using regular expressions. The current working tree
has a token-based `DefType` parser, but it is not verified: the existing
`--type-declaration-parser-only` probe fails earlier on the Type declaration
shape. Do not mark this pass migrated until the Type, contextual identifier,
and DefType parser regressions pass together. Update after focused verification:
declaration recognition and `DefType` are token based, and the permanent
Language FullTest now has a named, bounded `--type-declaration-parser-only`
checkpoint. The focused probe passes Type declarations, a contextual `Type`
variable, module array bounds, valid and invalid `DefType` ranges and native
default emission. The source-directive regression also passes, covering
comments/strings, metadata and included-file `DefType`.
The Windows `language-pipeline` FullTest passed on 2026-12-15 after these
changes, including lexer/compatibility, semantic binding, bound emission, and
the AST compile probe for Windows, Linux, and macOS targets. It also exposed
and verified the fix for JSON validation runtime closure when HTTP UI form
methods select the UI validation provider.

2026-12-15 update: removed the web/WASM Variant `Set` source-text rewrite.
That transform previously parsed statements to locate module-Variant targets,
deleted the `Set` token from the source, then forced downstream reparsing. The
AST binder already emits this assignment as a normal object/Variant assignment;
the web and WASM paths now pass the original parsed syntax through. The
Platform FullTest's WebCompilerSmoke regression compiles a module Variant
`Set` assignment and checks emitted assignment output.

Other candidates must be reviewed by their input type before migration. The
service metadata parser in `ServiceScriptSupport.cs` used regexes on XPscript
source, but graph traversal and repository-wide caller searches found no
callers for its parser, generated-code transform, runtime source, or Windows
host transform. The dormant source parser/runtime and the sample were removed;
`docs/services.md` and `docs/cli-reference.md` now accurately state that only
installing an existing executable is supported. This resolves the disconnected
service source feature/documentation gap without adding a test workflow.
Active runtime selection uses syntax identifier nodes. The unused
`AstObjectSupportRegistry.UsesObject` helper was removed; its XPscript `Rem`
regex scan had no caller. `ApplicationDependencyCatalog` scans generated C# for
emitted dependency markers, not XPscript source. The live
`AstObjectSupportRegistry.RemoveStringsAndComments` helper is only called on
generated C# for dependency selection and build configuration. A regex or replacement
over generated C# (for example platform portability, Notes runtime assembly,
or UI host/runtime postprocessors), generated HTML/JavaScript, compiler
diagnostics, or runtime data is not an XPscript source rewrite. Such passes may
still merit structured generated-code APIs, but they are outside this
source-to-AST DoD item. `AstObjectSupportRegistry` only controls whether an
object name is rejected by the AST route; its `Ast` label does not prove that
every object member is implemented or covered. Runtime
`RegexValidate`, `RegexMatch`, and the XPscript string `Replace` function are
language runtime APIs, not compiler preprocessors. New candidates should be
recorded here with their source input, owning phase, and permanent FullTest
fixture before being counted as migration blockers.

2026-12-15 update: the active browser-WASM server bridge planner now consumes
the parsed declarations for procedures, signatures, module globals, server
state references, reserved helper-name checks, and server-side options. It no
longer injects marker comments into XPscript source or rewrites parameter
headers with regex. Its focused `WebCompilerSmoke` passes. The recursion
validator likewise consumes AST call expressions, with permanent cycle and
false-positive cases in that smoke suite.

2026-12-15 update: `BrowserWasmServerSideMetadata` authorization cleanup and
planning marker insertion now use procedure attributes and declaration spans
from the AST. Spinner delay and role/rule values are read from syntax-owned
metadata; the source-line procedure-header regex and comment scanner are
removed. `WebCompilerSmoke` passes. The `WebBrowserWasmSmoke` module
initializer exercises accepted/rejected server-boundary cases before the
long-running WASM build phase. The full WASM smoke did not reach its bridge
checks because the local runner repeatedly stalled during SDK setup; it was
stopped. At that historical checkpoint, route-policy parsing was the remaining active rewrite. Its migration to typed AST metadata is recorded below.

Historical 2026-12-16 audit note: route-policy interpretation still used synthetic source lines at that point. On 2026-12-16 the production path was changed to typed metadata events derived from AST nodes, and local WebCompilerSmoke plus Windows Platform FullTest passed. See the current-state description above; the direct `XpsWebRouteMetadataParser.Parse(string)` compatibility API remains regex based by design.

2026-12-16 update: removed dormant `XpsServiceScriptParser`, service runtime
generator and Windows service host source compiler after confirming there were
no callers in the product tree. `xpscript service install` only registers an
existing executable through the platform service manager; service lifecycle
hooks and interval-job `.xps` compilation are explicitly documented as
unsupported. This removes an uncalled regex XPscript parser and stale advertised
feature rather than leaving a false migration action.

2026-12-15 update: shared `XpsWebSourceTransforms` now handles browser-WASM
and web compiler entry-point detection, Variant `Set` normalization, and
`ByVal` lowering for route-bound and server bridge parameters from syntax
nodes. `WebCompilerSmoke` checks string-literal preservation, entry-point
recognition and bound-parameter lowering. Both WebCompilerSmoke and the full
local WebBrowserWasmSmoke pass after the change.

`XpsWebRouteMetadataParser.Parse(string)` remains a compatibility entry point
for direct runtime callers and tests. The production compiler route is
`XpsWebSourceTransforms.ParseRouteMetadata`: it passes typed metadata events
whose attribute names/values, declaration names, and directives come from AST
nodes. Parameter-binding cleanup and final source sanitation use syntax spans,
preserving `[JsonName]`. The Web.Runtime policy engine consumes these events
without scanning synthetic source lines; only the direct string compatibility
API uses the legacy regex adapter. This dependency split avoids making
Web.Runtime reference compiler syntax. `WebCompilerSmoke` checks platform,
precompile target, defaults, prefix, explicit route, parameter binding,
validation, source cleanup, and opaque typed-event handling; its
`WEB_ROUTE_METADATA_AST=OK` marker is required by Platform FullTest. On
2026-12-16, WebCompilerSmoke and the local Windows Platform FullTest passed
with this implementation. The direct compatibility parser remains regex based
by design and is outside production AST route compilation.
