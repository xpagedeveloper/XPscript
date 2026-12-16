# AST test coverage map

## Local test ledger — 2026-12-16

This ledger records evidence already produced for the current local DOD pass;
do not rerun these checks just to reconfirm them. Windows runs are local.
Notes tests run locally on Windows only. Web, Browser-WASM and Android checks
are also local. Linux/macOS are reserved for full compiler/platform-specific
confirmation; no GitHub workflows were started for this ledger.

| Area | Recorded result | What it proves | Still open |
| --- | --- | --- | --- |
| Windows Language FullTest | Passed on the current working tree, `FULLTEST_SUITE_PASSED=language` (2026-12-16), including a run with pinned 0.9.3 baseline `394720a6a7fd7ee3c9be1dba78d051682758306f` | 103 compatibility fixtures across eight bounded sections, all six AST CLI shards, source charset/BOM coverage, Language diagnostics/runtime CLI/MCP checkpoints, and all 70 legacy-eligible corpus comparisons; the other 33 cases are explicitly AST-only | Reconfirm only if Language/compiler semantics change. The suite does not replace Linux/macOS final-candidate confirmation. |
| Windows XP Runtime FullTest | Passed locally on 2026-12-16, `FULLTEST_SUITE_PASSED=runtime` | All 12 API smoke buckets, including updated UI, database, session-state and NetworkTools assertions; runtime core, HTTP/TLS and MCP, XPImage, JSON/XML, XPAi, and Spreadsheet sections | Pinned 0.9.3 Spreadsheet comparison was skipped because `XPSCRIPT_SPREADSHEET_REFERENCE_BASELINE` was not configured; exhaustive API behavior remains open |
| Windows Platform FullTest | Passed locally on 2026-12-16, `FULLTEST_SUITE_PASSED=platform` | Web compiler smoke, browser-WASM client/server/client Playwright smoke, Android generated-project/backend contract (build-only), state isolation, archive, network/system and desktop dialog checks. Archive rollback assertion verifies failed extraction removes the newly committed file, restores an overwritten file, and preserves the blocking directory. | Android emulator/device runtime remains untested; cross-platform target confirmation remains open |
| Windows Notes FullTest | Passed, `FULLTEST_SUITE_PASSED=notes` | Local Notes compile/surface and CLI/MCP parity coverage | Notes test remains Windows-local; live Domino and unasserted member behavior remain separate gaps |
| Focused API property smoke | Full Runtime suite passed 12/12 buckets on 2026-12-16 | Runtime families plus Notes surface compile; database bucket checks SQLite behavior and local HTTP database assertions; NetworkTools checks localhost resolution, address classification, subnet properties and containment | Notes is compile/surface only; not exhaustive per-property coverage |
| Process execution / ShellExecute | Covered by the existing focused fixture and the recorded API smoke | `samples/shellexecute-basic.xps` asserts nonzero child exit code, stdout, stderr and `TimedOut=False` using structured arguments | Argument quoting, missing executable, timeout/tree termination and platform differences remain open; no retest in this pass |
| Application/session state | Updated family check and full Runtime FullTest passed | Initial state, Add/Set/Get, scope isolation, Exists, Remove return values, Count and Clear | Host-backed request/session identity, persistence, authentication and concurrency coverage remain open |
| Database API focused bucket | Focused database bucket and full Runtime FullTest passed | SQLite query/execute/scalar, defaults/setters, lifecycle, transactions; Domino REST and Supabase configuration/auth/CRUD/query/view/RPC response assertions against local mock | Provider-backed live databases and broader error/boundary/overload cases remain open |
| UIForm/UIListView/XPJson fixture | Focused AST debug compile/runtime and full Runtime FullTest passed; marker includes `fields=6 controls=5` | Five field types, selected properties, options/selection and existing ListView/JSON checks | Visual host rendering and remaining field/control properties remain open |
| Web | `WebCompilerSmoke`, `WebRestApiSmoke`, `WebBrowserWasmBrowserSmoke` passed | Local web compiler, REST and browser-WASM smoke paths | REST symlink checks skipped; browser-WASM auxiliary-resource 404 was logged |
| WASM | Platform FullTest and browser smoke passed | Local client/server WASM paths and browser interaction checkpoints | Auxiliary resource warning; broader host/edge matrix |
| Android | `AndroidCompilerProbe` and Platform setup/backend contracts passed | Compiler packaging and backend contract | API 30 emulator excluded, no physical device attached; actual runtime not tested. Device runtime is conditional on an available supported API-level device under the fixed release gate. |
| API reference audit | Focused text-reference audit passed with 302/302 references | Documented-member example-reference inventory only | Does not prove fixture execution/assertions; 75 explicit runner-name matches, 227 indirect/unmatched candidates |
| Source charset and BOM | Windows Release compiler build passed; `option-charset-source-encoding.ps1` passed with `OPTION_CHARSET_SOURCE_ENCODING_OK`; shard 2 passed through `AST_CLI_CHECKPOINT=shard-2-complete` | UTF-8 default including a BOM-prefixed file without `Option Charset`, explicit Latin-1 and Windows-1252 runtime byte behavior, Latin-1 include decoding, invalid-byte diagnostic, and UTF-8/16/32 BOM decoding (both byte orders). BOM takes precedence for source decoding while an explicit directive controls runtime byte operations. | Other supported code-page aliases and charset-sensitive file I/O edge cases remain open. This was focused local Windows verification, not a FullTest rerun. |
| Linux generated-build host resolution | WSL Ubuntu 24.04, .NET SDK 10.0.115: Release compiler build passed after restore; `ast-compile demo/archive/archive-extended.xps --debug` passed after symlink resolution fix; `AndroidCompilerProbe` passed on Windows with source invariant assertion | `CompilerToolResolver` now returns the final dotnet executable target for Unix symlink candidates before generated build code derives the SDK root. | Archive runtime not run because `demo/archive/example.rar` is absent. Repository sweep classification and hosted Linux/macOS FullTest evidence remain separate DOD gates. No full Platform FullTest was rerun. |

The broad checks above are evidence, not a blanket DOD sign-off. After related
code and permanent fixture work is grouped, run only the smallest relevant
suite that has not already verified the changed behavior. A later change may
justify a targeted rerun of an otherwise completed suite, but record its scope
and reason here instead of silently repeating the earlier run.

## Compatibility corpus inventory refresh — 2026-12-15

The current `tests/ast-compat/run-ast-compat.ps1` fixture array contains 103
entries: 33 explicitly marked AST-only and 70 eligible for pinned pre-migration
comparison (subject to per-fixture platform conditions). With the FullTest
section size of 14, the runner lists eight bounded sections. This corrects the
older 100/101 fixture counts below; neither a fixture count nor default
eligibility proves that every pinned comparison has run.

## Focused Windows array verification — 2026-12-14

The dynamic-array rank-retention change passed the focused `multidimensional-erase-runtime` comparison against the independently built pre-migration compiler `394720a6` (`LEGACY_COMPAT=OK fixture=multidimensional-erase-runtime`). The AST/MCP runtime probes also passed for this fixture and the separate AST-only invalid-rank fixture (`MCP_FOCUSED_RUNTIME_OK`). This turn repeated the exact pinned comparison from a detached worktree and passed again. The invalid rank-changing `ReDim` after `Erase` is classified as AST-only because the reference compiler aborts on that invalid case. Both fixture names are included in the permanent compatibility catalog and Language FullTest. This closes only the documented Erase reset/bounds/deallocation/reallocation behavior and the AST rank-change rejection path; broader array/List behavior remains open.

## Latest Windows Language FullTest — 2026-12-13

The latest complete local Windows Language FullTest recorded below is from
2026-12-10; the newer 2026-12-16 pass is summarized in the local test ledger
above and in the migration TODO. A 2026-12-13 rerun was interrupted during
later AST CLI shards and does not establish a pass. The 2026-12-13
multidimensional Erase and rank-retention changes passed focused CLI/MCP checks
and a pinned pre-migration comparison as recorded above. The prior complete run at that time included 100 AST compatibility corpus fixtures across eight bounded sections and all six AST CLI shards. This historical result predates the 103-fixture inventory above. The three
`ReDim Preserve` fixtures cover one-dimensional growth/shrinkage with lower
bounds `1` and `-2`, plus two-dimensional growth/shrinkage changing only the
last dimension. They assert bounds, retained overlapping Long values and
default values for new elements. Each fixture matches the pinned independent
pre-migration compiler `394720a6` and runs through AST CLI and MCP artifact
execution. The multidimensional Preserve and Erase cases now have permanent
Language FullTest CLI/MCP checkpoints. The Erase fixture was also run directly
against `394720a6`; both implementations produced
`MULTIDIMENSIONAL_ERASE_RUNTIME=OK`. It checks fixed-array default reset and
bounds across ranks, dynamic-array indexing and LBound failure after Erase, and successful
ReDim with new bounds/defaults after Erase. The reference and AST agree on
those observable outcomes; their runtime error numbers differ, so the fixture
asserts failure rather than a specific code. Broader rank, mutation, and
failure semantics remain open.
These are focused array behavior slices; the AST Definition of Done and
broader array/List behavior inventory remain open.

Filesystem failure diagnostics also have focused CLI/MCP parity coverage:
an output-directory creation failure preserves XPS9007 and the same `path`
and `operation=create-output-directory` properties through MCP compile. Invalid
source/output paths remain separately covered by XPS9005.

The previous complete local Windows Language FullTest passed on 2026-12-10
with the coverage recorded below.

The complete local Windows Language FullTest passed with
`FULLTEST_SUITE_PASSED=language`. It included the 92-case AST compatibility
corpus, all six bounded CLI shards, the Regex runtime checks, all five
documented function batches (including optional Base64 charsets and
Randomize/Rnd), Fix truncation for positive and negative fractions plus an
integer, LTrim/RTrim tab and newline handling, the CCur four-place rounding,
both Currency boundaries and positive/negative Currency-range regressions,
and the CLI/MCP runtime-feature selection probe. Regex rejection cases now also
execute through MCP-generated artifacts for invalid syntax, over-limit length,
control characters, and timeout. The CCur sample checks a typed
Currency constant and also passed through the MCP runtime probe. Regex checks include CLI/MCP acceptance at the
4096-character boundary, CLI rejection of over-limit and control-character
patterns, malformed-pattern errors, and the 250 ms timeout.
The Rnd follow-up verifies Single typing, seeded sequence replay, `Rnd(0)` and
negative-seed behavior, numeric promotion, and CLI/MCP execution.
The Timer follow-up verifies its `Single` type and seconds-since-midnight range;
`Randomize` without an argument now seeds from Timer, as the LotusScript
contract specifies. Both Timer and Rnd are checked through CLI and MCP.
The latest run also covers `Asc` errors for empty-string and `NULL` inputs in
both CLI and MCP-generated runtime artifacts.
The date/time built-in audit now exercises DateNumber normalization,
DateAdd/DateDiff day and month intervals, Year/Month/Day, DatePart, Weekday,
MonthName, DateValue/TimeValue, TimeNumber, and Hour/Minute/Second through
both CLI and MCP-generated artifacts in Language FullTest.
This verifies the current regression suite, not every documented language or
runtime API behavior; the AST Definition of Done remains open.

The local Windows Notes FullTest passed on 2026-12-10, including Notes
collection Count/Long arithmetic and the strict Notes runtime surface audit.
It remains a local Windows-only suite.

The subsequent local Windows Language FullTest rerun included the `Str(0)`
batch-2 assertion and passed. The assertion checks the documented leading
space for nonnegative `Str` input; built-in overload, boundary, and complete
CLI/MCP parity audits remain open.

A textual inventory of the callable signatures in the conversion, string,
Regex, and math/date sections of `docs/language-reference.md` found 88
function-shaped entries, each with at least one `.xps` call in `samples/`,
`tests/`, or `demo/`. This confirms sample invocation coverage only; it does not
prove runtime assertions, FullTest wiring, overload/edge coverage, or legacy
parity for every entry.

On 2026-12-13, `samples/reference-runtime-batch1.xps` gained MCP-generated
artifact execution with assertions for all 23 existing CLI output lines. The
focused `CompilerMcpProtocolProbe --fixture-only=reference-runtime-batch1`
passed on Windows. The Language FullTest now runs it after the CLI assertion;
this adds runtime parity for those calls without closing the wider function
overload and edge-case inventory.

On 2026-12-10, the Currency coverage audit found that integral assignments and
mixed Currency/integer arithmetic and comparisons were not lowered consistently
after Currency moved to decimal storage. The `currency-integral-interop.xps`
fixture now passes Windows AST compilation and execution and is wired into
Language FullTest.

The 2026-12-10 `CompilerMcpProtocolProbe` exposed XPS3001 at
`initialized-module-date-next.xps:10`: generic call initializers were
classified before the Date-specific typed-storage case. Supported module Date
initializers now use typed `XpDate` storage, allowing constructor ByRef
copy-back. The fixture verifies the updated global value through CLI and MCP;
the complete local Language FullTest and full MCP protocol probe both pass.

That full MCP run also exposed a stale List diagnostic expectation in the
probe: CLI and MCP both return XPS2003 (`ArgumentTypeMismatch`) for
`list-parameter-type-error.xps`. The probe now checks matching code and source
span across both surfaces.

On 2026-12-10, the XPSpreadsheet runtime fixture was expanded against the
documented member list. It now checks workbook/worksheet metadata and paths,
cell coordinates, range dimensions, formatting reads, AutoFit, worksheet/cell/
range clearing, AutoFilter clearing, and Open/Save/SaveAs/Close behavior. The
fixture runs through `AstSpreadsheetRuntimeProbe` in XP Runtime FullTest; the
complete local Windows XP Runtime FullTest passed with the expanded fixture.
The full local Windows `CompilerMcpProtocolProbe` also passed and validates the
fixture through CLI and MCP. MCP-generated runtime execution of spreadsheet
file I/O is not covered because the MCP compile source directory is temporary.
The memory-only `spreadsheet-reference.xps` fixture now executes as an
MCP-generated artifact in the permanent `CompilerMcpProtocolProbe`, asserting
workbook/worksheet reference mutation, ByVal sharing, ByRef replacement,
static reference retention, and typed cell references. The full local Windows
probe passed with this runtime case. The broader Spreadsheet compatibility row
remains partial; file I/O and the complete documented member/overload inventory
still need MCP runtime or independent baseline evidence.

Added `spreadsheet-mcp-file-io.xps` to close the MCP file-I/O evidence gap. It
creates and saves a workbook, reopens it through the MCP-generated artifact,
checks a cell value, closes both workbooks, and removes the file. The focused
MCP runtime probe passed on Windows using a harness-created temporary directory;
the fixture is now part of XP Runtime FullTest with named start/completion
checkpoints and a bounded process timeout. This verifies MCP file-I/O execution,
not the still-open legacy behavior comparison or exhaustive member/overload
inventory.

The 2026-12-10 XPAi runtime audit now compiles and executes the documented
`samples/xpai.xps` path through `AstHttpRuntimeProbe`. It exercises provider
presets, OpenAI-compatible headers, tool callbacks, session continuation,
streaming callback context, asynchronous HTTP, and provider error handling.
The probe exposed and fixed variadic `StreamCallback` binding/emission,
`MaxOutputTokens` assignment conversion, and duplicate AI tool runtime
inclusion when async HTTP and XPAi are used in one program. The full XPAi API
and pre-migration parity audit remains partial.

The sample also checks `SetPrompt`/`ClearPrompt`, `GetMessages` snapshots
surviving `ClearMessages`, and `SetOption`/`RemoveOption`/`ClearOptions` plus
`SetHeader`/`RemoveHeader`/`ClearHeaders`. The local mock server validates the
final composed prompt/messages and confirms that removed or cleared request
state is absent while the retained option and header are sent.
The provider response checks `Content` as a `Text` alias, rejects non-JSON
assistant text through `HasJsonResult`, and parses valid JSON using `ResultJson`.
Streaming coverage also sets `CollectStreamedResponse` false and verifies the
callback still receives both chunks while `response.Text` remains empty.
The provider error case now inspects a 400 `XPAiResponse` with
`ThrowOnHttpError = False`, then verifies the default throwing behavior after
restoring the property to `True`.
The structured-output sample also asserts that `Endpoint` reports the resolved
URL after setting `EndpointPath`; this catches drift between the endpoint
property and the URL used for requests.
`ResponseJsonSchema` is now covered through its clone getter and setter, along
with the structured-schema name/strict flags. The compiler symbol catalog and
MCP probe expose the property as `XPAi.ResponseJsonSchema As Variant` for
type-ahead consumers.
The structured-output sample exercises the one-, two-, and three-argument
forms of both `SetResultClass` and `SetJsonSchema`, including the behavior that
omitted name/strict arguments preserve the current settings. The catalog and
MCP probe expose both methods' optional arguments for type-ahead consumers.
The general XPAi sample also checks the documented `XPAITool` and
`XPAIToolFunction` helpers: function lookup and ordered names, parameter
access/mutation, registry removal, JSON metadata, defensive request-context
copies, context removal/clear, and `XPAIToolCall.CallId`/`SessionId` when no
session exists. `ResetSession` now has a check that it clears the provider
session ID while preserving the existing user message, registered tool, and
session request property. The session tool flow also verifies that a callback
receives the session ID returned with its tool-call response. The full XPAi
overload/member inventory remains open.

On 2026-12-11, upgraded `tests/ast-compile-probe/xpai-overloads-next.xps`
from compile-only to runtime coverage for `Complete(messages, model)`,
`Stream(messages, callback, model)`, and `StreamCallback(callback, context)`.
The focused probe exercises supplied messages and both callback forms against
deterministic local mock endpoints. It is included in XP Runtime FullTest with
named start/completion checkpoints and a process timeout. The focused probe
passed, and the complete local Windows XP Runtime FullTest passed with
`FULLTEST_SUITE_PASSED=runtime`, including `AST_XPAI_OVERLOADS_OK`. This closes
runtime execution for these overload call forms; exhaustive overload values,
provider edge behavior, MCP-generated artifact execution, and independent
pre-migration parity remain open.

`CompilerMcpProtocolProbe` also asserts that `xpscript_symbols` returns the
variadic `XPAi.StreamCallback` signature with `isParamArray: true`, preserving
it for tooling and type-ahead consumers.

`tests/ast-compile-probe/xpai-cancel-next.xps` now verifies that calling
`Cancel()` from the first stream callback aborts the active request, reports
the cancellation error, and does not deliver a later chunk. `AstHttpRuntimeProbe`
serves the stream in two timed chunks and runs this fixture as part of the
local Windows XP Runtime FullTest. This covers active stream cancellation;
the broader XPAi inventory and parity gaps remain open.

## Full Windows compatibility corpus — 2026-11-30

The full `tests/ast-compat/run-ast-compat.ps1` run compiled and executed 79
deterministic programs through the AST compiler. 59 fixtures matched the
independent pre-migration compiler exactly. The other 20 were explicitly
reported as not applicable to that reference because it rejects supported AST
syntax, has incorrect behavior relative to the language reference, or cannot
compile the fixture correctly. The corpus completed without an AST mismatch.

The first rerun had a false `xml-parity` mismatch: on Windows,
`CreateNoWindow = $true` caused the reference child process to emit non-ASCII
stdout in the active code page, while the compatibility harness decoded it as
UTF-8. Removing that process option and explicitly selecting UTF-8 for stdout
and stderr fixed the harness. Both the focused XML case and the complete corpus
then passed. This remains Windows evidence; Linux/macOS parity jobs are still
needed, and a 79-program corpus does not sign off every documented syntax or
runtime behavior, nor prove all CLI/MCP result combinations.

## Local compatibility verification — 2026-11-29

The previous Windows compatibility runs against the preserved 2026-11-26
package remain evidence for that binary only. Source commit `d56b84b9` was
already AST-routed, so it was not an independent legacy comparison. Corrected
focused and Language FullTest workflows now use pre-migration main revision
`394720a6a7fd7ee3c9be1dba78d051682758306f`. A fresh focused Windows slice
against that compiler passed nine selected CLI fixtures and matching MCP
runtime probes. The source reference rejects `Rem`, lacks `Application.NewLine`
and List element access, and emits invalid handler labels for Resume error
handling. A packaged Windows executable labelled 0.9.3 does accept these, but
its structured result reports AST-routed revision `d56b84b9`, so it is a
historical AST snapshot rather than independent legacy evidence. Those
fixtures remain AST/MCP tested and are excluded from source comparison.
AST extensions (`array-storage-bounds` and JSON-array `ForAll`) are also
excluded because the reference rejects their syntax. Linux/macOS jobs for the
corrected baseline are pending. The MCP protocol probe also validates source
cases and generated runtime behavior, including absolute Include and the
Date–Date validation regression. These results cover selected fixtures on
Windows only; the complete supported syntax/runtime inventory remains open.

The AST compiler is the production path for normal CLI and MCP compilation. The permanent Language FullTest combines focused parser/binder/emitter probes, bounded executable CLI shards, diagnostic checks and the `CompilerMcpProtocolProbe`. On 2026-11-28, commit `9259b614` passed all 15 PR-triggered workflows; aggregate FullTest passed on Windows, macOS and Ubuntu (run `46178860648`), and Language FullTest passed on Ubuntu (run `46178860678`). Historical ByRef Linux/macOS runs also passed. ByRef is dependency-free, so its future focused verification is Windows-only. These runs verify the regression set, not complete language compatibility.

## Covered by the permanent Language FullTest

- Lexer, syntax models, expression and statement parsing, binding, conversions, control flow, source spans and diagnostics.
- Module and class procedures, properties, constructors/destructors, inheritance, optional parameters, default ByRef, writable property/index copy-back and native reference lifecycles.
- `list-byref-copyback.xps` checks one-time List-key evaluation and List element mutation through AST CLI/MCP. `list-byref-multiple.xps` checks independent element updates. `list-byref-shared-alias-runtime.xps` confirms that repeated arguments for one List slot share the same writable location in both Sub and Function calls (outputs `31, 62, 31`). The pre-migration source uses separate temporary values and outputs `1, 32, 1`.
- `list-byref-copyback-error.xps` verifies that a List element mutation made through a `ByRef` argument remains visible after the callee raises an error and the caller resumes with `On Error Resume Next`. AST CLI and MCP both produce `LIST_BYREF_COPYBACK_ERROR=OK`. Independent pre-migration source `394720a6` compiles this case but loses the update and fails the caller assertion; this AST behavior follows the documented writable-storage contract and is recorded as an intentional compatibility correction, not a legacy match.
- `samples/file-io-portability.xps` checks default text output and UTF-8 round-trip file I/O through AST CLI/MCP; independent legacy parity still needs confirmation.
- Executable language/runtime fixtures split into six bounded AST CLI shards.
- Core control flow includes AST CLI/MCP regression coverage for `GoTo`, `GoSub`/`Return`, labels, lexical `With` scopes and selected `On Error`/`Resume` flows. Focused Windows comparisons against independent pre-migration source `394720a6` now cover `GoTo` loops, multiple/nested GoSub forms and selected Resume/error flows; exact CLI/MCP outputs match for the parity fixtures. The old compiler generates invalid labels or unreachable-code diagnostics for GoSub inside `For`/`If`, handler-error propagation and same-scope GoTo transfers inside `For`/`ForAll`; AST runs these supported cases successfully. Remaining transfer/resume combinations still need the broader audit. The executable language suite includes `samples/core-language.xps`; additional control-flow cases are in `tests/ast-compile-probe`.
- The object-route registry, generated-source target matrix, UIList event dispatch, source mapping, CLI behavior and MCP protocol/diagnostic contracts.
- `dollar-function-aliases-next.xps` exercises AST binding of `Error$`/`Format$`, preserves those spellings in string content, and runs through CLI and MCP validation/runtime checks. `ai-tool-callback-arity-error-next.xps` protects callback arity diagnostics and compares the diagnostic identity through CLI and AST-MCP.
- Native `Declare` has focused AST parser and six-RID target-option probes, plus Windows system-library ABI runtime coverage. The focused MCP protocol slice verifies the same ByRef diagnostic coordinates through CLI/MCP and compiles/runs `samples/native-scalar-abi.xps`. AST Focused Compatibility run `46668544273` also passed native CLI and CLI/MCP ABI execution against Linux `libc` and macOS `libSystem`.
- MCP `includeFiles` packages exercise ordinary `Include` resolution through all four source tools, nested virtual entry paths, repeated leading `../`, same-directory bare filenames, restricted request workspaces, rejected package traversal paths, and included-file diagnostic locations. The undefined-name fixture is pinned at `helper.xps:2:11` with an include trace in CLI and all three MCP source tools. Pre-migration source maps that generated-C# error to `helper.xps:3:53` without source text or trace; this known baseline source-map defect is explicitly classified. An absolute Include path is compared with the pre-migration reference in the AST compatibility suite and with all three MCP source tools when its source root is explicitly authorized. `CompilerMcpProtocolProbe` runs in Language FullTest; relative/bare and absolute Include runtime comparisons run in the AST CLI suite. The MCP probe also compiles and executes nested `GoSub` to guard source-mapped helper emission.

## Remaining compatibility work

- The documented LotusScript `Sqr` contract now has a focused negative-input
  runtime-error fixture, permanent Windows Language FullTest CLI and MCP checks,
  and matching language-reference/programming-skill documentation. HCL's
  documented behavior is authoritative for this semantic correction; the
  pinned pre-migration compiler's `NaN` result is not treated as the contract.

- The AST compatibility runner currently has 103 fixtures, of which 33 explicitly set `LegacyCompatible = $false` and 70 are eligible by default (with platform-conditional cases). Eligibility does not prove that every comparison has been executed. The multidimensional `Erase` fixture has focused pinned pre-migration evidence recorded above and is permanently exercised through CLI/MCP runtime checks. A separate AST-only fixture verifies rank-change rejection after Erase; the pre-migration compiler aborts on this invalid form. A fixture count alone is not proof of complete language compatibility.
- The Definition of Done remains open: compare every documented syntax and runtime behavior with the pre-migration compiler where its behavior is valid, and verify consistent CLI/MCP results. The area-level inventory is [ast-supported-syntax-compatibility-matrix.md](ast-supported-syntax-compatibility-matrix.md); each row remains partial until the documented surface has evidence.
- Expand parity fixtures where MCP currently validates or compiles a source without executing it or comparing its behavior with the legacy compiler. In particular, continue the documented built-in and runtime-object audit across Spreadsheet, XPAI, Notes, and the remaining language function families.
- XPImage has native AST runtime coverage in the sixth bounded CLI shard (`tests/ast-compile-probe/xpimage-runtime.xps`), the shared normal/AST parity fixture, and `samples/xpimage-runtime.xps` across Windows, Linux and macOS in XPImage FullTest (latest run: [48705111694](https://github.com/xpagedeveloper/XPscript/actions/runs/48705111694)). That workflow also checks package notices, concurrency, Kestrel and Browser-WASM target boundaries. These checks cover current fixtures and declared behavior; a complete API-member inventory and valid pre-migration behavioral comparison remain open.
- Continue XPimage lifecycle, API member, and multi-platform runtime comparisons; Notes execution remains a local Windows-only check.
- The AST debugger gap is closed for supported behavior: `DebuggerCoreProbe` covers mapped root/include source lines, breakpoints, stepping, scalar history, completion and runtime-error locations through generated AST output. Member/index mutation history is outside the established debugger contract. The old compiler implementations, shims and legacy CLI aliases have been removed from the product tree. A historical pre-migration source revision is still built temporarily by compatibility tests while that audit remains open.

## Platform FullTest coverage

- 2026-12-16 fixed release gate refresh: Windows XP Runtime FullTest passed
  (`FULLTEST_SUITE_PASSED=runtime`, all 12 API smoke buckets and remaining
  runtime sections), Platform FullTest passed (including Browser-WASM and
  Android backend contract), and Notes FullTest passed locally on Windows.
  The web Application API sample is now executed by `WebObjectsSmoke` through
  `XpsWebCompiler`, its required context for `Response`. Linux/macOS current
  candidate confirmation and Android device runtime remain open; no workflow
  was started. WSL Ubuntu 24.04 Release compiler build and
  `archive-extended-memory-write.xps` compilation passed; this was focused
  compiler validation, not a Linux FullTest.

- `WebCompilerSmoke` checks the AST-owned Browser-WASM authorization and route metadata transforms (platform, precompile targets, defaults, route prefix/template, parameter bindings, field validation and source sanitation). The `WEB_ROUTE_METADATA_AST=OK` marker is required by the local/hosted Platform FullTest gate. `WebRestApiSmoke` and `WebPrecompileSmoke` cover REST binding and precompile integration; their local Windows runs passed on 2026-12-15. The runtime route string parser remains as a compatibility API and is not removed by this coverage.
- Browser-WASM `WebBrowserWasmBrowserSmoke` exercises the documented in-memory XPSpreadsheet byte roundtrip, verifies file-path operations are rejected at runtime, and checks UIForm/toast/button interaction in Chromium.
- Browser-WASM `WebBrowserWasmSmoke` exercises `[ServerSide]` Archive creation and download through the WASM bridge.
- Desktop `DesktopUIFormLifecycleSmoke --headless-ast-generated` exercises AST-generated blocking `UIForm.ShowDialog` through the desktop host. Platform FullTest runs this probe on Windows and Linux.
- `StateScopeObjectProbe` generates desktop source through `AstCompiler` and checks that web Application/Process state is shared at the intended scope while Session/Request state stays isolated across users, applications and requests. Platform FullTest runs it with bounded execution.

Use `todo/ast-compiler-migration-todo.md` as the authoritative migration gate and status ledger. A feature is complete only when its focused probe, permanent FullTest coverage and legacy-parity evidence all pass.
