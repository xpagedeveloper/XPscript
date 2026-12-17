# XPScript service installation

`xpscript service install` registers an existing executable with the native
service manager. It does not compile `.xps` source into a service host or add
service lifecycle hooks to a compiled XPscript program.

```text
xpscript service install <executable> --name NAME --display-name "DISPLAY NAME" [--start auto|manual|disabled]
```

The command supports Windows Service Control Manager, Linux systemd, and macOS
launchd. `--name` and `--display-name` are required; `--start` defaults to
`manual`. Installation refuses to overwrite an existing service with the same
internal name. See [the CLI reference](cli-reference.md#xpscript-service-host-installation)
for the exact behavior and platform mappings.

Compiling an XPscript `.xps` file with service lifecycle hooks, interval jobs,
graceful stop handling, and native service hosting is not currently supported.
