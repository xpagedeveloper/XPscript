# Platform testing strategy

- Tests: execute test suites locally on Windows only. Do not start, dispatch, or rely on GitHub Actions workflows for tests on any operating system. Test-capable GitHub workflow triggers are disabled by repository policy.
- Web: execute available web integration and browser verification locally on Windows.
- WASM: execute available WASM checks locally on Windows.
- Linux and macOS: do not run or require tests for the fixed release gate. Historical evidence may be retained as supplemental information, but does not set current test policy.

Windows local results are the release test criterion. Inspect shared suites before execution and exclude out-of-scope targets. Follow `knowledge/test-failure-feedback-rule.md` for local tests.

Android: execute compilation and any available supported emulator/device tests locally on Windows. Use supported API levels; exclude Android 11/API 30 from routine emulator testing. Record build and runtime results separately. Device runtime remains conditional on a supported device being available.
