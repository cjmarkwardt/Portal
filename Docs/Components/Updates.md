# Portal updates

`PortalUpdater`, `PortalInstallation` and `Installer` update the portal, and its modules with it, from its
releases.

## Queuing

The new executable is downloaded beside the running one as `Markwardt.Portal.new`, with its version in
`update.queued`, and the enabled modules are test-loaded with it. Cancelling removes both files.

## Restarting

Under systemd a restart is the process ending. Once the portal has stopped it keeps the running file as
`.previous`, writes `update.pending` and moves the new one into place. A portal that ended without stopping is
swapped by `recover.sh`. The page that asked for the restart polls until a different process answers.

Run without systemd, the portal rebuilds itself in the same process.

## Falling back

`recover.sh` runs before every start. The first start after an update leaves `update.attempted`; a second
start that still finds `update.pending` means the new version never got through starting, so `.previous` is put
back and `update.failed` is left for the old version to report. A version that hangs is stopped by systemd's
start timeout and handled the same way.

The new version removes both markers only once its modules have started. A module that ran before and does not
start has it end itself for the script to put the old version back, with the reason written into
`update.pending` for that version to show. A module that takes the portal down while starting is undone the same
way, the module being named there before it starts. While the markers are there, no further update is queued and the
portal page refuses to restart. A portal stopped by someone in that time removes `update.attempted`, so that the
new version is tried again instead of being taken for failed.

## Development builds

Only a single-file executable updates itself; a build with its assemblies beside it does not.
