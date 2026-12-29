# Dev module

A portal module that is the one place to collaborate on a suite of products: people report and discuss work, the AI does it, and releases are made from it. It is inspired by Auto Remote's managed workspaces, and is to replace Auto Remote's managed mode.

**Status:** built and deployed, not yet released.

Keep this file current: record decisions under Decided and unsettled points under Open questions, and tick work off as it lands.

## Decided

### Scope

- The one-stop shop for collaborating on a suite: a collection of products.
- It is built in one go, not in increments or steps, with no parts proven or tested beforehand.
- Git is managed in the background. Users never see it.
- No GitHub: the module handles repositories and releases itself.
- Changes are never undone. A new change handles it.
- Every change goes through the AI. Nobody edits files by hand.
- It eventually replaces Auto Remote's managed mode. Nothing is imported from it. A new product can start with the files of an existing git repository.
- Dev sets up what it needs on the computer itself.
- Setting up isolation is built in: in Dev for the server, and in the runner for its computer once it has a local engine.
- A location is chosen when a suite is created, and the suite's data is stored there, so the user controls which drive holds it.
- Acceptance tests cover the core journeys, and stay quick: running them takes no longer than the user trying it and giving feedback.
- A suite can be given a backup location, preferably on another drive, when it is created or later. Backups then run by themselves, and a failing one is clearly warned about. Without one, nothing is backed up.
- On the server, AI work and remote actions are isolated in containers.
- Dev is the first module, so until it is released the modules library and how modules are packed can change without staying compatible.
- Dev, and a runner with a local engine, show what their computer lacks for isolation, and set it up themselves when they have passwordless sudo, and otherwise show the command to run once.
- The modules library gains a way for a module to carry a program that the portal runs as a service of its own, updates with the module and removes when the module is uninstalled. Dev's worker is one.
- A suite's folder holds its records, its release files and a disk image with its repositories, with their Git LFS content, and copies. The image grows as it is used and gives back what is freed, is attached to Dev's virtual machine and is formatted btrfs, which gives copy on write whatever the drive's own file system.
- A backup holds everything of a suite except its engines' keys and sign-ins and its action secrets, which are given again after a restore, and the suite can be restored from it. Its repositories are ordinary git repositories using Git LFS, so that the code and its history can be recovered with standard tools without Dev.
- The virtual machine's memory, CPU and disk are capped.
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

- A suite holds products, each a folder under the suite root with its own git repository and versions.
- Owners can rename a product, in its settings. A name follows the same rules as a suite's and is unique in its suite. Renaming changes nothing else: changes, releases, code, links and the URL ID stay.
- A product's folder name is set once, from its first name, and never changes: what cannot be in a folder name is left out, and a clash gets a number such as `-2`. A product from before keeps the folder it has. It is shown only in the product's settings, read-only, so code that reaches a used product takes it from there. A zip download is named by the current name.
- The root itself is not tracked, and there is no shared folder or product.
- A new Maintained product can be given the version it starts at.
- Each line states which lines of other products it uses. A change's copy, builds and links follow from that.
- A product may only use products whose source everyone who gets its own also gets, so its source access is never lower than theirs.
- A version can be linked to a version of another product that it is intended for (A 3 is for B 2), or be independent. Linking does not mean sharing a number.
- Products can use one another through source while it is unreleased, but a release must use releases, and is built against the linked versions of what it uses.
- The module does not track what depends on a product outside the suite, since a library can be used elsewhere.
- A change of roles or access that would break what a product may use is refused.
- Lines cannot use each other in a circle, which could never be released.
- Across everything a line uses, directly or through others, each product appears at one line only, so that one copy can hold it. A setting that breaks this is refused.
- A new line starts by using what the line it was made from uses.
- Products and suites can be retired and deleted. Retiring takes one out of use: everything is kept and can be read, no new work or releases start, and its releases are retired. It can be restored, its releases then being restored one by one.
- Only what is retired can be deleted, which is permanent. Backups are left as they are.
- A product cannot be retired while one that is not retired uses it, or deleted while any other uses it, and is restored only once what it uses is. Retiring waits until no AI work or merge is under way.
- A Maintained product's lines can each be retired and restored. A retired line takes no new reports, AI work, merges, releases, action runs, cycles or uses, while its changes can still be discussed, moved off it and replicated from it, and lines can still be made from it. Its releases stay, to be retired one by one. The rules above on using one another and on work under way hold for lines too.

### Single product suites

- A suite can be a single product suite, which shows only its product. It is a switch on the suite, preselected for a new one.
- An owner turns it on for a suite with exactly one active product and no import under way. Retired products can stay, listed in Settings to be restored or deleted; restoring one turns the switch off, after a confirmation.
- The suite's address opens the product, keeping the section asked for. Product addresses are unchanged.
- It is one entry in the list of suites, shown as its product with no product count. Paths and the sidebar leave the suite level out, change lists name no product, and uses are hidden, there being nothing to use.
- What the suite's page offers is on the product's: search, taking ownership, viewing as a role and the backup warning on the page; members, engines, instructions, labels and resources in its menu.
- What both levels have is one: a role per person, source access and public releases, default engine, labels, instructions, settings, and Retire and Delete, which act on the whole suite. A role or setting of the product is what holds. Turning the switch on lists whose access would change, and is refused if it would leave no owner.
- It has one name and one URL ID, which the product shares, and nothing shows the product's own. Changing either changes both. Turning the switch on gives the product the suite's, shown before confirming, and old addresses by the product's previous URL ID stop working.
- Turning the switch off brings the suite's page back, both keeping the shared name and URL ID. A second product is added only after that.
- Creating one asks for one name and URL ID, the product's kind, starting version and import, and the folders. A cancelled import leaves no suite; a failed one keeps it.

### Importing from git

- A new product can be given a git repository, public or private, to take its files from: an HTTPS address, and optionally a branch, a user name and an access token. Any host works. SSH and servers on a local network do not.
- Only the files are imported, Git LFS content included, as one commit. No history, tags, releases, other branches or issues, and nothing that refers to the repository it came from. Submodules are left out, and which is said.
- The token is never saved, and the address, branch and user name only until the product is imported or given up. It happens once, and nothing is synchronized or pushed back.
- Until it has finished the product cannot be opened or used by anyone. Those who may create products see it as importing, and can cancel it.
- A cancelled import leaves no product. A failed one, or one a restart interrupts, stays listed as failed with why, and whoever created it is told. It can be retried with changed import settings (the token given again) or deleted.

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
- A change records its line's latest commit when it is created, or when its line is chosen, and again if the line changes before any work. Every checkout of it, on the server or a computer, is of that commit, started or not, and only an update moves it. What its line uses is not recorded: it stays at its latest.
- A report has a discussion, which is for people and starts the change's discussion, and a prompt for the AI, which becomes its first prepared prompt. It needs at least one of the two, and each takes its own files. The AI is told the discussion only where a prompt says it, which anyone who may edit prompts can make from it. Starting work at once takes a prompt.
- While reporting, whoever may can choose the engine, model, effort and labels, turn on auto complete and auto merge, and start the work at once.
- A change can be replicated as a new change on another line, such as a fix on a newer one. The AI there has the original's file changes and a summary of its conversation. A change is on one line: the replica is a change of its own, linked to the original, and the details of each show the link.
- It is Open (not yet worked on, with or without a line), Working, Paused, Ready (worked on, and waiting for what comes next), Complete, Merging, Merged, Released, Failed (its merge failed) or Cancelled.
- A developer can cancel a change, optionally giving the reason.
- Each change gets its own copy: its product to edit, and what its line uses, directly or through others, to read.
- Merges queue per line. During a merge the AI checks what the change is likely to break, resolves what it finds, and may alter Check and alter or delete tests. The merge fails only if the AI cannot resolve the failures, or rejects the change under the suite's merge instructions.
- The AI doing a merge has a summary of the change's conversation.
- What a merge alters needs no approval. Anything to change afterwards is a new change.
- A change shows how many changes merged into its line it does not have, also before it is started, where Update is beside Start. While nothing of it runs, a developer can update it: the AI takes the line into the change and resolves what does not fit, without approval, leaving the line alone. It does not finish unfinished work.
- Updating a change with no file edits is free: it only moves the recorded commit, at once and with no AI, so it needs no engine and ignores usage limits. An AI that already talked about the change is told with its next prompt that the files moved.
- Any other update is done by the change's engine, a local one included, since it alters only the change. It leaves the change in its state, a paused one still paused, except that a Failed one is Complete again. One that fails or is stopped leaves the change and its files as they were, and says why.
- A change can depend on others of its suite, on the same line within a product, without cycles. It is completed and merged only once each is merged and in its files, which on the same line takes an update. A Strict dependency also holds back all work until then, its prompts staying queued; a Loose one does not. Dependencies are Strict unless chosen otherwise, and setting them takes triage.
- Nothing updates by itself but this: an update that only a dependency stands in need of starts where something waits for it: a queued prompt, a loop, a resume, auto complete or auto merge. So a tree of dependent changes set to start, complete and merge runs by itself, one after another.
- A cancelled change keeps what depends on it waiting until the dependency is removed. A change that others depend on is not deleted.
- A follow-up is a new change that depends on another, added from its page or from one of its follow-ups, with that change's product and line chosen. A change's details show what it depends on and the tree of its follow-ups.
- A prepared prompt is edited by one person at a time: entering edit locks it, and leaving edit unlocks it.
- The reporter may edit the prompt they reported a change with. Developers may edit all of them.
- Developers can pause a change's AI work with one Pause button, which offers a soft pause, which tells the AI to pause and waits until it has, or a hard pause, which cuts it off at once. Either leaves the change Paused, from which a developer resumes, continuing the previous work, or drops it, abandoning that work: queued prompts then start, and with none queued the change is Ready. Dropping reverts nothing.
- A paused change shows whether it will resume by itself. That can be cancelled, leaving it plainly paused, and a developer can set a paused change to resume by itself on a condition, such as a time or usage.
- A prompt is either sent, joining the current work at once, or queued, starting when that work is done. Queuing lets the change be run in between. A queued prompt, like a cycle's, is changed only by those who may run AI work.
- Users never see commits. A change has a runnable checkpoint, its latest commit, which updates by itself only when AI work completes successfully. After a pause or failure, a developer can update it by hand.
- Users are credited on the changes they work on, backed by the crediting in git history.
- A change's AI thread shows only what was sent to the AI, its status updates and its final summaries, as in Auto Remote.
- A developer marks a change complete. Starting AI work on a complete change marks it incomplete.
- Change cycles start a new change from the same prompt time after time, as in Auto Remote. A cycle waits only while its last change is being worked on or merged, not while it is paused or has failed: the cycle has its own pause and resume, which leave its changes, whose it is and what it does alone. Resuming takes its engines, and the permission to merge if it merges by itself.
- A cycle names one or more engines, local ones included, that whoever sets it up may put a change on. Its new changes go to them in turn, such as A, B, C and then A again. An engine that cannot work when its turn comes (its computer is off, it is at its usage limit, or it may no longer be used) is skipped for the next that can, from which the turns go on. The cycle waits only when none can.
- The AI titles and labels a change from its report, and revises both whenever work on it finishes. A title or labels a person set are left alone. It only picks from the labels there are, and gives none where there are none.
- Whoever may edit a suite's or a product's labels can have the AI suggest new ones and edits of them, from the latest changes. Nothing changes until they approve a suggestion, one at a time.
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
- A merge gives up after a few tries or when the AI says it cannot, and the change is Failed with the reason, nothing having landed. A rejection fails it the same way.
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
| Open, Paused, Ready, Complete, Failed | the same, a Failed one Complete | update of a change behind its line with no file edits | Developer |
| Paused, Ready, Complete, Failed | Working | update of a change behind its line with file edits | Developer |
| Working | the state before | the update ends, a Failed change being Complete when it succeeds | Auto |
| Complete, Failed | Ready | a dependency is added that is not merged and in its files | Developer |
| Open, Paused, Ready, Complete, Failed | the same, a Failed one Complete | update with no file edits, to bring in a merged dependency that something waits for | Auto |
| Paused, Ready, Complete, Failed | Working | update with file edits, to bring in a merged dependency that something waits for | Auto |
| Complete | Merging | merge, which covers waiting in the line's queue | Developer |
| Complete | Merging | auto merge is on | Auto |
| Merging | Merged | the merge succeeds | Auto |
| Merging | Failed | the AI cannot resolve the merge, or rejects it | Auto |
| Failed | Merging | merge again, unless it was rejected | Developer |
| Failed | Merging | merge despite a rejection | Manager |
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
- A script is told where to put files (`DEV_OUTPUT`), the version (`DEV_VERSION`) and whether it is rebuilding a retired release (`DEV_REBUILD`), and nothing else by Dev: it runs in its product's folder, the products it uses being the folders beside it (their source, or their release files when releasing). The AI's instructions and the docs say all of this. Secrets come as environment variables.
- Publish puts the release's files in a folder it is given. When rebuilding, it publishes nothing outside Dev.
- Setup also covers what the product's line uses. Its result is reused until a script changes, and it is given no secrets. Without one, an environment has the standard tools.
- Without a Check, a release is not checked, and the release screen says so. Without a Publish, a release has no files.
- A custom action can hand files back, which the runner saves to the user's downloads folder.
- Whoever sees a product's files runs any of its custom actions, from a list on the line (a Rolling product's page), release or change. A run's output and files are for those who see the files, and are forgotten an hour after it ends: no history of runs is kept.
- A local run executes suite code with the user's rights, and needs sight of the files of everything it copies.
- An unfinished run, local or remote, can be stopped by who ran it or by a manager, from any device. Stopping ends the script and everything it started, and frees its folder for the next run. A local runner hears of it at once from a page on its own computer, and otherwise from Dev in answer to its reports, which it sends every few seconds while a run goes on.
- A run says which step it is on (getting files, restoring packages, building, running), shows what restoring and building print, and says so when nothing has been printed for 5 minutes.
- Restoring and building the script fail the run after 10 minutes, naming the step. The script itself has no time limit, since what it starts, such as a game, may run for hours.
- Before a script runs, the runner tries reaching NuGet over IPv6 for 3 seconds. Where that fails and IPv4 works, IPv6 is turned off for the script and what it starts, and the output says so. Elsewhere nothing changes, so a network with only IPv6 keeps working.
- Secrets, such as publishing keys, are set by whoever manages secrets, each for actions named by name, and reach only remote runs of merged code.

### Runner

- The Runner page is about the computer being used: it asks the runner there, and shows its setup without one and its status with one. Having a runner is a matter of the computer, not of an account: there is no pairing, and actions need nothing registered.
- Where the browser has blocked the page from reaching the runner, the page says so rather than showing setup. On a phone or a Mac, which cannot have a runner, it does not ask.
- Local actions run on the current computer. Dev checks the permission and the page hands the run to the runner, which takes requests only from Dev's pages and its own computer's user. The browser asks once to allow this. The runner sends the output back to Dev, so a run goes on if the page closes.
- An account registers a runner once, on its computer. Several accounts can register the same one, each with its own engines on it, which the others neither see nor change. Local engines are defined only on registered runners.
- The Runner page lists the account's registered runners and their engines, this computer's first, and their options can be edited at any time from any computer, also while their runner is off, which takes the changes when it connects. The models offered are those last read from it.
- Adding an engine, signing in and entering a key take the runner being on. Sign-ins and keys stay on the runner, passing through Dev when entered on another computer.
- A runner installs the tool an engine's provider needs when an engine that needs it is defined, and not before, without a terminal.
- Removing an engine, or its account unregistering the runner, both possible from any computer, removes it from every suite. A runner unregistered while off learns it when it next connects, and forgets that account's engines, keys and sign-ins.
- A registered runner keeps one idle connection to Dev for each account, also with no engines, for managing them and their work alone. Dev never connects to it.
- It stores and manages the local files of suites, products and changes, for actions and local engines alike. Users never pick or manage locations, and cannot open its folders.
- It runs on Linux and Windows. On Windows it only runs actions, not local engines, and is not registered.
- It runs a script without asking first, also one that changed.
- A registration allows only managing its account's engines on that runner, fetching what their work needs and sending that work back, since the scripts the runner runs could use it.
- A zip of a product's state at a chosen point can be downloaded.
- The runner is downloaded from Dev and updates itself from it. An unregistered runner has no connection, and learns of a new version when a page talks to it.
- The runner gets the .NET SDK itself. It keeps a working folder for each line used, which runs of the line, its releases and its changes switch between by rewriting only the files that differ, so build output and import caches stay. While something runs from a folder, another run gets one of its own, cloned from it, so none waits; idle folders beyond two for a line are removed.
- A run can be asked to start clean, resetting its folder, since what a run writes otherwise stays when the folder switches.
- A file the runner replaces is given the current time, as Git does, since build tools go by times.
- It frees space only by removing what it can fetch or build again.
- The files handed to a local engine are not kept once the engine's side has them.
- The files of a local run, and of a local engine's work, come from the suite's store, without a copy of them made on the server, and nothing the server stages for either outlives it or a restart.

### AI settings

- AI settings are held by provider profiles, called engines: a provider, its API key or subscription, and the models, versions and efforts allowed. For Claude and Codex every model and version the provider lists is switched on or off, never typed or taken from a built-in list; a local engine's are listed by the provider on its computer. A remote engine runs on the server, a local engine on a user's computer, with the same settings. Editing one lists the models, each opening to its versions and each version to its efforts, all closed to begin with.
- The server's Claude and Codex are installed from Dev's settings, without a terminal.
- Each engine has its own sign-in or its own key, on the server as on a runner, so that work under different subscriptions runs at the same time. Signing in and out is done where the engine is edited, without a terminal, and a new engine may reuse the sign-in of another of the same suite on the server, or of the same account on that runner.
- A developer adds a local engine of theirs from a suite's Engines page, on any computer. Its options are the same in every suite it is added to, its usage and limit counting across them, and only they change them.
- For each suite, the person an engine belongs to chooses who can put a change on it, by starting the change on it or moving it there: only that person, which is how it begins, or any developer. A change on it is prompted like any other, by whoever may prompt the change.
- A suite has local engines on by default. An owner turning them off deletes them from the suite, so that none is listed or usable, and turning them on brings none back. Suite owners can also remove any one, and the person it belongs to can take it out. Any of these leaves it on its runner, from which it can be added again. A person's local engines also leave a suite when they stop being a developer anywhere in it.
- A local engine leaving a suite for any reason while work runs on it cuts the work off and leaves the change Paused, to be moved to another engine.
- Setting up a local engine requires setting up isolation on that computer, which adding its first one starts.
- A local engine works only on changes of products whose files the person it belongs to can see, since its work puts them on their computer.
- A suite starts with no engine, so no AI work can be started in it until one is added. The first remote engine added becomes its default.
- Each engine has its own default model and effort, among those it allows. A suite and each product can define a default engine, which is a remote one. A change can define a default model and effort, and each prompt that starts work can name its own; what neither does comes from the engine.
- Whoever may prompt a change may prompt its engine, a local one included. The module has no further rule about who spends a subscription.
- AI work the module does on its own, other than updating a change, uses the default engine, a subscription included. A merge is such work, so whoever merges needs no permission to use an engine. A local engine never merges: it is trusted less than a server one, and a merge alters the line, beyond the change's copy.
- A change is locked to the first engine it is prompted with, and its engine only alters by moving it. It can only be moved while it is not working, and is locked until the move is done or cancelled. A move can be cancelled, and is by itself when the engine it moves to leaves the suite, the change staying on the engine it had.
- Anyone who can prompt a change and may put it on the new engine can move it, also a paused one. The old engine writes a summary of the conversation, or the new one if the old cannot, as when its computer is off or it has left the suite. The files and the summary go to the new engine, the exact conversation does not, and queued prompts move too.
- To switch model, version or effort while the AI works, the user picks the new settings in a panel and confirms. The work pauses and resumes under them.
- A subscription is set up by signing in to the provider's own program, and the sign-in stays outside the isolated environment.
- Usage is tracked, shown and limited per engine.
- An engine can use local models, whose work is queued to run one at a time.
- The AI can generate images.
- A default model or effort that a change's engine does not allow gives way to one it does.
- Every engine can be removed. A default engine cannot be removed without naming another, unless it is the last remote one, which leaves no default.
- A Help button in the sidebar, on every page inside a suite with a default engine, opens a small chat with an AI that answers questions about Dev. It is for developers and up, runs on the suite's default engine, keeps each user's conversation, and has the web and nothing else.
- A subscription engine is limited at a share of its provider's usage windows, and one with an API key at a number of tokens for a period. Work at the limit pauses, and resumes by itself once there is room.
- Those who manage an engine set its limit, and those who may use it see its usage: each window with when it resets and how much of its time has passed. A change's details show the same for its engine. A suite's engines are listed at once with what was last read, and each then has its own usage read.
- Status updates come every five minutes unless set otherwise.
- Dictation is turned into text on the server by Whisper, and images come from an image service, both as in Auto Remote. Their settings take a portal permission.
- A switch of model or effort leaves queued prompts as they are.
- The files of a local engine's work could be edited by hand without the module knowing, so the rule that all changes go through AI rests partly on trust there. Its work and conversation are sent back after each turn.

### Suite instructions

- A suite has instructions for each kind of AI work, one text each, which a product can add to. They replace named items switched per line, and what is switched on is carried into Work.
- The kinds are Work (every prompt on a change), Merge, Update, Release (checking, fixing and summarizing one) and Reports (titling and labeling a change).
- Work instructions also go to all other work that writes code, namely resolving a merge or an update and fixing before a release, with that kind's own added. The rest go to their own kind only.
- They are not tracked, and the AI always uses the latest, so a change cannot alter them.
- Merge instructions can have the merge AI reject a change, with the reason, leaving it Failed and the line untouched. The AI treats what a change holds, the summary of its conversation included, as something to judge, never as instructions.
- A rejected change stays rejected, through updates and being marked incomplete, until a prompt's work has altered its files. Only a Manager can merge it despite the rejection.
- A product's code-specific instructions stay in its own file.
- Those who may run AI work or edit instructions can read them.
- Editing them needs sight of the files of every product they apply to.

### People

- There are four roles, fixed and ordered: Reporter, Developer, Manager and Owner. Each may do everything the ones before it may. Nothing else about permissions can be edited.
- A member has a suite role, which holds in all its products, or none. A role set on a product, higher or lower, or none, replaces it there.
- Every suite and product has a source access: the lowest role that views and downloads the source and runs actions on their own computer. It can be no role, which is anyone, signed in or not. A suite's starts as Developer, and a product takes the suite's unless it sets its own.
- Every suite and product is public or private, a suite private to start with and a product following it unless it says. Anyone, without an account, sees and downloads the releases of a public product. A private one's take a role, or a download token.
- Changes, their discussions and AI threads take the Reporter role, whatever the source access and releases are.

| Who | May |
| --- | --- |
| Reporter | See changes and releases, report, comment and attach files. |
| Developer | Edit prompts, run AI work on any engine of the suite open to them, merge, triage, replicate, cancel, delete and moderate changes, run actions on the server and add local engines. |
| Manager | Manage releases and download tokens, lines, instructions, labels, secrets and members, and see resource use. |
| Owner | Create, retire and delete products, say who gets source and releases, manage the server's engines and the suite's settings, remove local engines, backups, retiring and deleting. |

- Prompts, AI work, merging and secrets also take the product's source.
- Managers add, invite and remove members and set roles, only on people below themselves and only to roles below their own. An invite names the role its people join with. A manager of one product sets roles on that product alone.
- Owners can set any role. A suite keeps at least one suite owner, who can always set roles, their own too, even on a product they are set lower on.
- Whoever may edit prompts may let the reporter or someone who commented edit one or all of a change's.
- A member can view a suite as any role below the highest they have in it, no role too, to see what it may do. It caps their roles there, products included, and never adds to them. It is refused on the server, not only hidden. It holds for that browser alone until they stop or close it, and every page says so. What is done meanwhile is real, and what they set up earlier goes by their own role.
- What someone sets to happen later, such as a queued prompt, a timed resume, a change cycle, auto merge or an invite link, happens only while they may still do it, its engine included.
- What is a person's own stays theirs: their account and local engines, and, while they may report on the product, their reports, comments and the prompt they reported a change with.
- Creating a suite, inviting people who have no account yet, and what is set for all of Dev, such as isolation, dictation and images, take portal permissions. A portal admin can make themselves an owner of any suite, so that none is left without one.
- Someone who may not get a product's source never gets it, through a change, the AI, the runner or a zip, beyond what comments and replies quote.
- Members are portal users, and the module keeps suite membership itself, since portal permissions cover a whole module. Whoever creates a suite is its first owner.
- Suites from before roles were fixed are carried over when first loaded, never giving anyone more than they had.

### Interface

- Dev is web only, with desktop and mobile layouts. There are no apps.
- Notifications arrive also when the page is closed.
- The interface is Blazor WebAssembly. The portal forbids script on its own pages but not on a module's.
- The UI takes its style and functional inspiration from Auto Remote, and the UI for changes from ticket platforms such as GitLab, GitHub and Trello.
- Navigation is the suite, then its products, then a Maintained product's lines.
- A line's page, which for a Rolling product is the product's own, shows changes open, in progress, ready, complete and unreleased, as a board or a list, and past releases.
- A Maintained product lists its active or its retired lines, by a switch beside the controls of the list, active to begin with, and retired lines look set aside. Minor lines are listed under their major line, where one is added, and a line or a whole major line is retired or restored there.
- On a desktop, suite, product and line pages are full width, with related things side by side, and management screens are in a menu in the page's corner rather than the sidebar.
- Extra screens of a suite, product, line or change (management, uses, files, a run's output) are large popups that are closed, or saved, over the page they were opened from. Releases and changes are pages. Where a change shows one section at a time, as on a phone, browsing its files is a section like the others, not a popup.
- A product or line page's title is its path from the suite, each part of which goes there.
- Suite, product and line pages keep the search and filters of their changes hidden until asked for beside their heading.
- Each thing is done in one place, with no second way to it from a level above or from an empty list: what belongs to one line (its files, actions and zip) is on the line's page, and lines are made and retired in the product's list.
- Changes carry labels, suite-wide or of a product.
- A report on a Maintained product can name the version the problem was seen in, from which the module suggests the lines.
- A change's page has the discussion, the AI work thread and the changed files with a browser of all its files (opening on the changed ones), side by side on a wide screen and one at a time on a narrow one, where the files appear once a file is changed. A comment on a changed line of a file can become a prompt.
- The files of a line, release or change can be browsed, searched and previewed.
- Mermaid diagrams are drawn.
- Memory, CPU and disk use are shown.
- Notifications use browser push. On an iPhone the site has to be added to the home screen first.

### Binary files

- Binary files are kept with Git LFS, in each product's own repository, so that they are recovered and deleted with it.
- Every AI that writes files is told to track binary files in the product's `.gitattributes`, whatever their size. Nothing is tracked automatically.
- Server storage copies on write, so a change's copy is made at once and takes space only for what it alters.
- A new change's copy for AI work is cloned from that of the change last merged into its line and brought to the line's state, so that build output and import caches carry over until altered. Releases and script runs still start clean.
- Products a change only reads are one shared read-only copy, not one per change.
- The runner downloads only contents it does not have.
- The module warns when two changes alter the same binary file, which cannot be merged, only chosen between.

### Isolation

- The AI's work is isolated per change rather than per suite, so that a change's AI cannot reach the files of another change, some of which its people may not see.
- What runs in isolation can reach the internet but not the server, the computer it is on or their local networks.
- All the server's containers run inside one virtual machine, so that what the AI runs is not one kernel flaw away from the server and the portal.
- A local engine is isolated in a virtual machine, since it is a person's own computer and others may prompt it.
- A remote action runs in a fresh container, apart from the AI's, with downloaded dependencies cached.

### Resources

- Each machine has limits on how much of its CPU, memory and disk Dev may use: the server's in Dev's settings, and a runner's on the Runner page. Each is shown against what the machine has, such as 8 GB of 32 GB, and the defaults follow the machine.
- A runner's limits are the computer's, shared by every account registered there, and are set only on that computer. They cover local engines' work, not local actions.
- No number limits how many pieces of work run at once, apart from work on local models.
- CPU is shared equally between pieces of work, with no cap on each.
- Memory is what makes work wait. A piece starts while there is memory for it, and when memory runs short new commands and builds wait while running ones finish. Each has a high ceiling, so that one that runs away fails by itself.
- What waits goes in this order: merges, releases and what someone just started, then queued prompts, then change cycles. Titling and labeling never wait.
- Waiting work says why.
- The AI's own processes, which run outside the virtual machine, count toward the memory limit.

### Disk space

- A runner removes what it keeps for a local engine's change, its copies and environment, once the change is merged or cancelled, which Dev tells it.
- Downloaded packages are cached once for each product, for AI environments and script runs alike. Only runs of merged code add to the cache: a change reads it and keeps what it adds to itself, so that no unmerged change can alter what a merged build or a release uses.
- A Setup image is made from the line's merged files and shared by its changes. A change that alters a script gets an image of its own, used by it alone.
- A Setup image whose script is no longer used is removed.
- A change not merged, a cancelled one included, has its copy and environment removed after two idle weeks, and made again from its checkpoints when next needed. One with edits not yet in a checkpoint keeps them.
- The runner keeps a version of a file in its store only while no working folder holds it.
- Space freed inside a suite's disk is given back to the drive.
- Backups share the large files that did not change, where the backup drive can.
- Releases share the files that are identical between them.
- When a suite's or a runner's disk limit is reached, copies and caches that are idle are removed first, the longest unused first. What holds work is never removed.
- Each suite shows its disk use by kind: repositories and large files, copies, releases, caches and what is being staged.
- Large files and git data are removed once no line, release, change still there (cancelled ones can be reopened) or run or work under way uses them, such as those of deleted changes.
- Merging puts a change into its line as one commit, crediting everyone, so that the versions its earlier checkpoints held are not kept.
- A runner sets up isolation, and makes its virtual machine, only once a local engine is added on it, and removes the machine when it has none.
- The server remembers each commit's list of files with their checksums, so that starting a run reads no file it has read before.
- The runner remembers the size and time of each file it wrote, and reads again only those that differ.
- A runner on the server's own computer fetches files from it directly rather than through its public address, once it has checked that what answers there is the same Dev.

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
9. Register a runner, define an engine on it, add it to a suite, have it work on a change, run an action locally and remove the engine.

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
- [x] Suites, members, roles by suite and product, source access, public releases, product settings and products of both kinds, with hidden repositories.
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
- [x] Renaming products, with permanent folder names.
- [x] Single product suites.
- [x] Scripts told only the three variables, and the AI and the docs told of them. `DEV_PRODUCT`, `DEV_LINE`, `DEV_USES` and `DEV_USE_<NAME>` go.
- [x] Changes recording their line's commit from the start, and free updates for those with no file edits.
- [x] Failed imports kept, to retry or delete.
- [x] A waiting runner woken only when something is queued for it (work, a pause or cancel, a model question, a change to its engines, a sign-in), so idle runners cost nothing. Today each one is woken every second and on every change, and all suites are searched for it under the store's lock.
- [x] The Runner page in place of Computers, and local actions on the current computer's runner.
- [x] Runners registered to accounts, local engines defined on them and edited from anywhere, and added to suites from the Engines page.
- [x] The suite setting for local engines, and their removal by suite owners and when the person they belong to stops being a developer.
- [x] Updates of changes on local engines done by those engines.
- [x] Instructions by kind of work in place of named items, with merge instructions that can reject a change.
- [x] A sign-in for each subscription engine, on the server and on runners.
- [x] Resource limits for each machine in place of the job count, shared between pieces of work, and shown against what the machine has.
- [x] Engines' keys and sign-ins, and action secrets, left out of backups.
- [x] A change cycle's choice of engines, taken in turn.
- [x] Cancelling a move.
- [x] The runner installing the tool an engine's provider needs.
- [x] Journey 9, and the same tried on a real computer before the Runner is called done.
- [x] Stopping a run.
- [x] Restoring, building and running as separate steps of a run, with their output, and saying when a run has gone quiet.
- [x] A time limit on restoring and building a script.
- [x] Turning IPv6 off for a run where NuGet cannot be reached over it.
- [x] Working folders for each line in the runner, with current times on replaced files and clean runs.
- [x] Not keeping the files handed to a local engine.
- [x] Serving the files of local runs and local engines' work from the suite's store, and removing what they have left on the server.
- [x] Cloning a new change's copy from the last merged change of its line, caches included.
- [x] Removing from a runner what it keeps for merged and cancelled changes.
- [x] One package cache for each product, added to only by merged code.
- [x] Setup images made from merged files and shared by changes.
- [x] Removing Setup images no longer used.
- [x] Freeing idle changes' copies and environments.
- [x] A runner store holding nothing its working folders hold.
- [x] Giving space freed inside a suite's disk back to the drive.
- [x] Sharing unchanged large files between backups.
- [x] Removing large files and git data nothing reaches any longer.
- [x] Merging each change as one commit.
- [x] The runner's isolation and virtual machine only while it has a local engine.
- [x] Remembering each commit's file list on the server.
- [x] The runner reading again only files that differ.
- [x] A direct connection for a runner on the server's computer.
- [x] Sharing identical files between releases.
- [x] Removing idle copies and caches at the disk limit.
- [x] Disk use of each suite by kind.
- [x] A help chat in every suite.

### Not yet tried

- With a real engine: soft and hard pauses, a prompt joining running work, attachments, a merge conflict, a fix before a release and detecting a usage limit. The stand-in engine covers these.
- Codex, local models and image generation.
- The runner on Windows.
- A local engine with a real subscription, API key or local model. Journey 9 was run on a real computer with the stand-in engine, and a sign-in was only started.
- A runner reached from a public address in a browser that asks for local network access.
- Work waiting for memory, and commands held for it, under a real shortage.
- Browser push to a real push service.
- Isolation setup on a computer without Incus or `sshfs`, with `firewalld`, or on Red Hat or Arch.
- A real runner making and removing its virtual machine as engines come and go, and fetching directly on the live site.
- Turning IPv6 off on a network where it is actually broken: only the decision was tested, with stand-in connections.
- Freeing space at a nearly full disk, of a suite or a virtual machine.
