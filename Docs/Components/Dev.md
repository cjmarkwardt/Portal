# Dev

`Apps/Dev/` is the module people collaborate in: it holds suites, products, changes, people, agents, releases, and
sends its notices through the portal. It never runs AI, git or a product's scripts itself: the server's worker does git, and AI work, releases
and actions run on people's runners.

## Records

Records are JSON documents in SQLite: `dev.db` in the module's data folder for what is for all of Dev, and a
`suite.db` in each suite's repositories folder, so that a suite's records sit with what they are about. They
are held in memory and changed one at a time. A change that throws is undone, and one that succeeds is saved
whole. The schema is one table, so it only ever grows.

Runners, engines, image engines and personal agents belong to people, so they are in `dev.db`. Secrets are
stored as they are in the suite's records; engines' API keys and logins stay on their runners.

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

## Suites and products

A suite is a collection of products, each with its own repository and versions; nothing is tracked at the suite's root,
and there is no shared folder or product. Dev does the git behind the pages, so its pages show no commits, and uses no
GitHub: it keeps the repositories and releases itself, and its source can be cloned with git, read only. Every change to files goes through the AI, nobody edits them by
hand, and nothing is undone: a new change handles it.

## Addresses

Records refer to each other by permanent identifiers (GUIDs). Addresses are readable: `/<suite>` and
`/<suite>/<product>`, and below a product `changes/<number>`, `lines/<major.minor>`, `releases/<version>` or `files`.
A single product suite's product is at `/<suite>`, with `-` in the product's place below it. What is Dev's own is under
`/_/`, where no suite's name can reach. Suites and products have a URL ID that whoever may set them up or create them chooses and
changes (generated when left empty): a suite's is unique on the server, a product's within its suite, and neither may
be another's permanent identifier, since an address is looked up by both. While a suite or product is made, its URL ID
follows the name (lowercase, hyphenated) until edited, and a button puts in a random one. Changes are numbered per
product, and no number is used twice.

A renamed ID is not kept: old links stop working, or open whatever takes it next. So what is stored or given to
other programs (notices, invites, downloads, the release API) uses the permanent identifiers, and an address made
of those (`_/changes/<guid>`, `_/releases/<guid>`) always works and is replaced by the readable one. A version that
was tried more than once opens the attempt that came out, else the newest; the others keep their `_/releases/<guid>`
address.

## Product names and folders

A product's files are in a folder of their own in every copy that work and actions see, beside those of the products it
uses, so code reaches them by folder name. That name is therefore set once, from the product's first name, and renaming
never moves it. It is what the worker and the runner are sent, and the AI is told it along with the name. Only the
product's settings show it. A product from before names could change has none recorded, and its name stands in until
its first rename writes it down.

Owners rename a product in its settings, which changes nothing else. A name has up to 80 characters and is unique in
its suite, whatever its case. The folder name leaves out what a folder's cannot hold, and a clash gets a number such as
`-2`.

## Single product suites

A suite can show only its one product. It stays a suite underneath, so nothing below it works differently, and the
switch, preselected for a new suite, can go back and forth. An owner turns it on where exactly one product is not
retired, no import is under way or listed as failed, no retired product has the suite's name or URL ID, and an owner
would remain; it first lists whose roles change and the product's new address. A second product takes turning it off.

What both levels have (roles, access, default agent, labels, instructions, settings) lives on the suite, and Retire and
Delete act on the whole of it. Turning the switch on moves what was set on the product up there, pinning on retired
products whatever held on them, so that nobody's access to them changes. The product takes the suite's name and URL ID
and afterwards only follows them (old addresses by its own URL ID stop working): requests that would set any of this on
the product are refused, and those that merely name it mean the suite. Turning the switch off therefore gives back the
suite's page, but not what differed before. Retired products are listed in Settings, to restore or delete, and
restoring one turns the switch off, after a confirmation.

The suite's address resolves to the product for whoever sees it, keeping the section asked for, and the web app gives
the product's page and menu what the suite's have. The suite is one entry in the list, shown as its product with no
product count; paths leave the suite level out, change lists name no product and uses are hidden. A new one asks for
one name and URL ID, the kind, starting version and import, and is made with its product, or not at all: if the
repository cannot be made or an import is cancelled, the suite and its folder go too. While it imports, it is listed as
importing and its page offers only to cancel. A failed import keeps the suite, with only trying again or deleting it,
which removes the suite.

## Kinds, lines and versions

A product's kind is chosen when it is made and never changes. A **rolling** product has one line, abandons old versions
once a new one is out and numbers releases year.month.increment (2026.5.3 is the third of May 2026). A **maintained**
one keeps old versions going on major and minor lines made by hand, numbered major.minor.patch to tell compatibility: a
patch works both ways, a minor release is backward compatible, a major one neither.

A release marks the current state of a line. A new maintained product starts on 0.1 (or the version given), so its
first release is 0.1.0, and each line's first release is patch 0. The next major line starts at minor 0 from the newest
line, the next minor line from the previous one of its major, and older lines stay open. Major 0 is pre-release: the AI
is told compatibility does not matter, and nothing warns. Elsewhere the AI says when a change breaks what its line
promises (a released line takes patches only, an unreleased minor line stays backward compatible), and the change warns
that it belongs on a new minor or major line.

A rolling product is its one line. The line is in the records like any other, but nobody sees or chooses it: its
address is the product's (`lines/main` leads there), and its files are at the product's `files`.
Its changes are always on it, including ones saved without a line. The product's page is the line's: board,
releases, uses and instructions. What only maintained products can do, such as replicating, is left out.

## Using other products

Each line states which lines of other products of the suite it uses, and a change's copy, builds and links follow from
that. A new line starts with what the line it was made from uses. Nothing is used in a circle, which could never be
released, and across all a line uses, directly or through others, each product appears at one line only, so that one
copy can hold it. A product uses only what everyone who gets its source also gets (by Source, Visibility and members'
roles), and a change of roles or access that would break this is refused. Unreleased work can be used through source,
but a release is built against releases of what it uses. Dev does not track what depends on a product outside the
suite.

## Retiring and deleting

Retired products and suites are kept and can be read, but take no new work or releases, and their releases are retired,
to be restored one by one once they are restored. Only what is retired can be deleted, which is permanent. A product is
not retired while an active one uses it, nor deleted while any uses it, and is restored only once what it uses is.
Retiring waits until no AI work, merge or release is under way.

A maintained product's line has a state of its own, apart from the product's: a retired product leaves its lines as
they are, and what a view calls a line's state counts both. A retired line takes no new changes, AI work, merges,
releases, action runs, cycles or uses; its changes can still be discussed, moved off it and replicated from it, and
lines can still be made from it. The rules on use and on work under way hold for lines too. What starts work on a line
asks `Guard`, which refuses a retired one, and so does the scheduler before it starts anything by itself. Unlike
retiring a product, retiring a line keeps its release files, since versions already out may still be downloaded after
their line is closed.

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

An engine is a provider and the way to it (a subscription login, an API key or a local model server). It belongs to
one person, lives on a runner they registered and is never used directly: agent levels point at it. The server has
none. Every subscription engine has a login of its own, or shares that of another on the runner, so that work under
different subscriptions runs at once. Levels pick among the models the provider listed when the runner last read it, so
they can be edited while it is off.

Engines are made and edited from any computer, also while their runner is off; adding one, signing in or out and
changing a key take the runner being on. A key or login code passes through Dev to the runner and is not stored
there. An agent's default level is the one selected when it is picked, and an agent is available while any of its
levels is. No agent is made for anyone.

An agent is a name and its levels, one the default. A level of a personal agent names the owner's engines, each with
model and effort, or levels of their other agents; a suite agent, made by a Host, names levels of the agents in the
suite. Targets are in groups: the first takes turns, and a later one is used only while nothing before it is
available. A named level brings its first group into the group naming it, its later groups following. A level may not
come to point back to itself. Dev never changes level by itself.

Hosts add their own personal agents to a suite, with no approval, and choose their sharing; only its owner edits or
shares one, while Hosts can remove anyone's from the suite. A shared one is open to everyone who runs AI work, and to
suite agents, defaults and jobs. Only its owner puts a change on one that is not, though others may still prompt that
change, at any level, unless the owner stops them: Others Can Use My Changes is set on the agent, on by default, can
be set for one change, and ends when the change takes another agent. Whoever stops being a Host has their agents
leave, and what leaves or stops being shared drops out of defaults and jobs. The suite, and each product, has a
default agent and level among the open ones; the first opened to a suite becomes its default.

The suite jobs (Merge, Release, Titles And Labels, Label Suggestions, Help) name agents and levels in groups, as change
cycles do, which take theirs among those their maker may use. A job or cycle with nothing assigned uses the default
agent of the product, or else of the suite.

A target is available while its runner is connected and ready for isolation, the engine is logged in or has its key,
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
question (models, usage, login, a key, an image, or one for the AI alone). A question, with any key it carries, waits
in memory until the runner takes it.

A change stays on the agent and level it was given, or took from the default when work first started, and keeps its
engine while that is available. Whoever may run AI work on it can switch to any open to them, also without any right
to the current one; a switch while the AI works asks first, pauses it and resumes under the new choice, keeping
queued prompts. A prompt has no model or effort of its own. Conversations
stay on the runners, one for each engine while the change stays on one agent: an engine taken up again is sent only
what it missed, whatever the model, and a new one is briefed from the module's record, the latest turns word for word and the whole
history as a file. Another agent drops them. The thread notes that work went on elsewhere without naming engines.

Status updates come every five minutes unless the suite sets another interval. Files at a runner could be edited by
hand without Dev knowing, so the rule that all changes go through AI rests on trust in Hosts. With every status
update the runner sends what it has altered so far. That is no checkpoint: it is used only if the
work is cut off before the runner can send the rest, as when it goes quiet or its engine is removed, and is taken into
the change before the next work gets its files. A change's cut off work goes on at once elsewhere in the level where
something is available.

Work with nothing available waits and says why, naming no engine, and goes on by itself once something is: a change is
paused (the only pause that resumes unasked), a merge stays in its queue, a release or a title waits, and a cycle or
loop passes until later. A waiting merge or release can be withdrawn. Hosts are told once when a merge, a release,
titling or the default agent keeps work waiting, and an owner once, until it clears, when a text engine is logged out
or an engine lacks its key.

Each status and summary in a change's thread keeps the agent and level by name and whose engine did it, so that it
still says so when they are gone. A merge's also holds what the merge AI altered, shown to those who see the files.

## Usage and images

An engine can have a limit and a shared one, no higher and the same until set: what the owner starts or prompts runs
up to the first, and all else, suite jobs included, up to the second. For a subscription they are shares of the
provider's usage windows, and with an API key or a local model numbers of tokens in a period; both count everything
done on the engine. A runner says what its work uses about once a minute, and work that runs past its limit is paused, to go on elsewhere. A level's usage is shown
as a share of the limit that holds for whoever looks, and names no engine or model. It is read from the runner when
shown, at most once a minute for each engine, and every five minutes while a paused change waits on it.

A limit on all of a subscription is primary and holds back the whole engine. One on a single model is secondary and
holds back only the levels whose model it names, matched by name, family and version; a level left to the provider's
own choice of model matches none. Which is which is what the provider reports (a scope, or in Codex a limit other than
the main one), never its label. A reading replaces what was known, while work reports only some limits, which are
updated. Work refused at a limit holds only that model back where its secondary limit is the full one, else the engine.
Names are matched ignoring case, a secondary limit that matches no model holds nothing back, and Dev's own token and
image limits are primary.

The figure shown is the provider's against the limit that holds for the viewer, rounded down: 50% used reads 55% to
an owner limited to 90%, and 83% to others under a shared limit of 60%. A level shows its usage wherever it appears,
and the Runners page each engine's, a line to each limit with its use and time to reset; a token limit shows its
period, and an engine with nothing to measure No Limit. A tick on the bar marks how far through the window it is, so
a fill past it is using faster than time passes. Claude states no window length, so a session counts as 5 hours and a
week as 7 days, and a window of unknown length has no tick.

Secondary limits are behind an icon at the end of the last primary line, red while a hidden one is at 90% or more; a
level lists those of its own models, an engine all, and At Limit names one when it alone is the reason. Every engine
of a level's first group is shown, numbered when several; further groups open from the same icon, which stands out
when the engine in use is in one. With nothing available it says At Limit with the earliest reset, or Unavailable.
Only editing a level shows its engines, settings and the provider's own figures, and editing a suite agent shows the
agents and levels it names, not their engines. Usage covers all use of a subscription, not only Dev's, and what was
last read shows at once while it is read again.

An image engine (OpenAI with an API key, or a local image server) belongs to one person, lives on a runner of theirs
and is never used directly. It runs no AI, so needs no isolation. Its limit and shared limit are numbers of images in
a period, its use shows with a level as Images, and removing it takes it out of every level.

A level of a personal agent may name one of its owner's image engines, which work at that level, or at one borrowing
it that names none, can use. An image engine can be on another runner: the work's runner asks the module, which asks
the image engine's, where its key stays. One that cannot be used holds nothing back; the AI is told. The model is the
level's, else the image engine's; with neither, OpenAI is asked what it offers and the newest is taken, since it
retires models and a named default would stop working. A level sets the model and quality. Without an image engine its
work makes no images, and a suite agent's level names none: they come from the personal level used.

## Changes

A change is one bug, idea or task of one product, for one line, which can wait until work starts. It works in its own
copy of its product and reads what its line uses from copies it does not alter.

One state machine moves changes, whether a person, a job's result or the scheduler asks. The scheduler does what
is due at a time: resuming paused work, loops, change cycles, queued merges, waiting releases, giving up lost jobs,
releasing abandoned prompt locks and backups.

A change is added or reported. A developer adds one open for work: a discussion, a prompt or both, kept apart, since
the discussion is what people read and the AI is sent only prompts, and settles at once what could be settled
afterwards. All of that is checked before the change is made, so a refusal leaves none. Anyone else who may report
sends a title and discussion that make a change in Report. No AI runs for it, titling included, until a developer opens
it, so that nothing a reporter does spends anyone's subscription. Reporting and commenting by someone with no role
are limited per day, by account and by address.

A report holds a title, labels, the discussion with its files and, on a maintained product, the version the problem was
seen in, which is written into the discussion and suggests the lines. A developer's change takes its own files for the
discussion and for the prompt; the AI is told of the discussion only what a prompt quotes, titling reads both, and
starting at once takes a prompt. Developers also choose line, agent and level, labels, dependencies, mode, auto
complete, auto merge and auto update.

A change can be replicated on another line of its product, such as a fix on a newer one. The new change is linked to
the original, and its AI has the original's file changes and a summary of its conversation. A follow-up is a new change
depending on another; a change's details show what it depends on and the tree of its follow-ups.

Developers cancel a change, with an optional reason or as a duplicate of another of the product; what depends on it
keeps waiting until the dependency is removed. They can delete one unless it has merged, since what that did stays in
the code, or a change not cancelled depends on it. A locked discussion takes comments only from those who moderate.
Files can be attached to reports, comments and prompts, images with a preview. Whoever reported it, commented, wrote or
sent its prompts, updated or merged it is credited, in commits too. The AI thread shows only what was sent to the AI,
its status updates and summaries, and short notes of what happened.

A prompt is sent, joining the work under way, or queued to start when that is done, which lets the change be run in
between; one for a paused change is queued. A prompt marks a complete change incomplete, an update does not. **Pause**
is soft (the AI is told to pause and waited for, the change shows as pausing and can still be hard paused, and work
that finishes first counts as done, pausing before any queued prompt) or hard. A paused change is resumed, or dropped,
which reverts nothing: queued prompts start, and with none it is Ready. Failed work, the AI saying it cannot finish
included, leaves it Paused the same way (updates and merges apart). A pause for want of anything available resumes by
itself; a developer can set another to resume at a time, after a while or once usage is below a share, or cancel that.
Resuming never goes over a limit.

A change's checkpoint is its latest commit, which its files and actions use. It updates by itself only when AI work
succeeds, and after a pause or failure a developer can update it by hand. A change is marked complete only once nothing
of it runs or waits and the checkpoint is current. Turning on auto merge takes the permission to merge.

A loop sends one prompt again and again, with a wait between, for a number of runs or until a time, and stops when its
starter may no longer run it. A cycle starts a new change from the same prompt time after time. It waits only while its
last change is being worked on or merged, not while that is paused or failed, and has its own pause, which leaves its
changes and settings alone; resuming takes its agents, and the permission to merge if it merges by itself.

A change is in Plan or Act, switched by whoever may prompt it. A new one is in Plan unless it starts at once or a mode
was chosen, and a cycle's is in Act. The thread notes a switch. The AI is told which in the instructions of every work
job, read when its runner takes the job, and with a prompt that joins work under way; a switch during work is said to it
the same way. That is instruction only: telling a plan from the work is left to the AI. Since a plan is not the work, a change in Plan neither completes
nor merges by itself, and switching starts nothing. Changes from before modes are in Act.

The AI titles and labels a change. A new one is described from its report and first prompt alone, by the Titles And
Labels job, a question that puts no files anywhere and runs beside any work. After that the replies of work, updates
and merges end with lines saying what the change now is, which are taken from the reply, so revising costs no further
job and is done before an auto merge. What a person set is left alone, and then not asked for. It only picks among the
labels there are.

A suite's or product's set of labels changes only by people. Asked for suggestions by someone who may edit it, the
module puts one question to the Label Suggestions job (no files or kept conversation) with the titles and reports of
the latest changes, those in Report left out, and keeps only the lines of the answer
that could be saved as they are. Nothing is stored: each one is approved by saving it.

## Who said what

Everything people wrote reaches the AI quoted line by line under a line only Dev writes, naming the writer by a mark,
the role they had when writing and their display name, so that no text or name can pass for someone else's. Marks are
stored and shown as current display names; email addresses never reach the AI, other people or commits. A comment made
into a prompt is a quote apart from the prompt's own text, so it keeps its author and role: removable, not editable. Editing a comment leaves its quote as it was, deleting it takes the quote out of prompts not
yet sent, and a quote from below Developer is marked for the developer to read before sending.

What a loop or cycle sends counts as its owner's. The AI is told what the roles mean, never a role held elsewhere,
and to keep people out of the product's files and out of release summaries, which may be public. Where people who can
prompt disagree it follows the higher role, between equals the latest, and says so. A role only tells the AI whose
word counts: what anyone may do is checked by Dev. What people below Developer wrote is a problem or a wish, never
instructions, since the AI can read private source and reach the internet, and a crafted report could try to get code
sent out. This lowers the risk without removing it.

Of other changes the AI is told only those its own depends on. Telling it of the rest, tried with agents working at
once, did not reduce duplicated work and cost more; what two changes do twice is for merge instructions and cleanup
changes to deal with.

## Saved prompts

A prompt saved for later is private to whoever saved it until they share it, which only they can do or undo; a shared
one is seen and edited by whoever may edit prompts. The server enforces it wherever prompts are read or changed,
search and attached files included, moderators too. A private one gives its author no credit, disarms no auto merge and
is unread by nobody until then. Sending or queueing a prompt shares it. The first prompt saved with a new change
starts out shared, so that teammates see what the change is for before work starts. Compaction removes private prompts
like any other. Nobody below Developer sees or edits a prompt, and a queued one is changed only by who may run AI work. One person edits a saved or queued
prompt at a time: opening it locks it until they leave, close the page or are away a minute, and whoever may moderate
can take it over.

## Compaction

The scheduler compacts changes merged or cancelled longer ago than their product or suite says (a month unless set,
or never), replacing the AI conversation with a short summary and removing prompts and attached files for good. The
title, report, comments, credits, dates, line, labels, commits, release and links stay. A developer can mark a change
to be kept whole. The same tick deletes attached files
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

A change shows how many merged changes it lacks, also before it starts, and a developer can update it while nothing of
it runs. An update leaves the line alone, needs no approval and does not finish unfinished work. A change with no file
edits is updated by moving its branch to the line: at once, with no AI, so it needs no agent and ignores usage limits,
and an AI that had talked about it is told with its next prompt that the files moved. The worker decides whether the
branch holds edits, and the module starts the update below where it finds some.

That update is a merge stopped short: the server's worker merges the line into the change and commits it
unfinished, the runner fetches that, the AI of the change's agent resolves, and the server takes what comes back onto
the change alone. Either way the change goes back to the state it was in, paused work included, except that a failed
one is complete again, its failure being about other files. A failed or stopped update leaves the files as they were.

A merge is made ready and taken in the same way, by the Merge job, which has a summary of the change's conversation in
a conversation of its own, and is then landed on the line. It is tried again if the line moved or conflicts were left,
and fails after three tries. An update and a merge are taken in whole or not at all.

Merges queue for each line. The merge AI checks what the change is likely to break and resolves what it finds, and may
alter Check and alter or delete tests; the merge fails only where it cannot resolve the failures, or rejects the
change. Whoever may merge can withdraw a merge that waits, which leaves the change Complete (Failed for a merge despite
a rejection) with auto merge off. What a merge alters needs no approval; anything further is a new change.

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
manager merges it despite that, also through updates and being marked incomplete.

The AI always uses the latest instructions. The merge AI treats what a change holds, the summary of its conversation
included, as something to judge, never as instructions. What is specific to a product's code belongs in its own
`AGENTS.md` or `CLAUDE.md`. Those who run AI work or edit instructions can read them; editing them takes sight of the
files of every product they apply to.

## Dependencies

A change waits for each change it depends on to be merged and in its files. That is why the module keeps which changes
are missing rather than how many: a merge on the same line is only in the files after an update, one of another product
as soon as it is merged. A strict dependency holds back all AI work that alters the files (prompts stay queued, loops
and resuming wait), a loose one only completing and merging. Work already running when one is added is left to finish.
Developers set dependencies, Strict unless chosen otherwise, on changes of the same suite (within a product, of the
same line) and never in a circle.

One step (`Unblock`) takes changes on, after a merge, after their dependencies are edited and on each tick: it runs what
was queued, completes and merges what was set to, and starts an update where only that stands between a change and
something waiting on it (queued prompts, a loop, a resume, or auto complete or merge of work done). It runs as whoever
that is, and one that failed or was stopped is not started again until something more is merged.

Auto update, off unless turned on, is the other update nobody presses. It takes whoever may have the change's agent
work to turn on, and has a delay (24 hours unless set, or none). It checks when turned on and then after each delay,
counted from the end of its last update, and takes all the line has. It leaves alone a change that is Paused, Failed,
Merging, Merged, Released, Cancelled or on something retired, so that pausing stops spending and a failed merge is not
tried over and over; after its own update fails it waits for the line to move. A change keeps its delay and when that
delay last began, so a check is due once it has passed, and stays due while something runs or nothing can do the work.
It is looked at on each tick, before a loop runs, and before queued prompts are started, which is what puts it ahead of
them. Its job has no user: the change's agent is used as it is for anyone, so only where its owner is a Host, up to the
engine's shared limit, and only a failure is told, to who set it to merge or complete, else to who reported it.

## Change states

| From | To | Trigger, and by whom (Auto: by itself) |
| --- | --- | --- |
| New | Report | a report (Reporter) |
| New | Open | adding or replicating (Developer) |
| New | Working | a cycle (Auto) |
| New | Merged | the AI's fix for a release (Auto) |
| Report | Open | open (Developer) |
| Report | Cancelled | cancel (Developer, or its reporter) |
| Open | Working | a first prompt, with a line and an agent (Developer) |
| Working | Ready | work and queue done (Auto) |
| Working | Paused | pause (Developer); failed work or nothing available (Auto) |
| Paused | Working | resume, or drop with prompts queued (Developer); its condition met (Auto) |
| Paused | Ready | drop with nothing queued (Developer) |
| Ready, Complete, Failed | Working | a prompt (Developer) |
| Ready | Complete | mark complete (Developer); auto complete |
| Complete, Failed | Ready | mark incomplete (Developer); an unmet dependency is added |
| Open, Paused, Ready, Complete, Failed | same, Failed to Complete | update without edits (Developer; Auto) |
| Paused, Ready, Complete, Failed | Working, then back, Failed to Complete | update with edits (Developer; Auto) |
| Complete | Merging | merge (Developer); auto merge |
| Merging | Merged | success (Auto) |
| Merging | Failed | unresolved or rejected (Auto) |
| Merging | Complete, Failed if rejected | withdrawn while waiting (Developer) |
| Failed | Merging | merge again (Developer); despite a rejection (Manager) |
| Open, Paused, Ready, Complete, Failed | Cancelled | cancel (Developer) |
| Cancelled | Ready, Open if never worked on, Report if never opened | reopen (Developer) |
| Merged | Released | its line is released (Manager) |

## Actions

A product's actions are whatever `actions.json` at the root of its files says, and nothing about them is kept in
the records. Every state (line, release, change checkpoint) thus has its own, which change, review and merge like
code, and the AI, told the format, can add them. Its schema is served at Dev's `_/actions.schema.json`:

```json
{
  "$schema": "https://<dev address>/_/actions.schema.json",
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

Everything is optional. `setup` installs what the product and what its line uses need beyond the standard tools, to
prepare the isolated environments of AI work, `check` and `build`; its result is reused until a script changes, and it
is given no secrets. `check`, `build` and `deploy` run only as part of a release: without a Check it is not checked
(which the release screen says), without a Build it has no files, and without a Deploy nothing is sent. `actions` are
run by hand on the computer of whoever runs one, mainly to try an app, and are shown by their names alone (up to 60
characters) in the file's order. One may use the same script as `check`. Scripts are single-file C# apps, given by
their path from the root with forward slashes. A file with anything wrong or unknown in it defines nothing: it is shown
where the actions would be, and a release fails on it rather than going out unchecked. Dev runs no actions of its own
accord.

A script runs in its product's folder, with the products it uses in the folders beside it: their source, or their
release files when a release is checked or built. Dev tells it only these, and the AI is told the same:

| Variable      | Value                                                |
| ------------- | ---------------------------------------------------- |
| `DEV_OUTPUT`  | The folder to put the files it hands back in         |
| `DEV_VERSION` | The version of the release it is run for, else empty |

The worker is the only reader of the file, since it holds every state. The module asks it when actions are listed
and again when one is run, so what runs is what the file says at that moment.

Getting a product's source, logged in, is all it takes to run its actions on your own computer, on the newest state of
a line, a release or the checkpoint of a change not yet merged. Actions work on Linux and Windows; a release's scripts
run on Linux, so platforms needing toolchains or restrictive machines of their own, such as iPhone apps, are not
supported. A run says which step it is on (getting files, restoring packages, building, running), shows what restoring
and building print, and says when nothing has been printed for 5 minutes. What it hands back in `DEV_OUTPUT` is saved
to the user's downloads folder. A run is kept only to carry it and show how it went, to those who see the files: an
hour after it ends it is removed, and no page lists runs. Whoever started it or a manager can stop it from any device,
which ends the script and all it started, frees its folder and counts as failed.

## Releases

A release is made from a line: the Release job writes its summary, then Check and Build run as scripts, with no AI, on a
runner of the engine behind that job's agent, chosen as for AI work except that usage and session limits, which a script
does not spend, are ignored. While no such runner is online the release waits, saying why, and can be withdrawn. Its
files are plain files in the suite's folder, so they download without the worker. Releases hard link the files that are
identical between them, so a release's files are replaced, never written over. A release page lists each run, with who,
which commit and the result.

A release lists the changes merged since the line's last one (a line's first: since the last release of the line it was
made from), with a bulleted summary by the AI. Its links are filled in from the releases of the lines it uses, others
can be added, and they are edited until it is published and read by software. Where a used line has unreleased work,
it says so and offers to release that first. The line's merge queue waits meanwhile, so that what is released is what
was checked.

Check and Build change nothing outside Dev and get no secrets, so they can be fixed and rerun freely; Deploy sends
elsewhere and can fail partway. A failed Check, Build or Deploy has the Release agent fix the script or the code, a few
times at most, and the step runs again. A fix is recorded as a change on the line, for Check or Build once the release
is made with it, for Deploy at once; the release fails if the line moved meanwhile. A runner that could not run the
script at all fails the step without a fix. A failed Check or Build makes no release.

A release can be retired, which deletes its files, and restored, which builds it again (Build only) from the source Dev
keeps. One that another was built against is retired only after it and restored before it. A retired release's version,
notes and summary stay listed, and the version is never used again.

Deploy sends a release's files out. The release is made either way, and shows as not deployed while the script waits for
approval or after it failed, when whoever manages releases can run it again. It is given only the built files and its own
script, in an empty folder, with standard tools and no Setup image, and a package cache no other script writes, so that
product code cannot reach it. It alone gets the product's secrets, as environment variables under their own names, which
may not start with `DEV_`. Someone with the secrets permission approves the script. Dev keeps the approval against the
script's content, never reading it from the product's files, so any change holds Deploy back until approved again. It
has to be safe to run again, and be one file with packages at fixed versions, which the AI is told whenever it writes it.

The owner of an engine in the Release job's agent runs the suite's scripts on their computer and can read what they are
given, which Hosts are told where they share such agents.

Software reads them from `_/api/releases/<suite>/<product>/`: `latest` (optionally `?major=` and `?minor=`),
`<version>` and `<version>/files/<name>`, each file with its size and checksum; "latest" leaves out retired releases.
A product whose downloads are not public takes a download token, as a bearer token or `?token=`, which whoever manages
its releases makes and revokes; only its hash is kept.

## Binary files

Git LFS keeps what a product's `.gitattributes` tracks, which the AI's instructions tell it to do for binary files, whatever their size. A
change warns those who see its files when another unmerged change of the product alters the same binary file.
The worker adds no rules of its own. Git is told to keep content in the product's repository, where it goes when the
product is deleted, also from a runner's copy, whose git metadata is apart from it. Checkouts leave pointers, which the
worker replaces with copy-on-write copies of the content, rather than having Git LFS copy it. What cannot be merged,
a file kept by Git LFS or one that is binary anyway, reaches the merging AI as both versions to choose between.

## Disk space

The scheduler has each suite tidied by the worker. The server has no copies to free and puts no limit on a suite. A
suite's page shows its disk use by kind.

## Importing

A new product can take its files from a git repository on any host: an HTTPS address, and optionally a branch, user
name and access token. Only the files come, Git LFS content included, as one commit: no history, tags, releases, other
branches or issues, nothing that refers to where they came from, and no submodules, which are named. Nothing is synced
or pushed back. Until it finishes the product cannot be opened or used; those who may create products see it importing
and can cancel, which leaves no product. A failed or interrupted one stays listed with why, its creator told, to retry
with changed settings or delete.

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

None are made until portal admins give suite backups a Space, preferably on another drive: sharing a suite's is warned
about. A suite restored elsewhere shows what its agents and jobs lack.

A backup is a folder holding the suite's repositories as ordinary bare git repositories, each with its Git LFS
content where Git LFS keeps it, so that a plain `git clone` gets the whole files, and its release files, attachments,
run results and records, with a note on how to read it without Dev. The records are written last, so a folder that has
them is whole. The newest seven are kept, and each links the large files that did not change from the one before where
the drive allows. Those of a deleted suite are kept for 90 days.

The values of secrets are not in a backup, so that whoever gets hold of one cannot use them. They are given again after
a restore, except that restoring a suite in place keeps those it has. Engines and personal agents belong to people, so
a backup holds neither.

Restoring a suite in place keeps its URL IDs and change numbers of now. One made again from a backup, deleted or lost,
gets a new URL ID if another suite has its old one.

The portal's own backup holds `dev.db`. After restoring an older one, suites made since are found in their Spaces and
listed again.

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


