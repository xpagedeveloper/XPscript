# Regex and replace rewrite inventory

This inventory covers regular expressions and text replacements that inspect or
rewrite XPscript source. Runtime Regex/string APIs and transformations of
generated C#, HTML, JavaScript, diagnostics, or filesystem paths are separate
concerns and are not XPscript source processors.

## Migrated

- Route and browser-WASM metadata discovery uses declaration and attribute
  syntax nodes. Route parameter binding, source sanitation, ServerSide markers,
  recursion checks, entry-point detection, and bound-parameter edits use AST
  nodes and source spans. Route policy interpretation also consumes typed
  metadata events populated from AST attribute names/values, declaration names,
  and directive tokens. The direct string parser remains a compatibility API;
  production compiler callers do not scan synthetic source lines.
- `ReDim`, `Option Base`, `Option Compare`, `Type`, module array bounds,
  `DefType`, native declarations, and module/procedure signatures are parsed
  from syntax/token structures rather than regex source normalization.
- Variant module-field `Set` normalization was removed. The AST binder already
  emits this as a normal Variant assignment, so the web/WASM path now passes
  the unmodified statement to AST compilation.

## Remaining active work

No active production XPscript source rewrite has been identified in the
compiler/runtime source audit. The web route policy path now passes typed
metadata events to the policy engine; its production path does not run the
string/regex discovery adapter. The public
`XpsWebRouteMetadataParser.Parse(string)` compatibility API still uses regexes
for direct callers and tests, which is not the AST compiler route.

The dormant `XpsServiceScriptParser`, service runtime generator and Windows
service host implementation were removed after confirming there were no
production callers. The actual `service install` CLI registers an existing
executable; XPscript service-source compilation is documented as unsupported.
The Notes Variant entries are compatibility behavior
and host-runtime evidence gaps after deletion of the Notes source transform;
they must not be counted as active regex rewrites.
XPImage runtime selection uses parsed identifier, call and type-reference
syntax through `AstRuntimeFeatureSupport`; `AstImageSupport` derives the public
callable catalog from the runtime declaration and binds constructor/method
overloads. The XPImage runtime fixtures cover construction and file/base64
loading. The source-shape audit found no active XPscript rewrite specific to
XPImage; broad member/error parity remains a runtime coverage gap. Error-flow,
implicit `With`, and other syntax features must be assessed against their
current parser and binder implementations; historical inventory entries do
not by themselves mean an active regex rewrite remains. The unused `AstObjectSupportRegistry`
XPscript string/comment scanner was simplified to remove its dead `Rem`
regex-processing path. Its live callers scan generated C# for host dependency
and build-metadata markers, which is outside the XPscript-source migration.

## Excluded from this source rewrite count

- `RegexValidate`, `RegexMatch`, and the language `Replace` function are
  runtime behavior, not compiler preprocessors.
- Regex scans over generated C# in application dependency selection, platform
  output shaping, and UI integration operate after AST emission.
- `AstObjectSupportRegistry.RemoveStringsAndComments` is used on generated C#
  by dependency selection and build configuration; it is not an XPscript
  source preprocessor.
- `XpsWebRouteMetadataParser.Parse(string)` is a compatibility entry point for
  direct callers and tests. The production compiler uses typed
  `XpsWebMetadataLine` events built from syntax nodes.
- Source-level service parsing has no implementation; only native service
  installation for an existing executable is supported.

## Runtime object/property evidence

`tests/ApiSurfaceAudit/run-api-surface-audit.ps1` has two different kinds of
evidence. Its property-smoke mode executes nine bounded runtime fixtures and
compiles two Notes samples for a tenth compile/surface-only bucket. The
non-smoke report maps documented member names to an example `.xps` file by
text search; it does not prove that the example runs in FullTest or asserts
the member's output. On 2026-12-16 the existing Windows FullTests were recorded
as passing; these runs are not repeated for this audit. Consult the family
evidence and explicit coverage limits in
`docs/ast-supported-syntax-compatibility-matrix.md` before treating any
property as tested.

Generated-runtime postprocessors are not a single category. Notes processors
are called by `NotesRuntimeSource`/`NotesRuntimeSourceBuilder` to adapt assembled
Notes C# runtime source; UIForm/UIListView processors are called after bound
XPscript emission to assemble UI host/runtime C#; network, system-inventory,
filesystem and AI processors adapt their corresponding generated runtime code.
These are not XPscript source rewrites, but API member behavior still needs
AST compile/runtime coverage. `AstObjectSupportRegistry` only prevents certain
object names from being rejected by the AST route; its `Ast` route label is not
proof that every member is implemented or covered.
