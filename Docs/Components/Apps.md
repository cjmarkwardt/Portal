# Apps

`AppManager`, `AppStore`, `CrashLog` and `AppFolders` keep track of the modules: whether each is enabled, its
subdomain and settings, and whether it runs.

## Enabled and disabled

A module the database does not know yet is added enabled, on its id as subdomain or the next free variation.
One that is disabled is closed and nothing of it runs, its worker included; its data stays.

## Subdomains

A module moves to another subdomain only once that address is seen to reach this portal, since another program
may have it. The one it leaves keeps answering for it (`app_addresses`), each with its own sign-in, until
another module is given that name, so that links and registered runners still work. A browser counts the new
address as a new site, so it asks again for push and for reaching a runner on its computer.

## At start

Modules are started one after another once the portal is up, and requests for them wait for that. For each:

1. If this version of the portal ended while the module was starting, it is disabled.
2. A module that unhandled exceptions were traced to three times within an hour is disabled.
3. Otherwise it is started. One that does not start stays off, with the rest running.

While an update is not yet confirmed, a module that ran before it and does not start undoes the update instead.
Whether a module ran is kept per module, and left as it was until the update is decided.

Once all have started the update is confirmed, and each running module is told through
`IPortalModuleHooks.Settled`, which is when it may do what the previous version could not live with.

Enabling a module forgets its crashes.

## Locking

Actions on one module are serialized, and choosing subdomains is serialized across modules.

## Folders

Under the data folder, `apps/<id>/` holds `built/` (what was unpacked from the module), `data/` (with
`data/worker/` for a worker) and the log. A log that grows past 5 MB is moved to `.1`. `module-crashes/` holds
what is known about modules that ended the portal.

## Database

The `apps` table keeps columns earlier portals used, since a failed update runs the previous version on the same
database.
