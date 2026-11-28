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
