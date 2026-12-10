# AST migration audit results

Recorded on 2026-11-22 on branch `investigate-ast-compiler`.

## Syntax coverage

The complete Windows AST CLI corpus was rerun with `tests/ast-compile-probe/run-ast-cli.ps1`. The corpus exercises language syntax, diagnostics, classes, constructors/destructors, arrays, control flow, files, databases, HTTP, JSON/XML/CSV, spreadsheets, XPAi, Notes metadata, UIForm/UIListView, platform targets and source-span mapping. The run emits named checkpoints and must finish with `AST CLI compilation probe passed` before it is treated as a green full-corpus result.

The coverage map is maintained in [ast-test-coverage-map.md](ast-test-coverage-map.md). Unsupported syntax must remain an explicit diagnostic; it must not be silently dropped or miscompiled.

## Legacy compatibility audit

The packaged Windows executable labelled 0.9.3 reports AST-routed revision `d56b84b9`; it is not an independent legacy compiler. The old parser/transpiler implementation, public rejection shim, test-only expression oracle and legacy command aliases have been removed from the current compiler tree. Runtime source providers and AST postprocessors remain because AST-generated programs consume them; they are not legacy compiler routes.

Normal CLI `compile`/`run` and MCP compilation call `AstCompiler`; the protocol probe verifies this route and matching CLI/MCP validation for its checked-in compatibility fixtures, plus selected runtime parity cases including relative and absolute Include, `Rem`, `Application.NewLine` and GoSub error recovery. The broader published-language syntax/runtime inventory remains open in `todo/ast-compiler-migration-todo.md`; temporary historical-source comparisons are isolated test references and are not shipped.

## Incremental and cross-file cache evidence

`tests/AstIncrementalCacheProbe` passed with the process-local caches enabled explicitly (the same behavior is now the default; set the variables to `0` to opt out):

```text
AST_BOUND_CACHE_HIT_OK hits=3 misses=8
AST_EDIT_COMPILE_BENCHMARK clean_ms=8342.4 cached_ms=1027.7 include_edit_ms=1051.7 source_edit_ms=1138.3 emission_hits=3
```

This verifies opt-in process-local bound-tree and method-emission reuse, source/include invalidation and clean/cached output equivalence for the probe. It now also verifies the opt-in persistent artifact manifest (`XPSCRIPT_AST_PERSISTENT_CACHE=1`): an unchanged output directory is reused, while an included-file edit invalidates it. The persistent layer reuses a completed target artifact; selective per-file C# project emission and a persistent cross-file symbol workspace remain future architectural work.

## CLI compilation benchmark

The existing 500-line CLI benchmark completed successfully on the same Windows host:

```text
CLI_BENCHMARK_AST_SECONDS=14.181
CLI_BENCHMARK_AST_SECOND_SECONDS=3.329
CLI_BENCHMARK_AST_BYTES=160256
CLI_BENCHMARK_AST_TOTAL_BYTES=271797
```

These are local observations only, not a cross-runner performance claim. Phase-level legacy-versus-AST timings still require instrumentation around preprocessing, lexing/parsing, binding, emission and Roslyn/build.

## AST phase timing instrumentation

Set `XPSCRIPT_AST_PHASE_TIMINGS=1` to emit one JSON record per successful AST compilation on stderr:

```text
AST_PHASE_TIMINGS={"preprocessing":27.8,"lexing_parsing":315.8,"binding":77.3,"emission":39.8,"roslyn_build":1387.5,"source":"shared-runtime.xps","total_ms":1849.6}
```

The legacy compiler entry point is intentionally disabled in this branch, so a legacy-versus-AST phase comparison requires running the published legacy-compatible compiler separately. The AST phase instrumentation is now available for that controlled comparison without changing normal output.

## AST phase benchmark, 2026-12-10

Ran the existing five-iteration phase benchmark against the generated
500-line `tests/cli-compiler-benchmark/string-number-array-500.xps` fixture
using `scripts/ast-phase-benchmark.ps1`. The fixture generator and two clean
CLI runs came from `tests/cli-compiler-benchmark/run-cli-compiler-benchmark.ps1`.
The host was Windows 11 Pro build 26300, .NET SDK 10.0.404, and a 13th Gen
Intel Core i7-1355U; the repository revision was `d9ffaf6e`.

| Phase | Median ms | Min ms | Max ms |
| --- | ---: | ---: | ---: |
| Preprocessing | 28.328 | 26.068 | 31.490 |
| Lexing and parsing | 496.343 | 455.094 | 512.042 |
| Binding | 181.293 | 177.965 | 204.758 |
| Emission | 114.097 | 101.364 | 120.274 |
| Roslyn build | 7,568.216 | 7,262.683 | 7,977.988 |
| Total | 8,389.657 | 8,032.572 | 8,847.520 |

The two `--runtime=false --single-file=false --rid win-x64 --security=off`
CLI measurements were 8.214 s and 3.772 s. They use different compile options
from the phase benchmark (`--runtime=true`) and are recorded separately.
These are local AST-only observations, not a legacy comparison or a
cross-runner performance claim. The measured Roslyn phase dominates this
fixture; any optimization decision needs the same workload/options on the
defined hosted runners and an equivalent published-compiler baseline.

## Local AST and legacy CLI timing probe, 2026-12-10

Ran five clean, separate-process Windows builds for each compiler on the same
500-line `tests/cli-compiler-benchmark/string-number-array-500.xps` fixture,
using `compile <fixture> -o <fresh-output> --runtime=true`. The AST compiler at
`8fa88674e8f799f96ee08a277228ac1732a1e9b5` was compared with the independent
pre-migration compiler at
`394720a6a7fd7ee3c9be1dba78d051682758306f`. At the time of this probe,
`compile` dispatched to `AstCompileAsync`; the current route now goes through
`CompileAsync`/`CompilerDriver`, whose backend uses
`AstCompiler.GenerateSourceAsync` and preserves the executable-path output
contract. The pinned baseline DLL was built from the pre-migration revision.
Both compilers received the same source, runtime flag and fresh output
argument, but the pre-correction output contracts differed: AST treated `-o`
as an output directory and emitted `Generated.exe` (79.7 MB) plus
`Generated.pdb` (80 KB), while legacy treated it as an executable path and
emitted one 37.7 MB executable plus `Third-party-license.txt`. These timings
are retained only as diagnostic evidence for the corrected route; they are
not a packaging-equivalent performance comparison.

Host: Windows 11 Pro build 26300, .NET SDK 10.0.404, 13th Gen Intel Core
i7-1355U. Timings are end-to-end CLI wall time in milliseconds:

| Compiler | Runs (ms) | Median ms | Min ms | Max ms |
| --- | --- | ---: | ---: | ---: |
| AST (`8fa88674`) | 7,838.962; 8,297.365; 8,146.742; 8,602.267; 8,422.162 | 8,297.365 | 7,838.962 | 8,602.267 |
| Legacy (`394720a6`) | 20,993.338; 19,592.938; 20,164.116; 18,717.799; 18,432.541 | 19,592.938 | 18,432.541 | 20,993.338 |

This is a local, single-fixture observation. It is not a hosted-runner,
representative-corpus, output-equivalent, or phase-by-phase result. It does
not close the performance gate or establish a general performance claim.
