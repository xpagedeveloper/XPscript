# Graphify on Windows

The Codex PowerShell process may omit the uv tool executable directory from PATH. First check `Get-Command graphify`. For this installation the executable is under `%APPDATA%\uv\tools\graphifyy\Scripts`; add that directory to both the current process PATH and the user's persistent PATH, avoiding duplicate entries. The Graphify skill contains the PowerShell snippet. Then invoke `graphify query` or `graphify update .` by command name and verify it resolves to the expected `graphify.exe`.

Do not reinstall Graphify just because the command was missing from PATH. If the resolved executable reports `uv trampoline failed to canonicalize script path`, investigate that launcher error separately; it is distinct from PATH resolution.
