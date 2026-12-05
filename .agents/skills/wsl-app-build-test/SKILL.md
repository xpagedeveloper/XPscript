---
name: wsl-app-build-test
description: Build and test repository apps in a clean WSL2 Linux snapshot. Use when validating Linux behavior or compiling/testing an app in WSL.
---

# WSL app build and test workflow

Use the configured Ubuntu WSL distro as a disposable Linux validation environment. It has baseline build tools, Git, Python 3, PowerShell (`pwsh`), and .NET SDKs 10 and 11. The optional `wasm-tools` workload is installed only when setup is run with `-InstallWorkloads`.

## Snapshot and source placement

1. Read `.codex/test-policy.json`, repository instructions, SDK pins (`global.json`, `Directory.Build.*`, `NuGet.config`), and existing test scripts first.
2. Never build under `/mnt/c` or another Windows-mounted path. Create a unique session directory under the WSL Linux filesystem, for example `~/codex-sessions/<repo>-<timestamp>-<random>/`.
3. Use a clean, authorized source snapshot. On Windows PowerShell, do not pipe `git archive` bytes directly to `wsl.exe`; PowerShell can corrupt the binary stream. Write the archive to a temporary `.tar` file with `git archive --format=tar --output=<file> <commit>`, convert its path with `wslpath -a`, then extract it under `~/codex-sessions/`. For uncommitted user changes, copy only the needed tracked and explicitly authorized files; preserve their contents and never mutate the original checkout. Do not copy `.git`, `bin`, `obj`, `node_modules`, package caches, credentials, or unrelated prior-run artifacts.
4. Record the source commit and any included uncommitted files in the session notes. Do not reset or clean the user's checkout.

## Build and test

1. Inspect available tools and SDKs (`dotnet --list-sdks`, `pwsh --version`, `python3 --version`, `git --version`). Confirm the repository's required SDK/workloads exist before claiming a target is tested.
2. Restore dependencies sequentially. Use the repository's pinned SDK and documented commands; for .NET, set `MSBUILDDISABLENODEREUSE=1` and build/test with `--no-restore` after restore.
   - The repository `global.json` accepts .NET 10.0.100 and later SDKs via `rollForward: major`, so .NET 10 is used when installed, with .NET 11 as the fallback when no eligible .NET 10 SDK is available. This supports SDK 10 and 11 without rolling into .NET 12+. Confirm with `dotnet --version` from the snapshot root before restoring/building. The target framework remains `net10.0` unless a command explicitly selects another framework.
   - If testing an older snapshot whose `global.json` pins a later patch such as .NET 10.0.404, the installed .NET 10.0.115 and .NET 11.0.100 are insufficient under `latestPatch`. In that disposable snapshot only, preserve its original `global.json` as `global.json.codex-original` and write a valid temporary file selecting an installed SDK. Avoid deeply nested PowerShell/Bash/JSON quoting: create JSON with PowerShell `Set-Content -Encoding ascii` to a temporary file and copy it into WSL, then verify using `python3 -m json.tool global.json` and `dotnet --version`. This workaround does not verify the original SDK pin.
   - To verify with the repository's pinned .NET 10 SDK, install .NET 10 in Ubuntu and confirm `dotnet --version` resolves to the selected 10.0 SDK before restoring/building.
3. Run the narrow relevant test first, then the full applicable test suite. Include Linux-specific targets when supported. For WASM, verify `wasm-tools` is installed for the selected SDK before invoking the repository's documented WASM build/test commands.
   - To publish only the Linux x64 CLI, restore for that RID, then skip the CLI project's default multi-RID publishing target: `dotnet restore src/XPScript.Cli/XPScript.Cli.csproj -r linux-x64`, followed by `dotnet publish src/XPScript.Cli/XPScript.Cli.csproj -c Release -r linux-x64 --self-contained false --no-restore -m:1 -p:SkipUnifiedPublish=true -o publish/xpscript/linux-x64`. Without `-p:SkipUnifiedPublish=true`, Release publish also emits configured Windows and macOS packages; a Windows publish banner alone does not mean the Linux output failed.
   - For a small app run, set `DOTNET_ROOT=/usr/lib/dotnet` and `XPSCRIPT_TEMP_ROOT` to a directory inside the Linux snapshot, then invoke `./publish/xpscript/linux-x64/xpscript run <fixture.xps>`. Example XPscript source: `Sub Main()` / `Print "WSL_XPSCRIPT_OK"` / `End Sub`. The runner creates a temporary SDK project; keeping its temp root under the snapshot lets SDK resolution find that snapshot's `global.json`. The Linux-only publish and smoke run passed with SDK 10.0.115 in Ubuntu 24.04; the same smoke also passed with SDK 11.0.100. These checks verify CLI/app compilation and execution, not the full Linux test suite.
4. Keep output and temporary artifacts inside the current session directory. Do not share mutable build output across SDK versions or runs.
5. Preserve failed snapshots and logs for diagnosis. Delete only the current session after success, after verifying the resolved path is inside `~/codex-sessions` and contains the unique session marker. Never delete another run's files or follow symlinks.

## Report

Report the source revision, SDK/runtime versions, exact commands, test results, skipped targets and why, and any remaining session artifacts. A missing SDK, workload, emulator, or dependency is blocked/unavailable, never a pass. Stop only processes started by the current task.
