# Using Dev

## What there is

Dev is where software is worked on with AI. A **suite** is a group of products with its members, agents, labels and
instructions, kept in a folder of the server. A **product** has its own code. A **change** is one bug, idea or task,
numbered per product, with a discussion, AI work and edits to the files. Merging a change puts its edits in a **line**,
and a **release** is made from a line.

A product is either **Rolling** (one line, versions are dates) or **Maintained** (major and minor lines, each released
on its own). The kind cannot be changed. A **single product** suite shows only its one product.

## Getting around

- The account icon at the top right opens a menu: the portal, your account and **Sign Out** (or **Sign In**), then
  **Suites** and **Agents**. Other modules are reached through the portal. The number on the icon, on **Suites** and on **Notices** counts unread notices.
- The title of a suite, product or line page is its path from the suite, each part a link; a change, release or run has an arrow up.
- On a wide screen a suite, product or line page shows its main things side by side. On a phone they are tabs under
  the title: **Products** and **Changes** on a suite, **Overview** and **Changes** on a product, **Changes**
  and **Releases** on a line, **Discussion**, **Work** and **Files** on a change.
- Everything else is in the **Menu** (`...`) in the page's corner: Members, Agents, Instructions, Labels, Resources,
  Settings, Cycles, Uses, Release API, Files and Download Zip, as they apply.
- **Files** and **Download Zip** are on a line, a release or a change, not on a maintained product as a whole. A
  change's files open on what it altered, with **All** for everything it holds. On a phone, a change has **Files**
  once it has changed a file.
- **Help**, in the Menu of any page inside a suite, opens this chat, for developers and up.

## Roles

Each role can do everything the ones before it can. A role can be set per product under Members.

- **Reporter**: sees changes, reports, comments and downloads releases. Cannot run AI work.
- **Developer**: runs AI work with any agent open to them, edits prompts, merges, sets labels and lines, replicates,
  cancels, deletes and moderates changes.
- **Host**: also adds their own agents to the suite and sets their sharing, makes suite agents, sets default agents,
  assigns the suite jobs and can remove anyone's agent from the suite.
- **Manager**: also manages releases, lines, members, invite links, instructions, labels, secrets, download tokens,
  sees Resources, and can merge a change the AI rejected.
- **Owner**: also creates, retires and deletes products, manages source and release access, suite settings, and can
  retire or delete the suite.

Who sees source files, whether releases are public and who may report is set by owners per suite (**Settings**) and per
product. With **Reporting** set to **Any Signed-In User** (off to begin with), anyone signed in may do what a Reporter
may without being a member; they are not listed under Members. **View As**, in
a suite, product or line page's `...` menu, tries out a lower role for yourself until you press **Stop** on the banner.

## Creating things

- **New** on the Suites page makes a suite: name, URL ID, **Single Product** or **Multiple Products**, folder, optional
  backup folder and optionally some of your own agents to start with, with the **Default Agent** among them. It needs
  the portal permission to create suites.
- **New** beside Products makes a product: name, URL ID, kind, starting version for maintained ones, and
  optionally **Import From Git** (repository URL, branch, user name and access token for private repositories). Only
  the files are imported, not the history. A failed import can be retried with other settings or deleted.
- A URL ID is what the address uses. While making a suite or product it follows the name, until edited; the button
  beside it puts in a random one. Changing it under **Settings** breaks old links. A product's folder name is set
  once and never changes when it is renamed.

## Reporting and working on a change

**Report** asks for a **Discussion** (what people read), a **Prompt** (what the AI is told), or both. Developers can
also choose line, agent and level, labels, dependencies, **Mode**, **Start Now**, **Auto Complete** and
**Auto Merge**.
The AI writes the title and picks labels, and updates them as it works, unless a person set them.

A change page has **Discussion** (comments, `Ctrl+Enter` sends, **Make Prompt** turns one into a prompt), **Work** (the
AI's side) and the files. **Details** shows line, labels, dependencies, follow-ups and linked changes.
The `...` menu has Track, Rename, Auto Complete, Auto Merge, Download Zip, Replicate, Prompt Editors, Lock Discussion
and cancelling or deleting.

Each change is in **Plan** or **Act** mode, shown in the prompt box and switched there by whoever may prompt
it. In Plan the AI discusses and plans, keeping the plan in documents among the product's files (where it already keeps
them, else `Plans/`), and alters nothing else; in Act it does the work. It is an instruction to the AI, not a lock.
Switching while the AI works tells it at once, and switching starts no work. A change in Plan does not complete or
merge by itself, though you can still do either by hand. A report is in Plan unless **Start Now** is on or a mode is
chosen, and changes made by cycles are in Act.

A violet button in the prompt box names the change's **agent and level**, such as `Daily · Standard`, and turns amber
while the change waits on them. It shows the level's usage and switches the level or the agent for whoever may run AI
work on it. A switch while the AI works pauses the work and resumes it under the new choice. A change that was given
no agent takes the default when work first starts.

In **Work**:

- **Send** (`Ctrl+Enter`) starts work on the prompt. **Queue** sends it once the work before it is done. **Save** keeps
  it as a prepared prompt. Prepared and queued prompts have buttons to edit and delete them.
- **Loop** sends the same prompt again and again, at an interval, up to a number of runs or a time.
- While it works, **Pause** asks **Soft** (finishes its step) or **Hard** (cut off at once). A paused change can
  **Resume**, **Drop** the paused work, or **Resume Later** (after a delay, at a time, or once usage is below a
  percentage).
- The AI posts status updates while working (the interval is a suite setting) and a summary at the end.

On a wide window **Files**, **Discussion** and **Work** each collapse to a bar, giving the others their room. In
Files, **Changed** opens a file as its diff and **All** as the file, and **Diff** / **File** switches an altered one.
The **Word Wrap** button on a file or diff turns wrapping off and on everywhere.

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
- The changes of a suite, product or line are shown as **Board** or **List**, chosen beside the filter button.
- **Release** (in the line's Menu, for managers) shows the version, the changes in it and any warnings, takes notes,
  and runs the product's Check and Build scripts on a runner of the Release agent. A failed or held Deploy leaves the
  release **Not Deployed**, with **Run Deploy Again** on its page for managers.
- **Uses** says which other products' lines a line builds against. Releasing may ask to release those first.
- **Release API** gives the address programs download releases from, and download tokens.

## Cycles

**Cycles** (on a product) start a new change from the same prompt every so often, on one or several agent levels in
turn, optionally completing and merging by itself. They can be paused.

## Actions

`actions.json` at the root of a product's files names the product's scripts, each a single-file C# app given by its
path: `setup`, `check`, `build` and `deploy`, used by Dev itself, and `actions`, an object of button names and their
scripts, as in `{ "build": "Scripts/Build.cs", "actions": { "Open Editor": "Scripts/Open.cs" } }`. All are optional.
The buttons are shown on a line, release or change, and run on your **computer**, which needs the runner. The easiest
way to add one is to ask the AI in a change to add it.

A release runs `check`, `build` and then `deploy` on a runner of the **Release** job's agent, waiting while none is
online, so whoever owns that engine runs the suite's scripts and can read the secrets given to them. When one fails,
the Release agent fixes it and it runs again. `check` and `build` run in the product's Setup environment and `build`
puts the release's files in `DEV_OUTPUT`. `deploy` runs in a folder holding only those files, with standard tools only,
and is the one script given the product's **Secrets** (under its Settings), as environment variables. It has to be safe
to run again. It runs only once someone who may manage secrets has approved it on the release's page, and again after
every change to it.

## Setting up AI work

All AI work, merges included, runs on **runners**: people's own computers with their own subscriptions or models. The
server runs no AI. To get a suite its first agent:

1. **Agents**, then **This Computer**: install the runner program on the computer with the command shown (a
   terminal on Linux, PowerShell on Windows), then **Register** it to your account. Engines need Linux.
2. **Add** an **engine** to it under **Runners**: **Claude** or **Codex** with your own subscription or an API key, or **Local Models** (a
   model server). **Usage Limit %** (or a token limit and period for a key) caps your own use, **Shared Limit %** work
   done for others. **Image Engines**, OpenAI with an API key or a local server, make images, with a model and limits of their own.
3. **New** under **Agents** (same page) makes a personal agent. It has **levels**, such as Quick and Careful, one of them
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

A level's **usage** is a line for each provider limit: how much is used against what holds for you, a mark for how far
through its time it is, and how long until it resets (click that for the exact time). Limits on a single model, and
further groups, open with the button at the end; the button is red while a hidden limit is nearly full. Engines are
not named and several of a group are numbered. A limit on one model holds back only levels using that model.

A conversation is kept per engine while a change stays on one agent. Another engine is briefed from Dev's record of the
change. Switching to another agent drops the conversations.

A runner with an engine starts with its computer and keeps running while signed out; on Linux it may show a command to
run once for that. What it built stays for the next change of the same line. Its CPU, memory and disk limits are set
under **This Computer**, on that computer, and it also runs actions.

## Members, instructions and labels

- **Members**: add people with an account, or make an **Invite Link** with a role, a number of uses, days valid and
  optional approval.
- **Ban** (managers, on someone below them): in a member's `...` menu, or on their report or comment. They lose their
  role and all access to the suite, invite links included, and the addresses they used there are refused too, signed in
  or not, public releases included, unless a member with a role asks from one. Members lists banned accounts and
  addresses, each unbanned on its own; unbanning does not give the role back. What they wrote stays.
- **Instructions**: text the AI follows for each kind of work (work, merge, update, release, reports). A product can add
  to its suite's.
- **Labels**: suite or product labels. **Suggest** asks the AI for improvements to approve or dismiss.

## Settings, backups and notices

- Suite **Settings** (owners): name, status interval, access, backup folder and interval, **Back Up Now**, restore a
  backup, Single Product, URL ID, retire and delete.
- **Notices**, on the Suites page beside the suites (a tab on a phone), lists what needs your attention. Track a change to hear of it. Hosts
  also hear when work waits for an agent, and an owner when their engine is signed out or lacks its key.
- The microphone beside a text box dictates into it. Developers and up of that product have it.

## This help chat

It answers questions about Dev. It runs on the agent of the suite's Help job, or the default agent, and counts towards
that engine's usage. It cannot see or change anything of the suite, and can only read the web. Developers and up have
it, each their own chat in each suite, which **Clear** forgets.
