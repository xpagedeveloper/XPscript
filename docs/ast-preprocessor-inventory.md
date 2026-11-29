# AST preprocessor inventory

`AstCompiler.CompileAsync` currently applies these source-level steps before parsing:

- removes request-binding attributes and normalizes `Static` declarations;
- rewrites selected file, binary-I/O and utility commands to AST helper calls;
- normalizes line continuations, constants and `Error$`;
- rewrites `ReDim` into `ArrayResize`;
- rewrites selected XPImage calls and encoding helpers;
- normalizes labels and lowers supported GoTo/GoSub control flow; unsupported
  Resume/On Error syntax receives AST diagnostics;
- retains `With` scope semantics in bound AST nodes, including supported
  implicit member reads/writes.

The listed transformations preserve behavior or delegate to explicit AST
helpers; unsupported syntax is rejected rather than silently erased. Continue
the published-compiler comparison for each documented syntax/runtime inventory
entry before closing the migration Definition of Done.

## Property rewrite regression

The `p.Member` assignment and `Print p.Member` regular-expression rewrites were removed. They converted valid property operations on a variable named `p` into `AstNoOp()` calls, silently dropping reads and writes. The focused `qualified-p-member-runtime.xps` regression verifies that assigning and printing `p.Name` returns `Kalle` through AST CLI and MCP.
