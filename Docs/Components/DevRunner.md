# Dev's runner

`Apps/Dev/Runner/` runs on a person's own computer, Linux or Windows. It is built into the module, installed by a script
Dev serves, starts with the computer's session and updates itself from Dev, and it gets the .NET SDK itself where there
is none, and git: on Windows a portable one beside itself, on Linux by the distribution's package manager where that
asks nothing, and else it says what to install. It uses none of the computer's git settings. It asks Dev for work, so nothing needs to reach the computer from outside: it holds an idle request to Dev for
each registration, engines or not.

## Registrations

Having a runner is a matter of the computer, not of an account: actions need nothing registered. An account registers a
computer once, on that computer, and several accounts can register the same one, each with engines of its own on it that
the others neither see nor change. Engines exist only on registered runners. Unregistering, possible from anywhere,
takes the runner's engines out of every agent; a runner that is off learns it when it next connects, and then forgets
that account's keys, logins and files.

## Reaching it from the browser

Running actions and managing the runner of the computer one is at must not depend on an account, so Dev's page talks to
the runner directly, on a fixed set of loopback ports. The runner answers only requests from Dev's own origin, naming a
loopback host, from a connection of the operating system user it runs as. The browser may first ask the person to allow
the site local network access, which the page needs; where the browser blocks it, the page says so instead of offering
setup. On a platform that cannot have a runner (a phone, a Mac) the page does not ask. A computer not registered to the
account is shown all the same, with Register for those who may. An unregistered runner has no connection to Dev, so it
learns of a new version when a page talks to it.

A runner follows Dev to a new address while the old one still answers. It learns the new one only from Dev, asked at the
address it knows when it starts, with each answer to its polls, and when a page from another origin calls. It takes it
once Dev answers there with that same address, never going from HTTPS to HTTP. A runner too old to follow gets there by
updating itself, which the old address serves too.

Registering the computer to an account starts there too: the page gets a short-lived pairing code from Dev and hands it
to the runner. A local action is handed over the same way, as a ticket that logs in for that one run, so it works on a
runner registered to no account.

A registration's login can only fetch what its user may see and send back the results of its own jobs, since the
scripts it runs could read it.

## Files to and from Dev

Files travel as git packs and Git LFS contents at addresses of Dev's for runners, so only what the other side lacks is
sent, and each is checked as it arrives. A state comes as one commit without its history, and what the AI altered goes
back as one on top of it, which Dev checks as a whole before it keeps it. Large ones go in parts and go on from the
last part after a restart of either side, also in a later job. Nothing has a time limit while it moves. Git LFS itself
is not needed. A runner gets work only once it is on Dev's version. What one of another version still finishes is done
again where it cannot say all this version asks, such as whether a merge was rejected.

## While Dev is away

A runner holds what it has to send (reports, results and built files) and tries again for as long as Dev does not
answer, as in maintenance or an update, so work finished meanwhile is not lost. It asks for work again within half a
minute. A push whose large files Dev no longer knows it wanted is sent again.

## When the runner restarts

What it was doing is not taken up from its own records, since Dev may have given it to another meanwhile: its worker
drops the jobs it kept, and Dev hands them out again. What the AI altered since the last push is still in the change's
copy, and stays there for the next work on it as long as Dev's state is the one it was made on. Where Dev has moved on,
as after a backup was restored, its state counts. A job stopped with the runner is never reported as failed. Where only
the worker stops, the runner starts it again and the same jobs go on.

## Runs

An action's script runs without the runner asking first, also one that changed. The runner sends the output to Dev
itself, so a run goes on if the page closes.

A run restores and builds its script, then runs it, as separate processes, so that what each prints is seen.
Restoring and building may take ten minutes together, and leave no build server behind, which would hold the step's
output open. The script has no limit. Where NuGet cannot be reached over IPv6 while it can over IPv4, IPv6 is turned
off for the script and what it starts. A run is stopped from Dev's page, which also tells the runner of that computer;
any other runner learns it from Dev refusing its next report, sent every few seconds.

## Working folders

The runner stores the local files of suites, products and changes, for actions and engines alike; nobody picks or
manages where, and Dev offers no way to open the folders.

It keeps each product's git data once, and a folder for each line used, which runs of the line, its releases and its
changes switch between by writing only the files that differ, so build output and import caches stay. A replaced file
gets the current time, since build tools go by times. While something runs from a folder another is cloned from it, so
no run waits, and two idle ones are kept for a line. A run can be asked to start clean, which removes what earlier
runs left and restores what they altered. Symbolic links are left out, so that none leads out of the folder.

A Git LFS file is fetched straight into the folder, or copied from another that holds it, and not kept a second time.
Nothing is removed that cannot be fetched or built again. What versions before this layout kept is dropped once.

Where the runner is on Dev's own computer it fetches files from the portal's port directly. It first has what answers
there prove it knows the token, so that the token is never sent to another program.

The first fetch of a large product takes many minutes, so an action's run shows what the runner is doing and how far
the download is. Dev takes a run whose runner has asked for and reported nothing for two minutes to be lost. What has
arrived stays, so running again continues from there. Actions run with the user's rights, with the desktop session's
display even when the runner started before anyone logged in.

## Release scripts

A runner with an engine also runs Check, Build and Deploy of releases, with no AI, through the same worker and isolation.
Check and Build start from a clean copy of the release's source, Deploy from an empty folder with the release's files
and the approved script; files made on the same runner are not fetched back. What the script prints is sent as it comes, the files it hands back when it ends, and everything
brought for it is then removed.

## Engines

For AI work it runs the same worker the server does, isolated the same way, brings the change's files to it and sends
what the AI altered back to Dev, every five minutes and at the end. Each account's work is kept apart from the others'. It
also answers what only it can: a provider's models, login and usage, one-off questions to an engine, and images. It
installs the tool an engine's provider needs, says when that is missing or too old, and keeps each login and API key on
the computer.

A command that starts a model server when it does not answer runs as the computer's user, so only that user sets it,
with the runner's own command: `dev-runner model-server <address> <command>` in the runner's folder, where an empty
command removes one and no arguments list them. It is kept by the server's address for every registration
(`model-servers.json`, readable by the user alone). Neither Dev nor its pages can set or read it; Dev only hears which
engines have one.

When a change is merged or cancelled Dev tells it to
remove its copy and environment (a cancelled one's conversation stays), except that the copy of the change last merged
into each line is what the next one there starts from, so build output is not built again. When a suite from before
Spaces is deleted Dev tells it to remove everything it keeps for that suite, once it runs a version that knows how.

A computer has to be ready for isolation before an engine can be added. The virtual machine is there only while some
registration has an engine, and two weeks longer, so that adding one again fetches nothing; image engines need none. A runner with an engine or image engine has its user's services
linger, so it starts with the computer and keeps running logged out, or shows the command that makes it. Engines need
Linux; on Windows the runner only runs actions and is not registered.

## Limits

CPU, memory and disk limits are the computer's, set only on it and shared by every registration. They cover engines'
work and release scripts, not actions; the server has none to set. Each is shown against what the machine has. A limit
left at its default is stored as none, so that it goes on following the machine. A suite's disk image only ever grows,
so a lower disk limit holds only for new suites.

The page reads what is in use now from the runner it can reach, every few seconds while shown and visible: processor time
sampled over half a second from the virtual machine, without starting it, and from the programs the runner started, the
memory the limit counts, and each suite's disk. The disk limit being for one suite, the fullest is shown, with the rest
listed on request, a suite the account cannot see without its name. An older runner does not say until it has updated.
