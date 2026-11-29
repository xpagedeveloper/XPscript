# AST test coverage map

## Local compatibility verification — 2026-11-29

On Windows, the previous 26-program full compatibility run (16 general cases in
`tests/ast-compat`, seven checked-in `tests/ast-compile-probe` parity cases, one
harness-generated absolute Include fixture, and two sample cases:
`samples/if-layouts.xps` and `samples/nested-resume-targets.xps`)
produced identical output through the preserved local
published 0.9.3 executable and AST. The newly added
`resume-current-next-runtime.xps` fixture was separately run through both and
produced identical output (`RESUME_NEXT_RUNTIME=OK`). The compatibility runner also passes
against compiler source revision `d56b84b9cc8c14b1374e0319861435a616fe9ad1`,
the source snapshot corresponding to the published 0.9.3 baseline. The MCP
protocol probe validates 26 source cases through CLI `validate`
and AST-MCP, including the Resume fixture, and separately compiles and executes
absolute Include through all three MCP source tools; the full
`CompilerMcpProtocolProbe` passed, including the new Resume MCP runtime output.
Only
`xpscript_ast_validate` remains as an
MCP validation tool. This includes the Date–Date regression that previously
compiled and ran but failed CLI/MCP validation. These local results cover this
fixture set and Windows only; CI for the current changes and the complete
published syntax/runtime inventory are still open.

The AST compiler is the production path for normal CLI and MCP compilation. The permanent Language FullTest combines focused parser/binder/emitter probes, bounded executable CLI shards, diagnostic checks and the `CompilerMcpProtocolProbe`. On 2026-11-28, commit `9259b614` passed all 15 PR-triggered workflows; aggregate FullTest passed on Windows, macOS and Ubuntu (run `46178860648`), and Language FullTest passed on Ubuntu (run `46178860678`). The pushed ByRef Linux/macOS workflow also passed (run `46178855184`). This verifies the current regression set, not complete published-0.9.3 compatibility.

## Covered by the permanent Language FullTest

- Lexer, syntax models, expression and statement parsing, binding, conversions, control flow, source spans and diagnostics.
- Module and class procedures, properties, constructors/destructors, inheritance, optional parameters, default ByRef, writable property/index copy-back and native reference lifecycles.
- `list-byref-copyback.xps` compares one-time List-key evaluation and List element copy-back against published 0.9.3; the focused MCP probe checks the same generated runtime output.
- `samples/file-io-portability.xps` compares default text output and UTF-8 round-trip file I/O through published 0.9.3, AST CLI and MCP.
- Executable language/runtime fixtures split into six bounded AST CLI shards.
- Core control flow including `GoTo`, `GoSub`/`Return`, labels, lexical `With` scopes and selected `On Error`/`Resume` flows. `tests/ast-compat/15-goto-loop.xps`, `samples/nested-resume-targets.xps` and the `resume-current-next-runtime.xps`, `resume-next-rearm.xps` and `resume-handler-error.xps` fixtures compare loop transfers, nested `Resume Next`, `Resume` retry, advancement, repeated automatic error skipping and nested handler error propagation against published 0.9.3. The MCP protocol probe checks matching CLI/MCP validation and runtime output for each. Unsupported forms receive AST diagnostics; these cases do not establish full published-language parity. The executable language suite includes `samples/core-language.xps`; broader control-flow cases are in `tests/ast-compile-probe`.
- The object-route registry, generated-source target matrix, UIList event dispatch, source mapping, CLI behavior and MCP protocol/diagnostic contracts.
- MCP `includeFiles` packages exercise ordinary `Include` resolution through all four source tools, nested virtual entry paths, repeated leading `../`, same-directory bare filenames, restricted request workspaces, rejected package traversal paths, and included-file diagnostic locations. An absolute Include path is compared with the published reference in the AST compatibility suite and with all three MCP source tools when its source root is explicitly authorized. `CompilerMcpProtocolProbe` runs in Language FullTest; relative/bare and absolute Include runtime comparisons run in the AST CLI suite. The MCP probe also compiles and executes nested `GoSub` to guard source-mapped helper emission.

## Remaining compatibility work

- `array-storage-bounds.xps` compares lower/upper bounds, shared Variant storage, replacement arrays and invalid replacement preservation through published 0.9.3, AST CLI and MCP. The focused Linux/macOS workflow passed both OSes (run `46236298515`).
- `samples/application-crypto.xps` compares the deterministic encrypt/decrypt, authenticated context, key profile and re-encryption flow against published 0.9.3; AST CLI and MCP runtime both emit `APPLICATION_CRYPTO_OK` on Windows. Linux and macOS passed in run `46237241755`.
- `xml-parity.xps` compares document replacement, element and attribute access, serialization and escaping across published 0.9.3, AST CLI and MCP. Linux and macOS passed in run `46238135951`.
- `json-runtime.xps` compares JSON stringify/parse, object and array mutation, and stable invalid-input/index errors across published 0.9.3, AST CLI and MCP. Windows, Ubuntu and macOS pass in run `46238603868`.
- `date-runtime-api-next.xps` compares month-overflow normalization through `DateNumber` and `DatePart`; Windows published-reference, AST CLI and MCP agree, and Ubuntu and macOS passed in run `46238895559`.
- `samples/application-runtime-args-copy.xps` verifies `Application.Args` lower/upper bounds, element types, copy-on-read mutation, and unchanged runtime values against published 0.9.3, AST CLI and MCP. Windows and Ubuntu pass; macOS is queued in run `46239360119`.
- `samples/array-sort-regression.xps` verifies case-insensitive String sorting and numeric/date typed array ordering against published 0.9.3, AST CLI and MCP. Windows passes; Linux/macOS checks are queued in the current focused workflow.
- The Definition of Done remains open: audit every supported syntax and runtime behavior against the published 0.9.3 compiler, and verify consistent results from CLI and MCP. The 39-case corpus and current FullTest prove only their covered fixtures, not complete language compatibility. The first area-level inventory is [ast-supported-syntax-compatibility-matrix.md](ast-supported-syntax-compatibility-matrix.md); every row is explicitly partial until its full documented surface has evidence.
- Expand parity fixtures where the current MCP probe validates source but does not compare executed behavior with the legacy compiler.
- Investigate XPImage end-to-end runtime behavior and lifecycle parity beyond dependency selection and current platform-specific coverage.
- The AST debugger gap is closed for supported behavior: `DebuggerCoreProbe` covers mapped root/include source lines, breakpoints, stepping, scalar history, completion and runtime-error locations through generated AST output. Member/index mutation history is outside the established debugger contract. The remaining legacy surfaces are the disabled `XPScriptTranspiler` API and CLI aliases (migration-hint shims), plus the `AdvancedXPScriptTranspiler` test-only expression oracle; none is an active compilation route.

## Platform FullTest coverage

- Browser-WASM `WebBrowserWasmBrowserSmoke` exercises the documented in-memory XPSpreadsheet byte roundtrip, verifies file-path operations are rejected at runtime, and checks UIForm/toast/button interaction in Chromium.
- Browser-WASM `WebBrowserWasmSmoke` exercises `[ServerSide]` Archive creation and download through the WASM bridge.
- Desktop `DesktopUIFormLifecycleSmoke --headless-ast-generated` exercises AST-generated blocking `UIForm.ShowDialog` through the desktop host. Platform FullTest runs this probe on Windows and Linux.
- `StateScopeObjectProbe` generates desktop source through `AstCompiler` and checks that web Application/Process state is shared at the intended scope while Session/Request state stays isolated across users, applications and requests. Platform FullTest runs it with bounded execution.

Use `todo/ast-compiler-migration-todo.md` as the authoritative migration gate and status ledger. A feature is complete only when its focused probe, permanent FullTest coverage and legacy-parity evidence all pass.
