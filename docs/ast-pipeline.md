# AST compiler pipeline

The AST compiler currently processes a source package in this order:

1. `AstCompiler.CompileAsync` reads the root source. Include resolution parses each physical file into a source-package syntax fragment and uses `SourceDirectiveDeclarationSyntax` to resolve Include/Use paths. It also produces an expanded compatibility buffer and physical line map because declarations may currently span include boundaries.
2. `DeclarationParser` builds declarations and procedure syntax nodes from the flattened source.
3. `StatementParser` and the expression parser build syntax nodes for the selected procedure.
4. `StatementBinder` resolves names, overloads, conversions and control-flow bound nodes.
5. `BoundMethodEmitter` and `BoundStatementEmitter` emit C# from the bound tree.
6. Roslyn compiles the generated C# together with the shared runtime source and writes `Generated.dll`.

Directive recognition and syntax-shape validation have moved into the lexer/parser. Package-level feature analysis and managed/native dependency packaging consume parsed source fragments, including native `Declare Lib` declarations whose application-local paths are resolved relative to their physical declaring file. Binding/emission still uses the expanded compatibility buffer while cross-file declarations and physical spans are migrated. Configurable `identity`/`replace` source rewriting was removed; legacy callers receive XPS8010. The live pass status and required behavior are tracked in `docs/ast-preprocessor-inventory.md`. GoTo/GoSub and their runtime behavior are represented in AST and covered by Language FullTest. A feature is complete only after its syntax is represented in the bound tree, emitted structurally and compared with the published compiler.

The machine interface exposes only `xpscript_ast_validate` for validation. It uses the AST compiler and returns a structured, non-executing validation result. The CLI `validate` command remains available, and the Language FullTest compares its result with AST-MCP for the compatibility corpus.

`tests/CompilerMcpProtocolProbe` pairs this path with the `Static` lifetime fixture. The AST CLI executes the fixture and expects `1`, `2`; AST-MCP validates the identical source. New AST features must add an equivalent paired regression before machine exposure.

The published compiler remains the compatibility reference. Its executable under `publish/xpscript/win-x64` is not rebuilt by the AST workflow.

Application-level `Option`, `Const` and `Declare` lines are retained in the syntax tree as application declaration nodes. Their existing compatibility/emission handling remains unchanged. The focused `.wps` fixture `tests/ast-compile-probe/application-declarations.wps` produces `42` through the AST compiler. The published reference executable is Windows-only and cannot be executed in the Linux validation environment, so this fixture's static-reference execution remains an environment limitation.

Target-specific entry points use the same AST unit: `Sub Main` is preferred for console-style targets; when it is absent, the first `Sub` or `Function` is emitted as the target entry method. Route attributes such as `[Get]` are removed at the AST boundary so the procedure declaration remains reusable by the target host. `tests/ast-compile-probe/target-entry-point.wps` verifies the fallback path and prints `7`.

Block parsing is structural at the statement level. `If`, `For`, `ForAll`, `While`, `Do` and `Select` parsers consume their matching terminator tokens and emit a diagnostic when the terminator is missing or mismatched; the focused AST probe includes an unterminated-block regression.

The compilation-unit emitter is connected to both the `ast-compile` CLI and AST-MCP validation through `AstCompiler`. It binds real procedure bodies, emits the shared runtime and compiles an executable `Generated.dll`; the CLI regression executes the result while MCP validates the same source through the same entry point.

## Comments and trivia

The AST lexer treats apostrophe and line-start `Rem` comments as trivia: comment text is skipped and is not represented as a syntax node or token. The terminating newline remains a `NewLineToken`, so statement boundaries and source positions are preserved. Apostrophes inside quoted string literals remain part of the string token. This keeps the syntax tree focused on compilable structure while retaining enough source information for diagnostics and compatibility preprocessing.
