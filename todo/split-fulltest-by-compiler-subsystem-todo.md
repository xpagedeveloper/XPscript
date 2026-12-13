# Split FullTest by compiler subsystem

## Goal

Split the monolithic language FullTest into smaller, focused test suites based on the compiler/runtime subsystem they exercise. The suites should run independently and, where possible, in parallel in GitHub Actions.

## Test rule

- [ ] Preserve the repository rule that a newly discovered failure gets a small focused regression test.
- [ ] Put that focused regression test first in the relevant subsystem suite.
- [ ] If an existing failing test is already small and focused, move it first instead of duplicating it.
- [ ] Do not let a failure in one subsystem prevent unrelated subsystem suites from running.

## Proposed suites

### Current findings

- XP Runtime FullTest has five bounded selectors (`runtime-core`, `runtime-http`, `runtime-objects`, `runtime-data`, `runtime-spreadsheet`) and a macOS matrix with `fail-fast: false`.
- The non-CLI Language FullTest remains one `-Suite language` body. The workflow runs the ten existing focused parser/lowering/Declare/Exit-flow probes in their own Ubuntu/macOS matrix job, diagnostics/syntax coverage (`language-diagnostics`), lexer/binder/emitter/compile coverage (`language-pipeline`), function/parameter coverage (`language-functions`, Windows-only for its ByRef policy), runtime-selection/JsonParse coverage (`language-runtime-semantics`), and six existing CLI shards as independent matrix jobs on Ubuntu/macOS with `fail-fast: false`; the aggregate Language job delegates these CI-owned sections. Local `-Suite language` still includes diagnostics, pipeline, functions, runtime semantics, runtime compatibility, and all six shards. Recent local verification was limited to changed selectors rather than rerunning the broad language suite.
- The documented runtime and compatibility block now has a `-Suite language-runtime` selector. It preserves the former pre-Language ordering for local `-Suite language` and `-Suite all`; `XPSCRIPT_LANGUAGE_RUNTIME_EXTERNAL=true` lets the CI aggregate skip the block because the dedicated job owns it. The standalone selector skips the later Language and Notes blocks. Local Windows execution passed the standalone selector and the full Language suite: debugger probe, documented runtime CLI/MCP and error cases, all eight AST compatibility corpus sections (99 fixtures), pre-migration diagnostic compatibility, all six AST CLI shards, and the trailing compiler assertions. Its dedicated Ubuntu/macOS matrix job has been added; workflow results are pending for the new commit.
- The focused-probe job preserves its existing commands and per-test timeouts. Its Linux/macOS result is pending in run [49142357403](https://github.com/xpagedeveloper/XPscript/actions/runs/49142357403). The older run [49139739926](https://github.com/xpagedeveloper/XPscript/actions/runs/49139739926) had all six Linux CLI shards pass; its aggregate jobs and macOS shard jobs remained queued or active during inspection.
- The standalone `language-runtime` selector passed on Windows using isolated `%TEMP%` output and temp roots. The AST compatibility corpus reported eight passing sections: seven groups of 14 and a final group of one, for 99 fixtures total; the pinned main/AST diagnostic compatibility probe also passed. Then full `-Suite language` passed on Windows with isolated output/temp roots, including six AST CLI shards and the trailing compiler checks. The runtime block is now suppressed from `-Suite language` only when CI explicitly sets `XPSCRIPT_LANGUAGE_RUNTIME_EXTERNAL=true`, avoiding duplicate CI execution while retaining local behavior.
- Workflow expression validation initially rejected job-level use of `matrix.os` in `if`. Moving the existing `skip_macos` condition to checkout/setup/build steps produced a valid workflow; the latest matrix includes the focused-probe and language-runtime jobs as well as six CLI shards on Ubuntu/macOS.
- The DefType CLI/MCP runtime parity probe passed locally but failed at its workflow step on run [49148418236](https://github.com/xpagedeveloper/XPscript/actions/runs/49148418236). That run remains queued overall due to the macOS matrix job and GitHub has not exposed the failed-step log. The probe was moved into an early `language-diagnostics` selector/job, which explicitly builds the compiler and probe project before executing it; the broad language job delegates this section only in CI. Hosted rerun is required to establish whether clean-runner build state was the cause.
- The `language-diagnostics` selector now also owns reserved-identifier syntax and eight CLI/MCP diagnostics, escaped-quote lexer CLI/MCP parity, invalid DefType syntax, and size-literal invalid-input CLI/MCP diagnostics. The matching checks were removed from the later broad language body to avoid repeated execution; positive size-literal runtime parity remains in the language body. Expanded selector passed locally on Windows on 2026-12-13.
- Added `language-pipeline` for the lexer/syntax model, semantic binder, C# emitter and compiler probe; its extracted checks passed locally on Windows on 2026-12-13, including generated desktop targets for Windows, Linux and macOS. The full language suite was not rerun for this extraction. The new selector delegates out of the CI aggregate, and the standalone job builds its probe projects explicitly before execution.
- Added `language-functions` for default-ByRef under `Not`, Variant `ForAll`, the focused ByRef regression matrix and array signature fixtures. The ByRef matrix stays Windows-only, matching its existing platform rule; array-signature outputs are constrained to the configured test output root. All checks passed locally on Windows on 2026-12-13 (about 2 minutes). Its GitHub job is staged but deferred until the next substantial workflow batch per user preference.
- Added `language-runtime-semantics` for JsonParse member-scope CLI execution and MCP runtime-feature-selection artifact execution. Both assertions passed locally on Windows on 2026-12-13. CI aggregate delegates the selector; its Linux/macOS job is staged for the next substantial workflow batch.
- A source scan counted 242 lines containing shared execution helpers (`Run-Xps`, `Invoke-Bounded`, `Compile-Xps`, or `Invoke-CompiledXps`) in `run-fulltests.ps1`: 82 before the Language block (shared/reference runtime), 36 within Language, 20 Notes, 45 Runtime, and 59 Platform/Archive. This is a navigation count, not a unique assertion or coverage count: helper loops expand to multiple tests and nested scripts add coverage.
- The shared `cli-common.ps1` provides `Get-AstCliContext` (compiler/output/temp roots), `Invoke-BoundedDotnetRun` (subprocess timeout and output capture), and `Write-AstCliCheckpoint`. Shard scripts 2–6 call local `Invoke-Fixture` wrappers; shard 1 is in `run-ast-cli.ps1` and returns after the shared prefix at its marker. This is enough to start a named fixture manifest, but not enough to assert one destination per test yet.
- The shard boundaries are execution groups, not a finished compiler-subsystem taxonomy. In particular shard 1 runs a long shared CLI/API prefix before returning, while shard 2 groups operators, arrays, files, runtime globals, date, and JSON array fixtures. Smaller syntax/operators/files/class/runtime groups still need a fixture-level extraction with coverage parity.
- The permanent Language workflow matrix runs shard 1 via `run-ast-cli.ps1 -Shard 1` and shards 2–6 via their existing scripts on both Ubuntu and macOS. In run [49139739926](https://github.com/xpagedeveloper/XPscript/actions/runs/49139739926), all six Linux shard jobs passed. Local Windows checks passed for shards 1–4 and 6; the standalone constructor/destructor probes also passed. Shard 5's initial combined invocation was interrupted during destructor coverage, then `run-ast-destructor.ps1` passed independently. The six-shard macOS matrix remains unverified because its jobs were queued.
- Initial line-pattern inventory on 2026-12-13 found 225 fixture/assertion call patterns in `run-fulltests.ps1` and 177 fixture/checkpoint call patterns across AST CLI shard scripts 2–6 (counts include checkpoints and invocation helpers, so use the named fixture manifest as the authoritative coverage count). Shard 1 exits near line 433 of `run-ast-cli.ps1`, after its shared prefix; the prefix runs once in shard 1 and is not repeated by shard scripts 2–6.
- Keep the latest macOS Spreadsheet failure in view: four runtime sections passed and Spreadsheet failed in run [49134784727](https://github.com/xpagedeveloper/XPscript/actions/runs/49134784727). The patched diagnostic-retention code is being rechecked by run [49136018562](https://github.com/xpagedeveloper/XPscript/actions/runs/49136018562), which was queued at the time of this inventory.
- Before splitting the remaining Language FullTest, enumerate the actual assertion/fixture invocations across `run-fulltests.ps1`, `run-ast-cli.ps1`, shard scripts, and focused probe projects. Record one destination per assertion, current prerequisites and order, timeout/source diagnostic behavior, OS constraints, output/temp roots, and the test mode (parse, compile, runtime, CLI/MCP, baseline comparison, or host integration).
- Extract additional bounded subsystem selectors only after that inventory exists. Ensure each existing assertion has exactly one destination unless overlap is documented, independent jobs use isolated output/temp roots, and aggregate coverage matches the pre-split count.

### Parser / Syntax

- [x] Create initial Parser/Syntax coverage in `language-diagnostics` and `language-pipeline`.
- [ ] Move remaining declarations, statements, If/Else, loops, Select and general syntax coverage into the focused selectors.
- [ ] Include parser-specific diagnostics where appropriate.

### Functions / Parameter Passing

- [x] Create initial Functions/Parameter Passing suite (`language-functions`).
- [ ] Move remaining Function/Sub tests into it.
- [x] Move focused ByRef and array signature regression tests into it; inventory remaining ByRef/ByVal assertions.
- [ ] Move return-value and nested-call tests into it.
- [x] Move the focused default-ByRef `Not` regression into this suite and keep it first while it represents the latest failure.

### Operators / Expressions

- [ ] Create an Operators/Expressions suite.
- [ ] Move Not, And, Or, Xor and related logical-operator tests into it.
- [ ] Move comparison and arithmetic expression tests into it.
- [ ] Move operator/array compatibility tests into it.

### Types / Variables

- [ ] Create a Types/Variables suite.
- [ ] Move Variant tests into it.
- [ ] Move array, object, conversion and scope tests into it.

### Compiler Diagnostics

- [ ] Move remaining compiler-error and CLI/MCP diagnostic assertions embedded in `-Suite language` into `language-diagnostics`.
- [ ] Move expected compiler-error tests into it.
- [ ] Verify diagnostic codes, source locations and messages.
- [ ] Include focused coverage for diagnostics such as XPS2014.
- [ ] Keep machine compiler/MCP diagnostic behavior synchronized with normal compiler diagnostics.

### Runtime

- [ ] Create a Runtime suite.
- [ ] Move runtime-error and runtime-helper tests into it.
- [ ] Test normalized runtime errors without exposing managed C# stack traces by default.
- [ ] Test full diagnostic/stack information when debug mode is enabled.

### Standard Library

- [ ] Create a Standard Library suite.
- [ ] Move string, date, math, file and other standard-library language tests into it.
- [ ] Split this suite further later if it becomes too large.

## GitHub Actions

- [ ] Update FullTest workflow configuration so remaining subsystem suites run as separate jobs.
- [ ] Run independent suites in parallel where possible, respecting Windows-only ByRef coverage.
- [ ] Give each job a clear subsystem-specific name.
- [ ] Preserve useful logs and failure output for each suite.
- [ ] Ensure one failed suite does not cancel unrelated suites.
- [ ] Keep platform-specific tests separate from language/compiler subsystem tests where appropriate.

## Test runner cleanup

- [ ] Refactor `.github/scripts/run-fulltests.ps1` so each subsystem can be selected directly.
- [ ] Remove duplicated setup logic between suites.
- [ ] Keep common compile/run helpers shared.
- [ ] Rename other regression variables/messages whose names no longer match what they test.
- [ ] Document where a new regression test should be placed.

## Verification

- [ ] Verify every existing language FullTest test is assigned to exactly one appropriate suite, unless intentional cross-suite coverage is documented.
- [ ] Verify all new suites pass independently.
- [ ] Verify all suites can run together in CI.
- [ ] Compare test coverage/count before and after the split so no existing tests disappear accidentally.
- [ ] Verify a deliberately failing focused test fails only its relevant suite while unrelated suites continue.
- [ ] Update repository testing documentation/knowledge with the final suite structure.

## Current inventory and evidence before regrouping

The Language FullTest now has independent workflow execution for focused compiler probes, documented runtime/compatibility, and six CLI shard groups; the broad `-Suite language` block still contains many mixed subsystem checks. Local Windows verification passed for the standalone `language-runtime` selector and for full `-Suite language` after adding the selector. The aggregate Language job still contains MCP protocol, lexer, and CLI compatibility workflow steps. The runner invokes `run-ast-cli.ps1 -Shard 1` and then the separate shard 2–6 scripts. `run-ast-cli.ps1` executes a large shared prefix before its shard-1 early completion at about line 434, so that prefix reruns on each invocation of the script and is not one shard’s exclusive coverage. Do not equate the six existing AST CLI shards with compiler-subsystem suites: their contents cross categories and several only compile their fixtures.

| Current execution group | Observed scope | Split caution |
| --- | --- | --- |
| Top-level focused checks before shards | Filesystem and generated-build diagnostics; reserved identifier/parser syntax and CLI/MCP diagnostics; escaped-quote lexer; invalid size literals; DefType syntax/runtime parity; default-ByRef `Not`; Variant `ForAll`; ByRef and array signatures; JsonParse scope; runtime-feature selection; separate Type/REST/native-Declare/Exit-flow probes in the workflow | Filesystem/build and selected syntax/diagnostic cases are in `language-diagnostics`; lexer/binder/emitter/compiler probes are in `language-pipeline`; function/parameter cases are in `language-functions`; JsonParse scope/runtime-feature selection are in `language-runtime-semantics`; positive size-literal runtime remains in language pending the broader standard-library/runtime mapping. Ten workflow-only probes remain in their matrix job. |
| Pre-Language documented runtime and compatibility block | DebuggerCoreProbe; documented callable/runtime batches; runtime error contracts and CLI/MCP parity; AST compatibility corpus in eight bounded sections (99 fixtures); pre-migration diagnostic compatibility | Selectable as `language-runtime`; CI aggregate skips it only when the dedicated job is selected via `XPSCRIPT_LANGUAGE_RUNTIME_EXTERNAL=true`; output/temp roots must be isolated when running beside other jobs. Both standalone `language-runtime` and full `language` passed locally on Windows; new Ubuntu/macOS jobs are awaiting CI. |
| CLI “shard 1” | First invocation of `run-ast-cli.ps1 -Shard 1`; the script still runs the shared pre-shard prefix first, including object-route/API audits, XPHttp network sample, class/CLI option cases, result formats, dependency reporting, WebIIS packaging and nested GoSub. | The `-Shard 1` branch returns only after the nested GoSub section. Prefix checks run in every invocation of this script and are not unique to shard 1; count them separately and avoid multiplying them into six semantic suites. Inspect remaining post-boundary cases separately. |
| CLI shard 2 | Operators, arrays, file runtime and aliases, runtime globals, date/JSON-array spellings, static storage and array parameter/method/constructor cases | Crosses operators, types/arrays and standard library. |
| CLI shard 3 | Native JSON/XML/HTTP/CSV samples and JSON Schema | Primarily data/runtime APIs; many entries assert compilation only, while dedicated Runtime probes cover execution. |
| CLI shard 4 | Class method and property behavior: optional/ByRef parameters, inheritance, indexed/virtual/setter dispatch | Runtime object lifecycle and function/parameter semantics overlap. |
| CLI shard 5 | Constructor, destructor and XPImage harnesses | XPImage runtime has separate Runtime coverage; avoid duplicate lifecycle assertions unless intentional. |
| CLI shard 6 | UIForm JSON-schema runtime and exclusion checks, parser/source-map diagnostics, final CLI sample, transitive runtime fixtures for JSON Schema, HTTP/JSON, filesystem, database and CSV | Deliberately cross-cutting; assign each assertion individually, and document intentional cross-suite runtime parity. |
| Focused probe projects | Ten Type/REST/native-Declare/Exit-flow parser and runtime probes now run as a separate Ubuntu/macOS workflow job; remaining AST lexer, binder, emitter, compile, machine interface, MCP protocol, inheritance/diagnostics and compatibility corpus checks run elsewhere | Map each probe to the behavior it asserts, not just its project name. |

Before adding language selectors, inventory the actual invoked fixtures/assertions from the runner, six shard scripts, nested helper scripts and focused probe projects. Record one destination suite per assertion (or the explicit reason for intentional overlap), current order/checkpoints, timeout, source-path diagnostics, OS condition, and whether the evidence is parse, compile, runtime, CLI/MCP parity, pinned-reference comparison, or host integration. Capture the pre-split assertion/fixture counts and compare after regrouping. Then extract suites without changing assertions, run every selector independently, and run the combined Language suite. Notes remains local Windows only; Linux Language tests follow the documented Codex Cloud policy and macOS uses GitHub Actions.

The runtime section split in the XP Runtime FullTest is separate work and does not check off any item here. No language assertions have yet been re-assigned, and this migration todo remains open.
