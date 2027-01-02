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
updates, releases and what someone just started, then queued prompts and loops, then missions), and titling never
waits. Jobs of one change never run together, and merges into one line happen one after another. A waiting job says why. Jobs are kept on disk: AI work cut off by a restart continues its conversation in the files it had, while a
script, which may already have published something, is reported as failed instead of run again. Whoever starts the
worker can have it drop them instead (`DEV_RUNNER_FRESH`).

A pause while a job still prepares its environment (which the first run in a new suite or with a new setup script
spends minutes on) stops it at once; a virtual machine being started is left to finish. A hard pause
stops the AI with every command it started; if it does not end within seconds, its program is ended.

A release's script is run by a runner's worker on the files the runner brought it, and what it hands back is left for the
runner to send. Deploy is built from its one file into a folder outside the release's files and started in them, so that
no SDK command runs among files the product made.

## Repositories

Each product is a bare repository with a branch for each line and unmerged change, a change's made at its line's
commit before anything works on it. Files that `.gitattributes` gives to Git LFS stay out of git: each content is
stored once and the repository holds a small pointer.

The server makes commits in the repository alone. What a runner pushes is one commit with whole trees, so it is checked
before anything refers to it (`PushStore`): built on the job's commit, no names git or a computer takes for something
else, no submodules, and nothing in git that `.gitattributes` gives to Git LFS. The last push of a change is kept with
it, so that the next sends only what is new. An update or merge is `git merge-tree` of the line into the change, by the
change's attributes: conflicts are marked in the commit the runner starts from, and a binary or Git LFS file altered
on both sides is there as both versions. The AI on the runner resolves, and only then does the change or the line
move, so a failed merge lands nothing. A release's fix of a script lands the same way, only on the line it was made
from. The change goes into the line as one commit, so the versions its earlier checkpoints held are not kept.

Pages ask about repositories of many gigabytes, so each answer costs what it shows. What a change altered, and which
merged changes it lacks, are worked out once for a pair of commits and kept in memory up to a limit; the diff of one
file is read on its own. A folder is listed alone, a search stops git at the 200 hits shown, and a zip or a downloaded
file is written to the response while git reads it, large ones from where Git LFS keeps them. What git prints is taken
as it comes (`SinkStream`) wherever it may be long. Files over 10 MB count as binary (`core.bigFileThreshold`), and the
patch a change is replicated from names binary files without their contents.

On a runner a change's copy is a folder of plain files whose git data is kept outside it, so nothing the AI writes
there can become a git setting or hook. Every copy is a btrfs snapshot with its git index, switched to its state by
writing only the files that differ, and removed as one. Each line keeps two to start from: its base, which is what the
last merged change left, build output included, and a clean one nothing is built in, which used products, release
scripts and Setup images come from. Never from another change's, whose files would leak into it. Side chats on a
change share one read-only copy for each state, and those on a line and planners the clean one. Dev's own filter stands in for git-lfs, which would write each file a
second time. Nothing may alter the owner, mode or index of a whole copy, as git then reads every file again. The copy of a change untouched for two weeks is removed, unless it holds edits no commit does, and
made again from its checkpoints when next needed.

Tidying a suite, once a day while nothing runs, packs what is new in the repositories (git never does by itself) and
removes what no kept state reaches: those of lines, releases and changes still there, cancelled ones included, as they can
be reopened. Once a week it is estimated how much git data nothing reaches, and from a quarter on the repository is packed
anew without it. Anything in use must therefore have a reference by the time the suite's lock is let go. On a runner,
whose copies borrow the objects, they are only set aside for two weeks first. Which Git LFS files each commit names
anew is worked out once and kept in the repository's `dev/states`, so one that no commit left names goes without reading
the repository, unless it was written in the last two weeks.

Backups copy the files themselves, in the worker's process: the references are noted first and nothing that removes files
runs until the end (`IRemovalGate`), so whatever they name is found while work goes on. Packs, objects and Git LFS files
are named by what they hold, so one that is there already is linked or left.

A runner is sent a state as a pack of what it lacks and Git LFS contents straight from where they are kept, so no copy
of them is made on the server (`SourceStore`). The virtual machine has no login and no way to its computer: the runner
talks to Dev and its worker passes packs in and out (`StateStore`).

## Engines

Claude Code, Codex, GitHub Copilot and local models are driven through the Live AI library, on the runner, rather than by driving an
Auto Remote server, whose clients must run its exact version. Their programs and logins stay on its computer, while
their file and shell tools are confined to the change's isolated environment. Live AI is only opened once an engine is
asked something, so a runner without engines needs no AI tool.

Work ends with an answer whose shape Live AI checks (`WorkAnswer`): done, cannot and why, unfinished, or for a merge
rejected, with a summary and what else the module asks for, such as the change's title. Work that ends without one is
asked for it once more and then failed, so that work that merely stopped is never taken for done. Likewise a limit, a
lost login or a missing tool is told by the kind of Live AI's failure, never by its wording. A prompt sent to work under
way joins it and is covered by the same answer. Every message on the way is a status update, reported when the AI calls
a tool or says something else after it; where a prompt is to be confirmed first, the first message after it is that and is
reported at once. What happened while the AI was not there goes with the prompt as notes, which
are not the user's words.

A conversation belongs to one change and engine, and a side chat's to the chat. Live AI keeps them in `conversations`,
found by the labels they were given, and moves one to where the change's copy is and to the login the engine uses now.
One that cannot be gone on with is begun anew from the module's record. Those of versions that kept their own record of
them are removed a day after this way began, not at once, as the version before would need them if an update is taken
back.

Use is counted from the events of work as it goes, so that stopped work counts too, and for a question from its result,
so nothing counts twice. A question cancelled on the way has no result, so what it used is not counted.

A model server that takes one prompt at a time (an option of the engine, on unless turned off) is queued for by Live AI,
in the order prompts come and with short questions among them, and what waits says so. One Live AI instance holds the
queue, shared by all engines held to it, so engines with the option off are given another. A server the runner has a
command for is started by Live AI when it does not answer as its models are listed or run, and ends with the worker.

Services linked to an account are given to a conversation with each piece of work, so work without them has none even
where the conversation had them before.

The AI hands tasks only to the helpers its job names, through Live AI, and to none where the job names none. They are
given anew each time a conversation is loaded, and the keys among them are taken out of it when it ends. Live AI counts
their use apart from the work's and tells it by helper (`HelperWatch`), so each goes to its own engine. The helpers of an
engine at a limit or without its login are taken out at once, which Live AI follows from the next prompt. A helper that
fails fails only its task.

Images are made with Live AI's image tool, which never replaces a file. A job whose agent has an image engine gives its
session an image setup at each load, with a generator that says what the engine's models can do and passes each request
on to the runner, its images as files in a folder of the request. The worker on the image engine's runner makes them with
Live AI's own generator for OpenAI or a local server.

A question that belongs to no change is asked in a conversation that is thrown away, with no tools, or with the web
alone where it is a help question. Its answer can be asked for in a shape, which then comes as JSON that fits it. A
side chat (`ChangeAsker`) keeps a conversation of its own and alters no file: its
files are mounted from a read-only container, and it has neither a shell nor tools that write files.

Providers' tools are installed and logged in from Dev's pages through Live AI, so nobody needs a terminal: Claude's
login gives a page and waits for the code that page shows, Codex's and Copilot's give a page and a one-time code (device
sign-in, which works from any machine's browser). Each login is an account of Live AI's in a folder of its own,
`sign-ins/<id>/claude`, `codex` or `copilot`. Whether a tool is there, its version and its login are read without a prompt. One
older than Live AI takes cannot be used, and installing updates it; where the installer put it is remembered
(`tools.json`), as an older one may come first on the `PATH`.

All but local models are asked for their models, with efforts, only when the tool is there and logged in (or has a key).
Only a list that came from the tool is shown, never the one built into Live AI, and else the page says why, as where a
local server does not answer. With the models goes which of them each general choice comes to, and work that runs on a
general choice says which it runs on. Usage is read without a prompt and costs nothing. Live AI says which limits cover one
model alone. The worker reads again when work is refused at a limit, so that Dev sees which one is full.

A script is restored, built and run as separate steps, restoring and building within ten minutes.

Secrets are masked in everything a script prints, including one split between two pieces of output.

## Development and tests

The server's worker also turns dictated speech into text, with Live AI's Whisper, whose model it fetches once, and
serves git clones.

`DEV_SANDBOX=direct` runs everything on the computer itself without isolation, for tests and development only. No AI is
built into the worker for them: tests give it Live AI's fake, with a script that does what the lines of a prompt say
(`Apps/Dev/StandIn/`). A worker that is a process of its own loads it where `DOTNET_STARTUP_HOOKS` names its assembly,
which ships with nothing. Tests that boot a virtual machine run only with
`DEV_VM_TESTS=1`; the others need no subscription, use real git and take minutes.
