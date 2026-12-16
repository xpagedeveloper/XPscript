# Platform testing strategy

- Windows: execute tests on the local development machine. GitHub Actions must not execute Windows tests; keep GitHub test matrices on Linux and/or macOS as appropriate. Windows build/compile-only validation may remain in GitHub Actions.
- Web: execute tests locally, including web integration and browser verification.
- WASM: execute tests locally.
- Linux: execute tests in Codex Cloud against a committed GitHub revision. Record the tested SHA and results in `todo/CodexLinuxtest.json`.
- macOS: execute tests using GitHub Actions workflows.

Do not treat a successful test on one platform as verification of another. Inspect shared suites before execution and exclude out-of-scope targets. Follow `knowledge/test-failure-feedback-rule.md` on every platform.

Android: execute compilation, emulator and available physical-device tests on the local development machine. Use supported API levels; exclude Android 11/API 30 from routine emulator testing. Record build and runtime results separately.
