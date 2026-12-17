# AST migration audit results

## XPImage writable source property — 2026-12-16

The focused XPImage source-loading audit found that `XPImage.Src` has a public
setter in the shared runtime, but AST binding imported every XPImage property
as read-only and `StatementBinder` rejected every XPImage member assignment.
AST import now derives property read/write access from the runtime declaration,
and the blanket rejection is limited to members without a setter. Added
`tests/ast-compile-probe/xpimage-source-loaders.xps` to assert data-URI `Src`
loading, `IsLoaded` and `LoadError` state, recovery after a failed source,
missing-file `XPImage.Load` error behavior, and instance/static `MimeType`.
The Windows Release compiler build passed with zero warnings/errors and local
`run-fulltests.ps1 -Suite runtime-objects` passed, including the shared
`xpimage-parity.xps` check and `XPIMAGE_SOURCE_LOADERS_OK`. No GitHub workflow
was started. This closes the writable-source binding gap only; the XPImage
member, overload, malformed-input and resource-boundary audit remains open.

Recorded on 2026-11-22 on branch `investigate-ast-compiler`.

## Syntax coverage

The complete Windows AST CLI corpus was rerun with `tests/ast-compile-probe/run-ast-cli.ps1`. The corpus exercises language syntax, diagnostics, classes, constructors/destructors, arrays, control flow, files, databases, HTTP, JSON/XML/CSV, spreadsheets, XPAi, Notes metadata, UIForm/UIListView, platform targets and source-span mapping. The run emits named checkpoints and must finish with `AST CLI compilation probe passed` before it is treated as a green full-corpus result.

The coverage map is maintained in [ast-test-coverage-map.md](ast-test-coverage-map.md). Unsupported syntax must remain an explicit diagnostic; it must not be silently dropped or miscompiled.

## Legacy compatibility audit

The packaged Windows executable labelled 0.9.3 reports AST-routed revision `d56b84b9`; it is not an independent legacy compiler. Do not use that installed executable as the compatibility baseline. The independent pre-migration source reference is commit `394720a6a7fd7ee3c9be1dba78d051682758306f`, built from a temporary worktree by the AST compatibility and benchmark harnesses. The old parser/transpiler implementation, public rejection shim, test-only expression oracle and legacy command aliases have been removed from the current compiler tree. Runtime source providers and AST postprocessors remain because AST-generated programs consume them; they are not legacy compiler routes.

## Pinned pre-migration reference and difference index

The canonical source baseline for migration comparisons is the independent
pre-migration commit
`394720a6a7fd7ee3c9be1dba78d051682758306f` (2026-10-11). The permanent
fixture inventory and per-fixture `LegacyNote`/`LegacyExpected` records live in
[`tests/ast-compat/run-ast-compat.ps1`](../tests/ast-compat/run-ast-compat.ps1).
With `-PublishedCompilerPath` supplied, the harness compares executable output
for compatible fixtures and emits `LEGACY_REFERENCE_NOT_APPLICABLE` with the
documented reason for excluded fixtures. Intentional or documented differences
are explicitly marked `LegacyCompatible = $false` or `LegacyExpected`; examples
include `CCur` precision, `InStrB` byte positions, missing `StrCompare`, GoSub
control flow, Variant array replacement, List ByRef aliasing, and Type value
copy semantics. The deterministic Spreadsheet subset has a separate paired
artifact observation comparison in `tests/AstSpreadsheetRuntimeProbe` and is
wired into XP Runtime FullTest when the baseline SHA is configured.

This index is intentionally bounded by its evidence: it covers only fixtures
in the compatibility harness and the Spreadsheet observations, not every
documented built-in/runtime member, every Notes host API, or all target hosts.
The installed executable labelled 0.9.3 is not a substitute for this source
revision. Do not claim full legacy parity from these fixture results; remaining
families and unlisted differences stay open in the compact AST compiler DoD
checklist.

## End-to-end performance evidence and release threshold

The reproducible measurement entry point is the local Windows harness
`tests/cli-compiler-benchmark/run-cli-compiler-benchmark.ps1`. It builds the
candidate compiler and pinned pre-migration source, runs five fresh-process /
fresh-output CLI builds per compiler for each selected workload, executes each
generated artifact, and requires a case-specific runtime marker. The local AST
phase script separately measures `hello.xps`, `reference-runtime-batch5.xps`
and the generated `string-number-array-500.xps` workload. Reproduce the local CLI comparison with
`tests/cli-compiler-benchmark/run-cli-compiler-benchmark.ps1 -LegacyCompilerPath
<path-to-pinned-xpscriptc.dll> -Iterations 5`; the historical source commit is
`394720a6a7fd7ee3c9be1dba78d051682758306f`.

The recorded measurements below are Windows-only observations from one
machine. Per the repository test policy, no GitHub workflow is used to run
tests or benchmarks; Linux and macOS results are outside the fixed release gate.
On 2026-12-12, the five-iteration AST phase benchmark passed for the
representative `hello.xps`, `reference-runtime-batch5.xps` and synthetic
500-line `string-number-array-500.xps` workloads. Total phase medians were
9,549.925 ms (range 9,241.478–10,009.366), 10,445.920 ms (range
9,301.999–10,990.284) and 11,045.639 ms (range 10,734.924–11,580.204),
respectively. The Roslyn generated-C# build phase dominated each measurement.
Raw per-iteration observations were written to
`out/ast-phase-benchmark/ast-phase-benchmark.csv` on the test machine; that
output directory is ignored and is not committed.

On 2026-12-13, the CLI benchmark harness was expanded to five fresh-output
iterations for each of three real deterministic fixtures plus the existing
synthetic 500-line workload. Every AST and pinned `394720a6` artifact executed
and printed its case-specific marker. The date comparison, ArraySort and
JSON API cases also passed the independent pinned-reference compatibility
runner (`LEGACY_COMPAT=OK`). On Windows 11 Pro build 26300/.NET SDK 10.0.404,
AST versus pinned median compile times (min–max) were: date comparisons
2,694.730 ms (2,406.368–2,944.234) vs 5,028.023 ms
(4,959.391–5,164.640); ArraySort 2,914.534 ms (2,812.326–3,363.090) vs
5,584.565 ms (5,474.043–6,403.194); JSON API 3,356.817 ms
(3,193.129–3,702.327) vs 5,838.965 ms (5,737.316–5,953.762); and the
synthetic workload 3,331.438 ms (3,244.357–3,482.699) vs 8,135.211 ms
(8,094.460–8,466.936). Each legacy artifact passed runtime validation.
The harness now generates the synthetic source under its output root rather
than overwriting the checked-in fixture, and bounds compiler processes at five
minutes with named progress markers. These are single-host observations only;
they do not set a release threshold or close Linux/Ubuntu evidence.

These phase timings do not compare AST against the pinned compiler and do not
justify a pass/fail threshold. Release evidence still needs current-candidate
Windows and Ubuntu CLI comparison artifacts, comparable repeated measurements
on the representative corpus, host/SDK/workload metadata and spread, and an
explicitly agreed maximum regression tolerance. Keep the threshold unset until
that tolerance is chosen and the measurements support applying it; do not infer
one from the fastest run or a single fixture.

Native JSON no longer has a separate payload-size limit for values or
serialized output. The 8 MiB UTF-8 parse-input limit, 64-level nesting limit,
and 100000-node structural limit remain in force.

`XPJsonDocument.SizeBytes()`, `XPJsonElement.SizeBytes()` and
`XPJsonNavigator.SizeBytes()` return UTF-8 byte counts of their serialized
JSON. `Size` on JSON documents/elements/navigators and collections counts
immediate items. `XPJsonObject.SizeBytes()` and `XPJsonArray.SizeBytes()`
provide serialized byte counts. XML `Size` counts top-level/child items (zero
for attributes); XML document/node/attribute `SizeBytes()` methods report the
UTF-8 byte count of serialized XML. Notes objects retain LotusScript-compatible
`Size` storage-byte behavior and expose `SizeBytes` as an explicit alias.
Focused AST CLI and MCP artifact checks cover the JSON/XML byte-size methods.

A separate five-iteration end-to-end CLI benchmark completed on Windows 11 Pro
build 26300, .NET SDK 10.0.404, source SHA `01d9a608fa73d77b61387a629e4ff4f198923ce9`,
using the pinned pre-migration compiler `394720a6` and the synthetic
500-line `string-number-array-500.xps` workload. Every generated artifact
executed and printed `CLI_BENCHMARK_OK`. AST compile median was 5,250.086 ms
(range 5,001.475–8,837.574); pinned 0.9.3 median was 9,720.423 ms (range
9,029.765–12,123.996). The AST artifact was 236,544 bytes versus 162,816 bytes
for pinned 0.9.3. Raw per-iteration CSV is in the ignored machine-local
`out/cli-compiler-benchmark-current/cli-compiler-benchmark.csv`. This single-host
synthetic comparison is not representative enough to set an acceptance
threshold; Linux results and measurements across the documented corpus remain
open.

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

## Matched AST and legacy CLI benchmark, 2026-12-10

An initial run exposed that `compile` dispatched to `AstCompileAsync` and
interpreted `-o` as an output directory, unlike the pinned pre-migration
compiler's executable-path contract. The normal `compile` command now routes
through `CompileAsync`/`CompilerDriver`, whose backend uses
`AstCompiler.GenerateSourceAsync`. `tests/cli-compatibility/run-cli-compatibility.ps1`
asserts that `compile -o <path>` writes a file at that exact path.

After the correction, ran five separate-process builds per compiler on the
same 500-line `tests/cli-compiler-benchmark/string-number-array-500.xps`
fixture using `compile <fixture> -o <fresh-output> --runtime=true`. AST source
revision: `7fb179b2`; independent pre-migration compiler revision:
`394720a6a7fd7ee3c9be1dba78d051682758306f`. Both produce one self-contained
executable at the requested path plus `Third-party-license.txt`; artifact
sizes differ (AST 40.6 MB, legacy 37.7 MB).

Host: Windows 11 Pro build 26300, .NET SDK 10.0.404, 13th Gen Intel Core
i7-1355U. Timings are end-to-end CLI wall time in milliseconds. Each run used
a fresh process and output; the first run was retained rather than discarded:

| Compiler | Runs (ms) | Median ms | Min ms | Max ms |
| --- | --- | ---: | ---: | ---: |
| AST (`7fb179b2`) | 12,144.861; 9,075.396; 8,821.913; 8,599.551; 8,516.302 | 8,821.913 | 8,516.302 | 12,144.861 |
| Legacy (`394720a6`) | 20,993.338; 19,592.938; 20,164.116; 18,717.799; 18,432.541 | 19,592.938 | 18,432.541 | 20,993.338 |

This is local evidence from one fixture and one Windows host. It does not
cover the representative corpus, hosted runners, or phase-by-phase timings,
so the overall performance gate remains open.

## Reproducible benchmark harness repair, 2026-12-11

The manual benchmark harness had regressed to one AST run and a second AST
run; it no longer built or measured the pinned legacy compiler. The harness
now requires an explicit compiler DLL path for the independent source baseline
`394720a6a7fd7ee3c9be1dba78d051682758306f`, runs five fresh-output CLI builds
per compiler with identical options, executes each generated artifact outside
the compile timer, and reports all values plus median and min/max range. The
workflow builds the reference in a temporary worktree and removes that
worktree after the run. AST phase measurements remain separate and do not
imply legacy phase timings.

A local Windows validation ran on branch commit `efe357ba` with .NET SDK
10.0.404 using the 500-line fixture and `--runtime=false --single-file=false
--rid win-x64 --security=off`. Every generated artifact printed
`CLI_BENCHMARK_OK`. Times are end-to-end CLI compile milliseconds; the first
run is intentionally retained:

| Compiler | Runs (ms) | Median ms | Min ms | Max ms |
| --- | --- | ---: | ---: | ---: |
| AST (`efe357ba`) | 7,556.576; 3,639.506; 3,627.714; 4,013.382; 3,692.158 | 3,692.158 | 3,627.714 | 7,556.576 |
| Legacy (`394720a6`) | 29,696.834; 7,841.980; 7,540.514; 7,631.872; 7,606.148 | 7,631.872 | 7,540.514 | 29,696.834 |

The first-run spread is substantial, so these medians are reported with the
full range and are not used to make a general speedup claim. The pinned
historical compiler restore reported NuGet advisories for its old
`System.Security.Cryptography.Pkcs` 10.0.0 dependency; no dependency changes
were made to the reference source. Hosted Windows/Ubuntu workflow results and
the three-source AST phase corpus remain pending because GitHub does not
register this branch-only manual workflow until it reaches the default branch.

A second Windows 11 / .NET SDK 10.0.404 run of the committed harness on
`46fce2cc` removed the explicit Windows RID so hosted Linux runs can execute
the same fixture on their native target. All ten generated artifacts again
passed `CLI_BENCHMARK_OK`. Results, in milliseconds:

| Compiler | Runs (ms) | Median ms | Min ms | Max ms |
| --- | --- | ---: | ---: | ---: |
| AST (`46fce2cc`) | 12,057.151; 4,166.898; 3,948.530; 4,137.859; 3,759.124 | 4,137.859 | 3,759.124 | 12,057.151 |
| Legacy (`394720a6`) | 11,288.346; 8,068.874; 8,297.494; 8,175.041; 8,202.701 | 8,202.701 | 8,068.874 | 11,288.346 |

The latest run preserves the same substantial first-run variance and does not
support a generalized performance comparison. Hosted Windows/Ubuntu results
remain pending.

## Local AST phase corpus, 2026-12-11

Ran `scripts/ast-phase-benchmark.ps1 -Iterations 5` on the same Windows 11
host and .NET SDK 10.0.404. Values are median and min/max milliseconds across
five fresh output directories. Locale-specific separators from the console
were normalized to decimal points here. This measures the AST pipeline only;
the legacy compiler does not expose equivalent phase timings.

| Source | Phase | Median ms | Min ms | Max ms |
| --- | --- | ---: | ---: | ---: |
| `hello.xps` | Preprocessing | 27.439 | 23.945 | 30.267 |
| `hello.xps` | Lexing and parsing | 419.885 | 366.896 | 433.390 |
| `hello.xps` | Binding | 99.854 | 90.695 | 108.520 |
| `hello.xps` | Emission | 44.977 | 40.213 | 45.530 |
| `hello.xps` | Roslyn build | 7,171.979 | 7,004.152 | 7,614.927 |
| `hello.xps` | Total | 7,697.555 | 7,570.119 | 8,213.423 |
| `reference-runtime-batch5.xps` | Preprocessing | 27.504 | 26.176 | 31.886 |
| `reference-runtime-batch5.xps` | Lexing and parsing | 429.614 | 408.516 | 489.992 |
| `reference-runtime-batch5.xps` | Binding | 91.379 | 86.561 | 105.716 |
| `reference-runtime-batch5.xps` | Emission | 48.185 | 45.314 | 54.593 |
| `reference-runtime-batch5.xps` | Roslyn build | 7,865.121 | 7,427.282 | 7,902.009 |
| `reference-runtime-batch5.xps` | Total | 8,460.510 | 8,006.322 | 8,582.678 |
| `string-number-array-500.xps` | Preprocessing | 32.966 | 28.855 | 33.582 |
| `string-number-array-500.xps` | Lexing and parsing | 542.636 | 531.794 | 647.778 |
| `string-number-array-500.xps` | Binding | 207.333 | 188.522 | 213.533 |
| `string-number-array-500.xps` | Emission | 130.163 | 125.332 | 137.692 |
| `string-number-array-500.xps` | Roslyn build | 8,205.312 | 8,038.611 | 8,562.935 |
| `string-number-array-500.xps` | Total | 9,117.322 | 8,946.371 | 9,485.884 |

The recorded `persistent_cache` phase was 0.000 ms for all samples. Roslyn
build dominates these fixtures. This host-local observation does not close
the hosted cross-runner benchmark requirement or establish a general
performance claim.

## Current-source benchmark refresh, 2026-12-12

Ran the existing five-iteration end-to-end harness and AST phase corpus on
Windows 11 Pro build 26300 with .NET SDK 10.0.404, working source SHA
`9b015708e09380f482bbe81f175e971bced218c9`, and pinned pre-migration compiler
`394720a6a7fd7ee3c9be1dba78d051682758306f`. The synthetic
`string-number-array-500.xps` artifacts all executed and printed
`CLI_BENCHMARK_OK`. End-to-end elapsed milliseconds:

| Compiler | Runs (ms) | Median ms | Min ms | Max ms |
| --- | --- | ---: | ---: | ---: |
| AST (`9b015708`) | 9,050.799; 5,572.705; 6,190.851; 5,730.686; 4,953.627 | 5,730.686 | 4,953.627 | 9,050.799 |
| Pinned legacy (`394720a6`) | 11,005.203; 9,755.446; 10,119.243; 8,207.465; 8,263.780 | 9,755.446 | 8,207.465 | 11,005.203 |

The AST phase script also completed five iterations per source. Median phase
milliseconds (preprocessing / lexing-parsing / binding / emission / Roslyn /
total):

| Source | Median phases (ms) |
| --- | --- |
| `hello.xps` | 37.974 / 431.714 / 120.689 / 41.423 / 7,759.291 / 8,403.411 |
| `reference-runtime-batch5.xps` | 32.715 / 434.201 / 121.076 / 67.864 / 8,094.626 / 8,848.457 |
| `string-number-array-500.xps` | 45.904 / 538.955 / 243.865 / 137.987 / 8,661.397 / 9,599.591 |

Roslyn dominates these AST builds. The synthetic CLI result is one local
machine/workload; its first-run spread is substantial and it does not set a
release acceptance threshold. Representative real-project end-to-end
comparisons and a justified acceptance threshold remain open. No general
performance claim is made.

## Current-source representative CLI refresh, 2026-12-16

Ran the local Windows harness with five iterations for date comparisons,
ArraySort, JSON API and the synthetic 500-line source, comparing working source
`eb47a0680091334edabee8f566db6dd0c6c0beb0` with pinned pre-migration source
`394720a6a7fd7ee3c9be1dba78d051682758306f`. All 40 generated artifacts
executed and passed their required runtime markers. End-to-end compile times in
milliseconds (median, min–max):

| Workload | AST | Pinned legacy |
| --- | ---: | ---: |
| Date comparisons | 2,430.332 (2,374.088–3,595.627) | 5,009.605 (4,957.393–29,815.064) |
| ArraySort | 2,503.852 (2,424.211–3,060.546) | 5,466.130 (5,339.029–5,502.695) |
| JSON API | 2,997.109 (2,952.452–3,227.909) | 5,641.654 (5,525.626–5,747.301) |
| Synthetic 500-line | 2,898.520 (2,876.327–2,923.365) | 7,982.533 (7,757.538–8,249.634) |

Host: Windows 11 Pro build 26300, .NET SDK 10.0.404. Raw observations are in
the ignored local output `out/fixed-gate-benchmark-current/cli-compiler-benchmark.csv`.
The first pinned date-comparison run is a clear startup outlier and is retained
in the five-run range. This is representative local evidence only; no
maintainer-approved performance acceptance threshold exists, so performance
sign-off remains open.

## Notes Variant generated-source ownership, 2026-12-16

On Windows, `dotnet build src/XPScript.Compiler/XPScript.Compiler.csproj -c
Release --no-restore --verbosity quiet` passed with zero warnings and errors.
`dotnet run --project tests/ast-compile-probe/AstCompileProbe.csproj -c
Release -- --notes-variant-source-only` passed and emitted
`AST_NOTES_VARIANT_DYNAMIC_SOURCE_OK` and
`AST_NOTES_VARIANT_SET_NOTHING_SOURCE_OK`. The checks capture generated C# to
verify dynamic Variant `Values`/`GetItemValue` calls and the expected
Variant `Set`/`Is Nothing` lowering, then compile the Set fixture. This is
compiler source-shape evidence only; it does not establish LotusScript or
Domino runtime semantics. The checks are wired into the local Windows Notes
FullTest; that full suite has not been rerun for this addition.

Follow-up strengthened `notes-variant-document-value-read.xps` with nested and
indexed Variant reads plus two side-effecting index calls. The generated-source
audit now asserts each index helper appears exactly once at its call site.
`dotnet run --project tests/ast-compile-probe/AstCompileProbe.csproj -c
Release -- --notes-variant-source-only` passed again, emitting both Variant
source markers. Notes runtime semantics remain unverified without configured
Notes Client/Domino integration.

## Fixed-corpus pinned comparison refresh, 2026-12-16

Built the independent pre-migration compiler from pinned source
`394720a6a7fd7ee3c9be1dba78d051682758306f` in a detached Windows worktree.
Ran all eight bounded sections of `tests/ast-compat/run-ast-compat.ps1` with
`-PublishedCompilerPath <pinned-xpscriptc.dll>`, section size 14, and a unique
output root at `out/fixed-gate-legacy-compat-20261216`. All 103 fixtures
compiled and executed through AST. All 70 eligible fixtures were compared: 69 exactly matched pinned output; one (`reference-runtime-batch5`) matched after excluding its explicitly documented Timer and seeded-Rnd differences. The other 33 fixtures were explicitly classified AST-only. Per-fixture and section logs are in the ignored output directory.

This refresh found that `multidimensional-erase-runtime` had been marked
legacy-compatible even though pinned 0.9.3 initializes a two-dimensional Date
array to a nonzero value. The fixture verifies the LotusScript zero date
`1899-12-30`, which the AST implementation supplies; it is now classified
AST-only with the observed reference difference recorded in its `LegacyNote`.
The AST fixture passed. The pinned source build succeeded with four NuGet
vulnerability advisory warnings and no build errors; those warnings did not
affect compatibility results. No GitHub workflow was started.
