# Using Dev

## What there is

Dev is where software is worked on with AI. A **suite** is a group of products with its members, agents, labels and
instructions, kept in a folder of the server. A **product** has its own code. A **change** is one bug, idea or task,
numbered per product, with a discussion, AI work and edits to the files. Merging a change puts its edits in a **line**,
and a **release** is made from a line.

A product is either **Rolling** (one line, versions are dates) or **Maintained** (major and minor lines, each released
on its own). The kind cannot be changed. A **single product** suite shows only its one product.

## Getting around

- The sidebar lists the current level and can be opened with the button at its top. The icon at its top lists the
  levels above (module, suite, product, line), and the title's path does the same on product and line pages.
- On a wide screen a suite, product or line page shows its main things itself, and everything else is in the **Menu**
  (`...`) in the page's corner: Members, Agents, Instructions, Labels, Resources, Settings, Cycles, Uses, Release
  API, Files and Download Zip, as they apply. On a phone they are tabs at the bottom.
- **Files** and **Download Zip** are on a line, a release or a change, not on a maintained product as a whole. A
  change's files open on what it altered, with **All** for everything it holds. On a phone, a change has **Files**
  once it has changed a file.
- **Help**, in the sidebar, opens this chat on any page inside a suite, for developers and up.

## Roles

Each role can do everything the ones before it can. A role can be set per product under Members.

- **Reporter**: sees changes, reports, comments and downloads releases. Cannot run AI work.
- **Developer**: runs AI work with any agent open to them, edits prompts, merges, sets labels and lines, replicates,
  cancels, deletes and moderates changes, and runs actions on the server.
- **Host**: also adds their own agents to the suite and sets their sharing, makes suite agents, sets default agents,
  assigns the suite jobs and can remove anyone's agent from the suite.
- **Manager**: also manages releases, lines, members, invite links, instructions, labels, secrets, download tokens,
  sees Resources, and can merge a change the AI rejected.
- **Owner**: also creates, retires and deletes products, manages source and release access, suite settings, and can
  retire or delete the suite.

Who sees source files and whether releases are public is set per suite (**Settings**) and per product. **View As**, in
a suite, product or line page's `...` menu, tries out a lower role for yourself until you press **Stop** on the banner.

## Creating things

- **New** on the Suites page makes a suite: name, optional URL ID, **Single Product**, folder and optional backup
  folder. It needs the portal permission to create suites.
- **New** beside Products makes a product: name, optional URL ID, kind, starting version for maintained ones, and
  optionally **Import From Git** (repository URL, branch, user name and access token for private repositories). Only
  the files are imported, not the history. A failed import can be retried with other settings or deleted.
- A URL ID is what the address uses. Changing it under **Settings** breaks old links. A product's folder name is set
  once and never changes when it is renamed.

## Reporting and working on a change

**Report** asks for a **Discussion** (what people read), a **Prompt** (what the AI is told), or both. Developers can
also choose line, agent and level, labels, dependencies, **Start Now**, **Auto Complete** and **Auto Merge**.
The AI writes the title and picks labels, and updates them as it works, unless a person set them.

A change page has **Discussion** (comments, `Ctrl+Enter` sends, **Make Prompt** turns one into a prompt), **Work** (the
AI's side) and the files. **Details** shows line, labels, dependencies, follow-ups and linked changes.
The `...` menu has Track, Rename, Auto Complete, Auto Merge, Download Zip, Replicate, Prompt Editors, Lock Discussion
and cancelling or deleting.

A violet button left of the change's buttons names its **agent and level**, such as `Daily · Standard`, and turns amber
while the change waits on them. It shows the level's usage and switches the level or the agent for whoever may run AI
work on it. A switch while the AI works pauses the work and resumes it under the new choice. A change that was given
no agent takes the default when work first starts.

In **Work**:

- **Send** (`Ctrl+Enter`) starts work on the prompt. **Queue** sends it once the work before it is done. **Save** keeps
  it as a prepared prompt.
- **Loop** sends the same prompt again and again, at an interval, up to a number of runs or a time.
- While it works, **Pause** asks **Soft** (finishes its step) or **Hard** (cut off at once). A paused change can
  **Resume**, **Drop** the paused work, or **Resume Later** (after a delay, at a time, or once usage is below a
  percentage).
- The AI posts status updates while working (the interval is a suite setting) and a summary at the end.

States: **Open** (nothing done), **Working** (working or queued), **Paused** (paused or failed work waits), **Ready**
(worked on), **Complete**, **Merging**, **Merged**, **Released**, **Failed** (merge failed), **Cancelled**.

To finish a change: **Complete**, then **Merge**. **Reopen** goes back. **Auto Complete** and **Auto Merge** do these by
themselves. Merging runs an AI check of the merge and resolves conflicts, and with merge instructions it may reject the
change, saying why. A merge or release that still waits for an agent can be given up with **Withdraw Merge** or
**Withdraw Release**.

## Behind and updating

A change keeps the code of its line as it was when it was made. A badge such as **2 Behind** counts changes merged
since that it lacks. **Update** brings it up to date: at once when it has no edits, otherwise the AI merges and
resolves conflicts. Nothing updates by itself except where only that stands between a change and something waiting on
it.

**Update Checkpoint** appears when there is newer work than the checkpoint, which is the state that files and actions
of a change use.

## Dependencies

A change can depend on others (**Depends On** in the details or the report). **Strict** holds back all AI work until
they are merged and in its files, **Loose** only holds back completing and merging. **Follow-Up** reports a change
that depends on this one.

## Lines, releases and using other products

- A maintained product page lists major and minor lines, with buttons to start the next minor or major line and to
  retire or restore them. A toggle switches between active and retired lines.
- A line shows its changes as **Board** or **List**, with search and filters.
- **Release** (in the line's Menu, for managers) shows the version, the changes in it and any warnings, takes notes,
  and builds with the product's check and publish scripts.
- **Uses** says which other products' lines a line builds against. Releasing may ask to release those first.
- **Release API** gives the address programs download releases from, and download tokens.

## Cycles

**Cycles** (on a product) start a new change from the same prompt every so often, on one or several agent levels in
turn, optionally completing and merging by itself. They can be paused.

## Actions

`actions.json` at the root of a product's files defines buttons shown on a line, release or change. Actions either run
on the **server** or on your **computer**, which needs the runner. `setup`, `check` and `publish` are special entries
used by Dev itself, and `actions` lists the rest, each with a `name`, a `script` (a single-file C# app) and `server`
true or false. The easiest way to add one is to ask the AI in a change to add it. Secrets for scripts are set under the
product's Settings.

## Setting up AI work

All AI work, merges included, runs on **runners**: people's own computers with their own subscriptions or models. The
server runs no AI. Until a suite has an agent that others may use, its page lists the steps for Hosts:

1. **Runner** (in the sidebar of Dev's start page): install the program on the computer with the command shown (a
   terminal on Linux, PowerShell on Windows), then **Register** it to your account. Engines need Linux.
2. **Add** an **engine** there: **Claude** or **Codex** with your own subscription or an API key, or **Local Models** (a
   model server). **Usage Limit %** (or a token limit and period for a key) caps your own use, **Shared Limit %** work
   done for others. **Image Engines**, OpenAI with an API key or a local server, make images, with a model and limits of their own.
3. **Agents** (same sidebar): **New** makes a personal agent. It has **levels**, such as Quick and Careful, one of them
   **Default**. Each level names engines with their model, version and effort, or a level of another of your agents,
   and may name an image engine so that the AI can make pictures.
4. In the suite, **Agents**, then **Add** under Personal (Hosts only). **Share With Suite** lets others pick it and the
   suite use it. Without that only you put a change on it, and others may still prompt that change unless you turn
   **Others Can Use My Changes** off.

**Max Sessions**, on an engine and on each level, caps how many pieces of work run at once there; empty means any
number. Short questions such as titles and help do not count. Work goes to another in the level while one is full, or
waits for room.

A level's targets are in **groups**: Dev takes turns within the first, and goes to the next only while nothing in it is
available. Dev never changes level by itself. A target is unavailable while its runner is off, its engine is signed
out, lacks its key or is at its limit, or may not be used there. Work with nothing available waits, says why, and
carries on by itself.

**Suite agents**, made by Hosts under Suite, name levels of the agents in the suite. **Jobs** says which agents do
**Merge**, **Release**, **Titles and Labels**, **Label Suggestions** and **Help**, and uses the default agent for any
left empty. A suite and each product can set a **Default Agent**. An engine only works on products whose files its
owner sees, and for others only while its owner is a Host.

A level's **usage** shows how much of each provider window is used against the limit that holds for you, how far
through the window it is and when it resets. No engine or model is named, several engines of a group are numbered, and
an icon opens the further groups.

A conversation is kept per engine while a change stays on one agent. Another engine is briefed from Dev's record of the
change. Switching to another agent drops the conversations.

A runner with an engine starts with its computer and keeps running while signed out; on Linux it may show a command to
run once for that. What it built stays for the next change of the same line. Its CPU, memory and disk limits are set on
its page, and it also runs local actions.

## Members, instructions and labels

- **Members**: add people with an account, or make an **Invite Link** with a role, a number of uses, days valid and
  optional approval.
- **Instructions**: text the AI follows for each kind of work (work, merge, update, release, reports). A product can add
  to its suite's.
- **Labels**: suite or product labels. **Suggest** asks the AI for improvements to approve or dismiss.

## Settings, backups and notices

- Suite **Settings** (owners): name, status interval, access, backup folder and interval, **Back Up Now**, restore a
  backup, Single Product, URL ID, retire and delete.
- **Notices**, in the sidebar of Dev's start page, lists what needs your attention. Track a change to hear of it. Hosts
  also hear when work waits for an agent, and an owner when their engine is signed out or lacks its key.
- Dev's own **Settings** (in the sidebar of Dev's start page, for its administrators): isolation (the virtual machine work runs in),
  the AI tools, resource limits and dictation.

## This help chat

It answers questions about Dev. It runs on the agent of the suite's Help job, or the default agent, and counts towards
that engine's usage. It cannot see or change anything of the suite, and can only read the web. Developers and up have
it, each their own chat in each suite, which **Clear** forgets.
