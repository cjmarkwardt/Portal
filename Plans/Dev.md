# Dev module

A portal module that is the one place to collaborate on a suite of products: people report and discuss work, the AI does it, and releases are made from it. It is inspired by Auto Remote's managed workspaces, and is to replace Auto Remote's managed mode.

**Status:** built, not yet released or deployed.

Keep this file current: record decisions under Decided and unsettled points under Open questions, and tick work off as it lands.

## Decided

### Scope

- The one-stop shop for collaborating on a suite: a collection of products.
- It is built in one go, not in increments or steps, with no parts proven or tested beforehand.
- Git is managed in the background. Users never see it.
- No GitHub: the module handles repositories and releases itself.
- Changes are never undone. A new change handles it.
- Every change goes through the AI. Nobody edits files by hand.
- It eventually replaces Auto Remote's managed mode. Nothing is imported from it or from existing repositories.
- Dev sets up what it needs on the computer itself.
- Setting up isolation is built in: in Dev for the server, and in the runner for its computer.
- A location is chosen when a suite is created, and the suite's data is stored there, so the user controls which drive holds it.
- Acceptance tests cover the core journeys, and stay quick: running them takes no longer than the user trying it and giving feedback.
- A suite can be given a backup location, preferably on another drive, when it is created or later. Backups then run by themselves, and a failing one is clearly warned about. Without one, nothing is backed up.
- On the server, AI work and remote actions are isolated in containers.
- Dev is the first module, so until it is released the modules library and how modules are packed can change without staying compatible.
- Dev and the runner show what their computer lacks for isolation, and set it up themselves when they have passwordless sudo, and otherwise show the command to run once.
- The modules library gains a way for a module to carry a program that the portal runs as a service of its own, updates with the module and removes when the module is uninstalled. Dev's worker is one.
- A suite's folder holds its records, its release files and a disk image with its repositories, large files and copies. The image grows as it is used, is attached to Dev's virtual machine and is formatted btrfs, which gives copy on write whatever the drive's own file system.
- A backup holds everything of a suite, and the suite can be restored from it. Its repositories are ordinary git repositories and its large files plain files, so that the code and its history can be recovered with standard tools without Dev.
- The virtual machine's memory, CPU and disk are capped, and only so many pieces of AI work and remote actions run at once. The rest wait in a queue.
- The build is done only once the journeys that need virtual machines have run, and one journey has run with a real engine.

### Portal

- The portal manages all account functions, including self sign-up, invite links and approval. Modules keep no accounts of their own.
- The portal's interface is Blazor WebAssembly too, to be consistent with Dev's.
- Self sign-up is off until a portal admin turns it on. It confirms the email address, and can require approval. A new account has no role.
- An invite link is for a number of accounts or any number, may expire, and says whether its accounts need approval.
- Accounts gain a name. People change their own name and email, and can delete their account.
- A portal admin can verify an account as being who it says, which shows as a checkmark.
- A module can ask the portal for an invite link and learns who joined by it, so that a Dev manager can bring people straight into a suite.
- Every report comes from an account.
- The new account screens are built in Blazor WebAssembly.
- Its pages allow only the portal's own script and WebAssembly.
- The portal and modules share one set of components for the look and the header, provided by the modules library.
- The module template and sample use Blazor WebAssembly too.

### Suites and products

- A suite holds several products, each a folder under the suite root with its own git repository and versions.
- The root itself is not tracked, and there is no shared folder or product.
- Each line states which lines of other products it uses. A change's copy, builds and links follow from that.
- A product may only use products whose files every role that may see its files may also see, so that giving someone a role never breaks this.
- A version can be linked to a version of another product that it is intended for (A 3 is for B 2), or be independent. Linking does not mean sharing a number.
- Products can use one another through source while it is unreleased, but a release must use releases, and is built against the linked versions of what it uses.
- The module does not track what depends on a product outside the suite, since a library can be used elsewhere.
- A permission change that would break what a product may use is refused.
- Lines cannot use each other in a circle, which could never be released.
- Across everything a line uses, directly or through others, each product appears at one line only, so that one copy can hold it. A setting that breaks this is refused.
- A new line starts by using what the line it was made from uses.
- Products and suites can be retired and deleted. Retiring takes one out of use: everything is kept and can be read, no new work or releases start, and its releases are retired. It can be restored, its releases then being restored one by one.
- Only what is retired can be deleted, which is permanent. Backups are left as they are.
- A product cannot be retired while one that is not retired uses it, or deleted while any other uses it, and is restored only once what it uses is. Retiring waits until no AI work or merge is under way.

### Kinds, lines and versions

The kind is chosen when a product is created and cannot be changed.

| | Maintained | Rolling |
| --- | --- | --- |
| Old versions | maintained | abandoned once a new one is out |
| Lines | major and minor, created by hand | one |
| Version | major.minor.patch, showing forward and backward compatibility | year.month.increment (2026.5.3 is the third release of May 2026) |

- A release is made by marking the current state of a line.
- A new Maintained product is on major line 0, which starts at minor 1, so its first release is 0.1.0.
- The user creates the next major line, which starts at minor 0, and the next minor line within a major.
- A new minor line starts from the previous minor line of its major, and a new major line from the newest line of the previous one. Older lines stay open.
- A line's first release is patch 0, and each later one takes the next patch.
- Major line 0 is pre-release: the AI is told that compatibility does not matter there, and the module does not warn about it.
- A patch works both ways, a minor release is backward compatible, a major one neither. The module warns when a change to a released line looks like it belongs in a new minor line, or one to a minor line in a new major.

```
Library (Maintained)          App (Rolling)
  0.1 -> 0.1.0, 0.1.1           2026.5.1, 2026.5.2, 2026.6.1
  0.2 -> 0.2.0
  1.0 -> 1.0.0
```

### Changes

- A change is one bug, idea or task of one product, named when it is reported, and is for one line, which can wait until work starts.
- While reporting, whoever may can choose the engine, model, effort and labels, turn on auto complete and auto merge, and start the work at once.
- A change can be replicated as a new change on another line, such as a fix on a newer one. The AI there has the original's file changes and a summary of its conversation.
- It is Open (not yet worked on, with or without a line), Working, Paused, Ready (worked on, and waiting for what comes next), Complete, Merging, Merged, Released, Failed (its merge failed) or Cancelled.
- A developer can cancel a change, optionally giving the reason.
- Each change gets its own copy: its product to edit, and what its line uses, directly or through others, to read.
- Merges queue per line. During a merge the AI checks what the change is likely to break, resolves what it finds, and may alter Check and alter or delete tests. The merge only fails if the AI cannot resolve the failures.
- The AI doing a merge has a summary of the change's conversation.
- What a merge alters needs no approval. Anything to change afterwards is a new change.
- A prepared prompt is edited by one person at a time: entering edit locks it, and leaving edit unlocks it.
- The reporter may edit a change's first prepared prompt. Developers may edit all of them.
- Developers can pause a change's AI work with one Pause button, which offers a soft pause, which tells the AI to pause and waits until it has, or a hard pause, which cuts it off at once. Either leaves the change Paused, from which a developer resumes, continuing the previous work, or drops it, abandoning that work: queued prompts then start, and with none queued the change is Ready. Dropping reverts nothing.
- A paused change shows whether it will resume by itself. That can be cancelled, leaving it plainly paused, and a developer can set a paused change to resume by itself on a condition, such as a time or usage.
- A prompt is either sent, joining the current work at once, or queued, starting when that work is done. Queuing lets the change be run in between. A queued prompt, like a cycle's, is changed only by those who may run AI work.
- Users never see commits. A change has a runnable checkpoint, its latest commit, which updates by itself only when AI work completes successfully. After a pause or failure, a developer can update it by hand.
- Users are credited on the changes they work on, backed by the crediting in git history.
- A change's AI thread shows only what was sent to the AI, its status updates and its final summaries, as in Auto Remote.
- A developer marks a change complete. Starting AI work on a complete change marks it incomplete.
- Change cycles start a new change from the same prompt time after time, as in Auto Remote. A cycle waits only while its last change is being worked on or merged, not while it is paused or has failed: the cycle has its own pause and resume, which leave its changes, whose it is and what it does alone. Resuming takes the engine, and the permission to merge if it merges by itself.
- The AI titles and labels a change from its report, and revises both whenever work on it finishes. A title or labels a person set are left alone. It reuses the labels there are and makes a new one only where none fits.
- A discussion can be locked, after which only those who may moderate comment, and a change can be deleted.
- Files can be attached to reports, comments and prompts, with a preview of images.
- Text can be dictated by voice.
- A change is replicated onto a line of the same product.
- A prompt's lock is also released when its editor closes the page or has been disconnected for a minute, and whoever may moderate can take it over.
- Whoever reported a change, wrote its prompts or merged it is credited, and history shows them.
- A failure leaves a change Paused, holding its queue, as a pause does, and its work can be resumed or dropped the same way.
- A pause at a usage limit is set to resume by itself. Other pauses are not.
- A developer can set a paused change to resume at a time, after a length of time, or once the engine's usage is below a share. Resuming by itself never starts work over the engine's limit.
- A prompt for a paused change is queued, not sent.
- While a soft pause is waiting, the change shows as pausing and can still be hard paused. Work that finishes first counts as completed, and the change pauses before any queued prompt.
- A change is marked complete only once nothing of it runs or waits and its checkpoint is up to date.
- A change that has merged cannot be deleted, since what it did stays in the code. Deleting one is for developers.
- Turning on auto merge needs the permission to merge. A prompt or cycle edit from someone without it turns auto merge off, so that their work does not merge by itself.
- A merge gives up after a few tries or when the AI says it cannot, and the change is Failed with the reason, nothing having landed.
- History lists the merged changes of each line.

### Change states

Auto marks what happens by itself. The others are done by the role named.

| From | To | Trigger | By |
| --- | --- | --- | --- |
| New | Open | a change is reported or replicated | Reporter, Developer |
| New | Working | a change cycle starts a change | Auto |
| New | Merged | the AI fixes something before a release | Auto |
| Open | Working | a first prompt, which needs a line | Developer |
| Working | Ready | the work and the queue are done | Auto |
| Working | Paused | a soft or hard pause | Developer |
| Working | Paused | a usage limit is reached, or the work fails, which includes the AI saying it cannot finish | Auto |
| Paused | Working | resume, or drop with prompts queued | Developer |
| Paused | Working | its condition to resume is met | Auto |
| Paused | Ready | drop with nothing queued | Developer |
| Ready | Working | a prompt | Developer |
| Ready | Complete | mark complete | Developer |
| Ready | Complete | auto complete is on | Auto |
| Complete | Working | a prompt | Developer |
| Complete | Ready | mark incomplete | Developer |
| Complete | Merging | merge, which covers waiting in the line's queue | Developer |
| Complete | Merging | auto merge is on | Auto |
| Merging | Merged | the merge succeeds | Auto |
| Merging | Failed | the AI cannot resolve the merge | Auto |
| Failed | Merging | merge again | Developer |
| Failed | Working | a prompt | Developer |
| Failed | Ready | mark incomplete | Developer |
| Open, Paused, Ready, Complete, Failed | Cancelled | cancel, with an optional reason, or as a duplicate of another change | Developer |
| Cancelled | Ready, or Open if never worked on | reopen | Developer |
| Merged | Released | the line is released | Manager |

### Releases

- The full check, the Check action, runs before a release rather than on every merge. Problems need not be found sooner: the AI fixes whatever it finds before the release is made.
- A release lists the changes merged since the line's last one, with a high-level bulleted summary of them written by the AI.
- Releases are stored by the module and can be downloaded. A release can be retired, which deletes its files. They can be made again from the source.
- A release that another release in the suite was built against cannot be retired unless that one is, and is restored before it.
- Links are filled in when releasing, from the lines the line uses, a link to a used product being a release of the line used. Links to other products can be added. They can be edited until the release is published, and software can read them.
- The module has a simple web API, for each product, to find the latest version or the latest within a major or minor line, and to get a version's information and files.
- The portal installs and updates what Dev releases through that API.
- Releases can be downloaded without signing in where that is allowed.
- A retired release's version, notes and summary stay listed, and the version is never used again. The module keeps each release's source.
- The API leaves retired releases out of "latest", gives each file's size and checksum, and takes a token where the product's downloads are not public.
- Release files are plain files in the suite's folder, so downloads work without the worker or its virtual machine.
- Whoever may manage a product's releases makes and revokes its download tokens.
- A release that needs unreleased work of a line it uses says so and offers to release that one first, to those who may manage that product's releases.
- A line's merge queue waits while a release of the line is made, so that what is released is what was checked.
- A line's first release lists the changes since the last release of the line it was made from.
- A retired release can be restored, which builds it again.
- What the AI fixes before a release is recorded as a change on the line. The release only fails if the AI cannot fix it.
- A failed Publish makes no release. Each run is recorded with who, what checkpoint and the result.

### Actions

- Actions are single-file C# app scripts of a product, named by `actions.json` at the root of its files, which alone defines what actions exist. Special actions are used by the module itself. Custom actions are only run by people, by hand.
- There are three special actions, one of each per product. Setup prepares the isolated environments of the product's changes and remote actions, by installing what it needs. Check is the full check before a release. Publish runs to publish a release. Check and Publish are remote.
- Scripts have agreed inputs and outputs.
- The file says each custom action's name, its script's path and whether it runs on the server. Actions are not defined or changed anywhere else, so each line, release and checkpoint has its own, altered and merged like any file, by people or the AI.
- An action is local, run on the person's own computer, or remote, run on the server. Remote actions are needed for building and publishing that is specific to an app, technology or platform.
- A run is on the newest state of a line, a release, or the checkpoint of a change not yet merged.
- Remote runs are on Linux. Platforms that need restrictive machines or toolchains of their own, such as iPhone apps, are not supported.
- Actions are cross-platform: each works on Linux and on Windows.
- A script is told the product, line and version, where each used product is (its source, or its release files when releasing) and whether it is rebuilding a retired release. Secrets come as environment variables.
- Publish puts the release's files in a folder it is given. When rebuilding, it publishes nothing outside Dev.
- Setup also covers what the product's line uses. Its result is reused until a script changes, and it is given no secrets. Without one, an environment has the standard tools.
- Without a Check, a release is not checked, and the release screen says so. Without a Publish, a release has no files.
- A custom action can hand files back, which the runner saves to the user's downloads folder.
- Whoever sees a product's files runs any of its custom actions, from a list on the product, line, release or change. A run's output and files are for those who see the files, and are forgotten an hour after it ends: no history of runs is kept.
- A local run executes suite code with the user's rights, and needs sight of the files of everything it copies.
- Secrets, such as publishing keys, are set by whoever manages secrets, each for actions named by name, and reach only remote runs of merged code.

### Runner

- It stores and manages the local copies of suites, products and changes, for actions and local engines alike. Users only install it, never pick or manage locations, and cannot open its folders.
- A copy's files are replaced when an action runs on a different commit.
- It runs on Linux and Windows. On Windows it only runs actions, not local engines.
- It runs a script without asking first, also one that changed.
- The runner's sign-in can only fetch what its user may see and send back their local engines' work and run results, since the scripts it runs could use it.
- A zip of a product's state at a chosen point can be downloaded.
- The runner is downloaded from Dev and updates itself from it.
- The runner gets the .NET SDK itself. It keeps one copy for each line used and one for each unmerged change, keeps what runs made when updating a copy, and frees space only by removing what it can fetch again. A run at another commit waits while something is running from the copy.

### AI settings

- AI settings are held by provider profiles, called engines: a provider, its API key or subscription, and the models, versions and efforts allowed. For Claude and Codex every model and version the provider lists is switched on or off, never typed or taken from a built-in list; a local engine's are listed by the provider on its computer. A remote engine runs on the server, a local engine on a user's computer, with the same settings.
- The server's Claude and Codex are installed, signed in and signed out from Dev's settings, without a terminal.
- A local engine is managed only by whoever added it, and starts as theirs alone.
- Adding a local engine requires setting up isolation on that computer.
- A local engine works only on changes of products whose files its adder can see, since its work puts them on their computer.
- A suite starts with no engine, so no AI work can be started in it until one is added. The first remote engine added becomes its default.
- Each engine has its own default model and effort, among those it allows. A suite and each product can define a default engine, which is a remote one. A change can define a default model and effort, and each prompt that starts work can name its own; what neither does comes from the engine.
- Only those who may use a change's engine can run prompts in it. The module has no further rule about who spends a subscription.
- AI work the module does on its own uses the default engine, a subscription included. A merge is such work, so whoever merges needs no permission to use an engine.
- A change is locked to the first engine it is prompted with, and its engine only alters by moving it. It can only be moved while it is not working, and is locked until the move is done.
- Anyone who can prompt and may use the new engine can move a change, also a paused one. The old engine writes a summary of the conversation, or the new one if the old cannot or the mover may not use it. The files and the summary go to the new engine, the exact conversation does not, and queued prompts move too.
- To switch model, version or effort while the AI works, the user picks the new settings in a panel and confirms. The work pauses and resumes under them.
- A subscription is set up by signing in to the provider's own program, and the sign-in stays outside the isolated environment.
- Usage is tracked, shown and limited per engine.
- An engine can use local models, whose work is queued to run one at a time.
- The AI can generate images.
- A default model or effort that a change's engine does not allow gives way to one it does.
- Every engine can be removed. A default engine cannot be removed without naming another, unless it is the last remote one, which leaves no default.
- A subscription engine is limited at a share of its provider's usage windows, and one with an API key at a number of tokens for a period. Work at the limit pauses, and resumes by itself once there is room.
- Those who manage an engine set its limit, and those who may use it see its usage: each window with when it resets and how much of its time has passed. A change's details show the same for its engine.
- Status updates come every five minutes unless set otherwise.
- Dictation is turned into text on the server by Whisper, and images come from an image service, both as in Auto Remote. Their settings take a portal permission.
- A switch of model or effort leaves queued prompts as they are.
- The files of a local engine's work could be edited by hand without the module knowing, so the rule that all changes go through AI rests partly on trust there. Its work and conversation are sent back after each turn.

### Suite instructions

- Suite-wide AI instructions are not tracked, and the AI always uses the latest.
- They are named items, switched on or off per product line. A new item is on everywhere.
- They can be set to be switched on or off by themselves for future lines, or for future minor lines of a given major line, the latter winning.
- A product's code-specific instructions stay in its own file.
- Those who may run AI work, switch instructions or edit them can read them.
- Adding or changing an item, or switching one on, needs sight of the files of every product it is then on for, since the AI there follows it.

### People

- Everything anyone may do in a suite is a permission in a table of roles and side roles: the suite's table, and each product's.
- A suite has an ordered list of roles. A role has every permission of the roles below it.
- Anyone (without an account) and Signed in are built in at the bottom, and Owner, who may do everything but use others' local engines unticked and cannot be changed, at the top. The roles between are added, named, ordered and removed by owners. A suite starts with Reporter, Developer and Manager.
- Removing a role deletes the side roles that branch off it, product ones included. Nothing is moved down by itself: where its members move, and where the invite links naming it move, are each chosen, another role or no role. A moved link then stands on whoever removed the role, and one that makes new accounts is revoked if they may not invite those.
- A side role branches off a role of that ladder other than Anyone. It has everything that role has and its own ticks, and nothing inherits from it, the roles above that one included. It cannot have side roles of its own. A side role can also belong to one product, and then appears only in its table.
- A user has one normal role in a suite, and any number of side roles, and may do what any of them may.
- The suite's table holds each permission once, engines included, and nothing about actions.
- Each product has a table with the same roles, holding the permissions that can be for one product.
- In a product's table, a cell of a normal role can inherit from the suite's table (the default), enable or disable. An inherited value is shown as inherited.
- Enabling for a role enables it for the roles above, and disabling disables it for the roles below, so a role never has less than one below it. Disabling also takes the permission from the suite's side roles of those roles, unless the product's table enables it for them. Owner cannot be disabled.
- Side roles only inherit or enable. A person may do what any of their roles may, so a side role could not take away what the normal role gives.
- A product is closed off through its table, by disabling seeing changes and downloading releases for the highest role below Owner, and enabling them for those who should get in, such as a side role of the product.
- Adding, moving or removing a role opens nothing that a product's table closed.
- Anyone can only be allowed to see changes, see files and download releases, and Signed in also to report.
- A permission brings the ones it needs. Every product permission but downloading releases needs seeing changes, and running AI work, editing prompts, merging and managing secrets need seeing files too. Disabling a permission disables those that need it.
- Assigning roles works only on people whose normal role is below the setter's own, and gives or takes away only normal roles below it and side roles that may do nothing the setter may not. Owners can set any role. Ticked in a product's table, it gives only that product's side roles. Inviting and removing members keep the same limits, and an invite names the normal role its people join with.
- Each remote engine has its own row under the permission to use it, so who may use it is set in the suite's table.
- Each user has a personal permission table in a suite, which only they see and change, with a row for each of their local engines against the suite's roles. No tick means only they use it, owners included.
- Critical suite-wide permissions are Owner's alone, and cannot be ticked for any other role: editing the suite's roles and table, Edit suite settings, Retire suite and Delete suite.
- Whoever may edit permissions for a product changes its table and side roles. A change is refused unless everything it alters, through enabling up, disabling down or returning to inherit, is for roles below their own normal role or side roles of those, and gives only what they may do themselves.
- Comments and AI replies can quote code, so withholding files does not keep every line from someone.
- Every permission, engine rows included, has a tooltip explaining it in more detail, shown on hover, or on tapping it on a phone.

A new suite's ticks, where Owner has everything and Anyone and Signed in have nothing. "Product" marks what product tables hold too.

| Permission | Reporter | Developer | Manager | Product | Tooltip |
| --- | --- | --- | --- | --- | --- |
| See changes | x | x | x | x | See changes, their discussions and AI threads, history and release notes. |
| Report and comment | x | x | x | x | Report changes, comment on them and on changed lines you can see, and attach files. |
| Download releases | x | x | x | x | Download the files of releases and read their notes. |
| See files | | x | x | x | Browse and search files, see what changes altered, download zips and keep copies with the runner. |
| Edit prompts | | x | x | x | Add, edit and remove prepared prompts, and let the reporter or a commenter edit one. Running it also needs Run AI work. |
| Run AI work | | x | x | x | Send and queue prompts, pause, resume and drop work, move engines, update checkpoints, mark changes complete or incomplete, turn on auto complete and run loops and change cycles. Needs an engine you may use. |
| Merge changes | | x | x | x | Merge complete changes into their line and turn on auto merge. |
| Triage changes | | x | x | x | Set any change's labels and title, and the line of one not yet worked on. |
| Replicate changes | | x | x | x | Copy a change to another line, with its file changes and a summary of its conversation. |
| Cancel changes | | x | x | x | Cancel a change, with an optional reason, and reopen it. |
| Delete changes | | x | x | x | Permanently delete a change that has not merged. |
| Moderate | | x | x | x | Delete others' comments, lock discussions and take over a locked prompt. |
| Use engines | | x | x | | Run AI work on the server's engines. Each engine can also be ticked alone. |
| Add local engines | | x | x | | Add engines that run on your computer. You choose who else may use them. |
| Manage releases | | | x | x | Release lines, including what the AI fixes first, retire and restore releases, edit their links and make download tokens. |
| Manage lines | | | x | x | Create lines and choose which lines of other products they use. |
| Switch instructions | | | x | x | Choose which of the suite's instructions the AI gets on each line. |
| Edit instructions | | | x | | Add, change and remove the suite's AI instructions and choose how new lines get them. Needs sight of the files of the products they reach. |
| Edit product labels | | | x | x | Add, rename and remove a product's labels. |
| Edit suite labels | | | x | | Add, rename and remove the labels all products share. |
| Manage secrets | | | x | x | Set a product's secrets and which actions are given them. |
| Manage members | | | x | | Invite and remove people whose normal role is below yours. |
| Assign roles | | | x | x | Give and take away normal roles below yours, and side roles with no more than your own permissions. In a product's table, only its side roles. |
| See resource use | | | x | | See the memory, CPU and disk the suite uses. |
| Edit permissions | | | | x | Ticked only in a product's table. Tick what roles below yours may do there, and manage its side roles. |
| Create products | | | | | Add products to the suite. |
| Retire products | | | | x | Take a product out of use, which stops its releases being downloaded, and restore it. |
| Delete products | | | | x | Permanently delete a retired product. |
| Manage engines | | | | x | Add, change and remove the server's engines, set their models and usage limits and choose the default engine. In a product's table, only that product's default. |
| Edit suite settings | | | | | Owners only. Set status updates, set up backups and restore from them. |
| Retire suite | | | | | Owners only. Take the whole suite out of use and restore it. |
| Delete suite | | | | | Owners only. Permanently delete a retired suite. Its backups are left. |

Outside the table are only these:

- Creating a suite, inviting people who have no account yet, and what is set for all of Dev, such as isolation, dictation and images, take portal permissions, since no suite's table covers them. A portal admin can make themselves an owner of any suite, so that none is left without one.
- What is a person's own stays theirs: their account and local engines, and, while they may report on the product, their reports, comments and the first prompt of a change they reported.
- Whoever may edit prompts may let the reporter or someone who commented edit one or all of a change's.
- What someone sets to happen later, such as a queued prompt, a timed resume, a change cycle, auto merge or an invite link, happens only while they may still do it, its engine included.
- Where this plan names a developer or manager as who may do something, it means whoever has the matching permission, which by default is that role.
- Someone who cannot see a product's files never gets its source, through a change, the AI, the runner or a zip, beyond what comments and replies quote. Downloading releases is a permission of its own.
- Seeing changes, prompts and discussions is separate from seeing files, which is also what running actions takes.
- Members are portal users, and the module keeps suite membership itself, since portal permissions cover a whole module. Whoever creates a suite is its first owner.

### Interface

- Dev is web only, with desktop and mobile layouts. There are no apps.
- Notifications arrive also when the page is closed.
- The interface is Blazor WebAssembly. The portal forbids script on its own pages but not on a module's.
- The UI takes its style and functional inspiration from Auto Remote, and the UI for changes from ticket platforms such as GitLab, GitHub and Trello.
- Navigation is the suite, then its products, then a Maintained product's lines.
- A line's page, which for a Rolling product is the product's own, shows changes open, in progress, ready, complete and unreleased, then past releases. A Maintained product has a table of which lines have each change, following replicated changes.
- The suite's page shows the reports with no line yet and what waits for the viewer.
- Changes carry labels, suite-wide or of a product.
- A report on a Maintained product can name the version the problem was seen in, from which the module suggests the lines.
- A change's page has the discussion, the AI work thread and the changed files with a browser of all its files, side by side on a wide screen and one at a time on a narrow one. A comment on a changed line of a file can become a prompt.
- The files of a line, release or change can be browsed, searched and previewed.
- Mermaid diagrams are drawn.
- Memory, CPU and disk use are shown.
- Notifications use browser push. On an iPhone the site has to be added to the home screen first.

### Large files

- Large files are kept outside git, in a store that holds each distinct content once, which the repositories point to.
- Server storage copies on write, so a change's copy is made at once and takes space only for what it alters.
- Products a change only reads are one shared read-only copy, not one per change.
- The runner downloads only contents it does not have. Where the computer's file system cannot copy on write, it keeps fewer copies.
- The module warns when two changes alter the same large file, which cannot be merged, only chosen between.

### Isolation

- The AI's work is isolated per change rather than per suite, so that a change's AI cannot reach the files of another change, some of which its people may not see.
- What runs in isolation can reach the internet but not the server, the computer it is on or their local networks.
- All the server's containers run inside one virtual machine, so that what the AI runs is not one kernel flaw away from the server and the portal.
- A local engine is isolated in a virtual machine, since it is a person's own computer and others may prompt it.
- A remote action runs in a fresh container, apart from the AI's, with downloaded dependencies cached.

### Architecture

- The module (`Apps/Dev/`, released with the portal for now) holds suites, changes, people, releases, the API and notifications.
- A worker, a service of its own, runs the AI and does all git. Neither can happen in the module: modules share the portal's process, so an AI with a shell, and so whoever prompts it, could reach the portal's database, keys and mail password; and module updates restart the portal, which would end work in progress.
- The worker is built on the Live AI library, which Auto Remote uses, rather than driving an Auto Remote server, whose clients must run its exact version.

### Acceptance journeys

1. Set up Dev and create a suite in a chosen location with a backup, with a Maintained library and a Rolling app that uses it.
2. Sign up, be approved, report a problem, have the AI fix it, and merge it.
3. Replicate the fix to another line.
4. Merge two changes that conflict.
5. Release the library and then the app, and install the app through the portal.
6. Someone without access to a product gets none of its source, and a reporter cannot start AI work.
7. Queue a second prompt on a change, and run a custom action in between, locally and remotely.
8. Update the module while the AI works, and the work carries on.

They use a stand-in engine, so no subscription, and real git, and finish within a few minutes. Those needing virtual machines run only when asked.

## Open questions

None at present.

## Work

- [x] Packing Blazor WebAssembly into the portal and into a module.
- [x] Move the portal's interface to Blazor WebAssembly, with the shared components.
- [x] Portal accounts: self sign-up, invite links, approval and the rest.
- [x] Modules library: carrying and running a worker.
- [x] Isolation setup for the server and the runner, and a suite's storage in its chosen location.
- [x] Worker: isolated AI work that survives portal restarts, with engines.
- [x] Suites, members, custom roles and their permissions by product, product settings and products of both kinds, with hidden repositories.
- [x] Lines, what each uses, and replicating changes.
- [x] Actions: `actions.json`, scripts, their environments and secrets.
- [x] Changes: discussion, AI thread, checkpoints, per-line merge queues, history and credit.
- [x] Retiring and deleting products and suites.
- [x] Releases: full check, versions, built files, summaries, downloads, links, the API and retiring.
- [x] The portal installing and updating from the API.
- [x] Suite instructions and their switches.
- [x] The web interface.
- [x] Backups.
- [x] Acceptance tests of the core journeys.
- [x] What Auto Remote's managed mode has:
  - [x] Prepared prompts and who may edit them.
  - [x] Queued prompts, and soft and hard pausing, resuming, resuming by itself and dropping work.
  - [x] Marking complete, locking discussions, deleting changes and AI-written titles.
  - [x] Change cycles.
  - [x] Attached files, with image previews.
  - [x] Voice input, image generation and mermaid diagrams.
  - [x] File browser.
  - [x] Local models and usage limits.
  - [x] Memory, CPU and disk use.
  - [x] Viewing without signing in.
  - [x] Loops, auto complete and auto merge.
  - [x] Cancelling changes, with a reason, duplicates and reopening.
  - [x] Tracking, unread marks, search and notifications, also with the page closed.
  - [x] Moderation: deleting comments.
- [x] The runner: actions on Linux and Windows, local engines on Linux, and zip downloads.

### Not yet tried

- With a real engine: soft and hard pauses, a prompt joining running work, attachments, a merge conflict, a fix before a release and detecting a usage limit. The stand-in engine covers these.
- Codex, local models and image generation.
- Installing the runner to start by itself, and the runner on Windows.
- Browser push to a real push service.
- Isolation setup on a computer without Incus or `sshfs`, with `firewalld`, or on Red Hat or Arch.
