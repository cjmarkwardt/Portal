# Dev

`Apps/Dev/` is the module people collaborate in: it holds suites, products, changes, people, releases and
notifications. It never runs AI or git itself; a worker does, which the module tells what to do and follows.

## Records

Records are JSON documents in SQLite: `dev.db` in the module's data folder for what is for all of Dev, and a
`suite.db` in each suite's own folder, so that a suite and everything of it sits on the drive chosen for it. They
are held in memory and changed one at a time. A change that throws is undone, and one that succeeds is saved
whole. The schema is one table, so it only ever grows.

Secrets and engine API keys are stored as they are in the suite's records.

## Addresses

Records refer to each other by permanent identifiers (GUIDs). Addresses are readable, each inside the one above:
`suites/<id>/products/<id>`, then `changes/<number>`, `lines/<major.minor>` or `releases/<version>`. Suites and products have a URL ID that whoever may set them up or create them chooses and
changes (generated when left empty): a suite's is unique on the server, a product's within its suite. Changes are
numbered per product, and no number is used twice.

A renamed ID is not kept: old links stop working, or open whatever takes it next. So what is stored or given to
other programs (notices, invites, downloads, the release API) uses the permanent identifiers, and an address made
of those (`changes/<guid>`) always works and is replaced by the readable one. A version that was tried more than
once opens the attempt that came out, else the newest; the others keep their `releases/<guid>` address.

## Product names and folders

A product's files are in a folder of their own in every copy that work and actions see, beside those of the products it
uses, so code reaches them by folder name. That name is therefore set once, from the product's first name, and renaming
never moves it. It is what the worker and the runner are sent, and the AI is told it along with the name. Only the
product's settings show it. A product from before names could change has none recorded, and its name stands in until
its first rename writes it down.

## Single product suites

A suite can show only its one product. It stays a suite underneath, so nothing below it works differently, and the
switch can go back and forth.

What both levels have (roles, access, default engine, labels) lives on the suite. Turning the switch on moves what was
set on the product up there, pinning on retired products whatever held on them, so that nobody's access to them changes.
The product takes the suite's name and URL ID and afterwards only follows them: requests that would set any of this on
the product are refused, and those that merely name it mean the suite. Turning the switch off therefore gives back the
suite's page, but not what differed before. Restoring a retired product turns it off.

The suite's address resolves to the product for whoever sees it, and the web app gives the product's page and sidebar
what the suite's have. A new one is made with its product, or not at all: if the repository cannot be made or an import
is cancelled, the suite and its folder go too. While it imports, it is listed as importing and its page offers only to
cancel. A failed import keeps the suite, with only trying again or deleting it, which removes the suite.

## Rolling products

A rolling product is its one line. The line is in the records like any other, but nobody sees or chooses it: its
address is the product's (`lines/main` and `lines/<guid>` lead there), and its files are `.../products/<id>/files`.
Its changes are always on it, including ones saved without a line. The product's page is the line's: board,
releases, uses and instructions. What only maintained products can do, such as replicating, is left out.

## Retired lines

A maintained product's line has a state of its own, apart from the product's: a retired product leaves its lines as
they are, and what a view calls a line's state counts both. What starts work on a line asks `Guard`, which refuses a
retired one, and so does the scheduler before it starts anything by itself. Unlike retiring a product, retiring a
line keeps its release files, since versions already out may still be downloaded after their line is closed.

A major line is not a record, only what its minor lines share. Retiring or restoring one is one request for all of
them, so that a refusal of any leaves them all as they were.

## Talking to the worker

A request that belongs to a change of state is saved with it and sent afterwards, in order, so a worker that is
away or restarting gets it when it is back. Nobody waits long for a worker that is slow to take one, a pause goes
ahead of all but the start of its own job, and pages ask the worker nothing they can be shown without. What happens to a job comes back as numbered events that the module
asks for. After a restart of either side the module compares the jobs it expects with the ones the worker holds,
and starts again what was lost.

A prompt the AI never received, such as one whose work failed while being set up, is kept and given again rather
than replaced by a request to continue.

The worker asks a subscription for its usage through Live AI. Live AI misses the reset times of some of Claude's
reports, so for a window that has none the worker reads Claude Code's `/usage` itself.

## Changes

One state machine moves changes, whether a person, a job's result or the scheduler asks. The scheduler does what
is due at a time: resuming paused work, change cycles, queued merges, releasing abandoned prompt locks and
backups.

A change cycle names any number of engines, local ones too, and its changes are put on them in turn. One that cannot
work at the time (gone, not ready, at its limit or closed to whoever set the cycle up) is passed over, and the turns go
on from the one after whichever was used. With none named it uses the default engine.

A move to another engine can be cancelled until it is done, and is by itself when the engine it goes to leaves the
suite. The change stays on the engine it had.

A report is a discussion, a prompt or both, kept apart: the discussion is what people read, and the AI is sent only
prompts. It can settle at once what its reporter's permissions would let them settle afterwards: engine, model,
effort, labels, auto complete, auto merge and starting the work on the prompt. All of it is checked before the
change is made, so a refusal leaves none.

The AI titles and labels a change. A new one is described from its report and first prompt alone, by a short job with a
conversation of its own, which runs beside any work. After that the replies of work and merges end with lines
saying what the change now is, which are taken from the reply, so revising costs no further job and is done
before an auto merge. What a person set is left alone, and then not asked for. It only picks among the labels
there are.

Labels change only by people. Asked for suggestions, the module puts one question to the default engine through the
worker (no job, files or kept conversation), with the titles and reports of the latest changes, and keeps only the
lines of the answer that could be saved as they are. Nothing is stored: each one is approved by saving it.

## Behind and updating

A change starts from the commit its line was at when the change was made, or when its line was chosen, which the
worker records as the change's branch. Work on the server and on a computer, and reading its files, all use that
branch, so what is merged later is missing from the change until an update rather than overwritten by work done on
older files. What its line uses is read at its latest, as nothing records it.

Which merged changes a change lacks of its line is read by the worker from git: the changes marked as merged that the
line has and the change's branch does not. The module keeps them, so lists need not ask, and has them read again when a
merge or a release's fix lands, after an update and on reaching the worker again. A landing is also added to them at
once, so that nothing counts as having it in the meantime.

A change with no file edits is updated by moving its branch, and its copy if it has one, to the line: at once, with no
AI, so whatever its engine. Only the worker knows whether a copy holds edits, as work that was paused or failed leaves
them uncommitted, so it decides, and the module starts the update below where it finds some.

That update is a merge stopped short: the worker takes the line into the change's copy, the AI resolves, and the result
is committed on the change alone. It runs on the change's own engine, so the AI that knows the change keeps knowing
its files. For a local engine the server's worker makes the merge and commits it unfinished for the runner to fetch,
and takes what the runner sends back in as the result. Either way the change goes back to the state it was in, paused work included, except that a failed one
is complete again, its failure being about other files. A failed or stopped update leaves the files as they were.

## Engines and runners

A server engine belongs to a suite. A local engine belongs to a person and lives on a runner they registered: it is
defined and edited from the Runner page on any computer, added by them to the suites they are a developer in, and has
the same options and one usage limit in all of them. The suite only records that it is there and whether others may put
changes on it. It leaves when they or an owner take it out, when the suite turns local engines off, when they stop being
a developer anywhere in it, or when it or its runner is removed. Work cut off by that leaves its change paused, to be
moved. A local engine never merges, as it is trusted less than a server one and a merge alters the line.

A runner is registered once for each account that uses it, each with its own token and engines. It holds one request
open for each, which the module answers only when something is queued for that registration: work, a pause or cancel, a
question about models, usage or sign-in, or a change to its engines. Such a question, with any API key it needs, waits
in memory until the runner takes it and answers from its worker. API keys of local engines stay on the runner.

Every subscription engine has a sign-in of its own, so that engines under different subscriptions work at the same
time, and a new one may take that of another. It is signed in from the engine's dialog, wherever it runs. An engine
from before engines had their own keeps using the server's, which only whoever may set up Dev signs in or out.

## Instructions

A suite has one text of instructions for each kind of AI work (work, merge, update, release and reports), which a
product can add to. Work instructions also go to the other work that writes code. They are records, not files, so a
change cannot alter the ones it is judged by. Where merge instructions exist, the merge AI may reject the change with a
reason. That fails it without moving the line, and it stays rejected until a prompt's work alters its files, unless a
manager merges it despite that.

## Dependencies

A change waits for each change it depends on to be merged and in its files. That is why the module keeps which changes
are missing rather than how many: a merge on the same line is only in the files after an update, one of another product
as soon as it is merged. A strict dependency holds back all AI work that alters the files (prompts stay queued, loops
and resuming wait), a loose one only completing and merging. Work already running when one is added is left to finish.

One step (`Unblock`) takes changes on, after a merge, after their dependencies are edited and on each tick: it runs what
was queued, completes and merges what was set to, and starts an update where only that stands between a change and
something waiting on it (queued prompts, a loop, a resume, or auto complete or merge of work done). This is the only
update nothing asks for. It runs as whoever that is, and one that failed or was stopped is not started again until
something more is merged.

## Permissions

Roles are fixed, so what may be done is one map from each action to the lowest role that may do it. Only two things
are set per suite and product, the role that gets the source and whether releases are public, and a member's role can
be set per product. Each request finds its suite, product or change through one guard, which answers for what a
person may not see as though it were not there. Portal permissions cover only what no suite role can: creating
suites, Dev's own settings and inviting people who have no account.

A suite whose roles could still be edited is carried over once, when loaded, to the nearest fixed roles and access
that give nothing more. Its old tables stay in the records unread.

Viewing as a lower role is a cap that the browser keeps in a session cookie and sends with every request, downloads too. Trusting it is safe, as it can only take away, so the server keeps no state for it. The cap applies to the asking user's own roles for that request alone. Checks of what was saved earlier (queued prompts, loops, auto merge, invite links, who to notify, who gets a used product's source) go by the real role even when such a request runs them, or looking would cancel or revoke the user's work. It also sets aside what a portal admin may do around roles in that suite.

## Actions

A product's actions are whatever `actions.json` at the root of its files says, and nothing about them is kept in
the records. Every state (line, release, change checkpoint) thus has its own, which change, review and merge like
code, and the AI, told the format, can add them. Its schema is served at the module's `actions.schema.json`:

```json
{
  "$schema": "https://<dev address>/actions.schema.json",
  "setup":   { "script": "Scripts/Setup.cs" },
  "check":   { "script": "Scripts/Check.cs" },
  "publish": { "script": "Scripts/Publish.cs" },
  "actions": [
    { "name": "Seed Data", "script": "Scripts/Seed.cs", "server": true },
    { "name": "Open Editor", "script": "Scripts/Open.cs", "server": false }
  ]
}
```

Everything is optional. `setup` prepares isolated environments, `check` and `publish` belong to releases and run
only as part of them, and all three run on the server. `actions` are run by hand, on the server or, with `server`
false, on the computer of whoever runs one. Scripts are single-file C# apps, given by their path from the root with
forward slashes. A file with anything wrong or unknown in it defines nothing: it is shown where the actions would
be, and a release fails on it rather than going out unchecked.

A script runs in its product's folder, with the products it uses in the folders beside it: their source, or their
release files when a release is made. Dev tells it only these, and the AI is told the same:

| Variable      | Value                                                                                       |
| ------------- | ------------------------------------------------------------------------------------------- |
| `DEV_OUTPUT`  | The folder to put the files it hands back in                                                |
| `DEV_VERSION` | The version of the release it is run for, else empty                                        |
| `DEV_REBUILD` | `1` when a retired release is being rebuilt, so nothing is to be published elsewhere, else empty |

Secrets come as environment variables under their own names, which may not start with `DEV_`.

The worker is the only reader of the file, since it holds every state. The module asks it when actions are listed
and again when one is run, so what runs is what the file says at that moment.

Getting a product's source is all it takes to run its actions on your own computer. Running them on the server, where
secrets are, also takes the developer role. Secrets are the one thing still set in Dev, each naming
the actions given it (`Check`, `Publish` or a custom one's name), and only runs of merged code get them. Whoever can
merge a change can therefore point a named action at another script, as they could alter the script itself.

A run is kept only to carry it and show how it went: an hour after it ends it and its files are removed, and no
page lists runs. It can be stopped by whoever started it or a manager, and then counts as failed.

## Releases

A release is built by the worker from a line: the check, the AI fixing what it finds, publishing and the summary.
Its files are plain files in the suite's folder, so they download without the worker. Releases hard link the files
that are identical between them, so a release's files are replaced, never written over.

Software reads them from `api/releases/<suite>/<product>/`: `latest` (optionally `?major=` and `?minor=`),
`<version>` and `<version>/files/<name>`. A product whose downloads are not public takes a download token, as a
bearer token or `?token=`; only its hash is kept. A portal installs modules through this API.

## Binary files

Git LFS keeps what a product's `.gitattributes` tracks, which the AI's instructions tell it to do for binary files.
The worker adds no rules of its own. A change's git metadata is apart from its product's repository, so git is told
to keep content in the repository, where it goes when the product is deleted. Checkouts leave pointers, which the
worker replaces with copy-on-write copies of the content, rather than having Git LFS copy it. What cannot be merged,
a file kept by Git LFS or one that is binary anyway, reaches the merging AI as both versions to choose between.

## Disk space

The scheduler has each suite tidied by the worker and frees the copies of changes left idle for two weeks, cancelled
ones included. A suite's page shows its disk use by kind.

## Importing

The module keeps a product being imported apart from the products (`Imports`), so there is nothing to reach or to
guard against until the worker has made its whole repository. A failed import stays there with why, holding its name
and URL ID, until it is deleted or tried again. The address, branch and user name are saved with it to try again with,
and dropped with it. The access token is held only in the module's memory, so it is asked for again on a retry, and a
restart fails the imports under way. A retry is a new import under new identifiers, so nothing left of the failed one
gets in its way.

The worker (`Importer`) fetches one branch without history, downloads its Git LFS content, and copies only the
objects of its files into a new repository, committed afresh, so that nothing of where it came from comes along. The
repository is moved into place in one step. The token reaches git and Git LFS through a credential helper limited to
the repository's host, from a file only Dev reads, so other places the repository names never get it. Ending the
client of a command in the virtual machine leaves the command running, so those of an import run as units that are
stopped.

## Backups

A backup is a folder holding the suite's repositories as ordinary bare git repositories, each with its Git LFS
content where Git LFS keeps it, so that a plain `git clone` gets the whole files, and its release files, attachments, run results and records, with a note on how to read it without Dev. The records are written
last, so a folder that has them is whole. The newest seven are kept, and each links the large files that did not
change from the one before where the drive allows. A suite without a backup folder has none.

Engines' keys and sign-ins and the values of secrets are not in a backup, so that whoever gets hold of one cannot use
them. They are given again after a restore, except that restoring a suite in place keeps those it has.

Restoring a suite in place keeps its URL IDs and change numbers of now. One made again from a backup gets a new
URL ID, with a notice, if another suite has its old one.

## Choosing folders

Browsers give a page neither the server's folders nor the path of anything picked in their own dialog, so the
web app has a dialog of its own, listing folders over the API. Dev runs as the portal's account and cannot give
itself access to another's files, so instead of failing when something is created it asks the kernel up front
(which counts access lists) and shows the commands an administrator of the computer runs. Those open as little
as they can: folders on the way only for passing through, and nothing recursive where Dev is to write.

## Help chat

Developers and up in a suite with a default engine have a chat about how Dev works, from a button in the sidebar on
every page inside the suite: it costs the engine's usage, so it is for those who may use engines. A developer role on
any one product is enough. It runs on the default engine, and the conversation is kept in the suite, one for each
user.

Each question is a single question to the worker, with the latest of the conversation and what the AI is told about
Dev: a user guide (`src/Internal/Help/Guide.md`) and these documents, built into the module. So the guide changes with
the pages it describes, and all of it must stay small enough to start a program with. The AI gets the web and nothing
else: no commands, no images and no files of anything, only an empty folder of its own that goes with the question. It
knows nothing of the suite but the asker's role.

A question is answered in the background, as an answer can take longer than a request may. One cut off by a restart
is left unanswered, to be asked again.

## Web app

`Client/` is a Blazor WebAssembly app. It sends requests as JSON to `api/rpc/<request>`, with the records of
`Shared/` compiled into both sides, and waits on a number that moves with every change to know when to read
again. Every rule is enforced by the module.

The addresses of suites and what is in them all lead to one page (`Entity`), which asks the module what the
address names and shows that, at its readable address.

The sidebar follows where the viewer is: Portal, Dev, suite (unless a single product suite), product, line (of a
maintained product), change, each inside the one before. A button above the current one's name lists the levels above. Releases and runs are shown
inside the level they belong to. What each level has is worked out from the address alone (`Places`), apart
from the page.

A phone lists the level's sections along the bottom and shows one at a time. A window wide enough for the sidebar
has the room to show a suite, product or line at once, so their pages are full width, with what belongs together side
by side: a suite its products and changes; a maintained product its lines, changes and releases; a line its board,
releases and instructions. The rest, which is managed rather than watched, is in a menu in the page's corner
(`SectionMenu`), and the sidebar then lists no sections.

What that menu opens (members, engines, settings, a line's uses, the files of a line, release or change, and so on)
is a large popup (`Panel`) over the page it was opened from, not a page of its own, so closing it loses no place. It
still has its own address (`?tab=` or `/files`), so links, the back button and a phone's sections reach it. A screen
whose edits are saved together registers them with its panel, which then has the one Save button and asks before
throwing unsaved edits away. Other screens save each action as it is made. Releases and changes are things rather
than screens, so they stay pages. A narrow change view shows one section at a time, and its files are one of them
rather than a popup, offered once the change has altered a file, as before that they are only the line's; the address
of the whole of them shows the change until then.

A control has one place. What belongs to one line (its files, actions, zip and instructions) is on the line's page,
and lines are made and retired in the product's list, so no page repeats another's control, and an empty list has no
button of its own beside the one above it.

A line's changes are had as a board or as a list of all of them, finished ones too, by a switch at the top of the
page, on any window. Both are searched and filtered alike, except that a board's columns are the states. A maintained
product's list of lines has a switch of the same kind, between active and retired, and choosers elsewhere offer only
active ones.

Every page starts with the same head (`PageHead`): the way up, what it is with its state, and its actions. On a
product or line the way up is the path from the suite, each part a link (`TitlePath`), and elsewhere it is an arrow
to the level above. Only what is done next is a button there; the rest is in a menu beside them (`More`). The way up
is a component of its own, because the place changes before a page has read what it shows, and the rest of the head
must not render between.

A change is worked on with its files, discussion and AI work together, so a wide window shows them as panes
filling it, each scrolling on its own, with what is written next at the foot of its pane and separators to drag
between them, whose widths the browser keeps as shares of the window; the sidebar then shows
no entries, since each would only pick what a pane shows already. The files pane lists what was altered, or on request
everything there is, beside the diff or file chosen. A narrow window's files are a section that likewise opens on
what was altered (`?tab=files`, its diffs) and switches to the browser of all of them (`/files`). The AI's work opens on what was said last, the discussion on the report. The
change's facts are behind a button, as a further column where the window is wider still and sliding over the
panes otherwise; its labels also stand beside its state. A narrow window shows one section at a time, picked by
`?tab=`. Which
of the two it is is asked of the browser (`MediaWatch`) rather than left to the style sheet, so that only what is
shown reads the files, and both conversations are the same components either way, so what is typed survives a
resize.

A file is shown as it reads (`FileView`): markdown with its diagrams and the pictures it takes from the same files,
pictures and SVGs as pictures, each with its source a click away where it is text. A picture from anywhere else
stays a link, since loading it would tell its host who reads the page.

A phone starts a line or a rolling product with its board, since that is what it is opened for.

Notifications use browser push, so they arrive with the page closed.
