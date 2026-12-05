# AST compiler intentional behavior

This document records compatibility boundaries that are deliberate while the
AST compiler is being migrated. They are diagnostics or routing decisions, not
silent changes to XPscript semantics.

## Object routes and unsupported objects

- `AstObjectSupportRegistry` assigns every registered object either the AST
  route or an explicit unsupported route. The `AstCompileProbe
  --audit-object-routes` check requires every registered object to use AST;
  unsupported names receive a compiler diagnostic and are never sent to a
  legacy transpiler.
- XPImage uses the shared native runtime through AST-bound nodes.
- The legacy `NotesSAXParser`, `NotesSAXAttributeList` and `NotesSAXException`
  compatibility surface has been removed. XML parsing must use the native
  `XPXmlDocument`/`XPXmlNode` API; AST compilation reports `XPS1012` for the
  removed SAX types.

## Explicit AST diagnostics

The AST path reports a mapped `XPS1012` diagnostic instead of emitting a
partial or misleading C# program for features whose lowering is not complete:

- `On Error` and `Resume` statements;
- `With` and implicit member access;
- entry jumps into `For`/`ForAll` blocks;
- List-element expressions passed directly to `ByRef` parameters;
- truly unsupported syntax is reported as `XPS1012` rather than approximated.

The diagnostic keeps the XPscript filename and source span. MCP exposes the
same structured diagnostic as the CLI.

## Documented AST language extensions

- Integer size suffixes `kb`, `mb` and `gb` scale an integer by powers of
  1024 and produce a `Long`. The independent source-built 0.9.3 compiler at
  revision `394720a6` rejects these forms; the AST behavior is a documented
  extension. Decimal suffixes and values outside the `Long` range receive a
  mapped `XPS1012` diagnostic. `size-literals.xps` verifies the three valid
  suffixes through CLI runtime; temporary CLI/MCP checks verify the invalid
  diagnostic locations.
- `Application` and `Body` are restricted declaration names in scopes where
  they collide with runtime values, but remain legal as class members and
  user-Type fields when accessed through a receiver. The independent 0.9.3
  compiler rejects the positive member-scope fixture at `Public Application`;
  the AST behavior follows the documented scope rule and is verified by
  `reserved-identifier-member-scope.xps`.

## Deliberately deferred semantics

Complete error-handler transfer semantics and a small set of unknown native
class-method signatures remain deferred until their shared bound/runtime
representations are available. Constructors, fields, properties, methods,
inheritance, `Parent`, arrays and supported native references are lowered by
AST and covered by executable regressions. Unsupported signatures must not be
silently approximated with dynamic values or generated C# behavior.

AST image ownership also covers exception exits and evaluates replacements before
recycling old images. The legacy image preprocessor's end-of-procedure cleanup
does not guarantee cleanup on thrown errors. `xpimage-runtime.xps` tests AST cleanup
independently; `xpimage-parity.xps` compares the shared image API and normal exits.
# Legacy compiler disabled

Legacy transpilation is disabled, including explicit legacy commands and calls
from web/WASM paths that still reach a legacy transpiler. Such calls fail with
XPS1012 rather than compiling through a fallback. These failures identify paths
that still need migration; cross-platform compatibility is not yet proven.

The final AST-generated C# is checked for legacy compiler and removed SAX type
identifiers before backend compilation. Comments and string literals are ignored.
Shared runtime implementations remain permitted. Language FullTest exercises the
disabled-transpiler and generated-code checks through `--legacy-guards-only`.

