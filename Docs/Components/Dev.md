# Dev

`Apps/Dev/` is the module people collaborate in: it holds suites, products, changes, people, agents, releases and
notifications. It never runs AI, git or a product's scripts itself: the server's worker does git, and AI work, releases
and actions run on people's runners.

## Records

Records are JSON documents in SQLite: `dev.db` in the module's data folder for what is for all of Dev, and a
`suite.db` in each suite's repositories folder, so that a suite's records sit with what they are about. They
are held in memory and changed one at a time. A change that throws is undone, and one that succeeds is saved
whole. The schema is one table, so it only ever grows.

Runners, engines, image engines and personal agents belong to people, so they are in `dev.db`. Secrets are
stored as they are in the suite's records; engines' API keys and sign-ins stay on their runners.

## Storage

Nobody picks folders. A suite's large data is in the portal's Spaces, in a folder of its own for each of three data
groups: repositories (with its records), release files and attachments. Suite backups are a fourth group, with no Space
until a portal admin gives it one. The folders are asked of the portal whenever they are needed and never saved, since
the portal moves them in maintenance. A suite whose Space cannot be reached is unavailable and nothing is made in its
place, so it is whole again when the drive returns. What adds much (uploads, imports, new suites, releases) is refused
where a Space lacks the free room admins ask for; text and what runners send back are still taken.

Suites from before Spaces, which named folders of their own, are deleted with their files and backups once the update
that brought Spaces is staying, since until then the previous version may need them. Only what is provably the suite's
goes: a folder whose records name that suite, in it the entries named as Dev names what it writes, and backups named by
their times. Runners are told to drop what they keep for it. Runner registrations, engines and personal agents stay.

## Addresses

Records refer to each other by permanent identifiers (GUIDs). Addresses are readable, each inside the one above:
`suites/<id>/products/<id>`, then `changes/<number>`, `lines/<major.minor>` or `releases/<version>`. Suites and products have a URL ID that whoever may set them up or create them chooses and
changes (generated when left empty): a suite's is unique on the server, a product's within its suite, and neither may
be another's permanent identifier, since an address is looked up by both. A new one is suggested from the name. Changes
are numbered per product, and no number is used twice.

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

What both levels have (roles, access, default agent, labels) lives on the suite. Turning the switch on moves what was
set on the product up there, pinning on retired products whatever held on them, so that nobody's access to them changes.
The product takes the suite's name and URL ID and afterwards only follows them: requests that would set any of this on
the product are refused, and those that merely name it mean the suite. Turning the switch off therefore gives back the
suite's page, but not what differed before. Restoring a retired product turns it off.

The suite's address resolves to the product for whoever sees it, and the web app gives the product's page and menu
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
away or restarting gets it when it is back. Nobody waits long for a worker that is slow to take one, and pages ask the
worker nothing they can be shown without. What happens to a job comes back as numbered events that the module asks
for. After a restart of either side the module compares the builds and runs it expects with the ones the worker holds,
and gives up what was lost.

A prompt the AI never received, such as one whose work failed while being set up, is kept and given again rather
than replaced by a request to continue.

## Engines and agents

An engine is a provider and the way to it (a subscription sign-in, an API key or a local model server). It belongs to
one person, lives on a runner they registered and is never used directly: agent levels point at it. The server has
none. Every subscription engine has a sign-in of its own, or shares that of another on the runner, so that work under
different subscriptions runs at once. Levels pick among the models the provider listed when the runner last read it, so
they can be edited while it is off.

An agent is a name and its levels, one the default. A level of a personal agent names the owner's engines, each with
model and effort, or levels of their other agents; a suite agent, made by a Host, names levels of the agents in the
suite. Targets are in groups: the first takes turns, and a later one is used only while nothing before it is
available. A named level brings its first group into the group naming it, its later groups following. A level may not
come to point back to itself. Dev never changes level by itself.

Hosts add their own personal agents to a suite. A shared one is open to everyone who runs AI work, and to suite agents,
defaults and jobs; only its owner puts a change on one that is not, though others may still prompt that change unless
the owner says otherwise. Whoever stops being a Host has their agents leave, and what leaves or stops being shared
drops out of defaults and jobs. The suite, and each product, has a default agent and level among the open ones; the
first opened to a suite becomes its default.

The suite jobs (Merge, Release, Titles And Labels, Label Suggestions, Help) name agents and levels in groups, as change
cycles do, which take theirs among those their maker may use. A job or cycle with nothing assigned uses the default
agent of the product, or else of the suite.

A target is available while its runner is connected and ready for isolation, the engine is signed in or has its key,
it is under the limit that holds for the work, and it may be used there. Work puts files on the computer of the
engine's owner, who therefore has to see the files of the product and of what its line uses. Another's engine is used
only where its owner is a Host of the product, and through a suite agent only where they are a Host of the whole suite.

An engine and a level can each cap how many sessions run at once, across every suite. A session is work that alters
files (a turn, a merge, an update or a release fix); the short questions neither take one nor wait for one. A full
engine or level counts as unavailable to new work, so that it takes the next in turn or a later group, but refuses no
one: a prompt sent then waits for room.

A suite that had engines of its own is carried over once, when loaded: they go, unfinished work waits for an agent and
cycles pause.

## AI work

A job goes to the runner of the engine chosen for it. A runner holds one request open for each account registered on
it, which the module answers only when something is queued: work, a pause or cancel, a change to its engines, or a
question (models, usage, sign-in, a key, an image, or one for the AI alone). A question, with any key it carries, waits
in memory until the runner takes it.

A change stays on the agent and level it was given, or took from the default when work first started, and keeps its
engine while that is available. Whoever may run AI work on it can switch to any open to them; a switch while the AI
works pauses it and resumes under the new choice. Conversations
stay on the runners, one for each engine while the change stays on one agent: an engine taken up again is sent only
what it missed, and a new one is briefed from the module's record, the latest turns word for word and the whole
history as a file. Another agent drops them. The thread notes that work went on elsewhere without naming engines.

With every status update the runner sends what it has altered so far. That is no checkpoint: it is used only if the
work is cut off before the runner can send the rest, as when it goes quiet or its engine is removed, and is taken into
the change before the next work gets its files. A change's cut off work goes on at once elsewhere in the level where
something is available.

Work with nothing available waits and says why, naming no engine, and goes on by itself once something is: a change is
paused (the only pause that resumes unasked), a merge stays in its queue, a release or a title waits, and a cycle or
loop passes until later. A waiting merge or release can be withdrawn. Hosts are told once when a merge, a release,
titling or the default agent keeps work waiting, and an owner once when an engine is signed out or lacks its key.

Each status and summary in a change's thread keeps the agent and level by name and whose engine did it, so that it
still says so when they are gone. A merge's also holds what the merge AI altered, shown to those who see the files.

## Usage and images

Every engine has a limit and a shared one no higher: what the owner starts or prompts runs up to the first, and all
else, suite jobs included, up to the second. A runner says what its work uses about once a minute, and work that runs past its limit is paused, to go on elsewhere. A level's usage is shown
as a share of the limit that holds for whoever looks, and names no engine or model. It is read from the runner when
shown, at most once a minute for each engine, and every five minutes while a paused change waits on it.

A limit on all of a subscription is primary and holds back the whole engine. One on a single model is secondary and
holds back only the levels whose model it names, matched by name, family and version; a level left to the provider's
own choice of model matches none. Which is which is what the provider reports (a scope, or in Codex a limit other than
the main one), never its label. A reading replaces what was known, while work reports only some limits, which are
updated. Work refused at a limit holds only that model back where its secondary limit is the full one, else the engine.
Secondary limits are behind a button, red while one hidden there is nearly full.

A level of a personal agent may name one of its owner's image engines, which work at that level, or at one borrowing
it that names none, can use. An image engine can be on another runner: the work's runner asks the module, which asks
the image engine's, where its key stays. One that cannot be used holds nothing back; the AI is told. The model is the
level's, else the image engine's; with neither, OpenAI is asked what it offers and the newest is taken, since it
retires models and a named default would stop working.

## Changes

One state machine moves changes, whether a person, a job's result or the scheduler asks. The scheduler does what
is due at a time: resuming paused work, loops, change cycles, queued merges, waiting releases, giving up lost jobs,
releasing abandoned prompt locks and backups.

A change is added or reported. A developer adds one open for work: a discussion, a prompt or both, kept apart, since
the discussion is what people read and the AI is sent only prompts, and settles at once what could be settled
afterwards. All of that is checked before the change is made, so a refusal leaves none. Anyone else who may report
sends a title and discussion that make a change in Report. No AI runs for it, titling included, until a developer opens
it, so that nothing a reporter does spends anyone's subscription. Reporting and commenting by someone with no role
are limited per day, by account and by address.

A change is in Plan or Act. The AI is told which in the instructions of every work job, read when its runner takes the
job, and with a prompt that joins work under way; a switch during work is said to it the same way. That is instruction
only: telling a plan from the work is left to the AI. Since a plan is not the work, a change in Plan neither completes
nor merges by itself, and switching starts nothing. Changes from before modes are in Act.

The AI titles and labels a change. A new one is described from its report and first prompt alone, by the Titles And
Labels job, a question that puts no files anywhere and runs beside any work. After that the replies of work, updates
and merges end with lines saying what the change now is, which are taken from the reply, so revising costs no further
job and is done before an auto merge. What a person set is left alone, and then not asked for. It only picks among the
labels there are.

Labels change only by people. Asked for suggestions, the module puts one question to the Label Suggestions job (no
files or kept conversation) with the titles and reports of the latest changes, and keeps only the lines of the answer
that could be saved as they are. Nothing is stored: each one is approved by saving it.

## Who said what

Everything people wrote reaches the AI quoted line by line under a line only Dev writes, naming the writer by a mark,
the role they had when writing and their display name, so that no text or name can pass for someone else's. Marks are
stored and shown as current display names; email addresses never reach the AI, other people or commits. A comment made
into a prompt is a quote apart from the prompt's own text, so it keeps its author and role: removable, not editable.

## Saved prompts

A prompt saved for later is private to whoever saved it until they share it, which only they can do or undo; a shared
one is seen and edited by whoever may edit prompts. The server enforces it wherever prompts are read or changed,
search and attached files included, moderators too. A private one gives its author no credit, disarms no auto merge and
is unread by nobody until then. Sending or queueing a prompt shares it. The first prompt saved with a new change is
private, though titling still reads it, and compaction removes private prompts like any other.

## Compaction

The scheduler compacts changes merged or cancelled longer ago than their product or suite says, replacing the AI
conversation with a short summary and removing prompts and attached files for good. The same tick deletes attached files
nothing uses any more, and those never sent once nearly a day old, and forgets expired addresses and limit counts.

## Behind and updating

A change starts from the commit its line was at when the change was made, or when its line was chosen, which the
worker records as the change's branch. Work on the server and on a computer, and reading its files, all use that
branch, so what is merged later is missing from the change until an update rather than overwritten by work done on
older files. What its line uses is read at its latest, as nothing records it.

Which merged changes a change lacks of its line is read by the worker from git: the changes marked as merged that the
line has and the change's branch does not. The module keeps them, so lists need not ask, and has them read again when a
merge or a release's fix lands, after an update and on reaching the worker again. A landing is also added to them at
once, so that nothing counts as having it in the meantime.

A change with no file edits is updated by moving its branch to the line: at once, with no AI, so whatever its engine.
The worker decides whether the branch holds edits, and the module starts the update below where it finds some.

That update is a merge stopped short: the server's worker merges the line into the change and commits it
unfinished, the runner fetches that, the AI of the change's agent resolves, and the server takes what comes back onto
the change alone. Either way the change goes back to the state it was in, paused work included, except that a failed
one is complete again, its failure being about other files. A failed or stopped update leaves the files as they were.

A merge is made ready and taken in the same way, by the Merge job, which has a summary of the change's conversation in
a conversation of its own, and is then landed on the line. It is tried again if the line moved or conflicts were left,
and fails after three tries. An update and a merge are taken in whole or not at all.

A new change's copy on a runner is cloned from what the runner keeps of the change last merged into its line there,
and brought to the line's state, so build output and import caches carry over. Release builds and script runs still
start clean.

## Dictation

The server turns speech into text. It is always on, for developers and higher of the product being typed about, a lower
role viewed as included: the server checks it, and the pages show others no microphone.

## Instructions

A suite has one text of instructions for each kind of AI work (work, merge, update, release, and titles and labels), which a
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
something waiting on it (queued prompts, a loop, a resume, or auto complete or merge of work done). It runs as whoever
that is, and one that failed or was stopped is not started again until something more is merged.

Auto update is the other update nobody presses. A change keeps its delay and when that delay last began, so a check is
due once it has passed, and stays due while something runs or nothing can do the work. It is looked at on each tick,
before a loop runs, and before queued prompts are started, which is what puts it ahead of them. Its job has no user: the
change's agent is used as it is for anyone, so only where its owner is a Host, up to the engine's shared limit, and
followers hear of it only when it fails.

## Permissions

Roles are fixed (Reporter, Developer, Host, Manager, Owner), so what may be done is one map from each action to the
lowest role that may do it. Host is what it takes to add, make and assign agents in a suite. Who gets what is two
settings, on a suite and followed by each product unless it sets its own: Visibility (Private, Public, Open) and Source
(Developers, Members, Everyone). A member's role can be set per product. Each request finds its suite, product or
change through one guard, which answers for what a person may not see as though it were not there. Portal permissions
cover only what no suite role can, which is creating suites. Whoever signs up through a suite's invite link joins once
their account is confirmed.

An open product makes any signed-in user at least a Reporter on it, member or not, so that no request treats them
apart. Such a Reporter gets the source where Members includes Reporters, which the rule about what a product may use
takes into account. It does nothing at suite level: the suite shows to them because a product in it does.

Reporters get a change's discussion and state, never its AI work, prompts or why it paused or failed. The views leave
those out on the server, and searches and notices do the same.

A ban is a suite's list of accounts and of addresses, and the same permission checks refuse both, so that no way in has
to remember to: a banned account everything, and a banned address everything to whoever has no role there, public
releases and download tokens included. Addresses are held only as the portal's keyed hashes. The ones each account used
are noted as requests are let into a suite, at most once an hour each, since a write makes every page read again, and
kept a month; a banned one is kept three. This computer's own address is never noted. A Manager bans only those below
them, and a portal admin who takes a suite over is unbanned from it.

A suite from before these settings is carried over once, when loaded, to the nearest roles and access that give
nothing more. Old tables stay in the records unread.

Viewing as a lower role is a cap that the browser keeps in a session cookie and sends with every request, downloads too. Trusting it is safe, as it can only take away, so the server keeps no state for it. The cap applies to the asking user's own roles for that request alone. Checks of what was saved earlier (queued prompts, loops, auto merge, invite links, who to notify, who gets a used product's source) go by the real role even when such a request runs them, or looking would cancel or revoke the user's work. It also sets aside what a portal admin may do around roles in that suite.

## Actions

A product's actions are whatever `actions.json` at the root of its files says, and nothing about them is kept in
the records. Every state (line, release, change checkpoint) thus has its own, which change, review and merge like
code, and the AI, told the format, can add them. Its schema is served at the module's `actions.schema.json`:

```json
{
  "$schema": "https://<dev address>/actions.schema.json",
  "setup":  "Scripts/Setup.cs",
  "check":  "Scripts/Check.cs",
  "build":  "Scripts/Build.cs",
  "deploy": "Scripts/Deploy.cs",
  "actions": {
    "Seed Data": "Scripts/Seed.cs",
    "Open Editor": "Scripts/Open.cs"
  }
}
```

Everything is optional. `setup` prepares isolated environments, `check`, `build` and `deploy` run only as part of a
release, and `actions` are run by hand on the computer of whoever runs one, shown by their names in the file's order.
Scripts are single-file C# apps, given by their path from the root with forward slashes. A file with anything wrong or
unknown in it defines nothing: it is shown where the actions would be, and a release fails on it rather than going out
unchecked.

A script runs in its product's folder, with the products it uses in the folders beside it: their source, or their
release files when a release is checked or built. Dev tells it only these, and the AI is told the same:

| Variable      | Value                                                |
| ------------- | ---------------------------------------------------- |
| `DEV_OUTPUT`  | The folder to put the files it hands back in         |
| `DEV_VERSION` | The version of the release it is run for, else empty |

The worker is the only reader of the file, since it holds every state. The module asks it when actions are listed
and again when one is run, so what runs is what the file says at that moment.

Getting a product's source is all it takes to run its actions on your own computer. A run is kept only to carry it and
show how it went: an hour after it ends it is removed, and no page lists runs. It can be stopped by whoever started it
or a manager, and then counts as failed.

## Releases

A release is made from a line: the Release job writes its summary, then Check and Build run as scripts, with no AI, on a
runner of the engine behind that job's agent, chosen as for AI work except that usage and session limits, which a script
does not spend, are ignored. While no such runner is online the release waits, saying why, and can be withdrawn. Its
files are plain files in the suite's folder, so they download without the worker. Releases hard link the files that are
identical between them, so a release's files are replaced, never written over. A release page lists each run.

A failed Check, Build or Deploy has the Release agent fix the script or the code, a few times at most, and the step runs
again. A fix for Check or Build lands on the line once the release is made with it, one for Deploy at once. A runner that
could not run the script at all fails the step without a fix. A failed Check or Build makes no release. A retired
release built again runs Build only.

Deploy sends a release's files out. The release is made either way, and shows as not deployed while the script waits for
approval or after it failed, when whoever manages releases can run it again. It is given only the built files and its own
script, in an empty folder, with standard tools and no Setup image, and a package cache no other script writes, so that
product code cannot reach it. It alone gets the product's secrets, as environment variables under their own names, which
may not start with `DEV_`. Someone with the secrets permission approves the script. Dev keeps the approval against the
script's content, never reading it from the product's files, so any change holds Deploy back until approved again. It
has to be safe to run again, and be one file with packages at fixed versions, which the AI is told whenever it writes it.

The owner of an engine in the Release job's agent runs the suite's scripts on their computer and can read what they are
given, which Hosts are told where they share such agents.

Software reads them from `api/releases/<suite>/<product>/`: `latest` (optionally `?major=` and `?minor=`),
`<version>` and `<version>/files/<name>`. A product whose downloads are not public takes a download token, as a
bearer token or `?token=`; only its hash is kept.

## Binary files

Git LFS keeps what a product's `.gitattributes` tracks, which the AI's instructions tell it to do for binary files.
The worker adds no rules of its own. Git is told to keep content in the product's repository, where it goes when the
product is deleted, also from a runner's copy, whose git metadata is apart from it. Checkouts leave pointers, which the
worker replaces with copy-on-write copies of the content, rather than having Git LFS copy it. What cannot be merged,
a file kept by Git LFS or one that is binary anyway, reaches the merging AI as both versions to choose between.

## Disk space

The scheduler has each suite tidied by the worker. The server has no copies to free and puts no limit on a suite. A
suite's page shows its disk use by kind.

## Importing

The module keeps a product being imported apart from the products (`Imports`), so there is nothing to reach or to
guard against until the worker has made its whole repository. A failed import stays there with why, holding its name
and URL ID, until it is deleted or tried again. The address, branch and user name are saved with it to try again with,
and dropped with it. The access token is held only in the module's memory, so it is asked for again on a retry, and a
restart fails the imports under way. A retry is a new import under new identifiers, so nothing left of the failed one
gets in its way.

The worker (`Importer`) fetches one branch without history, downloads its Git LFS content, and copies only the
objects of its files into a new repository, committed afresh, so that nothing of where it came from comes along. The
repository is moved into place in one step. The token reaches git through a credential helper limited to
the repository's host, from a file only Dev reads, so other places the repository names never get it.

An import runs on the server, and its address is someone's to type, so it must not lead to the server or its local
networks, where things answer that trust whoever is there (the portal's local admin port among them). Git connects
through a proxy of the worker's own that tunnels only to addresses of the internet, which covers redirects and names
that resolve elsewhere the second time. Git LFS content is downloaded by the worker itself with the same check, since
Git LFS goes past a proxy for addresses of its own computer.

## Backups

Portal admins manage backups, since one holds everything of a suite: the time between them (daily unless set), leaving a
suite out, backing one up and restoring. A failing backup warns admins and the suite's owners.

A backup is a folder holding the suite's repositories as ordinary bare git repositories, each with its Git LFS
content where Git LFS keeps it, so that a plain `git clone` gets the whole files, and its release files, attachments,
run results and records, with a note on how to read it without Dev. The records are written last, so a folder that has
them is whole. The newest seven are kept, and each links the large files that did not change from the one before where
the drive allows. Those of a deleted suite are kept for 90 days.

The values of secrets are not in a backup, so that whoever gets hold of one cannot use them. They are given again after
a restore, except that restoring a suite in place keeps those it has. Engines and personal agents belong to people, so
a backup holds neither.

Restoring a suite in place keeps its URL IDs and change numbers of now. One made again from a backup, deleted or lost,
gets a new URL ID, with a notice, if another suite has its old one.

The portal's own backup holds `dev.db`. After restoring an older one, suites made since are found in their Spaces and
listed again.

## Accounts

Deleting an account deletes what is its own: engines, agents, runner registrations and names, Help conversations,
memberships and follows, its invite links and the prompts it never shared. With its content, its comments, prompts,
attachments, quoted words and what AI conversations and summaries say of it go too, as do reports nobody else built on.
A change that was worked on, that others wrote in or that something depends on stays without those words, and an
engine conversation that held them is dropped, so the next turn is briefed from what is left. Deletions are noted,
beside the suite backups too, and done again to whatever is restored.

A disabled account keeps its name and roles but is offered in no list of people to pick. Its engines are not used,
and what it set to happen later (queued prompts, loops, timed resumes, auto complete and merge) is stopped. A suite
with no owner who can sign in is marked for portal admins.

A person's name and avatar ring take the color of their role in the suite, and the portal's card on the name says the
role. Commits credit accounts by identifier; Dev uses no email address.

## Maintenance

While the portal is in maintenance Dev does no background work, writes nothing and refuses requests. Entering it pauses
AI work so that it goes on by itself afterwards. A runner holds what it has to send and tries again.

## Help chat

Developers and up (on any one product is enough) have a chat about how Dev works, from the menu of every page inside a
suite where the Help job or the default has an agent: it costs an engine's usage, so it is for
those who may use one. Each user has a conversation, kept in the suite.

Each question is a single question to a runner, with the latest of the conversation and what the AI is told about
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

Agents and engines are a person's own, so they are beside the suites, not inside one. Suites, Agents (the personal
agents), Runners and Notices are each a page of their own with an entry in the frame's account menu; a visitor has
only Suites. The unread notice count shows on the menu's icon and on Notices, and old addresses lead to the pages that
replaced them (`Moved`). Runners and agents are bars of which one is open at a time, each saying while closed what it
holds and what needs attention. The runner of the computer one is at comes first, tagged Local, with its setup and
install command there, before there is one too. A runner can be renamed by its owner, and keeps the name when it
registers again. Users are shown engines as text engines, beside image engines.

Dev is no level of its own: nothing stands for it, and the suite is the top of a page's path, with the list of suites
reached through the account menu. Each page's own navigation is what fits it. Where the viewer is (suite, unless a
single product suite, product, line of a maintained product, change, each inside the one before) and what the page's
menu offers are worked out from the address alone (`Places`), apart from the page. Releases and runs are shown inside
the level they belong to.

A change's Plan or Act switch and the one button of its agent and level, which switches them and shows their usage, are
in the box prompts are written in, where the next prompt is decided; a prompt has no choice of its own. A button that
sends a prompt or posts a comment has an arrow beside it (`SplitButton`) with the box's other actions, so only those two
controls stand apart from it. While the change is in Plan the arrow also has Act, which in one request switches the
change and sends the AI a prompt to implement the plan, with what is written added. A switch between two things shows
only the one that is on, and pressing it changes to the other (`StateSwitch`).

A new suite can start with agents of its creator's, one of them its default; without any that may be used, its page
says so to those who cannot add one.

A window from 48rem wide has the room to show a suite, product or line at once, so their pages are full width, with
what belongs together side by side: a suite its products and changes; a maintained product its lines, changes and
releases; a line its changes and releases. A narrower one shows them one at a time, chosen by tabs under the head: a
suite's products or changes, a product's overview or changes, a line's changes or releases. The rest, which is
managed rather than watched, is on any window in a menu in the page's corner (`SectionMenu`).

What that menu opens (members, agents, settings, a line's uses, the files of a line, release or change, and so on)
is a large popup (`Panel`) over the page it was opened from, not a page of its own, so closing it loses no place. It
still has its own address (`?tab=` or `/files`), so links and the back button reach it. A screen
whose edits are saved together registers them with its panel, which then has the one Save button and asks before
throwing unsaved edits away. Other screens save each action as it is made. Releases and changes are things rather
than screens, so they stay pages. A narrow change view shows one section at a time, and its files are one of them
rather than a popup, offered once the change has altered a file, as before that they are only the line's; the address
of the whole of them shows the change until then.

A control has one place. What belongs to one line (its files, actions, zip and instructions) is on the line's page,
and lines are made and retired in the product's list, so no page repeats another's control, and an empty list has no
button of its own beside the one above it.

The changes of a suite, product or line are had as a board or as a list of all of them, finished ones too, by a switch
beside the filters, which the browser remembers for each. Both are searched and filtered alike, except that a board's
columns are the states. A maintained
product's list of lines has a switch of the same kind, between active and retired, and choosers elsewhere offer only
active ones.

A page inside a suite starts with the same head (`PageHead`): the way up, what it is with its state, and its
actions. On a suite, product or line the way up is a path, each part a link (`TitlePath`), from the suite down, so a
suite's is its name alone. Elsewhere it is an arrow to the level above. Only what is done next is a button there; the rest is in a menu beside them (`More`). The way up
is a component of its own, because the place changes before a page has read what it shows, and the rest of the head
must not render between.

A change is worked on with its files, AI work and discussion, in that order, together, so a wide window shows them as panes
filling it, each scrolling on its own, with what is written next at the foot of its pane and separators to drag
between them, whose widths the browser keeps as shares of the window. Each pane can be collapsed to a bar, at least one
staying open, which the browser keeps too; what needs a collapsed one opens it. The files pane lists what was altered,
or on request everything there is, beside the diff or file chosen: from the altered list a file opens as its diff, from
all of them as the file, and an altered one switches to the other. Word Wrap, on until turned off, is one choice for
every file and diff. A narrow window's files are a section that likewise opens on
what was altered (`?tab=files`, its diffs) and switches to the browser of all of them (`/files`). The AI's work opens on what was said last, the discussion on the report. The
change's facts are behind a button, as a further column where the window is wider still and sliding over the
panes otherwise; its labels also stand beside its state. A narrow window shows one section at a time, picked by
tabs (`?tab=`). Which
of the two it is is asked of the browser (`MediaWatch`) rather than left to the style sheet, so that only what is
shown reads the files, and both conversations are the same components either way, so what is typed survives a
resize.

A file is shown as it reads (`FileView`): markdown with its diagrams and the pictures it takes from the same files,
pictures and SVGs as pictures, each with its source a click away where it is text. A picture from anywhere else
stays a link, since loading it would tell its host who reads the page.

A line, and so a rolling product, starts with its board, since that is what it is opened for; a suite and a maintained
product start with the list.

The popups that make something with many settings (a suite, a change) lay them out in groups, keep their buttons in
reach while the fields scroll, and once something is written close only by their buttons.

Notifications use browser push, so they arrive with the page closed.
