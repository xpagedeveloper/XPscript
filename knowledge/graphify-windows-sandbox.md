# Graphify on Windows

The Codex PowerShell process may omit the uv tool executable directory from PATH. First check `Get-Command graphify`. Never change the current-process, user, or system PATH unless the user explicitly instructs you to. For this installation the executable is under `%APPDATA%\uv\tools\graphifyy\Scripts`; invoke that existing `graphify.exe` by its absolute path for `query` or `update` commands.

Do not reinstall Graphify just because the command was missing from PATH. If the resolved executable reports `uv trampoline failed to canonicalize script path`, investigate that launcher error separately; it is distinct from PATH resolution.
