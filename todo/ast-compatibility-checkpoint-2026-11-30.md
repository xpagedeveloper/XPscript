# AST compatibility checkpoint — 2026-11-30

## Verified fixes

- Commit `216b18d5` restores Boolean typing for AST file predicates and related
  file operations. `file-copy-name-next.xps` passes CLI validation, its focused
  MCP runtime probe passes, and the broader CLI/MCP probe validates it.
- AST now parses `Open ... Charset ... [Encoding ...]` into explicit
  `OpenStatementSyntax` fields and routes encoded text file reads/writes through
  the existing text-I/O runtime. The file portability sample passes the CLI
  runtime, focused MCP runtime, and CLI/MCP validation checks.

## Next compatibility gap

The 61-fixture CLI/MCP probe passed the Charset fixture (case 30) and continued
through case 38. It then stopped at
`samples/increment-compound-operators.xps`: AST binding rejects Byte assignments
from integer literals and String-plus-number concatenation. Reproduce those
specific expressions, compare the published behavior, add a focused regression,
and resume the broader probe after the fix.

## Definition of Done status

The full supported-syntax/runtime inventory and target-specific behavior remain
open. CLI/MCP parity is only verified for the fixtures reached by the current
probe. Do not mark AST rollout or compatibility review complete until the
remaining inventory and legacy-route disposition have supporting test evidence.
