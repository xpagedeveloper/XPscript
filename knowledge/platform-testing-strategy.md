# Platform testing strategy

- Windows: execute tests on the local development machine.
- Web: execute tests locally, including web integration and browser verification.
- WASM: execute tests locally.
- Linux: execute tests in Codex Cloud against a committed GitHub revision. Record the tested SHA and results in `todo/CodexLinuxtest.json`.
- macOS: execute tests using GitHub Actions workflows.

Do not treat a successful test on one platform as verification of another. Inspect shared suites before execution and exclude out-of-scope targets. Follow `knowledge/test-failure-feedback-rule.md` on every platform.

Android testing is outside this allocation until its execution environment is specified.
