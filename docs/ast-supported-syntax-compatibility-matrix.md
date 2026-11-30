# AST supported-syntax compatibility matrix

Status: initial bounded inventory, not a Definition-of-Done sign-off. The
language contract is [language-reference.md](language-reference.md); runtime
objects and members are documented in [api-reference.md](api-reference.md) and
its topic references. The normal CLI and source-oriented MCP compilation route
through `AstCompiler`, but shared routing alone does not prove equal observable
behavior.

The deterministic AST compatibility runner contains 40 named
cases, including general language cases, focused historical parity fixtures,
samples and harness-generated Include input. Every case runs through the AST
CLI; legacy-compatible fixtures are also compared against main's pre-migration
compiler at `394720a6`, and selected cases have AST-MCP runtime assertions.
The previous source baseline `d56b84b9` routed its CLI through AST and was not
an independent reference. Earlier parity claims from that source-based run are
not counted until revalidated. Two current cases, array-storage replacement
and JSON-array `ForAll`, are explicit AST-only extensions because the
pre-migration compiler rejects those constructs. The
`CompilerMcpProtocolProbe` checks CLI/MCP validation for the corpus source cases, including Resume and Include,
and selected
MCP compile/runtime flows, including a separately generated absolute Include
case; it does not execute every documented syntax form through every interface.

The focused List `ByRef` alias regression uses the same List element for two
parameters in both a Sub and a Function call. AST CLI and MCP return `31, 62,
31`; the pre-migration compiler returns `1, 32, 1` because it creates separate
argument temporaries. Linux/macOS coverage for this narrow runtime case is
run by the focused ByRef workflow.

| Language-reference area | AST implementation path | Permanent regression evidence | Published 0.9.3 comparison | CLI/MCP evidence | Status / next audit |
| --- | --- | --- | --- | --- | --- |
| Source structure, comments, continuation, `Include` | `SyntaxLexer`, `DeclarationParser`, `IncludeSourcePreprocessor` | `tests/ast-lexer`; `tests/ast-compat/12-comments-and-rem.xps`, `13-line-continuation.xps`; `mcp-include-case` plus MCP package cases | The packaged 0.9.3 Windows binary accepts `Rem` and the fixture prints `COMMENTS_OK`; pre-migration source revision `394720a6` rejects a `Rem` comment before a statement. The fixture remains AST/MCP covered and is skipped only for this source-baseline comparison. | CLI and all three MCP source tools compile the absolute Include when its directory is supplied through `sourceRoots`; generated MCP runtime prints `84`. The MCP runtime probe executes the `Rem` and `Application.NewLine` fixtures. `includeFiles` package entries remain relative virtual paths. | Partial. Compare included-file diagnostic variants and continue the full source-structure inventory. |
| Declarations, scopes, procedures, parameters and return behavior | `DeclarationParser`, AST declaration binder, procedure binders and `BoundMethodEmitter` | `tests/ast-compile-probe` procedure, scope, Optional, ByRef and Static fixtures; six bounded AST CLI shards | Prior d56-based comparison claims are not independent evidence; selected ByRef fixtures need revalidation against `394720a6`. | Selected MCP probes validate, compile and execute fixtures with exact output checks | Partial. Inventory every documented signature, scope and defaulting form against the reference. |
| Expressions, operators, precedence, conversion and built-ins | expression parser, `ExpressionBinder`, `BoundExpressionEmitter` | `tests/ast-lexer`, `tests/ast-binding`, `operators-core.xps`, `samples/operators-arrays.xps`, conversion/runtime fixtures and reference-runtime samples | Windows matches the pre-migration compiler for core operator and operator/array samples, including Like wildcard classes. Fresh Linux/macOS comparisons are pending. | Focused MCP probe executes both operator fixtures with exact output checks. | Partial. Map each documented operator and built-in family; runtime API catalog coverage is separate. |
| Branching, loops, labels and error flow | `StatementParser`, `StatementBinder`, `BoundStatementEmitter`, `BoundErrorFlowEmitter` | `samples/if-layouts.xps`, `samples/nested-resume-targets.xps`; GoTo/GoSub, loop and `On Error`/`Resume` fixtures in `tests/ast-compile-probe`; `tests/ast-compat/15-goto-loop.xps` | On Windows, `15-goto-loop.xps`, `nested-resume-targets.xps`, `resume-current-next-runtime.xps`, `resume-next-rearm.xps`, `gosub-parity-audit.xps`, `gosub-on-error-goto.xps`, `gosub-on-error.xps`, `multiple-gosub.xps` and `nested-gosub-helper.xps` match exact output through independent pre-migration source `394720a6` and AST. The legacy compiler fails to compile GoSub inside a `For` (`gosub-loop.xps`) or `If` (`nested-gosub.xps`), handler-error propagation (`resume-handler-error.xps`), and same-scope GoTo inside loops (`goto-loop-body.xps`) with generated-label/unreachable-code errors; AST handles these documented forms. | Focused CLI/MCP runtime probes pass for all nine parity fixtures and the four AST corrections (`gosub-loop` prints `3`; `nested-gosub` prints `worker`, `after`; `resume-handler-error` prints `7001`, `PROPAGATION_OK`; `goto-loop-body` prints `6`, `15`). Other GoTo/Resume combinations remain separate. | Partial. Compare remaining supported transfer/resume forms and loop interactions; retain explicit diagnostics for unsupported forms. |
| Arrays, Lists and iteration | array/list syntax and binders; `BoundStatementEmitter`; array/List runtime providers | `tests/ast-compile-probe` array bounds, `ReDim`, `Erase`, List membership/alias, `ForAll`, ByRef and lifecycle fixtures | `redim-dynamic-nonzero-runtime.xps` and `array-parameter-runtime-next.xps` match exact output through independent pre-migration source `394720a6` and AST on Windows. The array parameter case confirms ByRef mutation preserves declared bounds `-2..0` (`41:-2:0`). It checks expression-derived nonzero lower/upper bounds, indexed writes, and value retention across `ReDim Preserve`. For `list-byref-multiple.xps`, the reference compiles but leaves values at `1, 2`; AST ByRef copy-back changes them to `11, 22`, following documented writable-element behavior. This is a known AST extension, not parity. Array storage replacement is also AST-only. | Dynamic nonzero `ReDim Preserve`, array ByRef bounds, and List ByRef copy-back are included in the permanent MCP runtime set and pass focused CLI/MCP probes. | Partial. Continue comparing array/List mutation, aliasing, copy-back, and rank/bounds failures against the reference.
| Classes, inheritance, constructors, destructors and properties | declaration/class binders, object support registry, class/property emitters | `tests/ast-compile-probe` constructor/destructor, overload, inheritance, native reference and property fixtures; `DebuggerCoreProbe` for generated execution mapping | Many historical per-feature comparisons exist, but the complete overload/lifecycle/property matrix is not compared to 0.9.3 | Selected MCP validation/compilation/runtime probes | Partial. Reconcile every documented lifecycle and property rule with reference behavior and errors. |
| Runtime statements and host APIs (console, files, process, dates, XML/JSON, databases, images, UI) | bound runtime statements, `AstObjectSupportRegistry`, runtime source providers and platform adapters | Language, XP Runtime and Platform FullTests plus feature probes and executable samples | `file-io-portability.xps` verifies default text output and UTF-8 write/read round-trip; `application-crypto.xps` verifies deterministic crypto round trips and profile metadata; `xml-parity.xps` and `json-runtime.xps` verify deterministic XML/JSON behavior | The corrected focused comparison against pre-migration main passed selected Windows fixtures. The packaged 0.9.3 Windows binary supports `Application.NewLine`, while pre-migration source `394720a6` does not; the AST/MCP fixture is covered and excluded only from that source comparison. Historical cross-platform comparisons using AST-routed `d56b84b9` are not legacy evidence. Platform-specific `SystemInventory` values have smoke/compile-surface tests but contain host-dependent data, so literal output equality is not meaningful. Broad per-member MCP parity remains absent | Partial. Re-run corrected baseline on Linux/macOS; inventory deterministic API families individually and identify environment-dependent APIs; record exact outputs or explicit stable invariants by target.
| Compiler commands, target selection and runtime options | `CompilerDriver`, AST CLI dispatch and target providers | `tests/cli-compatibility`; `tests/CompilerMcpProtocolProbe`; platform target workflows | Command compatibility has focused legacy evidence; this is interface parity rather than language syntax parity | CLI/MCP options are not identical by design; document the contracts and compare shared compilation semantics separately | Partial. Finish an option-by-option contract matrix and list intentional CLI-only operations. |

The focused runtime compatibility slice includes deterministic XML, JSON, date-normalization, `Application.Args`, `ArraySort` and operator/array cases. A fresh Windows comparison against main's pre-migration compiler passed for Application.Crypto, XML, date runtime, Application.Args, ArraySort and core/operator-array behavior. `array-storage-bounds.xps` and `json-runtime.xps` are AST-only cases where the exercised syntax is rejected by the pre-migration reference. Corrected Linux/macOS results are pending. The packaged 2026-11-26 Windows executable is a separate older baseline and differs from pre-migration source on Like wildcard output; see [ast-published-main-verification.md](ast-published-main-verification.md).


## Evidence rules

- A parser or binder fixture proves that case only; a successful compile is not
  runtime evidence.
- A published-reference comparison is recorded only when the same source was
  run through both compilers and the observable output or diagnostic identity
  was compared.
- MCP validation is not MCP execution. Record validation, virtual compilation,
  artifact compilation and runtime execution separately.
- Environment- or service-dependent cases must name the unavailable target or
  dependency and cannot be counted as complete based on compilation alone.
- AST-only improvements are recorded as intentional extensions only after the
  published reference has been tested and shown not to support that behavior.

Expand this matrix from every syntax section in the language reference and
every documented runtime family before marking the corresponding DoD items
complete. Keep fixture and workflow links current as the inventory grows.

## Focused property regression

A pre-parser rewrite that silently discarded assignments and reads through a local variable named `p` has been removed. `qualified-p-member-runtime.xps` now checks the documented property syntax through AST CLI and MCP; Windows output matches the independent pre-migration compiler (`Kalle`). This case is added to the compatibility runner. The broader property and syntax inventory remains partial.
