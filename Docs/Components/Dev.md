# Dev

`Apps/Dev/` is the module people collaborate in: it holds suites, products, changes, people, releases and
notifications. It never runs AI or git itself; a worker does, which the module tells what to do and follows.

## Records

Records are JSON documents in SQLite: `dev.db` in the module's data folder for what is for all of Dev, and a
`suite.db` in each suite's own folder, so that a suite and everything of it sits on the drive chosen for it. They
are held in memory and changed one at a time. A change that throws is undone, and one that succeeds is saved
whole. The schema is one table, so it only ever grows.

Secrets and engine API keys are stored as they are in the suite's records, so its backups hold them.

## Addresses

Records refer to each other by permanent identifiers (GUIDs). Addresses are readable, each inside the one above:
`suites/<id>/products/<id>`, then `changes/<number>`, `lines/<major.minor>` or `releases/<version>`. Suites and products have a URL ID that whoever may set them up or create them chooses and
changes (generated when left empty): a suite's is unique on the server, a product's within its suite. Changes are
numbered per product, and no number is used twice.

A renamed ID is not kept: old links stop working, or open whatever takes it next. So what is stored or given to
other programs (notices, invites, downloads, the release API) uses the permanent identifiers, and an address made
of those (`changes/<guid>`) always works and is replaced by the readable one. A version that was tried more than
once opens the attempt that came out, else the newest; the others keep their `releases/<guid>` address.

## Rolling products

A rolling product is its one line. The line is in the records like any other, but nobody sees or chooses it: its
address is the product's (`lines/main` and `lines/<guid>` lead there), and its files are `.../products/<id>/files`.
Its changes are always on it, including ones saved without a line. The product's page is the line's: board,
releases, uses and instructions. What only maintained products can do, such as replicating, is left out.

## Talking to the worker

A request that belongs to a change of state is saved with it and sent afterwards, in order, so a worker that is
away or restarting gets it when it is back. Nobody waits long for a worker that is slow to take one, a pause goes
ahead of all but the start of its own job, and pages ask the worker nothing they can be shown without. What happens to a job comes back as numbered events that the module
asks for. After a restart of either side the module compares the jobs it expects with the ones the worker holds,
and starts again what was lost.

A prompt the AI never received, such as one whose work failed while being set up, is kept and given again rather
than replaced by a request to continue.

## Changes

One state machine moves changes, whether a person, a job's result or the scheduler asks. The scheduler does what
is due at a time: resuming paused work, change cycles, queued merges, releasing abandoned prompt locks and
backups.

## Permissions

Each request finds its suite, product or change through one guard, which answers for what a person may not see as
though it were not there. Portal permissions cover only what no suite's table can: creating suites, Dev's own
settings and inviting people who have no account.

## Releases

A release is built by the worker from a line: the check, the AI fixing what it finds, publishing and the summary.
Its files are plain files in the suite's folder, so they download without the worker.

Software reads them from `api/releases/<suite>/<product>/`: `latest` (optionally `?major=` and `?minor=`),
`<version>` and `<version>/files/<name>`. A product whose downloads are not public takes a download token, as a
bearer token or `?token=`; only its hash is kept. A portal installs modules through this API.

## Backups

A backup is a folder holding the suite's repositories as ordinary bare git repositories, its large files as plain
files, its release files, attachments, run results and records, with a note on how to read it without Dev. The records are written
last, so a folder that has them is whole. The newest seven are kept. A suite without a backup folder has none.

Restoring a suite in place keeps its URL IDs and change numbers of now. One made again from a backup gets a new
URL ID, with a notice, if another suite has its old one.

## Choosing folders

Browsers give a page neither the server's folders nor the path of anything picked in their own dialog, so the
web app has a dialog of its own, listing folders over the API. Dev runs as the portal's account and cannot give
itself access to another's files, so instead of failing when something is created it asks the kernel up front
(which counts access lists) and shows the commands an administrator of the computer runs. Those open as little
as they can: folders on the way only for passing through, and nothing recursive where Dev is to write.

## Web app

`Client/` is a Blazor WebAssembly app. It sends requests as JSON to `api/rpc/<request>`, with the records of
`Shared/` compiled into both sides, and waits on a number that moves with every change to know when to read
again. Every rule is enforced by the module.

The addresses of suites and what is in them all lead to one page (`Entity`), which asks the module what the
address names and shows that, at its readable address.

The sidebar follows where the viewer is: Portal, Dev, suite, product, line (of a maintained product), change, each
inside the one before.
It lists the levels above, then the current one with its menu and, on a suite, a search box. Releases, runs
and files are shown inside the level they belong to. The menu holds everything that only moves between views,
so a page shows one thing with its own actions, and the address alone says which: the sidebar is worked out
from it (`Places`), apart from the page.

Every page starts with the same head (`PageHead`): a link up to the level above, what it is with its state, and
its actions. Only what is done next is a button there; the rest is in the menu beside them (`More`). A file view
or a run goes up to what it belongs to rather than to the level around it. The link is a component of its own,
because the place changes before a page has read what it shows, and the rest of the head must not render between.

A change keeps its facts and automation in a panel beside the discussion or the AI's work, hidden behind a
button where there is no room for both, and what is written next stays at the bottom of the window. A suite
starts with what waits for the viewer, and a line or a rolling product with its board, since that is what each is opened for.

Notifications use browser push, so they arrive with the page closed.
