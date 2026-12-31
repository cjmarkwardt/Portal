# Dev's worker

`Apps/Dev/Worker/` is the program that does the git and the AI work. The portal runs it as a service of its own for
the Dev module, so that none of this shares the portal's process, where what runs could reach the portal's database,
keys and mail password, and so that it carries on while the portal restarts, as for an update. Each runner runs one for
its engines, which `DEV_RUNNER=1` tells it. It is talked to in HTTP over a Unix socket, with the records of `Protocol/`.

The server's keeps each suite as plain folders (repositories with their Git LFS content) in the Space of its repositories, keeps
no working copy of anything and runs nothing of a product, so it needs no virtual machine, only `git` and `git-lfs`,
whose absence it reports. A runner's has a virtual machine and works on copies of changes.

## Jobs

AI work, merges and release scripts are jobs. No count limits how many run at once: a job waits for
memory, of which the AI's own processes on the computer and what the virtual machine uses are both counted. One may
always run, some is held back for each just started, and when it runs short new commands in the machine wait while
running ones finish. CPU is shared equally between jobs, with no cap on each. What waits goes by priority (merges,
updates, releases and what someone just started, then queued prompts and loops, then change cycles), and titling never
waits. Jobs of one change never run together, merges into one line happen one after another, and local models one at a
time. A waiting job says why. Jobs are kept on disk: AI work cut off by a restart continues its conversation, while a
script, which may already have published something, is reported as failed instead of run again.

A pause while a job still prepares its environment (which the first run in a new suite or with a new setup script
spends minutes on) stops it at once; a virtual machine being started is left to finish. A hard pause of the AI
interrupts it, and ends its program if it has not stopped within seconds.

A release's script is run by a runner's worker on the files the runner brought it, and what it hands back is left for the
runner to send. Deploy is built from its one file into a folder outside the release's files and started in them, so that
no SDK command runs among files the product made.

## Repositories

Each product is a bare repository with a branch for each line and unmerged change, a change's made at its line's
commit before anything works on it. Files that `.gitattributes` gives to Git LFS stay out of git: each content is
stored once and the repository holds a small pointer.

The server makes commits in the repository alone. Files a runner sends back are written through a temporary index
beside a temporary folder holding only the state's `.gitattributes` and `.gitignore`, so Git LFS keeps and git
ignores what it would in a working copy. An update or merge is `git merge-tree` of the line into the change, by the
change's attributes: conflicts are marked in the commit the runner starts from, and a binary or Git LFS file altered
on both sides is there as both versions. The AI on the runner resolves, and only then does the change or the line
move, so a failed merge lands nothing. A release's fix of a script lands the same way, only on the line it was made
from. The change goes into the line as one commit, so the versions its earlier checkpoints held are not kept.

On a runner a change's copy is a folder of plain files whose git data is kept outside it, so nothing the AI writes
there can become a git setting or hook. A merged change's copy, build output included, is kept as the start of the
line's next change. The copy of a change untouched for two weeks is removed, unless it holds edits no commit does, and
made again from its checkpoints when next needed.

Tidying a suite, once a day while nothing runs, packs the repositories and removes large files nothing has pointed to
for two weeks. What a line, a release or a change still there reaches is kept, cancelled changes included, as they can be
reopened. The files of a run, and those an engine's work starts from, are listed from git, remembered for each commit,
and each is read from the repository as it is fetched, so no copy of them is made on the server. What a runner sends
back waits in the suite's folder only while its job is there.

## Engines

Claude Code, Codex and local models are driven through the Live AI library, on the runner, rather than by driving an
Auto Remote server, whose clients must run its exact version. Their programs and logins stay on its computer, while their file and shell tools are confined to the change's isolated environment. Every message
of a run but the last is a status update, and the last is its summary. Which one is last is only known once more
follows, so a message is reported when the AI calls a tool or says something else after it, not before: waiting for the
next message would hold an update back through all the work after it. Should nothing more be said, that message is the
summary and replaces the update in the thread. A line `CANNOT: <reason>` in the summary means the work failed. A
conversation belongs to one change and engine.

A question that belongs to no change is asked in a conversation that is thrown away, with no tools, or with the web
alone where it is a help question.

Providers' tools are installed and logged in from Dev's pages, so nobody needs a terminal. The worker runs the
providers' own installers, which put the tools in its home folder, and their own login commands, each engine's in a
configuration folder of its own: Claude's gives a page and waits for the code that page shows, Codex's gives a page and
a one-time code (device sign-in, which works from any machine's browser).

Claude and Codex are asked for their models, with efforts, only when the tool is there and logged in (or has a key),
since otherwise at most a list built into it can be had, and the page says why. A local server is asked for its own.
Usage comes through Live AI, which says which limits cover one model alone. It sends a prompt of a few words on a cheap
model before reading, so a reading costs a little of the subscription, and there is none while that prompt is refused,
as at a limit on all use. The worker reads again when work is refused at a limit, so that Dev sees which one is full.

A script is restored, built and run as separate steps, restoring and building within ten minutes.

Secrets are masked in everything a script prints, including one split between two pieces of output.

## Development and tests

The server's worker also turns dictated speech into text, with Whisper, and serves git clones.

`DEV_SANDBOX=direct` runs everything on the computer itself without isolation, and `DEV_STAND_IN=1` replaces the
AI with a scripted engine. Both are for tests and development only. Tests that boot a virtual machine run only with
`DEV_VM_TESTS=1`; the others need no subscription, use real git and take minutes.
