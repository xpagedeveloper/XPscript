# AST test coverage map

## Local compatibility verification — 2026-11-28

On Windows, all 16 deterministic programs (`tests/ast-compat` plus
`samples/if-layouts.xps`) produced identical output through the preserved local
published 0.9.3 executable and AST. The compatibility runner also passes
against compiler source revision `d56b84b9cc8c14b1374e0319861435a616fe9ad1`,
the source snapshot corresponding to the published 0.9.3 baseline. The MCP
protocol probe validated all 16 through CLI `validate` and AST-MCP; the full
`CompilerMcpProtocolProbe` passed. Only `xpscript_ast_validate` remains as an
MCP validation tool. This includes the Date–Date regression that previously
compiled and ran but failed CLI/MCP validation. These local results cover this
fixture set and Windows only; CI for the current changes and the complete
published syntax/runtime inventory are still open.

The AST compiler is the production path for normal CLI and MCP compilation. The permanent Language FullTest combines focused parser/binder/emitter probes, bounded executable CLI shards, diagnostic checks and the `CompilerMcpProtocolProbe`. On 2026-11-28, commit `86121107` passed aggregate FullTest on Windows, macOS and Ubuntu (GitHub Actions run `46150054523`); Language, Platform, Notes, XP Runtime and XPImage FullTests and focused compiler/runtime and documentation guards also completed successfully. This verifies the current regression set, not complete published-0.9.3 compatibility.

## Covered by the permanent Language FullTest

- Lexer, syntax models, expression and statement parsing, binding, conversions, control flow, source spans and diagnostics.
- Module and class procedures, properties, constructors/destructors, inheritance, optional parameters, default ByRef, writable property/index copy-back and native reference lifecycles.
- Executable language/runtime fixtures split into six bounded AST CLI shards.
- Core control flow including `GoTo`, `GoSub`/`Return`, labels and lexical `With` scopes. Unsupported `On Error`/`Resume` forms receive AST diagnostics. The executable language suite includes `samples/core-language.xps`; focused GoSub cases are in `tests/ast-compile-probe`, and MCP validation/runtime diagnostics are asserted by `tests/CompilerMcpProtocolProbe/Program.cs`.
- The object-route registry, generated-source target matrix, UIList event dispatch, source mapping, CLI behavior and MCP protocol/diagnostic contracts.
- MCP `includeFiles` packages exercise ordinary `Include` resolution through all four source tools, nested virtual entry paths, repeated leading `../`, same-directory bare filenames, restricted request workspaces, rejected package traversal paths, and included-file diagnostic locations. `CompilerMcpProtocolProbe` runs in Language FullTest; absolute, parent-relative and bare-name Include runtime coverage runs in the AST CLI suite. The MCP probe also compiles and executes nested `GoSub` to guard source-mapped helper emission.

## Remaining compatibility work

- The Definition of Done remains open: audit every supported syntax and runtime behavior against the published legacy compiler, and verify consistent results from CLI and MCP. Passing the current FullTest proves the covered fixtures, not complete language compatibility.
- Expand parity fixtures where the current MCP probe validates source but does not compare executed behavior with the legacy compiler.
- Investigate XPImage end-to-end runtime behavior and lifecycle parity beyond dependency selection and current platform-specific coverage.
- The unused `CoreCompatibilityTranspiler` and `ExtendedCompatibilityTranspiler` bodies have been removed. The remaining `AdvancedXPScriptTranspiler` reference is a test-only expression compatibility oracle; `XPScriptTranspiler` and legacy CLI aliases are rejected compatibility surfaces that return the stable XPS1012 migration hint. Neither is an active compilation route. Their removal is cleanup of public rejection shims and test oracle, not an unresolved production fallback decision.

## Platform FullTest coverage

- Browser-WASM `WebBrowserWasmBrowserSmoke` exercises the documented in-memory XPSpreadsheet byte roundtrip, verifies file-path operations are rejected at runtime, and checks UIForm/toast/button interaction in Chromium.
- Browser-WASM `WebBrowserWasmSmoke` exercises `[ServerSide]` Archive creation and download through the WASM bridge.
- Desktop `DesktopUIFormLifecycleSmoke --headless-ast-generated` exercises AST-generated blocking `UIForm.ShowDialog` through the desktop host. Platform FullTest runs this probe on Windows and Linux.
- `StateScopeObjectProbe` generates desktop source through `AstCompiler` and checks that web Application/Process state is shared at the intended scope while Session/Request state stays isolated across users, applications and requests. Platform FullTest runs it with bounded execution.

Use `todo/ast-compiler-migration-todo.md` as the authoritative migration gate and status ledger. A feature is complete only when its focused probe, permanent FullTest coverage and legacy-parity evidence all pass.
