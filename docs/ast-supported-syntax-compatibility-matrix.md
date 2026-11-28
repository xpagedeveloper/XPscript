# AST supported-syntax compatibility matrix

Status: initial bounded inventory, not a Definition-of-Done sign-off. The
language contract is [language-reference.md](language-reference.md); runtime
objects and members are documented in [api-reference.md](api-reference.md) and
its topic references. The normal CLI and source-oriented MCP compilation route
through `AstCompiler`, but shared routing alone does not prove equal observable
behavior.

The deterministic published-0.9.3 execution corpus contains 22 programs:
15 general cases under `tests/ast-compat`, six focused historical parity
fixtures under `tests/ast-compile-probe`, and `samples/if-layouts.xps`.
The matching run proves those programs only. The `CompilerMcpProtocolProbe`
checks CLI/MCP validation for the corpus and selected
MCP compile/runtime flows; it does not execute every documented syntax form
through every interface.

| Language-reference area | AST implementation path | Permanent regression evidence | Published 0.9.3 comparison | CLI/MCP evidence | Status / next audit |
| --- | --- | --- | --- | --- | --- |
| Source structure, comments, continuation, `Include` | `SyntaxLexer`, `DeclarationParser`, `IncludeSourcePreprocessor` | `tests/ast-lexer`; `tests/ast-compat/12-comments-and-rem.xps`, `13-line-continuation.xps`; `mcp-include-case` plus MCP package cases | Exact parity for `Rem`, line continuation, two leading `../` segments, and a nested bare filename; MCP validation and generated runtime output match CLI (`42`) | Same Include source is checked by CLI validate and AST-MCP validation; MCP virtual/real compile and execution both resolve the virtual package | Partial. Add published-reference parity for absolute paths and source mapping/error variants. |
| Declarations, scopes, procedures, parameters and return behavior | `DeclarationParser`, AST declaration binder, procedure binders and `BoundMethodEmitter` | `tests/ast-compile-probe` procedure, scope, Optional, ByRef and Static fixtures; six bounded AST CLI shards | One basic function/parameter slice plus Static and optional behavior have historical per-fixture comparisons; not a complete declaration matrix | `CompilerMcpProtocolProbe` covers representative validation and compiled/runtime sources | Partial. Inventory every documented signature, scope and defaulting form against the reference. |
| Expressions, operators, precedence, conversion and built-ins | expression parser, `ExpressionBinder`, `BoundExpressionEmitter` | `tests/ast-lexer`, `tests/ast-binding`, `operators-core.xps`, conversion/runtime fixtures and reference-runtime samples | 22-program corpus covers basic arithmetic, calls, conditions, Date–Date comparisons and selected expressions only | Corpus validation plus selected MCP expression/runtime cases | Partial. Map each documented operator and built-in family; runtime API catalog coverage is separate. |
| Branching, loops, labels and error flow | `StatementParser`, `StatementBinder`, `BoundStatementEmitter`, `BoundErrorFlowEmitter` | `samples/if-layouts.xps`; GoTo/GoSub, loop and `On Error`/`Resume` fixtures in `tests/ast-compile-probe` | `if-layouts` and several focused control-flow cases have direct comparisons; the full error-flow matrix does not | Selected GoSub, validation and diagnostic parity in `CompilerMcpProtocolProbe` | Partial. Compare each supported transfer/resume form and loop interaction; retain explicit diagnostics for unsupported forms. |
| Arrays, Lists and iteration | array/list syntax and binders; `BoundStatementEmitter`; array/List runtime providers | `tests/ast-compile-probe` array bounds, `ReDim`, `Erase`, List membership/alias, `ForAll`, ByRef and lifecycle fixtures | ForAll List aliases, membership and List Erase now run in the 22-program comparison; not all operations or failures | The same fixtures are checked by CLI and AST-MCP validation; selected MCP runtime cases remain separate | Partial. Build a published-reference behavior table for bounds, mutation, aliasing, copy-back and failure semantics. |
| Classes, inheritance, constructors, destructors and properties | declaration/class binders, object support registry, class/property emitters | `tests/ast-compile-probe` constructor/destructor, overload, inheritance, native reference and property fixtures; `DebuggerCoreProbe` for generated execution mapping | Many historical per-feature comparisons exist, but the complete overload/lifecycle/property matrix is not compared to 0.9.3 | Selected MCP validation/compilation/runtime probes | Partial. Reconcile every documented lifecycle and property rule with reference behavior and errors. |
| Runtime statements and host APIs (console, files, process, dates, XML/JSON, databases, images, UI) | bound runtime statements, `AstObjectSupportRegistry`, runtime source providers and platform adapters | Language, XP Runtime and Platform FullTests plus feature probes and executable samples | The 22-program corpus covers only a very small portion. Some feature-specific reference records exist; they are not yet joined into a complete inventory | Platform/runtime probes cover selected CLI/MCP and target-specific flows; broad per-member MCP parity is absent | Partial. Inventory API-reference families separately, recording runtime output/state, diagnostics, target, reference availability and MCP surface for each. |
| Compiler commands, target selection and runtime options | `CompilerDriver`, AST CLI dispatch and target providers | `tests/cli-compatibility`; `tests/CompilerMcpProtocolProbe`; platform target workflows | Command compatibility has focused legacy evidence; this is interface parity rather than language syntax parity | CLI/MCP options are not identical by design; document the contracts and compare shared compilation semantics separately | Partial. Finish an option-by-option contract matrix and list intentional CLI-only operations. |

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
