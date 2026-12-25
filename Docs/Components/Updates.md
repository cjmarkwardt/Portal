# Portal updates

`PortalUpdater`, `PortalInstallation` and `Installer` update the portal from its releases.

## The swap

The new executable is downloaded as `Markwardt.Portal.new` while the portal runs. Once the portal has stopped
it keeps the running file as `.previous`, writes `update.pending` and moves the new one into place.

## Falling back

`recover.sh` runs before every start. The first start after an update leaves `update.attempted`; a second
start that still finds `update.pending` means the new version never finished starting, so `.previous` is put
back and `update.failed` is left for the old version to report. A version that runs removes both markers.
A version that hangs is stopped by systemd's start timeout and handled the same way.

## Development builds

Only a single-file executable updates itself; a build with its assemblies beside it does not.
