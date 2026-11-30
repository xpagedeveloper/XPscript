# AST migration risk list

## Current open risks

- **Published-language coverage is incomplete.** The 24-program compatibility corpus covers representative syntax, `Rem`, `Application.NewLine`, Date comparisons, selected control flow, List behavior and relative/absolute Include resolution; it does not map every documented statement, expression, built-in, runtime object or target behavior. Extend the inventory from the language/API references and executable samples, then add parity evidence for each supported entry.
- **CLI/MCP observable parity is not exhaustive.** The protocol probe verifies the shared AST route, validation for the deterministic corpus, structured diagnostics, include packages and selected compiled/runtime cases. It does not prove identical runtime output for every documented construct or every MCP operation.
- **Runtime and target boundaries need explicit parity evidence.** XPImage lifecycle/behavior across target runtimes and interactive Android device behavior remain separate gaps. Compile-only target success is not runtime evidence.
- **Historical compiler reference is test-only.** The product compiler tree no longer contains `XPScriptTranspiler`, `AdvancedXPScriptTranspiler`, their compatibility shims, or the legacy command aliases. While the parity audit remains open, tests may build the pre-migration source revision in an isolated temporary worktree; that reference is not shipped or selected by the product.

The AST debugger instrumentation gap is closed for the established behavior: `DebuggerCoreProbe` runs an AST-generated application and checks root/include source mapping, breakpoints, stepping, direct scalar history, completion and runtime-error locations. Member/index mutation history remains outside that contract, as in the previous debugger, and is not an AST migration blocker. See the debugger item in `todo/ast-compiler-migration-todo.md`.

Each compatibility item is closed only by executable AST coverage plus published-0.9.3 comparison where the reference supports the behavior. Compile-only success does not establish runtime parity.
