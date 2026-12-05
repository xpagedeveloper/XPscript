# Repository instructions for coding agents

## Response language

Respond to the user only in English. Do not use any other language.

Before starting repository work, review the `knowledge/` directory for relevant project knowledge, rules, conventions, and prior decisions. Apply any relevant guidance found there throughout the task, and keep it consistent with the repository's current implementation and authoritative documentation.

When changing XPscript's user-visible language, built-ins, runtime classes, constructors, object lifecycle, function signatures, filesystem behavior, XPDB/XPAI APIs, or recommended coding idioms, review `skills/xpscript-programming/SKILL.md` in the same change.

If the change affects how an LLM should write XPscript programs, update that skill in the same PR together with the authoritative documentation and executable regression/sample coverage.

Treat `docs/language-reference.md`, `docs/api-reference.md`, `docs/file-io-reference.md`, database/AI-specific docs, and executable `samples/*.xps` / `demo/**/*.xps` as the source of truth. Do not update the skill with speculative or unimplemented syntax.

## CI regression suites

Permanent regression coverage belongs in one of four broad workflows: Language FullTest, Notes FullTest, XP Runtime FullTest, or Platform FullTest. A focused feature workflow may be added while a feature is under active development or while diagnosing a regression, but once that feature is stable its coverage must be moved into the appropriate FullTest and the focused workflow removed. Do not permanently add one workflow per runtime object or API feature.

Whenever a function, built-in, runtime object, API, language feature, Notes capability, XP runtime capability, or platform capability is added or its behavior is changed, update the relevant permanent FullTest in the same PR. Add or update the executable sample/regression used by that FullTest so the new or changed behavior is actually exercised. If a change spans multiple areas, update every affected FullTest. A feature change is not considered regression-complete merely because it compiles or has documentation; the appropriate FullTest coverage must also be updated.

The permanent FullTest workflow files are `.github/workflows/language-fulltest.yml`, `.github/workflows/notes-fulltest.yml`, `.github/workflows/xp-runtime-fulltest.yml`, and `.github/workflows/platform-fulltest.yml`. Keep these workflows and their referenced executable regression/sample files synchronized with the functionality they cover.

During migrations, keep the old focused workflow running until equivalent coverage in the destination FullTest is green. Compile, documentation, IntelliSense API documentation, security/placeholder guards, release, cleanup, and other build/meta workflows are not part of this consolidation rule.

## Test diagnostics

Split long regression suites into named, bounded sections. Each section must emit a clear checkpoint before and after it, include a timeout for external processes, and preserve the failing source path and XPscript line in the error output. When a compiler or runtime failure is being diagnosed, run the relevant fixture with `--debug` so generated-C# and source-line diagnostics are retained in the workflow log. Do not leave a long-running test without progress output or a bounded failure.

## graphify

This project has a knowledge graph at graphify-out/ with god nodes, community structure, and cross-file relationships.

When the user types `/graphify`, use the installed graphify skill or instructions before doing anything else.

Rules:
- When graphify-out/graph.json exists, run `graphify query "<question>"` before your first grep, search or source-file read for a codebase question, and put this rule in every subagent prompt that explores code. Read raw files only for lines the graph or an earlier read already located. Use `graphify path "<A>" "<B>"` for relationships and `graphify explain "<concept>"` for focused concepts. These return a scoped subgraph, usually much smaller than GRAPH_REPORT.md or raw grep output.
- Dirty graphify-out/ files are expected after hooks or incremental updates; dirty graph files are not a reason to skip graphify. Only skip graphify if the task is about stale or incorrect graph output, or the user explicitly says not to use it.
- If graphify-out/wiki/index.md exists, use it for broad navigation instead of raw source browsing.
- Read graphify-out/GRAPH_REPORT.md only for broad architecture review or when query/path/explain do not surface enough context.
- After modifying code, run `graphify update .` to keep the graph current (AST-only, no API cost).
- A committed graphify-out/graph.json is rewritten whole on every build, so a large diff to it in a pull request is expected. Do not flag it as churn or suggest skipping the graph rebuild or its hooks.
# Security
Follow the execution boundaries in [CODEX_EXECUTION_POLICY.md](CODEX_EXECUTION_POLICY.md) for all project work.
# BEGIN CODEX SETUP MANAGED
The primary agent is the sole orchestrator. Use Graphify before source discovery, update incrementally, never start watchers. Apply reviewed Ponytail Pro full mode when installed. Never trade security or correctness for tokens. Assign nonoverlapping file ownership and bounded tasks. Subagents report to the orchestrator; do not spawn unnecessary agents. Only the orchestrator commits, pushes authorized feature branches or triggers approved macOS workflows. Never force push, deploy or elevate. Fetch/pull only without discarding changes.
Read .codex/test-policy.json. Internal platform-independent functions: Windows only. External or uncertain direct/transitive dependencies: all supported applicable platforms. Windows, Android emulator, WASM and web run locally. Linux uses WSL ext4 isolated source snapshot only if authorized by sandbox. macOS only via GitHub Actions; complete local tests first and verify workflow SHA and result. Do not trigger other workflows. Missing targets are blocked, not passed.
Use existing repository SDK pins and permanent tests. Restore sequentially; disable MSBuild node reuse. Serialize heavy builds, indexing and emulator sessions. Use the supplied Invoke-CodexTest.ps1 wrapper for foreground native tests. Put all temporary artifacts in unique temptest/sessions directories; never delete another session. Keep failed artifacts and delete only verified successful sessions. Never follow junctions or symlinks. Stop task-owned processes. Never clean user files. Check git status and report remaining artifacts. Only orchestrator declares completion.
# END CODEX SETUP MANAGED
