# Codex Execution Policy

## Purpose

This document defines the actions Codex may take while working in this project. It is intended to be linked from `AGENTS.md` so the same boundaries apply throughout the repository.

## Authorized development work

Codex may use internet access as needed for development tasks, including retrieving documentation and project dependencies. Codex may use the following tools when they are already installed and available:

- Git
- Graphify
- Playwright
- Windows Subsystem for Linux (WSL)
- .NET SDKs 10 and 11
- NuGet restore
- MSBuild
- Android emulator and Android build/compiler tools (adb tool)
- PowerShell and Python for project-related scripts (but same apply for these scripts regarding installation and changing windows settings)

Use these tools only in support of the user's task and within the project or other explicitly relevant locations.

## Approval and execution prompts

Follow the active Codex sandbox, approval, and operating-system controls. A written policy does not grant capabilities that the session or machine has not granted. If Codex displays an approval prompt, request approval through that prompt and wait for the user's decision. Do not evade prompts by changing command forms, nesting commands, using another shell/runtime, or delegating the same action to another tool.

## Software installation and Windows settings

Codex is **not authorized** to install, upgrade, or remove software on the machine, including developer tools, SDKs, workloads,  System Path, User Path,Packages installed globally, or system components. Codex is also **not authorized** to change Windows settings, system configuration, security controls, environment variables, **registry**services, drivers, WSL configuration, emulator/device configuration, or machine-wide/user-wide tool configuration.

If a task cannot proceed because a required tool is missing, a dependency requires a machine-wide installation, or a Windows setting must change, stop before making that change and explain what is needed. Ask the user to perform or explicitly authorize that specific change. Do not treat permission to use a tool as permission to install or configure it.

Project-local dependencies and generated build artifacts may be restored or created as part of the task when the restore/build command is scoped to the project and does not modify machine-wide state. If the command would install globally or change machine settings, ask first.

## Data, source control, and external effects

- Read and modify project files needed for the requested work, subject to the active filesystem sandbox.
- Do not delete user data or overwrite unrelated files. Before a necessary destructive or difficult-to-reverse change, explain the target and impact and obtain approval.
- Git commands may inspect status, history, diffs, and branches and may make local project changes needed for the task. Do not rewrite shared history, change remotes, push, publish, deploy, or create external releases without explicit authorization for that action.
- Do not access, print, or transmit credentials, tokens, private keys, or unrelated personal data. Do not send project contents to external services except where required by the task and permitted by the active session controls.
- Do not weaken security protections, disable endpoint protection, bypass execution policy, or circumvent access controls.

## Network use

Internet access is authorized for task-related development, such as reading technical documentation and restoring project dependencies. Use the network only through the session's configured access. Do not use it to upload source code, secrets, or private data unless the user specifically requests that transfer and the destination is clear.

## If blocked

When a command is denied, a tool is unavailable, or work requires a prohibited machine change, stop that part of the task. Report the exact capability or change needed and continue with any independent work that remains possible. Never claim a tool was used or a build succeeded unless it actually ran successfully.

## Monitor and halt any goal if found
If the User Path exceeds 1024 entries as is growing between each run
If system free storage is below 1 GB
If system Free Memory is below 500 MB
