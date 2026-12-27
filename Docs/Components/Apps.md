# Apps

`AppManager`, `ModulePackage`, `CrashLog` and `AppFolders` install, update and keep track of apps.

## Installing

A module comes from the portal's release, as `<id>.dll`, or from a repository or release address of its own,
as `app.dll`. Either is downloaded into a staging folder and read there (manifest, module library, needed runtime)
before it is put in place and started. A first install stays installed when it does not start, because the
settings it needs can only be filled in once it is there.

## Modules that come with the portal

They are the `.dll` files of the portal's release, named by their labels. Only the release of one version is
read, never the latest: the running portal's to install, and the queued one's, if there is one, to update. A
release that no longer has a module leaves it at its version. `Bundle` remembers a release only once it has
the portal's executable, which is uploaded after the modules.

## Queuing an update

The new release is read, required to fit the portal that will be running after the restart (the queued one if
there is one), and test-loaded with that portal and the app's settings. Only then is it recorded as pending;
the running version is not touched. Cancelling removes the pending release.

## At start

Apps are started one after another once the portal is up, and requests for apps wait for that. For each:

1. If the portal ended while this app was starting, a pending version that did it is dropped; otherwise the
   app is turned off.
2. An app that unhandled exceptions were traced to three times within an hour is turned off.
3. A pending version takes the current one's place. If it no longer fits the portal (a portal update it needs
   was undone) it is dropped. If it does not start, the previous version is restored and started. An update of
   a stopped app is tried the same way and the app stopped again.

Turning an app on by hand forgets its crashes.

## Locking

Actions on one app are serialized, and choosing subdomains is serialized across apps.

## Folders

Under the data folder, `apps/<id>/` holds `releases/<version>/` (the module and what was unpacked from it),
`data/` (with `data/worker/` for a worker) and the log. The release before the current one is kept, older ones are removed. Only `data/` survives
a delete without purge. A log that grows past 5 MB is moved to `.1`. `crashes/` holds what is known about
apps that ended the portal.
