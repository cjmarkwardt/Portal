# Apps

`AppManager`, `AppStore` and `AppFolders` keep track of the modules: whether each is enabled, its subdomain and
settings, and whether it runs.

## Enabled and disabled

A module the database does not know yet is added enabled, on its id as subdomain or the next free variation.
One that is disabled is closed and nothing of it runs, its worker included; its data stays. Enabling one that
does not start leaves it disabled, with the reason.

## Subdomains

A module moves to another subdomain only once that address is seen to reach this portal, since another program
may have it. The one it leaves keeps answering for it (`app_addresses`), passkeys included, until another module
is given that name, so that links and registered runners still work. A browser counts the new address as a new
site, so it asks again for push and for reaching a runner on its computer.

## At start

Modules are started one after another once the portal is up, and requests for them wait for that. A module is
part of the portal, so one that does not start fails the portal's start: the process ends, and after an update the
previous version is put back.

Once all have started the update is confirmed, and each running module is told through
`IPortalModuleHooks.Settled`, which is when it may do what the previous version could not live with.

## Locking

Actions on one module are serialized, and choosing subdomains is serialized across modules.

## Folders

Under the data folder, `apps/<id>/` holds `built/` (the unpacked worker), `data/` (with `data/worker/` for a
worker) and the log, `app.log`. A log that grows past 5 MB is moved to `.1`.
