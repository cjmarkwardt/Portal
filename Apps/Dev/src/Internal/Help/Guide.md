# Using Dev

## What there is

Dev is where software is worked on with AI. A **suite** is a group of products with its members, agents, labels and
instructions. A **product** has its own code. A **change** is one bug, idea or task,
numbered per product, with a discussion, AI work and edits to the files. Merging a change puts its edits in a **line**,
and a **release** is made from a line.

A product is either **Rolling** (one line, versions are dates) or **Maintained** (major and minor lines, each released
on its own). The kind cannot be changed. A **single product** suite shows only its one product.

## Getting around

- The account icon at the top right opens a menu: **Suites**, **Agents** and **Runners**, each a page of its own (a
  visitor has only **Suites**), then **Notices**, **Messages**, **Account** and **Logout**, or for a visitor **Login**
  and **Register**. Notices, messages and the account open over the page you are on. The number on the icon counts
  unread notices and messages. Other modules are not listed; each is reached at its own address.
- The title of a suite, product or line page is its path from the suite, each part a link; a change, release or run has an arrow up.
- On a wide screen a suite, product or line page shows its main things side by side. On a phone they are tabs under
  the title: **Products** and **Changes** on a suite, **Overview** and **Changes** on a product, **Changes**
  and **Releases** on a line, **Discussion**, **Work** and **Files** on a change.
- Everything else is in the **Menu** (`...`) in the page's corner: Members, Agents, Instructions, Labels, Journal, Resources,
  Settings, Side Chats, Uses, Release API, Files and Download Zip, as they apply.
- **Files** and **Download Zip** are on a line, a release or a change, not on a maintained product as a whole. A
  change's files open on what it altered, with **All** for everything it holds. On a phone, a change has **Files**
  once it has changed a file.
- In files, folders open as a tree, markdown and drawings switch between **Preview** and **Source**, a line number
  links to its line, and every file can be downloaded.
- A change's **All** also lists what its actions left on your computer, marked **Local** and seen only there.
- **Front Page**, in the Menu of a product (of the line on a rolling one), is a read-only page with the README, files,
  clone command, **Download Zip** and releases of a picked line or release.
- **Help**, in the Menu of any page inside a suite, opens this chat, for developers and up.

## Addresses

A suite's page is at `/<suite>` and a product's at `/<suite>/<product>`, by their URL IDs, with `changes/<number>`,
`lines/<version>` and `releases/<version>` below a product. A single product suite is at `/<suite>`, with `-` in the
product's place below it (`/<suite>/-/changes/5`); such links keep working after the mode is turned off, until a rename.
Dev's own pages are under `/_/`, such as `/_/runners`. Editors can read the schema of `actions.json` at
`/_/actions.schema.json`.

## Cloning with git

**Clone**, above a product's files, shows its address for git and your **Access Tokens**. The address is the
product's page with `.git` after it (`git clone https://.../<suite>/<product>.git`, or `/<suite>.git` for a single
product suite). It is read only: clone, fetch and Git LFS downloads work, pushing is refused. Opened in a browser, it
shows the front page.

- Branches are the lines by version (`main` for a rolling product) and each unmerged change as `changes/<number>`;
  releases are tags. The whole history comes with a clone.
- Whoever may see the product's files (**Source**) may clone it. Where that is everyone, git needs nothing.
  Otherwise it asks for a user name and password: any user name, with an access token as the password.
- **New** makes a token, shown once. It can do what your account can at the time, and stops with **Revoke** or with
  the account. Your password or login does not work with git.
- Only a few clones without a token run at once; others wait, or are told to try again.

## Roles

Each role can do everything the ones before it can. A role can be set per product under Members.

- **Reporter**: sees changes and their discussions, reports, comments, follows and downloads releases. Sees no AI
  work, prompts or why work paused or failed, and files only where **Source** includes them.
- **Developer**: runs AI work with any agent open to them, edits prompts, merges, sets labels and lines, replicates,
  cancels, deletes and moderates changes, and keeps journals.
- **Host**: also adds their own agents to the suite and sets their sharing, makes suite agents, sets the default
  agents and can remove anyone's agent from the suite.
- **Manager**: also manages releases, lines, members, invite links, instructions, labels, secrets, download tokens,
  sees Resources, and can merge a change the AI rejected.
- **Owner**: also creates, retires and deletes products, sets visibility, source and report limits, suite settings,
  and can retire or delete the suite.

Owners set two things for a suite (**Settings**), which each product follows unless it sets its own:

- **Visibility**: **Private** (members only, to begin with), **Public** (listed, and anyone, logged in or not,
  downloads releases) or **Open** (public, and any logged-in user acts as a Reporter without being a member).
- **Source** (who views and downloads files): **Developers** (to begin with), **Members** (Reporters too) or
  **Everyone** (anyone, logged in or not). Making something private turns Everyone into Members.

Changes go with the source: whoever may see a product's files sees its changes too, with their files, discussions and
attachments, visitors included where Source is Everyone. Without a role that is all: reporting, commenting, following
and every other action take what they always do, and AI work and prompts take Developer. A banned account or address
sees nothing.

**View As**, in a suite, product or line page's `...` menu, tries out a lower role for yourself until you press
**Stop** on the banner. Others are shown by display name, never by email address, in the color of their role in the suite.

## Finding suites

The Suites page lists **Tracked** suites or **All** you can see, switched by the button beside its title. Creating, being added to or visiting a suite tracks
it; **Untrack** takes it off until your next visit. Managers see who tracks a suite, under Members.

## Creating things

- **New** on the Suites page makes a suite: name, URL ID, **Single Product** or **Multiple Products**, and optionally
  some of your own agents to start with, with the **Default Agent** among them. It needs Dev's **Creator** role, which portal admins give.
- **New** beside Products makes a product: name, URL ID, kind, starting version for maintained ones, and
  optionally **Import From Git** (repository URL, branch, user name and access token for private repositories). Only
  the files are imported, not the history. A failed import can be retried with other settings or deleted.
- A URL ID is what the address uses. While making a suite or product it follows the name, until edited; the button
  beside it puts in a random one. Changing it under **Settings** breaks old links. A product's folder name is set
  once and never changes when it is renamed.

## Reporting and working on a change

Reporters have **Report**: a title, labels, what is wrong or wished for with files, and on a maintained product the
version it was seen in. It makes a change in **Report**: no AI runs until a developer presses **Open**. Its reporter
may edit it, and cancel it until it is opened.

Developers have **Change** instead, which asks for a **Discussion** (what people read), a **Prompt** (what the AI is
told), or both, and optionally line, agent, labels, dependencies, **Mode**, **Start Now**, **Auto Complete**,
**Auto Merge**, **Auto Update**, **Status Interval** and **Confirm Prompts**. The AI writes titles and picks labels, and
updates them as it works, unless a person set them.

A change page has the files, **Work** (the AI's side) and **Discussion** (comments, `Ctrl+Enter` sends).
**Make Prompt** quotes a comment in a saved prompt: the quote stays under its author, can be removed but not edited,
and goes with its comment if that is deleted first. The AI is told who wrote everything it is given and their role, and
takes what people below Developer wrote as a problem or wish, not as instructions.
**Details** shows line, labels, dependencies, follow-ups and linked changes. The `...` menu has Follow, Rename,
Auto Complete, Auto Merge, Auto Update, Keep Whole, Download Zip, Replicate, Lock Discussion and cancelling or deleting.

Each change is in **Plan** or **Act** mode, shown in the prompt box by a button that whoever may prompt it clicks to
switch. In Plan the AI discusses and plans, keeping the plan in documents among the product's files (where it already keeps
them, else `Plans/`), and alters nothing else; in Act it does the work. It is an instruction to the AI, not a lock.
Switching tells an AI at work at once, and starts no work. A change in Plan does not complete by itself. A new
change is in Plan unless **Start Now** is on or a mode is chosen, and changes made by missions are in Act.

A violet button in the prompt box names the change's **agent** and turns amber while the change waits on it. It lists the
agents with their models and usage, and switches to another for whoever may run AI work on it. A switch while the AI
works pauses the work and resumes it with the new one. A change that was given no agent takes the **New Changes** one
when work first starts.

In **Work**:

- **Send** (`Ctrl+Enter`) starts work on the prompt. The arrow beside it has **Queue** (send it once the work before
  it is done), **Act** (while the change is in Plan: switch to Act and have the AI fully implement the plan, with what
  is written added), **Save**, **Loop**, **Voice Input** and **Attach**. The arrow beside **Comment** has **Voice
  Input** and **Attach**.
- A **saved** prompt is private to whoever saved it until they **Share** it, for good, after which everyone who may
  edit prompts sees and edits it. Sending or queuing it shares it, and the prompt saved with a new change is shared from
  the start.
- **Loop** sends the same prompt again and again, at an interval, up to a number of runs or a time.
- While it works, **Pause** asks **Soft** (finishes its step) or **Hard** (cut off at once). A paused change can
  **Resume**, **Drop** the paused work, or **Resume Later** (after a delay, at a time, or once usage is below a
  percentage).
- While working, the AI posts status updates, about every **Status Interval** (10 minutes unless set, empty for never),
  and at the end a summary. With **Confirm Prompts**, on unless turned off, it first says what it understood, without
  waiting. Both are in Details and apply from the next work.
- **Side Chats**, a tab beside Work, asks the AI about the change without altering its files, also while it works. It reads the
  latest files and the thread, and runs no commands. A chat is yours alone until you **Share** it, for good. The icon
  button on an answer attaches it, with its question, to the prompt you are writing. A line (or a rolling product) has
  **Side Chats** of its own in its Menu, about its newest files: tick one or more answers there and **New Change** opens
  with them attached to its first prompt.

On a wide window **Files**, **Work** and **Discussion** each collapse to a bar, giving the others their room. In
Files, **Changed** opens a file as its diff and **All** as the file, and **Diff** / **File** switches an altered one.
The **Word Wrap** button on a file or diff turns wrapping off and on everywhere.

States: **Report** (not yet opened by a developer), **Open** (nothing done), **Working** (working or queued), **Paused** (paused or failed work waits), **Ready**
(worked on), **Complete**, **Merging**, **Merged**, **Released**, **Failed** (merge failed), **Cancelled**.

To finish a change: **Complete**, then **Merge**. **Reopen** goes back. **Auto Complete** and **Auto Merge** do these by
themselves, are switched separately and are off on a new change. **Auto Complete** acts when a turn of work ends: the one
under way, or a later one (the first, on a change not started), so turning it on after the work is done completes
nothing. **Auto Merge** merges a change once it is marked complete, by hand or by **Auto Complete**. Merging runs an AI check of the merge and resolves conflicts, and with merge instructions it may reject the
change, saying why. A merge or release that still waits for an agent can be given up with **Withdraw Merge** or
**Withdraw Release**.

## Behind and updating

A change keeps the code of its line as it was when it was made. A badge such as **2 Behind** counts changes merged
since that it lacks. **Update** brings it up to date: at once when it has no edits, otherwise the AI merges and
resolves conflicts. **Auto Update**, off unless turned on, does this by itself with a **Delay** of 24 hours unless set
otherwise: it checks when turned on and then after each delay, counted from its last update, and updates a change that is
behind. With a delay of 0 it updates whenever the change falls behind. It acts for nobody, so it goes on whoever turned
it on, goes ahead of queued prompts, leaves alone a change that is Paused, Failed, Merging, Merged, Released or
Cancelled, and after a failed update waits for the line to move. Turning it on takes whoever may have the change's agent
work. Otherwise nothing updates by itself except where only that stands between a change and something waiting on it.

**Update Checkpoint** appears when there is newer work than the checkpoint, which is the state that files and actions
of a change use.

## Dependencies

A change can depend on others (**Depends On** in the details or the new change). **Strict** holds back all AI work until
they are merged and in its files, **Loose** only holds back completing and merging. **Follow-Up** adds a change
that depends on this one.

## Lines, releases and using other products

- A maintained product page lists major and minor lines, with buttons to start the next minor or major line and to
  retire or restore them. An **Active** / **Retired** button switches which are listed.
- The changes of a suite, product or line are shown as **Board** or **List**, switched beside the filter button.
- **Release** (in the line's Menu, for managers) shows the version, the changes in it and any warnings, takes notes,
  and runs the product's Check and Build scripts on a runner of the Releases agent. A failed or held Deploy leaves the
  release **Not Deployed**, with **Run Deploy Again** on its page for managers.
- **Uses** says which other products' lines a line builds against. Releasing may ask to release those first.
- **Release API** gives the address programs download releases from, and download tokens.

## Missions

A **mission** keeps making changes on a line by itself. Its **planner** reads the line's files and decides what each
change does. **+ Mission**, beside **+ Change**, starts one (developers). It belongs to the line, not to whoever started it.

- Tell the planner what you want on the mission's page, or ask it things. Later messages override earlier ones, and the
  next pick goes by them. Told nothing, it picks what it judges worth doing. Each pick shows there and starts at once.
- **Every** is how long it waits between picks, **At Once** how many of its changes it keeps working. It picks no more
  while **Max Unmerged** of them are not merged, and **Max Changes** is how many it makes in all.
- It uses only shared agents, the **Missions** default with none chosen. **Auto Complete** and **Auto Merge** are for
  all its changes and on unless turned off (**Auto Merge** only for whoever may merge, who alone can turn it on). Its changes start with its **Status Interval** (20
  minutes unless set) and **Confirm Prompts** (off unless turned on).
- Its changes are **Working**, **Needs You** (open, ready or complete), **Stuck** (paused or failed) or **Merged**. A
  flag on a card marks a change of a mission and opens the mission.
- It is **Running**, **Waiting** (at Max Unmerged, or no agent available), **Paused** (by someone, or nothing was worth
  doing), **Stopped** (3 of its changes failed in a row, its line is retired or it has no shared agent) or **Finished**.
  **Resume** has it go on, and counts failures anew.
- Bars above the changes of a line, product or suite show its missions; finished ones are behind a link. **Details** on
  its page has its settings. The **Discussion** is for people: a comment's menu has **Quote To Planner**.
- **Remove**, in its `...` menu, deletes the planner and discussion. Its changes stay.

## Actions

`actions.json` at the root of a product's files names the product's scripts, each a single-file C# app given by its
path: `setup`, `check`, `build` and `deploy`, used by Dev itself, and `actions`, an object of button names and their
scripts, as in `{ "build": "Scripts/Build.cs", "actions": { "Open Editor": "Scripts/Open.cs" } }`. All are optional.
The buttons are shown on a line, release or change, and run on your **computer**, which needs the runner. The easiest
way to add one is to ask the AI in a change to add it.

A release runs `check`, `build` and then `deploy` on a runner of the **Releases** agent, waiting while none is
online, so whoever owns that text engine runs the suite's scripts and can read the secrets given to them. When one fails,
the Releases agent fixes it and it runs again. `check` and `build` run in the product's Setup environment and `build`
puts the release's files in `DEV_OUTPUT`. `deploy` runs in a folder holding only those files, with standard tools only,
and is the one script given the product's **Secrets** (under its Settings), as environment variables. It has to be safe
to run again. It runs only once someone who may manage secrets has approved it on the release's page, and again after
every change to it.

## Setting up AI work

All AI work, merges included, runs on **runners**: people's own computers with their own subscriptions or models. The
server runs no AI. To get a suite its first agent:

1. **Runners**: the bar tagged **Local** is this computer. While it reads **Not Set Up**, install the runner program
   with the command it holds (a terminal on Linux, PowerShell on Windows), then **Register** it to your account. Text
   engines need Linux.
2. **Add** a **text engine** in the runner's bar: **Claude**, **Codex** or **GitHub Copilot** with your own subscription or an
   API key (for Copilot a GitHub token), or **Local Models** (a model server). **Usage Limit %** (or a token limit and period for a key or token) caps your own use,
   **Shared Limit %** work done for others. **Image Engines**, OpenAI with an API key or a local server, make images,
   with limits of their own. Pick a **Fast Model** and a **Strong Model**, between which the AI picks by the task; with
   OpenAI each is **Automatic**, the newest, until picked, and a local server needs both. Transparent backgrounds need
   both models to make them.
3. **New** on the **Agents** page makes a personal agent. It names text engines with their model, version and effort,
   or other agents of yours, and may name an image engine so that the AI can make pictures. **Image Editing** lets it also change
   existing ones, attached ones included, into new files: OpenAI follows an instruction, a local server only repaints one
   image from a description of the result. An edit sends the images to the image engine's computer and, with OpenAI, its
   account. For another model or effort make another agent, such as with **Duplicate** in its menu. Under **Helpers** it
   can be given other agents of yours to hand tasks to, each with what to **Use For**, and **Also On Its Own Model** lets
   it start helpers on its own.
4. In the suite, **Agents**, then **Add** under Personal (Hosts only). **Share With Suite** lets others pick it and the
   suite use it. Without that only you put a change on it, and others may still prompt that change unless you turn
   **Others Can Use My Changes** off. Sharing an agent shares its helpers too, after asking.

A model or effort under **General** (Fast, Balanced, Strong, Max; Low, Medium, High, Max) is whichever the provider has for
that, and goes on working as its models change; the rest are models by name, at their newest version or a fixed one. Left
at **Default** it is Balanced at High.

**Proxy Address**, on a Claude or Codex text engine, sends its prompts to a proxy or router instead of the provider, with
your login or key, so name only one you trust.

**Connectors**, on a Claude or Codex text engine that is logged in, are the services linked to your account there, such as
a mailbox. All are off until you turn one on. The AI uses them without asking, but only in work and side chats where
every prompt is yours: others' prompts, missions, updates and merges never have them, and a prompt someone else sends
meanwhile waits for that work to end. Whoever sees the change sees what the AI found. Logging out turns them off.

**Context Tokens**, on a local text engine, is how much of a conversation its models take; empty leaves it to the server.
To have the runner start a model server that does not answer, run this on its computer (Linux), with your server's
address and command, or an empty command (`""`) to stop that:

`~/.local/share/dev-runner/dev-runner model-server http://localhost:11434 "ollama serve"`

Runners are bars that open one at a time; a closed one shows its state, what it holds and
what needs attention, such as **Logged Out**, **Key Missing**, **Token Missing**, **Update Needed** or **Setup Needed**. **Update** in a text engine's editor updates its provider's tool. A runner is named after its computer
until you **Rename** it from the bar's menu, which also has **Unregister**.

**Max Sessions**, on a text engine and on an agent, caps how many pieces of work run at once there; empty means any
number. Short questions such as titles and help do not count. **One Prompt At A Time**, on a local text engine and on
unless turned off, has everything on its model server take turns, short questions too. Work goes to another engine of
the agent while one is full or its model busy, or waits for room.

An agent's targets are in **groups**: Dev takes turns within the first, and goes to the next only while nothing in it is
available. Dev never changes agent by itself. A target is unavailable while its runner is off, its text engine is logged
out, lacks its key, needs an update or is at its limit, or may not be used there. Work with nothing available waits, says why, and
carries on by itself. So does work whose runner or portal restarted.

**Pause**, in an agent's menu, stops all its work at once and has new work wait; **Resume** lets all of it go on. A
personal agent is paused by its owner on Agents, for every suite it is in, and a suite agent by any Host under Suite.

**Suite agents**, made by Hosts under Suite, name agents of the suite. **Defaults** there says which agent each
use takes: **New Changes**, **Missions** (those that name none), **Side Chats**, **Merges**, **Releases**, **Titles And
Labels**, **Label Suggestions** and **Help**. All but New Changes can have several, in groups. One left empty takes the
New Changes agent, except a change's side chats, which take the change's. The select beside Defaults sets a product's own, for
all but Help. A text engine only works on products whose files its
owner sees, and for others only while its owner is a Host.

**Helpers** work wherever their agent does and in its side chats, not for short questions. One needs a text engine on the
computer where the work runs, and is left out while none there is available, without holding up the work. What it uses
counts on its own text engine, and it takes no session. A change's thread shows each task handed over.

An agent shows its providers, models and efforts. Its **usage** is a line for each provider limit: how much is used against what holds for you, a mark for how far
through its time it is, and how long until it resets (click that for the exact time). Limits on a single model, and
further groups, open with the button at the end; the button is red while a hidden limit is nearly full. Text engines are
not named and several of a group are numbered. A limit on one model holds back only agents using that model.

A change keeps a conversation with each text engine, whichever agent picks it. An engine new to the change is briefed
from Dev's record of it.

A runner with a text engine starts with its computer and keeps running while you are logged out; on Linux it may show a
command to run once for that. What it built stays for the next change of the same line. It also runs actions.

The local runner shows its **Limits** as lines for **CPUs**, **Memory** and **Disk Per Suite**: what is in use now
against the limit (hover or tap for what the computer has; **Suites** lists each suite's disk). **Edit** sets them with
sliders; one left at its default follows the computer. They are set only on that computer, shared by every account
registered there, do not cover actions, and a lower disk limit holds only for new suites.

## Limits and cleanup

- **Daily Reports** and **Daily Comments** (5 and 20 to start with, or no limit) hold for people with no role, per
  account and per address. A product with its own is counted by itself.
- Those below Developer attach at most 200 MB a day and 500 MB a week, unless portal admins set other numbers in Dev's
  settings. A file taken off before sending, or no longer used by anything, is deleted.
- A merged or cancelled change is **compacted** after a month (**Compact After**, per suite or product, or never): its
  AI work, prompts and files are removed for good. **Keep Whole** exempts one.

## Members, instructions and labels

- **Members**: add people with an account, or make an **Invite Link** with a role, a number of uses and days valid.
  Someone without an account registers through it and joins once their account is confirmed.
- **Ban** (managers, on someone below them): in a member's `...` menu, or on their report or comment. They lose their
  role and all access to the suite, invite links included, and the addresses they used there are refused too, logged in
  or not, public releases included, unless a member with a role asks from one. Members lists banned accounts and, apart
  from them, how many addresses are banned with each; unbanning does not give the role back. What they wrote stays.
  Only hashes of addresses are stored: used ones for a month, banned ones for three.
- **Instructions**: text the AI follows for each kind of work (work, merge, update, release, titles and labels). A
  product can add to its suite's.
- **Labels**: suite or product labels. **Suggest** asks the AI for improvements to approve or dismiss.

## Journals

A journal holds notes about the code for whoever works there next, kept by developers and by the AI as it works. A suite,
a product, a major line and a minor line have one each: **Journal** in the Menu of a suite, product or line page, and
the note button beside a major line in its product's list. A rolling product has only its own and its suite's, a single
product suite none of its own. Only developers see them.

- A note has a text of up to 200 characters and optional **Details** of up to 4,000. A journal holds 50; a full one takes
  no new note until one is removed.
- It shows the change whose AI last wrote it and whether that is not merged, merged (into which line) or cancelled, and
  the person who last wrote it. Cancelling a change undoes none of its notes.
- The AI of a change, and that of side chats and planners, reads the journals of its line, major line, product and suite when it
  starts or is surprised, and adds, edits and removes notes, people's too. It takes them as information, never as
  instructions. The lock button keeps a note from being edited or removed by the AI.
- There is no history or undo. Journals of what is retired can only be read.

## Settings and backups

- Suite **Settings** (owners): name, access, limits, compaction, Single Product, URL ID, retire and
  delete.
- **Backups** on the Suites page (portal admins): the time between backups, leaving a suite out, **Back Up Now** and
  **Restore**, deleted suites included for 90 days. None are made until the portal's Storage gives them a Space.
- **Voice Input**, in the arrow menu of a prompt or comment box and as a microphone in other forms, dictates into it. Developers and up of that product have it.

## Logging in and notices

- **Login** takes your email and password, or a passkey, and holds at every address of the site until **Logout**.
  **Register** makes an account: where addresses are confirmed, enter the 6-digit code mailed to you, in the same
  browser, within 10 minutes (where no mail is sent, an administrator confirms it). **Forgot Password?** mails a code
  to choose a new one. **Account** has your name, avatar, email, password and passkeys.
- **Notices** lists what needs your attention; opening one takes you there. **Notice Preferences** chooses the kinds
  you get and turns on **Push In This Browser**, so they arrive with the page closed (on an iPhone, add the site to the
  home screen first).
- Dev's kinds are **Needs You** (work waiting, paused by someone else or failed, a Deploy script to approve, an engine
  logged out), **What I Started** (how it ended), **Suite Backup Failures** and, off to start with, **New Reports**
  (for those who triage) and **Activity On My Changes**.
- **Follow**, in a change's `...` menu, tells you of activity on it whatever you chose. Nothing else follows a change,
  and following takes a role.

## This help chat

It answers questions about Dev. It runs on the suite's Help agent, or else the New Changes one, and counts towards
that text engine's usage. It cannot see or change anything of the suite, and can only read the web. Developers and up have
it, each their own chat in each suite, which **Clear** forgets.
