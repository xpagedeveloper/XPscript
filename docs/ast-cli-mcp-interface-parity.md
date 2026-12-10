# CLI and MCP interface contract

The CLI and MCP source tools share the AST compiler and binder. Their interfaces
serve different hosts, so they do not expose identical operations or packaging
controls. This document records the current contract; it does not claim that
every accepted source has exhaustive CLI/MCP runtime and diagnostic parity.

## Source and compilation operations

| Operation | CLI | MCP |
| --- | --- | --- |
| Validate | `xpscript validate <file.xps>` reads a local file. | `xpscript_ast_validate` accepts inline `source`, an optional relative `filename`, and an optional `includeFiles` map. It validates without publishing or executing. |
| Compile without publishing | No separate CLI operation. | `xpscript_virtual_compile` accepts inline source and returns compiler information without publishing an application. |
| Compile and publish | `xpscript compile <file.xps>` writes artifacts to `<source-directory>/ast-output` by default. `-o`/`--output` selects another output directory. | `xpscript_compile` accepts inline source. `outputDirectory` selects the output location; if omitted, it uses the MCP server working directory. |
| Compile and execute | `xpscript run <file.xps>` compiles and executes locally. `ast-run` is an explicit alias. | No execute tool is exposed. MCP compilation returns a published artifact path; execution is a host responsibility. |
| Symbol and diagnostic lookup | `symbols`, `describe`, and `explain` commands. | `xpscript_symbols`, `xpscript_describe`, and `xpscript_explain` tools. |

CLI compilation reads its source and included files from the filesystem. MCP
source tools accept a relative virtual filename plus an `includeFiles` object
whose keys are relative `.xps` paths and values are source text. MCP rejects
rooted paths, `.`/`..` path segments, more than 256 included files, source over
16 MiB, or a complete source package over 64 MiB.

The AST CLI treats `-o` as an output directory. This differs from the pinned
pre-migration CLI, which treated `-o` as the executable output path; the
existing CLI compatibility probe checks successful compilation but does not
assert this artifact-layout difference. See the open CLI output-contract item
in `todo/ast-compiler-migration-todo.md`.

## Packaging, target, and runtime controls

| Control | CLI | MCP |
| --- | --- | --- |
| Runtime identifier | `--rid` or `--platform`; defaults to the current process RID. | `runtimeIdentifier` on virtual compile and compile; omitted values use compiler defaults. |
| Application target | `--target desktop|console|webiis`. | No target selector. MCP compile uses the shared AST publish path and does not expose the WebIIS package target. |
| Target framework | `--target-framework`. | Not exposed. |
| Single-file and self-contained output | `--single-file` and `--runtime`. | Not exposed. |
| UI asset embedding | `--embed-assets`. | Not exposed. |
| Application arguments | `--Args` on `run`/`ast-run`. | No execution operation, so no application-argument field. |
| Output format | `--result-format text|json|xml` where supported by the command. | JSON-RPC structured content; no text/XML selection. |
| Debug and dependency security | `--debug`, `--info`, and `--security=off|warn|strict`. | `debug` and `securityMode` on virtual compile/compile; validation exposes `debug` only. |
| Restricted includes | `--restricted`, optionally with repeated `--source-root DIR`. | `restricted` and `sourceRoots` on virtual compile/compile. Validation uses the supplied virtual package and does not expose these compile options. |
| Source preprocessors | Repeated `--preprocessor SPEC`. | `sourcePreprocessors` on virtual compile/compile. |

## Host-only operations

The CLI also hosts `mcp`, `daemon`, and application execution commands. MCP
exposes only the source validation/compilation and catalog tools listed above;
it does not control daemon lifecycle, install editor integrations, choose
publish formats, or execute applications. MCP tool calls are JSON-RPC requests
over standard input/output and reject command-line arguments to `xpscript mcp`.

## Parity evidence still required

Sharing `AstCompiler` establishes a common front end, not exhaustive interface
parity. The Language FullTest and `CompilerMcpProtocolProbe` must continue to
compare matching accepted and rejected sources for success, runtime output,
diagnostic code, source path, line, and column. CLI-only packaging and execution
options should be tested through the CLI; MCP-only virtual source packaging and
include-file maps should be tested through the MCP protocol probe.
