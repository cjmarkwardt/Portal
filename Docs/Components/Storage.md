# Storage

`Spaces`, `SpaceMover`, `FileTree` and `Drives` in `App/src/Storage`, `Maintenance` and `MaintenanceControl` in
`App/src/Maintenance`, and `PortalBackups` in `App/src/Backups`, served by `StorageAdminApi` to the Storage tab.

## Spaces

A Space is a folder with a name, on any drive, that administrators define. Default, which is always there, is
`spaces/` in the data folder. Large data comes in groups, each assigned to a Space: the portal's message files and
backups, and those a module declares, which it can let be assigned item by item (as Dev does its suites). The
portal's database and programs, and each module's own data folder, stay where they are. A group's data is at
`<space>/<module>/<group>[/<item>]`, the portal's own under `portal`. The database records Spaces and what is
assigned to them; "none" and "same as the group" are recorded as choices too, so that a restore cannot bring back
an assignment that was taken away.

Every Space but Default holds a marker file, `.portal-space`, with its identifier. A folder without the right
marker counts as unreachable, so that the empty mount point of an unmounted drive is never written into, and
nothing is ever created in place of what cannot be reached. A folder with a marker is taken up again, also at a
new path, which is how a drive mounted elsewhere is pointed to. A Space cannot overlap the data folder or another
Space, and the portal's account has to be able to write to it. One is removed only while nothing is assigned to it
or kept in it; one that cannot be reached is only forgotten.

Each Space shows its free room. While that is under a minimum that administrators set (5 GB to start with),
uploads, imports, new suites, releases and portal backups that would go there are refused, so that a full disk
does not stop the portal and every module. Text and work sent back by runners are still taken, so that nothing done
is lost.

## Moving

Assigning data that already exists elsewhere is a move. It needs maintenance, and holds the gate that keeps
maintenance from being turned off and backups and restores from running. It is refused where the target already
has files or too little room.

Within one device, data is renamed, which takes no time or room. To another, or where a drive is mounted inside what
moves (which a rename would leave behind), it is copied. A rename that turns out to cross mounts after all is taken
back, and that data copied.

A move is journaled in the database and goes through three phases, resumed or undone after a restart:

1. **Copy**, of what is not renamed, into a folder beside the target named for the move. `cp -a --attributes-only` makes
   everything but the contents, keeping modes, times, links and hard links; each file is then read once, hashed
   and written. Once all is flushed to the drive, every copy is read back from it and its hash compared. A failure here
   removes only the copy.
2. **Place** renames the copies, or the data itself, into position, flushes that and records the new assignment. A
   failure before it is recorded removes the copies, and renames back what was renamed.
3. **Clean** removes from the old place only files that match the record. Anything added or changed since stays
   and is reported.

The records of what was copied are a file with a line for each in `moves/` in the data folder, what is in a folder
before the folder, and are never held in memory as a whole.

What a later move has made the data again is not deleted as the old copy of an earlier one. No link is ever
followed when deleting.

## Maintenance

The setting lasts through restarts and can carry a message to show. Only administrators can then log in and use
the portal; for everyone else its API refuses with the message, registration included. Every module is closed to all,
administrators too. Turning it on closes the portal and the modules at once, and only then tells the running
modules, stops their workers and restarts them idle, so that nothing is writing when a move or restore starts.
They are still started, so that an update made meanwhile is confirmed only if they start.
Turning it off restarts them again and passes on the accounts disabled meanwhile.

## Portal backups

Backups start once administrators give them a Space, apart from the Space of Dev's suite backups, which can be far
larger. A backup is a folder there, readable only by the portal's account since it holds password hashes and the
mail password: a consistent copy of the database (accounts, roles, settings, messages, avatars) and
`modules/<id>/`, written by each module's `Backup` hook (Dev's agents, runner registrations and list of suites).
Message files are left out, as they expire within a week. It is written under another name and renamed when
complete. One is made a day and seven are kept; a module that is disabled has its part carried over from the one
before. A failing backup, or a Space that shares the data's drive, is warned about, with a mark on the Storage tab.

A restore first checks the backup and makes a backup of what is there now (three of those are kept). The database
is taken back in one transaction, then each module's `Restore`, then accounts deleted since are deleted again from
the deletion list kept beside the backups, and the portal restarts. What describes this computer now rather than
then is kept: where Spaces are, the deletion list, sessions, push subscriptions, recent mail and the settings of
maintenance, local admin, updates and backups. Codes and password links are dropped.
