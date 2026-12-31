# Dev's runner

`Apps/Dev/Runner/` runs on a person's own computer. It is built into the module, installed by a script Dev serves,
starts with the computer's session and updates itself from Dev. It asks Dev for work, so nothing needs to reach the
computer from outside.

## Reaching it from the browser

Running actions and managing the runner of the computer one is at must not depend on an account, so Dev's page talks to
the runner directly, on a fixed set of loopback ports. The runner answers only requests from Dev's own origin, naming a
loopback host, from a connection of the operating system user it runs as. The browser may first ask the person to allow
the site local network access, which the page needs.

A runner follows Dev to a new address while the old one still answers. It learns the new one only from Dev, asked at the
address it knows when it starts, with each answer to its polls, and when a page from another origin calls. It takes it
once Dev answers there with that same address, never going from HTTPS to HTTP. A runner too old to follow gets there by
updating itself, which the old address serves too.

Registering the computer to an account starts there too: the page gets a short-lived pairing code from Dev and hands it
to the runner. A local action is handed over the same way, as a ticket that signs in for that one run, so it works on a
runner registered to no account.

A registration's sign-in can only fetch what its user may see and send back the results of its own jobs, since the
scripts it runs could read it.

## While Dev is away

A runner holds what it has to send (reports, results and built files) and tries again for hours while Dev does not
answer, as in maintenance or an update, so work finished meanwhile is not lost.

## Runs

A run restores and builds its script, then runs it, as separate processes, so that what each prints is seen.
Restoring and building may take ten minutes together, and leave no build server behind, which would hold the step's
output open. The script has no limit. Where NuGet cannot be reached over IPv6 while it can over IPv4, IPv6 is turned
off for the script and what it starts. A run is stopped from Dev's page, which also tells the runner of that computer;
any other runner learns it from Dev refusing its next report, sent every few seconds.

## Working folders

It keeps a folder for each line used, which runs of the line, its releases and its changes switch between by writing
only the files that differ, so build output and import caches stay. It records the size and time of what it wrote,
and reads again only files where those differ. A replaced file gets the current time, since build tools go by times.
While something runs from a folder another is cloned from it, so no run waits, and two idle ones are kept for a line.
A run can be asked to start clean.

A content is kept in the runner's store only while no folder holds it, and is copied from a folder that does rather
than fetched again. Nothing is removed that cannot be fetched or built again.

Where the runner is on Dev's own computer it fetches files from the portal's port directly. It first has what answers
there prove it knows the token, so that the token is never sent to another program.

The first fetch of a large product takes many minutes, so an action's run shows what the runner is doing and how far
the download is. Dev takes a run whose runner has asked for and reported nothing for two minutes to be lost. What has
arrived stays, so running again continues from there. Actions run with the user's rights, with the desktop session's
display even when the runner started before anyone signed in.

## Release scripts

A runner with an engine also runs Check, Build and Deploy of releases, with no AI, through the same worker and isolation.
Check and Build start from an empty copy of the release's source, Deploy from an empty folder with the release's files and
the approved script. What the script prints is sent as it comes, the files it hands back when it ends, and everything
brought for it is then removed.

## Engines

For AI work it runs the same worker the server does, isolated the same way, brings the change's files to it and sends
what the AI altered back to Dev, also with each status update. Each account's work is kept apart from the others'. It
also answers what only it can: a provider's models, sign-in and usage, one-off questions to an engine, and images. It
installs the tool an engine's provider needs, and keeps each sign-in and API key on the computer.

The folder it prepared is given up once the worker has the files. When a change is merged or cancelled Dev tells it to
remove its copy and environment (a cancelled one's conversation stays), except that the copy of the change last merged
into each line is what the next one there starts from, so build output is not built again. When a suite from before
Spaces is deleted Dev tells it to remove everything it keeps for that suite, once it runs a version that knows how.

A computer has to be ready for isolation before an engine can be added. The virtual machine is there only while some
registration has an engine; image engines need none. CPU, memory and disk limits are the computer's, set on it and
shared by every registration. The page reads what is in use now from the runner it can reach: processor time sampled
over half a second from the virtual machine, without starting it, and from the programs the runner started, the memory
that limit counts, and each suite's disk, the limit being for one. An older runner does not say until it has updated.
A runner with an engine or image engine has its user's services linger, so it starts with the computer and keeps running
signed out, or shows the command that makes it. Engines need Linux; on Windows the runner only runs actions and is not
registered.
