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

## Archive capability validation continuation regression

The source validator joins explicit `_` continuations when recognizing
Archive constructor declarations, so extended format capability checks cannot
be bypassed by splitting `New Archive(..., True)` across lines.
`ArchiveCapabilityProbe` covers a continued constructor and confirms
unsupported RAR writing still receives the normal compile-time diagnostic.
The MCP probe and CLI JSON check both preserve the same source line, column
and semantic category. Moving the analysis onto parsed Archive expressions
remains open migration work.

The constructor scan also splits colon-separated statements outside quoted
strings; a same-line `New Archive(..., True) : archive.Create("rar")` keeps
the intended unsupported-write diagnostic instead of misclassifying the
constructor argument.

Archive API calls now use the same joined logical line, so an explicitly
continued `archive.Create( _` call cannot bypass the unsupported-format check.
