# AST supported-syntax compatibility matrix

Status: initial bounded inventory, not a Definition-of-Done sign-off. The
language contract is [language-reference.md](language-reference.md); runtime
objects and members are documented in [api-reference.md](api-reference.md) and
its topic references. The normal CLI and source-oriented MCP compilation route
through `AstCompiler`, but shared routing alone does not prove equal observable
behavior.

The deterministic published-0.9.3 compatibility runner contains 39 named
cases, including general language cases, focused historical parity fixtures,
samples and harness-generated Include input. Every case is run through the
published compiler and AST CLI; selected cases also have AST-MCP runtime
assertions.
The previous full published-compiler run matched the original 26 programs;
`resume-current-next-runtime.xps`, `resume-next-rearm.xps`,
`list-byref-copyback.xps` and `resume-handler-error.xps` were separately
executed through both published 0.9.3 and AST CLI and matched exactly. The
re-arm case produces three successive post-error markers; the ByRef List case
confirms one-time index evaluation and value copy-back; the nested handler case
reports error `7001` and continues (`PROPAGATION_OK`). The
`samples/file-io-portability.xps` fixture separately passes its default-text
and UTF-8 round-trip assertions through published 0.9.3, AST CLI and MCP. The
`CompilerMcpProtocolProbe` checks CLI/MCP validation for the corpus source cases, including Resume and Include,
and selected
MCP compile/runtime flows, including a separately generated absolute Include
case; it does not execute every documented syntax form through every interface.

| Language-reference area | AST implementation path | Permanent regression evidence | Published 0.9.3 comparison | CLI/MCP evidence | Status / next audit |
| --- | --- | --- | --- | --- | --- |
| Source structure, comments, continuation, `Include` | `SyntaxLexer`, `DeclarationParser`, `IncludeSourcePreprocessor` | `tests/ast-lexer`; `tests/ast-compat/12-comments-and-rem.xps`, `13-line-continuation.xps`; `mcp-include-case` plus MCP package cases | Exact parity for `Rem`, line continuation, two leading `../` segments, a nested bare filename, and absolute Include resolution (`84`) | CLI published-reference fixtures and all three MCP source tools compile the absolute Include when its directory is supplied through `sourceRoots`; generated MCP runtime also prints `84`. The MCP runtime probe now executes the `Rem` and `Application.NewLine` fixtures and checks exact output. `includeFiles` package entries remain relative virtual paths. | Partial. Compare included-file diagnostic variants and continue the full source-structure inventory. |
| Declarations, scopes, procedures, parameters and return behavior | `DeclarationParser`, AST declaration binder, procedure binders and `BoundMethodEmitter` | `tests/ast-compile-probe` procedure, scope, Optional, ByRef and Static fixtures; six bounded AST CLI shards | `list-byref-copyback.xps` matches one-time List-index evaluation and scalar/string copy-back (`TAG_EVALUATED_ONCE`, `11`, `hello!`); other parameter forms remain partial | The focused MCP probe validates, compiles and executes the same fixture with exact output checks | Partial. Inventory every documented signature, scope and defaulting form against the reference. |
| Expressions, operators, precedence, conversion and built-ins | expression parser, `ExpressionBinder`, `BoundExpressionEmitter` | `tests/ast-lexer`, `tests/ast-binding`, `operators-core.xps`, conversion/runtime fixtures and reference-runtime samples | 39-case corpus covers basic arithmetic, calls, conditions, Date–Date comparisons and selected expressions. `operators-core.xps` compares exponentiation, integer division, Mod, boolean and bitwise And/Or/Xor/Not, Eqv and Imp through CLI and MCP. | Focused MCP probe executes `operators-core.xps` with exact output checks; published-reference Linux/macOS comparison is queued in the focused workflow. | Partial. Map each documented operator and built-in family; runtime API catalog coverage is separate. |
| Branching, loops, labels and error flow | `StatementParser`, `StatementBinder`, `BoundStatementEmitter`, `BoundErrorFlowEmitter` | `samples/if-layouts.xps`, `samples/nested-resume-targets.xps`; GoTo/GoSub, loop and `On Error`/`Resume` fixtures in `tests/ast-compile-probe`; `tests/ast-compat/15-goto-loop.xps` | `15-goto-loop.xps` matches published 0.9.3 output (`3`, `done`) for forward/backward label transfers around a loop. `nested-resume-targets.xps` matches (`outer-before`, `middle-before`, `middle-handler:7001`, `middle-after`, `outer-after`) for nested `Resume Next`. `resume-current-next-runtime.xps` matches (`RESUME_NEXT_RUNTIME=OK`) for retrying the faulting statement with `Resume` and advancing past it with `Resume Next`. `resume-next-rearm.xps` matches all three markers after successive errors under automatic `On Error Resume Next`. `resume-handler-error.xps` matches propagated error `7001` followed by `PROPAGATION_OK` when an inner handler itself fails. `gosub-on-error-goto.xps` matches (`handled`, `recovered`, `after`); the full error-flow matrix does not. | CLI validates and runs the published parity fixtures; MCP validates them and compiles/executes them with matching output. Other GoTo/Resume combinations remain separate. | Partial. Compare each supported transfer/resume form and loop interaction; retain explicit diagnostics for unsupported forms. |
| Arrays, Lists and iteration | array/list syntax and binders; `BoundStatementEmitter`; array/List runtime providers | `tests/ast-compile-probe` array bounds, `ReDim`, `Erase`, List membership/alias, `ForAll`, ByRef and lifecycle fixtures | `array-storage-bounds.xps` matches lower/upper bounds, shared Variant storage, replacement arrays and wrong-rank/type failure preservation (`ARRAY_STORAGE_BOUNDS_OK`); prior cases cover ForAll List aliases, membership and List Erase. Other operations remain unverified | The focused MCP probe validates, compiles and executes the array bounds fixture with exact output checks; Linux and macOS focused jobs passed (run `46236298515`) | Partial. Build a published-reference behavior table for bounds, mutation, aliasing, copy-back and failure semantics. |
| Classes, inheritance, constructors, destructors and properties | declaration/class binders, object support registry, class/property emitters | `tests/ast-compile-probe` constructor/destructor, overload, inheritance, native reference and property fixtures; `DebuggerCoreProbe` for generated execution mapping | Many historical per-feature comparisons exist, but the complete overload/lifecycle/property matrix is not compared to 0.9.3 | Selected MCP validation/compilation/runtime probes | Partial. Reconcile every documented lifecycle and property rule with reference behavior and errors. |
| Runtime statements and host APIs (console, files, process, dates, XML/JSON, databases, images, UI) | bound runtime statements, `AstObjectSupportRegistry`, runtime source providers and platform adapters | Language, XP Runtime and Platform FullTests plus feature probes and executable samples | `file-io-portability.xps` verifies default text output and UTF-8 write/read round-trip; `application-crypto.xps` verifies deterministic crypto round trips and profile metadata; `xml-parity.xps` and `json-runtime.xps` verify deterministic XML/JSON behavior against published 0.9.3 | AST CLI and MCP generated execution agree for these fixtures on Windows; crypto, XML and JSON Linux/macOS checks passed in runs `46237241755`, `46238135951` and `46238603868`. Platform-specific `SystemInventory` values have smoke/compile-surface tests but contain host-dependent data, so literal output equality is not meaningful. Broad per-member MCP parity remains absent | Partial. Inventory deterministic API families individually and identify environment-dependent APIs; record exact outputs or explicit stable invariants by target.
| Compiler commands, target selection and runtime options | `CompilerDriver`, AST CLI dispatch and target providers | `tests/cli-compatibility`; `tests/CompilerMcpProtocolProbe`; platform target workflows | Command compatibility has focused legacy evidence; this is interface parity rather than language syntax parity | CLI/MCP options are not identical by design; document the contracts and compare shared compilation semantics separately | Partial. Finish an option-by-option contract matrix and list intentional CLI-only operations. |

The focused runtime compatibility slice includes deterministic XML, JSON, date-normalization, `Application.Args`, `ArraySort` and core operator cases. Windows published-reference, AST CLI and AST-MCP outputs match for the previously completed cases; the current focused workflow checks `ArraySort` and operators on Linux/macOS. XML passed on Linux/macOS in run `46238135951`; JSON passed on Linux/macOS in run `46238603868`; date passed on Ubuntu and macOS in run `46238895559`; `Application.Args` Ubuntu passed in run `46239360119`, with macOS queued.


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
