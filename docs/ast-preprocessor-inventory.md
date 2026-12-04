# AST preprocessor inventory

Internal, dependency-free parser, binder, runtime and CLI/MCP parity checks use
Windows coverage. Focused Linux/macOS jobs are reserved for behavior that
depends on platform-specific or external dependencies, such as native ABI
loading against each system C library.

`AstCompiler.CompileAsync` is the compiler route used by normal CLI and
source-oriented MCP operations. It tokenizes and parses into XPscript syntax
nodes, binds those nodes and emits C# from the bound representation. This does
not mean all source normalization has been moved into syntax or bound nodes:
the compiler still runs source transformations before parsing. These passes
remain an open AST migration blocker; calling them compatibility passes does
not make the parser their owner or justify retaining them indefinitely. Each
language-syntax rewrite must move to syntax parsing, binding or lowering, or
have a documented non-syntax reason to remain before parsing.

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
- applies object-specific compatibility transforms for Notes and related
  runtime surfaces; Archive capability checks run separately as source
  validation without rewriting XPscript;
- converts selected file/binary-I/O statements,
  `$`-suffixed built-ins and a small number of host
  attributes into AST-recognized forms or explicit AST runtime calls.

Some transformations are still implemented with regular expressions or
line-based text edits in `AstCompiler.cs` and helper preprocessors. Object/API
compatibility transforms still run before parsing. These are outstanding
migration work, not completed AST behavior. Each move must preserve
comments/strings, source spans, evaluation order, and CLI/MCP parity. Focused
tests cover many individual transforms, but this inventory is not yet a
line-by-line proof that every rewrite has a regression or matches the
published compiler.

The audit has also identified remaining source-driven gates beyond the
object-specific rewrite passes. `ReservedIdentifierPreprocessor.Validate`
scans declaration lines before parsing and the persistent compilation-cache
lookup; its reserved-name rules should be validated from parsed declarations
without allowing a cache hit to skip diagnostics. The main AST compiler now
uses `RuntimeFeatures.Detect(CompilationUnitSyntax)` for runtime injection and
target restrictions. It adds parsed module-field declarations through a small
source extraction because `DeclarationParser` does not yet represent those
globals. The string overload remains in `BrowserWasmServerBridgePlan`, where
the bridge currently passes extracted procedure-body text; move that caller
to parsed procedure bodies before deleting the source detector. `ArchiveCapabilityValidator`
retains a source-line fallback for module and class-field declarations, while
Notes declaration/lifecycle/member transforms remain active before parsing.
These are individually tracked audit items, not justifications to keep
source-based ownership permanently.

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

`NotesConst.Member`, `SEARCH_DEPTH` and `SEARCH_BREADTH` are now resolved by
`ExpressionBinder` as supported AST constants instead of being replaced with
numeric or qualified source text in `NotesRuntimePreprocessor`. The
`notes-const-ast.xps` fixture verifies the member and bare constant forms
through the focused CLI/MCP probe. Remaining Notes declaration, lifecycle and
value rewrites in `NotesRuntimePreprocessor` are still active and remain part
of the migration audit.

Notes runtime dependency detection now strips comments and string contents
before checking for Notes type names. A source containing Notes names only in
line-start or separator-form (`: Rem`) comments and a quoted message no longer injects the Notes runtime. The
`notes-runtime-text-only-next.xps` generated-source probe verifies runtime
omission and literal preservation; the focused MCP runtime probe verifies
that CLI and MCP both execute the message unchanged. This removes a false
positive from source-based feature detection; detection itself remains a
pre-parser compatibility concern and Notes API transforms remain open work.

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
the same Variant local semantics as before, while the preprocessor still scans
the declaration to register lifecycle and member-rewrite metadata for following
statements. `NotesFullRuntimeSurfaceAudit` asserts that the declaration,
following `GetDatabase` call and `Recycle` call survive or are normalized as
expected. A focused parity probe compares strict CLI/MCP validation diagnostics
and successful CLI/MCP compilation for a source containing the dynamic call.
This removes the constructor source expansion only;
Notes lifecycle, member and other source transformations remain open audit
work. The existing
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
remaining Notes/API source rewrites still require individual audit and parity
evidence.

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
diagnostic. Capability validation still scans Archive constructors and API
operations in source text before parsing and remains an open syntax-owned
validation migration item. Procedure boundaries and parameter names now come
from parsed declaration spans and parameter nodes, so comments or strings
cannot affect Archive scope transitions. The scanner now uses
lexer string-token spans when recognizing Archive API expressions: a quoted
message containing text such as `archive.Password =` or
`archive.Create(""gzip"")` must not trigger a capability diagnostic. The
focused probe verifies this through AST generation, the CLI compatibility
runner records the pre-migration false positive as an intentional AST
correction, and the MCP runtime probe checks identical output. This fixes the
string-literal false positive but does not move the validator itself into the
parsed syntax tree. The source validator now joins explicit `_` line
continuations when recognizing Archive constructor declarations, so extended
format capability checks cannot be bypassed by splitting `New Archive(...,
True)` across lines. `ArchiveCapabilityProbe` covers a continued constructor
and confirms unsupported RAR writing still receives the normal compile-time
diagnostic. The MCP probe and CLI JSON check both preserve the same source
line, column and semantic category. Moving the capability analysis onto
parsed Archive expressions remains open migration work.
The constructor scan also splits colon-separated statements outside quoted
strings; a same-line `New Archive(..., True) : archive.Create("rar")` keeps
the intended unsupported-write diagnostic instead of misclassifying the
constructor argument.
Archive API calls now use the same joined logical line, so an explicitly
continued `archive.Create( _` call cannot bypass the unsupported-format check.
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
a multiline `If`, including MCP source lines. The source-line fallback remains
for module-level and class-field Archive declarations, which the declaration
tree does not expose as procedure statements; moving those declarations into
syntax is still open work. The probe runs in the permanent Platform FullTest.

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
JSON schema runtime selection and UI form schema call detection now also use
parsed identifier and member-call nodes rather than source regex/object scans;
the dependency-free binder probe covers false-positive and positive references.
UI dialog runtime inclusion now uses parsed identifier tokens rather than a
source regex; its comment/string false-positive and real-call cases are also
covered by `AstBindingProbe`.
SystemInventory runtime-provider inclusion likewise uses parsed identifier
tokens; the existing server-host warning still checks source annotations to
identify web execution context. Runtime-feature flags and CSV/spreadsheet
runtime snippets in the main AST compiler now use parsed types, calls and
identifier nodes; module-level fields are currently represented by a narrow
pre-parser extraction until the parser owns those declarations. Browser-WASM
bridge feature detection now parses each extracted procedure body as AST
syntax, including `Application.Crypto`, rather than scanning its text. The AST
binding probe and full WebBrowserWasmSmoke pass on Windows. CLI runtime
selection passes for the combined CSV, spreadsheet and JSON-schema fixture;
its MCP runtime check remains blocked by XPS7006 while securing the temporary
workspace ACL. The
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
