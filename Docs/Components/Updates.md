# Portal updates

`PortalUpdater`, `PortalInstallation` and `Installer` update the portal from its releases.

## Queuing

The new executable is downloaded beside the running one as `Markwardt.Portal.new`, with its version in
`update.queued`, and the apps are test-loaded with it. The modules that come with the portal are queued at its
version, in place of any they had waiting. Cancelling removes all of this.

## Restarting

Under systemd a restart is the process ending. Once the portal has stopped it keeps the running file as
`.previous`, writes `update.pending` and moves the new one into place; the next process then applies the
queued app updates. A portal that ended without stopping is swapped by `recover.sh`. The page shown while
restarting is the portal's only script: it asks until a different process answers.

Run without systemd, the portal rebuilds itself in the same process.

## Falling back

`recover.sh` runs before every start. The first start after an update leaves `update.attempted`; a second
start that still finds `update.pending` means the new version never finished starting, so `.previous` is put
back and `update.failed` is left for the old version to report. A version that runs removes both markers
before it starts any app, so an app cannot cause a portal update to be undone. A version that hangs is stopped
by systemd's start timeout and handled the same way.

## Development builds

Only a single-file executable updates itself; a build with its assemblies beside it does not.
