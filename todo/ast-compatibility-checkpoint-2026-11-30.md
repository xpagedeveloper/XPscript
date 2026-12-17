# AST compatibility checkpoint — 2026-11-30

## Verified fixes

- Commit `216b18d5` restores Boolean typing for AST file predicates and related
  file operations. `file-copy-name-next.xps` passes CLI validation, its focused
  MCP runtime probe passes, and the broader CLI/MCP probe validates it.
- AST now parses `Open ... Charset ... [Encoding ...]` into explicit
  `OpenStatementSyntax` fields and routes encoded text file reads/writes through
  the existing text-I/O runtime. The file portability sample passes the CLI
  runtime, focused MCP runtime, and CLI/MCP validation checks.
- The increment/compound-operator fixture now binds Byte literal conversions,
  Byte comparisons, and String-plus-number concatenation consistently. Its
  CLI run and MCP runtime check pass.
- Module-level arrays are now recognized by parenthesized indexing during
  strict binding. This fixes the default-private `Values()` declaration in
  `module-array-default-private-next.xps`; CLI validation and runtime pass, and
  the MCP runtime compatibility probe passes it as well.
- The full 61-fixture CLI/MCP validation comparison passed. The complete
  `CompilerMcpProtocolProbe` also passed its runtime and diagnostic sections.
- The dynamic nonzero-bound `ReDim` fixture now checks expression-derived
  bounds and indexed writes. It matches independent pre-migration source
  `394720a6`, passes AST CLI runtime, and passes the focused MCP
  validation/compile/runtime probe. The fixture is included in the permanent
  MCP runtime probe and the focused compatibility baseline.
- Fixed and covered same-element List `ByRef` aliasing for Sub and Function
  calls: two arguments that refer to one slot now mutate that slot directly
  (`31, 62, 31`). The executable fixture passes AST CLI runtime, focused MCP
  runtime and the bounded Windows ByRef script. The independent pre-migration
  compiler emits `1, 32, 1` due to separate argument temporaries.

## Next compatibility work

The current compatibility probe set is green. Continue reviewing the supported
syntax/runtime inventory in `docs/ast-supported-syntax-compatibility-matrix.md`
and `docs/ast-test-coverage-map.md`, especially entries that are marked
supported without an executable FullTest regression. The latest bounded array
check found no compiler behavior bug; it added independent-reference and
CLI/MCP regression evidence for expression-derived nonzero `ReDim` bounds.
Next compare additional array/List mutation, copy-back, and rank/bounds failures.
Then audit remaining preprocessing and compatibility paths to determine which
are still required by AST and which can be removed.

## Definition of Done status

The full supported-syntax/runtime inventory, target-specific behavior, and
remaining legacy-route disposition are still open. CLI/MCP parity is verified
for the current probe fixtures, not for every supported language/runtime
capability. Do not mark AST rollout or compatibility review complete until the
remaining inventory and legacy-route disposition have supporting test evidence.
