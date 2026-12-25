# Apps

`AppManager`, `AppPackage`, `IAppRunner`, `HealthProbe` and `AppFolders` install, update and run apps.

## Installing and updating

A package is downloaded and unpacked in a staging folder and checked there (manifest, entry assembly,
needed runtime) before anything is replaced. After a switch the app is started and must answer
`/_portal/health`; otherwise an update goes back to the installed release. A first install stays installed
when it does not start, because the settings it needs can only be filled in once it is there.

The release before the current one is kept, older ones are removed.

## Locking

Actions on one app are serialized, and choosing subdomains is serialized across apps.

## Folders

Under the data folder, `apps/<id>/` holds `releases/<version>/`, `data/`, the settings and environment files
and the log. Sockets are in the runtime folder. Only `data/` survives a delete without purge. Logs are copied
aside and emptied in place when they grow past 5 MB.

## Keys

Each start gives the app a new key for the portal's API, written to its environment file; the database
keeps its hash.
