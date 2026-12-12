# Repository instructions for coding agents

## Ponytail

For coding tasks, follow the Ponytail skill in `.codex/skills/ponytail/SKILL.md`.

## Response language

Respond to the user only in English. Do not use any other language.

## Machine PATH

Never change or update `PATH` on the machine, including the current process,
user, or system `PATH`, unless the user explicitly instructs you to do so.
When a command is unavailable through the existing `PATH`, invoke its existing
executable by absolute path instead. Do not modify environment settings to
work around command discovery.

Before starting repository work, review the `knowledge/` directory for relevant project knowledge, rules, conventions, and prior decisions. Apply any relevant guidance found there throughout the task, and keep it consistent with the repository's current implementation and authoritative documentation.

When changing XPscript's user-visible language, built-ins, runtime classes, constructors, object lifecycle, function signatures, filesystem behavior, XPDB/XPAI APIs, or recommended coding idioms, review `skills/xpscript-programming/SKILL.md` in the same change.

If the change affects how an LLM should write XPscript programs, update that skill in the same PR together with the authoritative documentation and executable regression/sample coverage.

Treat `docs/language-reference.md`, `docs/api-reference.md`, `docs/file-io-reference.md`, database/AI-specific docs, and executable `samples/*.xps` / `demo/**/*.xps` as the source of truth. Do not update the skill with speculative or unimplemented syntax.

## CI regression suites

Permanent regression coverage belongs in one of the broad suites: Language FullTest, Notes FullTest, XP Runtime FullTest, or Platform FullTest. Notes FullTest is maintained by `.github/scripts/run-fulltests.ps1 -Suite notes` for local Windows execution only; GitHub Actions must not execute Notes tests. A focused feature workflow may be added while a feature is under active development or while diagnosing a regression, but once that feature is stable its coverage must be moved into the appropriate FullTest and the focused workflow removed. Do not permanently add one workflow per runtime object or API feature.

Whenever a function, built-in, runtime object, API, language feature, Notes capability, XP runtime capability, or platform capability is added or its behavior is changed, update the relevant permanent FullTest in the same PR. Add or update the executable sample/regression used by that FullTest so the new or changed behavior is actually exercised. If a change spans multiple areas, update every affected FullTest. A feature change is not considered regression-complete merely because it compiles or has documentation; the appropriate FullTest coverage must also be updated.

The permanent CI FullTest workflow files are `.github/workflows/language-fulltest.yml`, `.github/workflows/xp-runtime-fulltest.yml`, and `.github/workflows/platform-fulltest.yml`. Keep these workflows and their referenced executable regression/sample files synchronized with the functionality they cover. The Notes FullTest remains a local Windows suite and is excluded from GitHub Actions.

During migrations, keep the old focused workflow running until equivalent coverage in the destination FullTest is green. Compile, documentation, IntelliSense API documentation, security/placeholder guards, release, cleanup, and other build/meta workflows are not part of this consolidation rule.

## Test diagnostics

Split long regression suites into named, bounded sections. Each section must emit a clear checkpoint before and after it, include a timeout for external processes, and preserve the failing source path and XPscript line in the error output. When a compiler or runtime failure is being diagnosed, run the relevant fixture with `--debug` so generated-C# and source-line diagnostics are retained in the workflow log. Do not leave a long-running test without progress output or a bounded failure.

## graphify

This project has a knowledge graph at graphify-out/ with god nodes, community structure, and cross-file relationships.

When the user types `/graphify`, use the installed graphify skill or instructions before doing anything else.

Rules:
- When graphify-out/graph.json exists, use the graph before your first grep, search or source-file read for a codebase question, and put this rule in every subagent prompt that explores code. For a precise structural lookup, run a terse `file:line` command — `graphify def NAME`, `graphify callers NAME` / `graphify callees NAME` (add `--depth 3` for callers of callers), `graphify chain FROM TO`, `graphify importers FILE`, `graphify tests NAME`, or `graphify outline FILE`; `callers` already cross-checks with rg, so do not grep again to confirm. Use `graphify query "<question>"` for a broad question about how a feature spans files. Read raw files only for the lines these commands point to. Use `graphify path "<A>" "<B>"` for relationships and `graphify explain "<concept>"` for focused concepts. When the answer is under a Markdown heading, `graphify section "<heading>"` prints that section's text, so the .md need not be opened. These return a scoped subgraph, usually much smaller than GRAPH_REPORT.md or raw grep output.
- Dirty graphify-out/ files are expected after hooks or incremental updates; dirty graph files are not a reason to skip graphify. Only skip graphify if the task is about stale or incorrect graph output, or the user explicitly says not to use it.
- If graphify-out/wiki/index.md exists, use it for broad navigation instead of raw source browsing.
- Read graphify-out/GRAPH_REPORT.md only for broad architecture review or when query/path/explain do not surface enough context.
- After modifying code, run `graphify update .` to keep the graph current (AST-only, no API cost).
- A committed graphify-out/graph.json is rewritten whole on every build, so a large diff to it in a pull request is expected. Do not flag it as churn or suggest skipping the graph rebuild or its hooks.
