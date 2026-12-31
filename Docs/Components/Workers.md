# Workers

`WorkerHost` runs the program a module brings beside itself. `ModuleHost` starts it after the module's background work,
stops it when the module is disabled, and removes it when a new version of the module has none.

## Under systemd

Each is a user unit, `portal-worker-<id>.service`, restarted whenever it ends. The unit names the version's
own unpacked files, so it is rewritten and restarted only when something in it changed or it is not running: a portal
restart alone leaves the worker running. It is enabled, so it also starts with the machine.

## Without systemd

The worker is a child process, restarted when it ends, and ends with the portal.

## Socket

The socket is in the worker's data folder. A Unix socket path is limited to 107 bytes, so for a deeper data
folder it moves to a short folder named after a hash, under the runtime directory or `/tmp`. The folders are
the portal account's only.
