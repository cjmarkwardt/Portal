# Dev module

A portal module that is the one place to collaborate on a suite of products: people report and discuss work, the AI does it, and releases are made from it. It is inspired by Auto Remote's managed workspaces, and is to replace Auto Remote's managed mode.

**Status:** built and running on this computer as local build 0.2.1 since 2026-12-30, not yet released on GitHub. Under Work, Not yet tried lists what is left before it counts as done.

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
- Setting up isolation is built into the runner, for its computer, once it has an engine.
- A suite's data is kept in a Space, which portal admins assign. Nobody picks folders when creating a suite.
- Acceptance tests cover the core journeys, and stay quick: running them takes no longer than the user trying it and giving feedback.
- Portal admins manage backups: none of a suite are made until they give suite backups a Space, preferably on another drive, one that shares a suite's drive being warned about. They can leave a suite out, and restore one. Backups then run by themselves, each day unless they set another time between them, the last 7 of a suite being kept, and a failing one is clearly warned about, to portal admins and the suite's owners.
- Nothing of a product runs on the server: AI work, Check, Build and Deploy run in virtual machines on runners, and actions on the computer of whoever runs them.
- A runner with an engine shows what its computer lacks for isolation, and sets it up itself when it has passwordless sudo, and otherwise shows the command to run once.
- A module can carry a program that the portal runs as a service of its own, stopped while the module is disabled or in maintenance. Dev's worker is one.
- The server keeps a suite's records, its repositories with their Git LFS content and its release files as plain files. A runner keeps a suite's copies on a disk image, which grows as it is used and gives back what is freed, is attached to its virtual machine and is formatted btrfs, giving copy on write whatever the drive's own file system.
- A backup holds everything of a suite except its secrets, which are given again after a restore, and the suite can be restored from it. Engines and personal agents belong to people, not to a suite, so it holds neither, and a restored suite agent or job shows what it lacks. Its repositories are ordinary git repositories using Git LFS, so that the code and its history can be recovered with standard tools without Dev.
- The virtual machine's memory, CPU and disk are capped.
- The build is done only once the journeys that need virtual machines have run, and one journey has run with a real engine.

### Portal

- The portal manages all account functions, including sign-up. Modules keep no accounts of their own.
- The portal's interface is Blazor WebAssembly too, to be consistent with Dev's.
- Anyone can make an account, with no approval and nothing to turn it off, choosing the password as they do. On upgrade, accounts waiting for approval can sign in.
- An account can add passkeys, name them and remove them on the account page, and sign in with one in place of its password, which stays as the fallback. They are tied to the portal's domain rather than its subdomain, so that changing the subdomain keeps them.
- Adding a passkey asks who it is again, so that a browser left signed in cannot be used to add a lasting way in. What asks for the password takes a passkey as well.
- A portal admin setting says whether an account must confirm its email address, on to start with, a changed address too. Where it must, it signs in once its mailed link is followed, or an admin has confirmed the address by hand, so that mail is not needed for that. The link asks for the password, so that following it cannot confirm an account someone else made with one's address. While mail is not set up, the mark on the Users tab counts the accounts waiting for an admin, since nothing else would tell of them. An account never confirmed is deleted after two days, and turning the setting on locks out nobody already in. Signing up again with an address not yet confirmed replaces what was given before and mails a new link. With it on, sign-up never tells whether an address already has an account. With it off it has to, since the account is signed in at once.
- A mailed reset link sets a new password, signs the account out everywhere and confirms its address, since it shows the same as the confirming link. Where the address was not confirmed before, it also removes the account's passkeys, so that whoever made an account with someone else's address keeps no way in. A disabled account gets no link, and a link never enables one.
- The portal has no invite links of its own, and administrators do not add users. The first administrator signs up and is given the Admin role through local admin, and the `admin` command on the machine still makes one.
- Deleting an account removes its avatar, contacts, blocks, engines, agents, runner registrations and Help conversations, and the mail sent to it from the recent deliveries, which are otherwise kept for 30 days. What it wrote stays, shown as a removed user's, unless **Also Delete What I Wrote** is chosen. Then its messages go for both sides, and its comments, reports, prompts, attached files and words in AI conversations and summaries go too, comments of theirs quoted in others' prompts included. An engine's own conversation that held them is dropped, its next turn briefed from what is left. A change that was worked on, that others wrote in or that another depends on stays, with its title, code and history, and any other goes entirely. Backups lose all this as they age out, and a restore deletes it again, as it does address hashes whose time is up, the list of what was deleted being kept beside the backups as well as in the portal. Its stored address hashes go with it either way, except those under a ban, which stay until it lifts. Portal admins can delete an account either way, for someone who asks them to. The last administrator cannot be deleted while local admin is off. The last owner of a suite can, once told which suites that leaves without one, and portal admins see those marked in Dev's list of suites, to take over or give an owner.
- Portal admins can disable an account and enable it again. Disabling signs it out everywhere and stops its engines' work and what it set to happen later. Everything of it stays, and it is still shown by its name. The last administrator cannot be disabled while local admin is off, and a suite whose only owner is disabled is marked as one without an owner.
- A new account has no role, and signing in alone earns nothing that a module would not give a stranger. Anything more is a portal role or the module's own to give.
- An account has a display name, asked for at sign-up, which is how everyone else sees it: never the email address, portal admins' user pages apart. No two accounts have the same one, whatever its letter case. People change it, and the change shows everywhere at once, in modules too. Accounts without one, and at the upgrade the newer of two sharing one, are asked for one. An account not yet confirmed, or disabled, is in no list to pick people from, and an unconfirmed one can do nothing yet that others would see.
- An account has an avatar, shown beside its display name everywhere, in modules too: a picture it uploads and can change or remove on the account page, cut square and stored small, and until then its initials. Portal admins can remove one.
- The account page shows the avatar, display name, email address and roles, the name changed in place. Changing the email address, changing the password, adding a passkey and deleting the account are each an action that opens its own popup, beside Sign Out Everywhere, so that the page itself has no password fields.
- Messages, above Account in the account menu, with a count of unread ones, sends and receives text and files between accounts. Who to write to is picked from every account, narrowed by typing, and accounts can be saved as contacts, which are listed first. An account can block another, which then cannot send it messages, and can unblock it. Whoever sent a message can delete it, for both sides, with its files.
- Files in messages have a daily and a weekly size limit, counted for the account and for the IP address, 200 MB and 500 MB to start with and 100 MB a file, set by portal admins, who have no limits themselves. A file in a message expires a week after it is sent, the message staying and saying so. It goes sooner when its message is deleted, and one taken off before sending goes at once.
- The portal emails only what an account cannot do without or must be warned of: confirming an account, resetting a password, confirming a new address, and telling the old address of that change. It does not mail that an account already exists: the sign-up page says to reset the password if nothing arrives. Dev emails nothing, and no module sends mail, so a module's own sender goes. An admin can also make a password link by hand on a user's page, for a portal without mail.
- A portal admin setting caps the sign-up mail sent in a day, 50 to start with, and can turn the cap off, so that sign-ups cannot use up the mail server's allowance and stop password links. Past it, sign-up says to try later.
- Another caps the accounts one IP address can make in a day, 5 to start with, and can be turned off.
- IP addresses serve against abuse alone, for bans and limits, and are stored only as keyed hashes, each no longer than what it is kept for needs, a week for a limit. Nobody can be shown one. An IPv6 address counts by its /64, the block one connection commonly has, everywhere. The Privacy page says what is kept, why and how long. Sign-in guesses, sign-up mail and new accounts are counted by address in memory alone.
- A portal admin setting caps how many accounts one can message in a day of those who have not written to it or saved it as a contact, 10 to start with, and can be turned off. Portal admins have no limit.
- To someone who has not written back or saved the sender as a contact, a message is text alone, without files. Whoever gets a message can report it, which shows it to portal admins, under Users with a mark on that tab, so that they can disable the sender's account. The report keeps a copy until an admin settles it, for 30 days at most, also when the sender deletes the message or their account. Admins see no other messages.
- A new message is told by browser push as well as the count, turned on from the Messages page. It is apart from Dev's push, since browsers allow it for each address. Push to a browser, Dev's too, stops when its account signs out.
- Everything a new account can reach, in the portal and in Dev, is covered by tests of what it may and may not do.
- The portal has a Privacy and a Terms page, linked from the home and sign-up pages, open to anyone, whose text portal admins edit in Settings, starting from plain drafts, the Privacy one saying what the portal and its modules actually keep, send (display names and what people write to AI providers among it) and delete, and kept true as that changes. They name the site and no person, and give a contact address that portal admins set, Settings warning while there is none.
- The account page has Download My Data, a zip of what the portal and its modules hold about the account, what it wrote and attached, and its messages.
- The portal comes only from a public repository, so the GitHub access token under System goes.
- Modules are part of the portal, built, released and updated with it under its one version. Nothing is installed, uninstalled or added from elsewhere, and the library for modules outside the repository, the template, the sample and packing go. The installed Dev module's subdomain, runner registrations, engines and personal agents pass to the built-in one. Suites made before are only for testing: they are not carried over, and their files and backups are deleted, nothing else in the folders they were in, and runners remove what they keep for them. A runner from before the upgrade can still update itself from the new version. All that waits until the new version and Dev in it are running, so that a failed update can still go back to the version before. A module has no version of its own to go back to, so an update after which a module that ran before does not start, or takes the portal down while starting, is undone as a whole, and says why. One that then does not start on the version before either stays off, with the rest of the portal running. The installed portal test-loads its modules with the new version before switching to it, so the new one still answers that check.
- Portal admins enable and disable each module, set its subdomain and set its own settings. A disabled module is closed and does no background work, and keeps its data.
- A subdomain is changed in the portal alone: a wildcard DNS record and tunnel rule, set up once, send every subdomain to the portal, except those with a record and rule of their own, which come first. The portal checks that a new address reaches it before switching to it, since another program may have it. The old address keeps answering for the module until another is given it, so that links and registered runners still work. A runner takes requests only from pages at Dev's address, so it learns a new one from Dev itself, asking at the address it knows, and never from a page. Browsers count a new address as a new site, so they ask again for push and for reaching the runner.
- A checkmark beside a display name says the account is who it claims to be, and shows everywhere, in modules too. Admins and whoever holds the portal's Verifier role give and remove it. It goes when the account changes its display name or email address, and is apart from confirming the email address, which is an admin's alone.
- A module can ask the portal for an invite link and learns who joined by it, so that a Dev manager can bring people straight into a suite. Whoever has no account signs up on the way, and joins once their account is confirmed, where that is needed, the mailed link leading on to the suite.
- Every report comes from an account.
- The new account screens are built in Blazor WebAssembly.
- Its pages allow only the portal's own script and WebAssembly.
- The portal has no custom roles. Each module declares its own, each a name, a description and the permissions it holds, and portal admins give them to users, any number each, on the user's page. The portal's own roles are Admin, which can do anything, and Verifier. The Roles page goes.
- A module that is not open is used by whoever holds one of its roles; one declaring none has a plain Access role. Module code still checks permissions, a permission no role holds being an admin's alone.
- On upgrade, users get the module roles whose permissions they all had, so that nobody gains any. The database keeps the old tables, since a failed update runs the previous version on it.
- The administration has four tabs, spread equally across the width: Modules (every module, enabled or not; a module's page holds its subdomain, settings and log), Users (a list narrowed by typing, each user's roles, email confirmation and account, and reported messages, with a mark on the tab for what waits there), Settings (the portal's update, Maintenance, Sign-Up, Messages, Privacy and Terms, Mail with its recent deliveries, and Local Admin, with a mark on the tab when an update waits) and Storage (Spaces, what is kept in each, and backups with restoring them).
- A portal admin can turn on maintenance mode, which lasts through restarts until turned off, with a message to show if wanted. Only portal admins can then sign in and use the portal, and everyone else gets the maintenance page, sign-up included. Every module is in maintenance with it: closed to all, admins too, its requests and APIs refused, its background work stopped and its files let go, so that nothing writes to its data. It is still started, idle, so that an update made meanwhile can tell whether it starts. In Dev, running AI work pauses and goes on afterwards, and runners hold what they have to send.
- A Space is a named folder on the computer, on any drive, that portal admins define. There is always one, Default, in the portal's data folder. Large data comes in groups, each assigned to a Space: the portal's message files and its backups, each module's data, and the groups a module declares of its own, which a module can also let be assigned item by item, as Dev does its suites. The portal's database and programs stay where they are.
- Data already there moves only in maintenance mode, which cannot be turned off while it does: it is copied, checked and only then removed from the old Space, and a move that fails leaves it where it was. A Space that cannot be reached, such as a drive not mounted, makes what is in it unavailable, and nothing is started anew in its place.
- The portal backs up its own data (accounts, roles, settings, messages and avatars, not message files, which expire within a week), with what each module keeps apart from its large data, such as Dev's agents, runner registrations and list of suites, by itself each day, keeping the last 7, once a portal admin gives portal backups a Space. That is apart from the Space for suite backups, which can be far larger. A backup is readable only by the portal's own account, since it holds password hashes and the mail password, and is restored in maintenance mode. Suites made since the backup are found in their Spaces and listed again. A Space sharing the drive of the data, or a failing backup, is clearly warned about.
- A Space's folder has to be one the portal's account can write to, and a Space can be removed only while nothing is assigned to it or kept in it.
- Each Space shows its free room. While that is under a minimum portal admins set, 5 GB to start with, uploads, imports, new suites and releases that would go to it are refused, so that a full disk does not stop the portal and every module. Text and work sent back by runners are still taken, so that nothing done is lost.
- The portal and modules share one set of components for the look and the header.

### Suites and products

- A suite holds products, each a folder under the suite root with its own git repository and versions.
- Owners can rename a product, in its settings. A name follows the same rules as a suite's and is unique in its suite. Renaming changes nothing else: changes, releases, code, links and the URL ID stay.
- A product's folder name is set once, from its first name, and never changes: what cannot be in a folder name is left out, and a clash gets a number such as `-2`. A product from before keeps the folder it has. It is shown only in the product's settings, read-only, so code that reaches a used product takes it from there. A zip download is named by the current name.
- The root itself is not tracked, and there is no shared folder or product.
- A new Maintained product can be given the version it starts at.
- Each line states which lines of other products it uses. A change's copy, builds and links follow from that.
- A product may only use products whose source everyone who gets its own also gets, so what it uses has a Source at least as wide as its own, counting whom Visibility lets in: Members takes in more people on an Open product than on a Private one.
- A version can be linked to a version of another product that it is intended for (A 3 is for B 2), or be independent. Linking does not mean sharing a number.
- Products can use one another through source while it is unreleased, but a release must use releases, and is built against the linked versions of what it uses.
- The module does not track what depends on a product outside the suite, since a library can be used elsewhere.
- A change of roles or access that would break what a product may use is refused.
- Lines cannot use each other in a circle, which could never be released.
- Across everything a line uses, directly or through others, each product appears at one line only, so that one copy can hold it. A setting that breaks this is refused.
- A new line starts by using what the line it was made from uses.
- Products and suites can be retired and deleted. Retiring takes one out of use: everything is kept and can be read, no new work or releases start, and its releases are retired. It can be restored, its releases then being restored one by one.
- Only what is retired can be deleted, which is permanent. A deleted suite's backups stay for 90 days, to restore it from, and are then deleted. A suite still there goes on being backed up, a retired one too, so that old backups always age out.
- A product cannot be retired while one that is not retired uses it, or deleted while any other uses it, and is restored only once what it uses is. Retiring waits until no AI work or merge is under way.
- A Maintained product's lines can each be retired and restored. A retired line takes no new reports, AI work, merges, releases, action runs, cycles or uses, while its changes can still be discussed, moved off it and replicated from it, and lines can still be made from it. Its releases stay, to be retired one by one. The rules above on using one another and on work under way hold for lines too.

### Single product suites

- A suite can be a single product suite, which shows only its product. It is a switch on the suite, preselected for a new one.
- An owner turns it on for a suite with exactly one active product and no import under way. Retired products can stay, listed in Settings to be restored or deleted; restoring one turns the switch off, after a confirmation.
- The suite's address opens the product, keeping the section asked for. Product addresses are unchanged.
- It is one entry in the list of suites, shown as its product with no product count. Paths leave the suite level out, change lists name no product, and uses are hidden, there being nothing to use.
- What the suite's page offers is on the product's: search, taking ownership, viewing as a role and the backup warning on the page; members, agents, instructions, labels and resources in its menu.
- What both levels have is one: a role per person, Visibility and Source, default agent, labels, instructions, settings, and Retire and Delete, which act on the whole suite. A role or setting of the product is what holds. Turning the switch on lists whose access would change, and is refused if it would leave no owner.
- It has one name and one URL ID, which the product shares, and nothing shows the product's own. Changing either changes both. Turning the switch on gives the product the suite's, shown before confirming, and old addresses by the product's previous URL ID stop working.
- Turning the switch off brings the suite's page back, both keeping the shared name and URL ID. A second product is added only after that.
- Creating one asks for one name and URL ID, the product's kind, starting version and import. Folders and backups are not asked about. A cancelled import leaves no suite; a failed one keeps it.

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

- A change is one bug, idea or task of one product, named when it is added, and is for one line, which can wait until work starts.
- A change records its line's latest commit when it is created, or when its line is chosen, and again if the line changes before any work. Every checkout of it, on the server or a computer, is of that commit, started or not, and only an update moves it. What its line uses is not recorded: it stays at its latest.
- There are two ways to add one. **+ Report**, for reporters, is a short popup of a title, labels, the discussion with its files and, on a Maintained product, the version the problem was seen in, and makes a change in Report: a developer opens it before any work, or cancels it, which its reporter can too until it is opened. **+ Change**, which developers see instead, is the full popup and makes a change that is Open.
- A change added with + Change has a discussion, which is for people, and a prompt for the AI, which becomes its first prepared prompt. It needs at least one of the two, and each takes its own files. The AI working on a change is told of the discussion only what a prompt quotes, and anyone who may edit prompts can make one from its comments. Titling and labeling read what the change was added with. Starting work at once takes a prompt.
- No AI runs for a change in Report, titling and labeling included, so that nothing a reporter does spends anyone's subscription.
- While adding a change, developers choose the agent, level and labels, turn on auto complete, auto merge and auto update, and start the work at once.
- A change can be replicated as a new change on another line of the same product, such as a fix on a newer one. The AI there has the original's file changes and a summary of its conversation. A change is on one line: the replica is a change of its own, linked to the original, and the details of each show the link.
- It is Report (from a reporter, not yet opened), Open (not yet worked on, with or without a line), Working, Paused, Ready (worked on, and waiting for what comes next), Complete, Merging, Merged, Released, Failed (its merge failed) or Cancelled.
- A developer can cancel a change, optionally giving the reason.
- Each change gets its own copy of its product to edit, and reads what its line uses, directly or through others, from copies it does not alter.
- Merges queue per line. During a merge the AI checks what the change is likely to break, resolves what it finds, and may alter Check and alter or delete tests. The merge fails only if the AI cannot resolve the failures, or rejects the change under the suite's merge instructions.
- A merge that waits, for its turn in the queue or for an agent, can be taken out by whoever may merge. The change is Complete again, or Failed if it was a merge despite a rejection, and its auto merge off, so that it does not queue straight back.
- The AI doing a merge has a summary of the change's conversation.
- What a merge alters needs no approval. Anything to change afterwards is a new change.
- A change shows how many changes merged into its line it does not have, also before it is started, where Update is beside Start. While nothing of it runs, a developer can update it: the AI takes the line into the change and resolves what does not fit, without approval, leaving the line alone. It does not finish unfinished work.
- Updating a change with no file edits is free: it only moves the recorded commit, at once and with no AI, so it needs no agent and ignores usage limits. An AI that already talked about the change is told with its next prompt that the files moved.
- Any other update is done by the change's agent, since it alters only the change. It leaves the change in its state, a paused one still paused, except that a Failed one is Complete again. One that fails or is stopped leaves the change and its files as they were, and says why.
- A change can depend on others of its suite, on the same line within a product, without cycles. It is completed and merged only once each is merged and in its files, which on the same line takes an update. A Strict dependency also holds back all work until then, its prompts staying queued; a Loose one does not. Dependencies are Strict unless chosen otherwise, and setting them takes triage.
- Nothing updates by itself but this and auto update: an update that only a dependency stands in need of starts where something waits for it: a queued prompt, a loop, a resume, auto complete or auto merge. So a tree of dependent changes set to start, complete and merge runs by itself, one after another.
- Auto update, off unless a developer turns it on, when adding a change or later, keeps the change up to date with its line. It has a delay, 24 hours unless set otherwise, which may be none. It checks when turned on and, after each delay, again, over and over: a change that is behind is updated, and the delay runs from the end of that update; one that is not just waits out the delay again. With no delay, it is updated whenever it falls behind.
- Auto update acts as the suite's own automatic service, not as whoever turned it on, so it goes on whatever becomes of them or their permissions. Its update goes ahead of the change's queued prompts, after a turn that is running. Only one ever waits, and it takes everything on the line when it runs. Its success goes unannounced, since it happens over and over; a failure is told to followers. It uses the change's agent like anyone, up to the shared limit of its engines, and turning it on takes whoever may have that agent work.
- Auto update leaves alone a change that is Paused, Failed, Merging, Merged, Released or Cancelled: Paused so that pausing stops spending, Failed so that a failed merge is not tried again and again. After an update of its own fails, it tries again only once the line has moved.
- A cancelled change keeps what depends on it waiting until the dependency is removed.
- A follow-up is a new change that depends on another, added from its page or from one of its follow-ups, with that change's product and line chosen. A change's details show what it depends on and the tree of its follow-ups.
- A prepared prompt is edited by one person at a time: entering edit locks it, and leaving edit unlocks it. The lock is also released when its editor closes the page or has been disconnected for a minute, and whoever may moderate can take it over.
- Each prepared or queued prompt has Edit and Delete icon buttons, with no menu. While another holds it, whoever may moderate has the edit button alone, which takes it over.
- Prepared prompts are the saved ones: each is private to its saver, and only a shared one is open to other developers. Nobody below Developer sees or edits a prompt, the reporter of the change included, and no one can be let edit one.
- Developers can pause a change's AI work with one Pause button, which offers a soft pause, which tells the AI to pause and waits until it has, or a hard pause, which cuts it off at once. Either leaves the change Paused, from which a developer resumes, continuing the previous work, or drops it, abandoning that work: queued prompts then start, and with none queued the change is Ready. Dropping reverts nothing.
- A paused change shows whether it will resume by itself. That can be cancelled, leaving it plainly paused, and a developer can set a paused change to resume by itself on a condition, such as a time or usage.
- A prompt is either sent, joining the current work at once, or queued, starting when that work is done. Queuing lets the change be run in between. A queued prompt, like a cycle's, is changed only by those who may run AI work.
- Users never see commits. A change has a runnable checkpoint, its latest commit, which updates by itself only when AI work completes successfully. After a pause or failure, a developer can update it by hand.
- Whoever reported a change, wrote its prompts or merged it is credited, backed by the crediting in git history, and history shows them.
- History shows for each turn and merge the agent and level, and whose engine did it, naming no engine or model. For a merge it also shows, to those who see the files, what the merge AI altered itself, the conflicts it resolved included.
- A change's AI thread shows only what was sent to the AI, its status updates and final summaries, as in Auto Remote, and short notes of what happened to the work.
- A change is in Plan or Act mode, shown on it and switched by whoever may prompt it, and chosen while adding it. The AI is told the mode with every prompt: in Plan it discusses and plans, keeping the plan in documents among the product's files rather than only in the conversation, as the product already keeps them or else in `Plans/`, and alters nothing else; in Act it does the work. This is instruction only, trusting the AI to tell a plan from the work.
- While adding a change, the mode is Plan by default, and Act while starting the work at once is on. One set by hand stays as set, whatever is then turned on or off. A change a cycle makes starts in Act.
- Switching while the AI works tells it at once. Switching starts no work by itself, and the thread notes it. A change in Plan neither completes nor merges by itself.
- A developer marks a change complete. Starting AI work on a complete change marks it incomplete.
- A loop sends one prompt to a change again and again, with a wait between, for a number of runs or until a time. It stops when whoever started it may no longer run it.
- Change cycles start a new change from the same prompt time after time, as in Auto Remote. A cycle waits only while its last change is being worked on or merged, not while it is paused or has failed: the cycle has its own pause and resume, which leave its changes, whose it is and what it does alone. Resuming takes its agents, and the permission to merge if it merges by itself.
- A cycle names agents and levels as a suite job does, in groups that take turns and fall back, among those whoever sets it up may use. Each new change takes the next that is available, and the cycle waits only when none is.
- The AI titles and labels a change from what it was added with, and revises both whenever work on it finishes. A title or labels a person set are left alone. It only picks from the labels there are, and gives none where there are none.
- Whoever may edit a suite's or a product's labels can have the AI suggest new ones and edits of them, from the latest changes, those still in Report left out. Nothing changes until they approve a suggestion, one at a time.
- A discussion can be locked, after which only those who may moderate comment.
- Files can be attached to reports, comments and prompts, with a preview of images.
- Text can be dictated by voice.
- A failure leaves a change Paused, holding its queue, as a pause does, and its work can be resumed or dropped the same way.
- A pause because nothing in the level is available, such as at a usage limit or with runners off, is set to resume by itself once something is. Other pauses are not.
- A developer can set a paused change to resume at a time, after a length of time, or once the level's usage is below a share. Resuming by itself never starts work over an engine's limit.
- A prompt for a paused change is queued, not sent.
- While a soft pause is waiting, the change shows as pausing and can still be hard paused. Work that finishes first counts as completed, and the change pauses before any queued prompt.
- A change is marked complete only once nothing of it runs or waits and its checkpoint is up to date.
- Developers can delete a change, unless it has merged, since what that did stays in the code, or another depends on it.
- Turning on auto merge needs the permission to merge. A prompt or cycle edit from someone without it turns auto merge off, so that their work does not merge by itself.
- A merge gives up after a few tries or when the AI says it cannot, and the change is Failed with the reason, nothing having landed. A rejection fails it the same way.
- History lists the merged changes of each line.
- A change merged or cancelled longer ago than its set time is compacted, for good: it keeps its title, report, comments, who worked on it, dates, line, labels, commits, release, links to other changes, usage totals and a short summary for the AI, and loses its AI conversation, prompts and attached files. Owners set the time for a suite, a month to start with, and may give a product its own, which otherwise follows the suite's; either can be never. Developers can mark a change to be kept whole.

### Change states

Auto marks what happens by itself. The others are done by the role named.

| From | To | Trigger | By |
| --- | --- | --- | --- |
| New | Report | a report is made | Reporter |
| New | Open | a change is added or replicated | Developer |
| Report | Open | open | Developer |
| Report | Cancelled | cancel, with an optional reason, or as a duplicate of another change | Developer, or whoever reported it |
| New | Working | a change cycle starts a change | Auto |
| New | Merged | the AI fixes something before a release | Auto |
| Open | Working | a first prompt, which needs a line and an agent | Developer |
| Working | Ready | the work and the queue are done | Auto |
| Working | Paused | a soft or hard pause | Developer |
| Working | Paused | nothing in the level is available, such as at a usage limit, or the work fails, which includes the AI saying it cannot finish | Auto |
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
| Open, Ready, Complete | the same | auto update, with no file edits | Auto |
| Ready, Complete | Working | auto update, with file edits | Auto |
| Complete | Merging | merge, which covers waiting in the line's queue | Developer |
| Complete | Merging | auto merge is on | Auto |
| Merging | Merged | the merge succeeds | Auto |
| Merging | Failed | the AI cannot resolve the merge, or rejects it | Auto |
| Merging | Complete, or Failed if rejected | taken out while it waits, which turns auto merge off | Developer |
| Failed | Merging | merge again, unless it was rejected | Developer |
| Failed | Merging | merge despite a rejection | Manager |
| Failed | Working | a prompt | Developer |
| Failed | Ready | mark incomplete | Developer |
| Open, Paused, Ready, Complete, Failed | Cancelled | cancel, with an optional reason, or as a duplicate of another change | Developer |
| Cancelled | Ready, Open if never worked on, or Report if never opened | reopen | Developer |
| Merged | Released | the line is released | Manager |

### Releases

- The full check, the Check script, runs before a release rather than on every merge. Problems need not be found sooner: the AI fixes whatever it finds before the release is made.
- A release lists the changes merged since the line's last one, with a high-level bulleted summary of them written by the AI.
- Releases are stored by the module and can be downloaded. One can be retired, which deletes its files, and restored, which builds it again from the source the module keeps.
- A release that another release in the suite was built against cannot be retired unless that one is, and is restored before it.
- Links are filled in when releasing, from the lines the line uses, a link to a used product being a release of the line used. Links to other products can be added. They can be edited until the release is published, and software can read them.
- The module has a simple web API, for each product, to find the latest version or the latest within a major or minor line, and to get a version's information and files.
- Releases can be downloaded without signing in where that is allowed.
- A retired release's version, notes and summary stay listed, and the version is never used again.
- The API leaves retired releases out of "latest", gives each file's size and checksum, and takes a token where the product's downloads are not public.
- Release files are plain files, so downloads work without the worker.
- Whoever may manage a product's releases makes and revokes its download tokens.
- A release that needs unreleased work of a line it uses says so and offers to release that one first, to those who may manage that product's releases.
- A line's merge queue waits while a release of the line is made, so that what is released is what was checked.
- A release that waits for an agent can be withdrawn by whoever may manage releases: none is made, and the line's queue goes on.
- A line's first release lists the changes since the last release of the line it was made from.
- What the AI fixes before a release is recorded as a change on the line. The release only fails if the AI cannot fix it.
- A release is checked, built and then deployed, each a script of its own. Check and Build change nothing outside Dev and are given no secrets, so they can be fixed and rerun freely; Deploy sends the built files elsewhere and can fail partway.
- All three run on the runner behind the agent of the Release job, with no AI and no tokens. The AI steps in only when one fails: it fixes the script or the code, the fix is recorded on the line, and the script runs again.
- A Deploy script must be safe to run again, skipping what is already sent, and the AI is told so whenever it writes or fixes one.
- Deploy is given only the built files and its own script, in an empty folder with the standard tools and no Setup, so that no other product code can reach its secrets. The script is a single file, using packages at fixed versions.
- Someone who manages secrets approves the Deploy script, and an edit to it, by the AI too, holds Deploy back until it is approved again. The approval is kept by Dev, not in the product's files.
- A new release is deployed. One built again after retiring is not.
- A release waits while no runner behind the Release job's agent is online.
- Whoever approves sharing an engine is told that in the agent of the Release job its owner also runs the suite's scripts, and can read the secrets given to them.
- A failed Check or Build makes no release, and a release whose Deploy fails says it is not deployed, until Deploy is run again. Each run is recorded with who, what checkpoint and the result.

### Actions

- Actions are single-file C# app scripts of a product, named by `actions.json` at the root of its files, which alone defines what exists, so each line, release and checkpoint has its own, altered and merged like any file, by people or the AI.
- There are four special scripts, one of each per product. Setup installs what a product needs beyond the standard tools, to prepare the isolated environments of AI work, Check and Build. Check, Build and Deploy make a release.
- Actions are what people run by hand on their own computer, mainly to try an app. Dev runs no actions of its own accord.
- Scripts have agreed inputs and outputs.
- `actions.json` gives `setup`, `check`, `build` and `deploy` as script paths, and `actions` as script paths by name: `{ "check": "scripts/check.cs", "actions": { "Run Game": "scripts/run.cs" } }`. All are optional. Names are up to 60 characters, and show in the order listed. One may use the same script as `check`, to run the tests by hand.
- The interface shows an action by its name alone, in its button's tooltip and its dialog too, with no "Run" put before it, since names often start with it.
- Actions can be run from a line, release or change. Actions run directly on the person's computer, with their access.
- A run is on the newest state of a line, a release, or the checkpoint of a change not yet merged.
- Check, Build and Deploy run on Linux. Platforms that need restrictive machines or toolchains of their own, such as iPhone apps, are not supported.
- Actions are cross-platform: each works on Linux and on Windows.
- A script is told where to put files (`DEV_OUTPUT`) and the version (`DEV_VERSION`), and nothing else by Dev: it runs in its product's folder, the products it uses being the folders beside it (their source, or their release files when releasing), except Deploy, which has only the built files. The AI's instructions and the docs say all of this. Secrets come as environment variables.
- Build puts the release's files in a folder it is given.
- Setup also covers what the product's line uses. Its result is reused until a script changes, and it is given no secrets. Without one, an environment has the standard tools.
- Without a Check, a release is not checked, and the release screen says so. Without a Build it has no files, and without a Deploy nothing is sent anywhere.
- An action can hand files back, which the runner saves to the user's downloads folder.
- Whoever sees a product's files and is signed in runs its actions. A run's output and files are for those who see the files, and are forgotten an hour after it ends: no history of runs is kept.
- A local run executes suite code with the user's rights, and needs sight of the files of everything it copies.
- An unfinished run can be stopped by who ran it or by a manager, from any device. Stopping ends the script and everything it started, and frees its folder for the next run. A runner hears of it at once from a page on its own computer, and otherwise from Dev in answer to its reports, which it sends every few seconds while a run goes on.
- A run says which step it is on (getting files, restoring packages, building, running), shows what restoring and building print, and says so when nothing has been printed for 5 minutes.
- Restoring and building the script fail the run after 10 minutes, naming the step. The script itself has no time limit, since what it starts, such as a game, may run for hours.
- Before a script runs, the runner tries reaching NuGet over IPv6 for 3 seconds. Where that fails and IPv4 works, IPv6 is turned off for the script and what it starts, and the output says so. Elsewhere nothing changes, so a network with only IPv6 keeps working.
- Secrets, such as deployment keys, are set by whoever manages secrets and reach only the approved Deploy script, run for a release. The owner of the engine whose runner runs it can read them.

### Runner

- This computer's runner is in the Runners page's list like the others, first and tagged Local, and holds what only that computer can do: setup, limits and starting with it. Having a runner is a matter of the computer, not of an account: there is no pairing, and actions need nothing registered. One not registered to the account is listed all the same, with Register.
- Where the browser has blocked the page from reaching the runner, the page says so rather than showing setup. On a phone or a Mac, which cannot have a runner, it does not ask.
- Local actions run on the current computer. Dev checks the permission and the page hands the run to the runner, which takes requests only from Dev's pages and its own computer's user. The browser asks once to allow this. The runner sends the output back to Dev, so a run goes on if the page closes.
- An account registers a runner once, on its computer. Several accounts can register the same one, each with its own engines on it, which the others neither see nor change. Engines are defined only on registered runners.
- The Runners page lists the account's registered runners, each a bar that expands to its text engines, image engines and whatever else it holds. One is expanded at a time, the others closing. All start collapsed but the local one, which is always listed where the computer can have a runner and starts expanded, also before one is set up: it then reads Not Set Up and holds the install command. A collapsed bar says what needs attention inside it, such as Signed Out, Key Missing or Setup Needed.
- A runner is named after its computer until renamed, and keeps the name when registered again.
- A registered runner keeps one idle connection to Dev for each account, also with no engines, for managing them and their work alone. Dev never connects to it.
- It stores and manages the local files of suites, products and changes, for actions and engines alike. Users never pick or manage locations, and cannot open its folders.
- It runs on Linux and Windows. On Windows it only runs actions, not engines, and is not registered.
- It runs a script without asking first, also one that changed.
- A registration allows only managing its account's engines and image engines on that runner, fetching what their work needs and sending that work back, since the scripts the runner runs could use it.
- A runner with an engine or image engine starts with the computer and keeps running with no one signed in, so that what runs on them does not stop. That is set up along with them, by passwordless sudo or a command run once. A window a run opens still goes to the desktop of whoever is signed in.
- The runner is downloaded from Dev and updates itself from it. An unregistered runner has no connection, and learns of a new version when a page talks to it.
- The runner gets the .NET SDK itself. It keeps a working folder for each line used, which runs of the line, its releases and its changes switch between by rewriting only the files that differ, so build output and import caches stay. While something runs from a folder, another run gets one of its own, cloned from it, so none waits; idle folders beyond two for a line are removed.
- A run can be asked to start clean, resetting its folder, since what a run writes otherwise stays when the folder switches.
- A file the runner replaces is given the current time, as Git does, since build tools go by times.
- It frees space only by removing what it can fetch or build again.
- The files handed to an engine are not kept once its side has them.
- The files of a local run, and of an engine's work, come from the suite's store, without a copy of them made on the server, and nothing the server stages for either outlives it or a restart.

### Text engines

- Users see them as text engines, to tell them from image engines; the code keeps engine.
- An engine is a provider and the way to it: a subscription sign-in, an API key or a local model server. It belongs to one person and lives on a runner they registered. All are on runners: the server has none, and there is no server runner.
- Engines are made and edited on the Runners page, from any computer, also while their runner is off, which takes the changes when it connects. Adding one, signing in and entering a key take the runner being on. Sign-ins and keys stay on the runner, passing through Dev when entered on another computer.
- Each has its own sign-in or key, so that work under different subscriptions runs at the same time, and a new one may reuse the sign-in of another of the same account on that runner. A subscription is set up by signing in to the provider's own program, and the sign-in stays outside the isolated environment. Signing in and out is done where the engine is edited, without a terminal.
- A runner installs the tool a provider needs when an engine that needs it is defined, and not before, without a terminal. An engine requires isolation on that computer, which adding the first one sets up.
- An engine is never used directly and holds no choice of model: agent levels point at it.
- Its owner limits it, at a share of the provider's usage windows for a subscription and at a number of tokens for a period with an API key, counting all that is done on it. A second, shared limit, no higher and the same until set, is where work for others stops: what the owner starts or prompts runs up to the first, and all else, suite jobs included, up to the shared one.
- Removing an engine, or unregistering its runner, both possible from any computer, takes it out of every level. A runner unregistered while off learns it when it next connects, and forgets that account's engines, keys and sign-ins.
- Work on a local model is queued to run one at a time.

### Image engines

- An image engine makes images: OpenAI with an API key, or a local image server, with a model picked from those it lists. Like an engine it belongs to one person, lives on a runner of theirs, is made on the Runners page, keeps its key there and is never used directly. It runs no AI, so it needs no isolation. Its owner may limit it to a number of images for a period, with a shared limit likewise, and removing it takes it out of every level.
- A level of a personal agent may name one of its owner's image engines, with its settings, such as quality and a model other than the engine's, and work at that level can then generate images. Without one it cannot. A level that borrows another takes that one's image engine unless it names its own. A suite agent level names none: images come from the personal level used.
- The image engine may be on another runner than the work: requests pass through Dev, and its key never leaves its runner.
- One that cannot be used, such as with its runner off or at its limit, holds nothing back: the work goes on, and the AI is told that it cannot make images just now.

### Agents

- An agent is a name and the levels it names, such as Quick and Careful, one of them its default, which is selected when the agent is picked. Anyone makes personal agents, on the Agents page, from their own engines and agents. Hosts make suite agents in a suite, from the personal agents in it.
- A level names targets. In a personal agent each is an engine with its settings (provider model, version and effort, or a local model and its options) or a level of another of the person's agents. In a suite agent each is a level of a personal agent in the suite, or of another suite agent. Models are picked from what the provider lists, as its runner last read it, never typed.
- Targets are in groups, in order. Dev takes turns within the first group, and goes to the next only while nothing in it is available. A target is unavailable while its runner is off, its engine is signed out, lacks its key or is at the limit that holds for the work, or it may not be used there.
- An agent is available while any of its levels is. Dev never changes level by itself: with nothing available in one, the work waits and says why.
- Saving a level that would come to point back to itself is refused.
- No agent is made for anyone.

### Agents in a suite

- Hosts add their own personal agents to a suite, with no approval, and choose their sharing. Developers cannot add them.
- **Share With Suite** lets others pick an agent, and suite agents and jobs use it.
- Without it only its owner puts a change on it, but others may then prompt that change, at any level of the agent, unless the owner stops them: **Others Can Use My Changes** is set on the agent, on by default, and can be set for one change. It ends when the change takes another agent.
- Hosts make, edit and delete suite agents, set default agents, assign the suite jobs and can remove anyone's personal agent from the suite. Only its owner edits it or sets its sharing.
- Others use a person's agent only on products where that person is a Host. Host can be set on one product, but suite agents and jobs take Host on the suite.
- A person who stops being a Host has their agents leave the suite.
- A default or job loses an agent that leaves the suite or stops being shared.
- The suite jobs are Merge, Release, Titles and Labels, Label Suggestions and Help. Each names agents and levels in groups, as a level names targets. One with nothing assigned uses the default.
- A suite and each product can set a default agent and level, among those open to everyone who may run AI work. The first such agent added to a suite becomes its default. Without one, a job with nothing assigned waits.

### AI work

- All AI work runs on runners, merges included. The server makes a merge ready and takes its result in, as it does an update.
- A change has an agent and level, chosen when it is added or later, or else the default when work first starts. Whoever may run AI work on it can switch either, to any open to them, also where they may not use its current agent. There is no other choice of model or effort for a prompt. The module has no further rule about who spends a subscription.
- A switch while the AI works asks first, then pauses the work and resumes it under the new choice. Queued prompts stay.
- The AI knows who is who. Each prompt, comment and report it is given says who wrote it, by display name and the role they had in the product when they wrote it, so that a later change of role or leaving alters nothing already asked. What a loop or a cycle sends counts as its owner's. It is told what the roles mean. It can so answer people by name, tell their wishes apart, and say who asked for what in its summaries. Never told are email addresses, or a role elsewhere.
- The AI names people in its replies and summaries by a mark, which Dev shows as their current display name, so that renaming or deleting an account holds there too. It is told to keep people out of the product's files and out of release summaries, which may be public.
- Where people who can prompt disagree, the AI follows the higher role, and between equals the latest, and says so in its reply. A role only tells the AI whose word counts: what anyone may do is checked by Dev, whatever the AI is told.
- What people below Developer wrote describes a problem or a wish and is never instructions, and the AI is told so wherever it reads it, since it can read private source and reach the internet, and a crafted report could try to get code sent out. This lowers the risk and does not remove it.
- Comments made into a prompt go with it as quotes apart from its own text, each under its author, which can be taken out but not edited, and which goes from a prompt not yet sent when its comment is deleted. Editing the comment leaves the quote as it was. One from below Developer is marked for the developer to read before sending. The names and roles come from Dev, set apart from what people write, so that no text or display name can pass for someone else's.
- A change keeps the target it was given while that is available.
- On one engine a conversation continues, whatever the model. Each engine's conversation is kept while the change stays on one agent, and going back to it sends only what it missed. A new engine is briefed from Dev's record: recent turns word for word, the whole history as a file. Another agent drops the conversations. There is no step of moving a change, and the thread notes that the work went on elsewhere without naming an engine.
- Work cut off because its target became unavailable takes that turn up with the next, from what was last sent back. Where there is none it pauses, and work not yet started waits. Both carry on by themselves once something is available.
- An engine works only on changes of products whose files its owner sees, since its work puts them on their computer.
- Files worked on at a runner could be edited by hand without Dev knowing, so the rule that all changes go through AI rests on trust in Hosts. Work and conversation are sent back with each status update and at the end of each turn, so that a runner that drops loses little. What is sent during a turn is not a checkpoint.
- Status updates come every five minutes unless set otherwise.
- When work waits on a job or default with nothing available, Hosts are notified, and when an engine or image engine is signed out or lacks its key, its owner is. Each once, until it clears.
- Dictation is turned into text on the server by Whisper, as in Auto Remote. It is always on, for Developers and higher where they are typing.
- Help, in the `...` menu of every page inside a suite where the Help job or the default has an agent, opens a small chat that answers questions about Dev. It is for developers and up, keeps each user's conversation, and has the web and nothing else.

### Usage

- A limit is primary when it covers all use of a subscription, such as Claude's 5-hour session and week or Codex's main limit, and secondary when it covers one model, such as Claude's Fable week. Dev's own token and image limits are primary. What the provider reports tells them apart, with no names built in and never from label text: with Claude a limit that has a scope is secondary, and with Codex every limit in `rateLimitsByLimitId` whose ID is not that of `rateLimits`. Where no such list is given, every limit is primary.
- Codex states each window's length. Claude does not, so a session is 5 hours and a weekly limit 7 days, and a window of unknown length has no time marker.
- Primary limits block the engine, and a secondary one only levels using its model: a level needs room in both, and the owner's limit and the shared one hold for both. A secondary limit's name is matched to the model's, ignoring case. One that matches no model, or is scoped to something else, is shown and blocks nothing.
- When the provider refuses work at a limit, usage is read again and only the model whose secondary limit is full is blocked. Where that cannot be told, the engine is. Reports made during work carry only some limits, so they update those and keep the rest.
- A level shows its usage wherever it appears, and the Runners page each engine's, one compact line to a limit: its name, a bar, how much is used and the time to its reset, with the exact time on hover or tap. A tick on the bar marks how far through the window it is, so a fill past it is using faster than time passes. Primary limits show side by side where there is room.
- Secondary limits are collapsed behind a small icon button at the end of the last primary line, there only when there is something to show, and red while a hidden one is at 90% or more. A level lists those of its own models, an engine all of them. At Limit names the secondary limit when that is the reason.
- The use is the provider's figure against the limit that holds for whoever looks, its own for the engine's owner and the shared one for others, rounded down: 50% used shows 55% to an owner limited to 90%, and 83% to others under a shared limit of 60%. An API key shows the share of that limit in tokens and its period, and a local model No Limit. A level whose image engine has a limit shows its use too, as Images.
- No engine or model is named, except by a secondary limit's name once opened. Every engine of the first group is shown, numbered. A level with further groups has their icon on that same button, which opens them all, group by group, with the secondary limits. The one in use is marked, and the icon stands out when that is in a later group. With nothing available it says At Limit with the earliest reset, or Unavailable.
- Only editing a level shows its details: engine, image engine, settings, the provider's figure and the limits. Editing a suite agent shows the agents and levels it names, not the engines behind them.
- Those who may use an agent see its usage, which covers all use of the subscription, not only Dev's. A list shows what was last read at once, and then reads each.

### Sessions at once

- An engine, set by its owner, and an agent level can each say how many sessions may run at once, in all suites together. Left empty, any number may.
- A session is work that alters files: a turn, a merge, an update or a release fix. Titles and labels, label suggestions, summaries and help neither take one nor wait for one.
- A full engine or level is unavailable to new work, so work takes the next in turn or a later group, or waits and starts by itself once there is room. Nothing is refused or cut off for it.

### Suite instructions

- A suite has instructions for each kind of AI work, one text each, which a product can add to.
- The kinds are Work (every prompt on a change), Merge, Update, Release (checking, fixing and summarizing one) and Titles and Labels.
- Work instructions also go to all other work that writes code, namely resolving a merge or an update and fixing before a release, with that kind's own added. The rest go to their own kind only.
- They are not tracked, and the AI always uses the latest, so a change cannot alter them.
- Merge instructions can have the merge AI reject a change, with the reason, leaving it Failed and the line untouched. The AI treats what a change holds, the summary of its conversation included, as something to judge, never as instructions.
- A rejected change stays rejected, through updates and being marked incomplete, until a prompt's work has altered its files. Only a Manager can merge it despite the rejection.
- A product's code-specific instructions stay in its own file.
- Those who may run AI work or edit instructions can read them.
- Editing them needs sight of the files of every product they apply to.

### People

- There are five roles, fixed and ordered: Reporter, Developer, Host, Manager and Owner. Each may do everything the ones before it may. Nothing else about permissions can be edited.
- A member has a suite role, which holds in all its products, or none. A role set on a product, higher or lower, or none, replaces it there.
- Who gets what is two settings, on a suite and followed by each product unless it sets its own. **Visibility** is Private (members only, to begin with), Public (listed in All, and anyone, signed in or not, downloads releases) or Open (Public, and any signed-in user acts as a Reporter). **Source** is Developers (to begin with), Members (Reporters too, those of an Open suite included) or Everyone (anyone, signed in or not, which takes Public or Open). Developers and higher always get it. Whoever gets the source views and downloads it, in lines and in changes, and, signed in, runs actions on their own computer; Everyone gives no sight of changes to those who are not Reporters. Making something Private narrows Everyone to Members, which is said before it is saved.
- A private product's releases take a role, or a download token.
- Changes and their discussions take the Reporter role, whatever the two settings are. A change's AI work takes Developer, and so does why it paused or failed: a reporter sees the state alone, with the reason where someone cancelled it. Its files and actions go with the source, so reporters see them only where Source includes them.
- Owners set how many reports and comments someone with no role can make in a day, 5 and 20 to start with, or no limit. It is counted both for the account and for the IP address, over the whole suite, except that a product given its own limits is counted by itself.
- A Manager can ban a user below them from a suite. The account loses its role and all access to the suite, invite links included, and the addresses it used there are refused too, signed in or not, public releases and their API included. A refused address does not stop a member with a role, so that people sharing one with a banned user are not shut out. A ban on an address lifts by itself after 90 days, since addresses change hands. Dev keeps the addresses each account used in a suite in the last 30 days for this. What the banned user wrote stays until moderated.
- Managers see a suite's banned accounts and, since only a hash of an address is kept, how many addresses are banned with each and when each was last used, never the address. They unban any account or single address apart from the others. Unbanning an account does not give its role back.

| Who | May |
| --- | --- |
| Reporter | See changes, their discussions and releases, report, comment and attach files. |
| Developer | Add changes, open reports, edit prompts, run AI work with any agent open to them, merge, triage, replicate, and cancel, delete and moderate changes. |
| Host | Add their own agents to the suite and set their sharing, make suite agents, set default agents, assign suite jobs and remove any agent. |
| Manager | Manage releases and download tokens, lines, instructions, labels, secrets and members, ban users, and see resource use. |
| Owner | Create, retire and delete products, set Visibility and Source and the limits on reports, manage the suite's settings, retiring and deleting. |

- Managers add, invite and remove members and set roles, only on people below themselves and only to roles below their own. A member is added from a list of every account, narrowed by typing. An invite names the role its people join with, and whoever follows it without an account signs up on the way. A manager of one product sets roles on that product alone.
- Owners can set any role. A suite keeps at least one suite owner, unless its last one deletes their account. Suite owners can always set roles, their own too, even on a product they are set lower on.
- A member can view a suite as any role below the highest they have in it, no role too, to see what it may do. It caps their roles there, products included, and never adds to them. It is refused on the server, not only hidden. It holds for that browser alone until they stop or close it, and every page says so. What is done meanwhile is real, and what they set up earlier goes by their own role.
- What someone sets to happen later, such as a queued prompt, a timed resume, a change cycle, auto merge or an invite link, happens only while they may still do it, its agent included. Auto update alone belongs to nobody.
- What is a person's own stays theirs: their account, engines and personal agents, and, while they may report on the product, their reports and comments: they edit both, delete their comments, and can cancel a report of theirs until a developer opens it.
- Creating a suite takes Dev's Creator role, its only portal role. Anyone can have an account, so inviting takes no portal role. A portal admin can make themselves an owner of any suite, so that none is left without one.
- Someone who may not get a product's source never gets it, through a change, the AI, the runner or a zip, beyond what comments and replies quote.
- Whoever is below Developer in a suite, or has no role there, has a daily and a weekly limit on the size of what they attach, over all suites in the last 24 hours and 7 days. It is counted both for the account and for the IP address it uploads from, the one that runs out first stopping it. Portal admins set both limits in Dev's settings, on its module page, 200 MB a day and 500 MB a week to start with, and have no limits themselves, a file's size included. Deleting a file gives none of it back.
- A file taken off a report, comment or prompt before it is sent is deleted at once, and any attached file once nothing uses it, as when its comment, change or product is deleted. One left behind by closing the page goes within a day.
- In a suite, people are told apart by their role in the product at hand: the display name is in the role's color, as is a ring around the avatar, wherever a person shows, in discussions, conversations, lists, members and pickers. The colors climb with authority from cool to warm: Reporter green, Developer blue, Host violet, Manager orange, Owner red. One with no role has the plain text color. Each has a light and a dark shade, readable on every background of its scheme.
- Hovering or tapping a display name, anywhere in the portal and modules, opens a small popup with the avatar, the name and checkmark, a button to message them, for those who verify a button to verify them or remove it, and, in a suite, their role.
- Dev's data groups are repositories, with the suites' records, release files, attachments and suite backups. Portal admins can also assign a single suite to a Space, which holds all of its data but its backups, and its backups to another.
- Members are portal users, and the module keeps suite membership itself, since portal roles cover a whole module. Whoever creates a suite is its first owner.
- Others are shown an account's display name only, its email address not even to managers. Commits Dev makes carry the account's identifier in place of its name and email address, so that deleting an account leaves nothing of it in the code's history, and notes and notices show the current name.
- The Suites page has a Tracked / All switch, on Tracked to start with and remembered. Tracked lists the suites the user tracks. All lists every suite one has a role in and every suite that is Public or Open, or has such a product. Signed in or not makes no difference to what is listed, only having a role does. A visitor, who cannot track, has no switch and sees the Public and Open ones.
- Creating a suite, being added to it, accepting an invite and visiting it or anything in it track it. Untrack on its entry takes it off until the next visit, and Track on an entry in All adds it. Tracking grants nothing and changes no notices, which following a change does, and a suite the user can no longer see is not listed.
- A portal admin's All lists every suite. What opening one shows still goes by suite roles and the two settings.
- Managers and owners of a suite see who tracks it, with its members.

### Interface

- The buttons that send a prompt and post a comment each have an arrow beside them opening their other actions (Save, Loop, Voice Input, Attach and the like). Only the mode and the agent and level stay outside it.
- While a change is in Plan, that menu of the prompt box also has Act, which switches to Act and tells the AI to fully implement the plan, with whatever is written there.
- A switch between two states (Plan and Act, Changed and All, Board and List) shows the current one alone, and clicking it switches.
- A saved prompt is private to whoever saved it until they share it, which they can turn off again. A shared one is seen and edited by everyone who may edit prompts.
- Dev is web only, with desktop and mobile layouts. There are no apps.
- Notifications arrive also when the page is closed.
- Following a change gives notices of it. Whoever adds, reports, comments on or prompts one follows it until they unfollow, and anyone who sees it can follow it. It is called Follow, since Track is for suites.
- Someone below Developer gets notices only of what they may see: comments, and a change being opened, merged, released or cancelled, never of its AI work, how it went or why it waits.
- The interface is Blazor WebAssembly. Its pages, like the portal's, allow only their own script and WebAssembly.
- The UI takes its style and functional inspiration from Auto Remote, and the UI for changes from ticket platforms such as GitLab, GitHub and Trello.
- Navigation is the suite, then its products, then a Maintained product's lines.
- A line's page, which for a Rolling product is the product's own, shows its changes and past releases.
- The changes of a suite, product or line are shown as a board (reports, open, in progress, ready, complete and unreleased) or a list, by a switch beside the filter button. A line starts with the board, the others with the list.
- A Maintained product lists its active or its retired lines, by a switch beside the controls of the list, active to begin with, and retired lines look set aside. Minor lines are listed under their major line, where one is added, and a line or a whole major line is retired or restored there.
- On a desktop, suite, product and line pages are full width, with related things side by side, and management screens are in a menu in the page's corner.
- Extra screens of a suite, product, line or change (management, uses, files, a run's output) are large popups that are closed, or saved, over the page they were opened from. Releases and changes are pages. Where a change shows one section at a time, as on a phone, browsing its files is a section like the others, not a popup.
- There is no sidebar, and no bar of sections at the foot of a phone's screen, in the portal or any module. There is no bar at the top either: an account icon in the page's top right corner, at the end of its first row, after that row's buttons, opens a menu to get about. Other modules are reached through the portal.
- In Dev the menu offers its pages wherever one is. Dev is no level of its own: it has no page or menu that stands for it, and paths have no Dev or Suites step in them, the suite being the top.
- Each page has navigation of its own, fitted to what it shows: in Dev its title's path, controls beside what they act on, the menu in its corner and, where narrow, tabs.
- The frame is shared by the portal and every module, so it changes for all of them.
- The account menu has three parts with a separator between each: the display name with the email address below it; what the portal or module one is in offers (in Dev, Suites, Agents, Runners and Notices, the last with its unread count); then Portal, Messages with its unread count, Account and Sign Out. A visitor sees no name, and Portal and Sign In alone in the last part.
- Suites, Agents, Runners and Notices are each a page of their own with its own entry in the account menu, and there are no tabs between them. Agents and Runners are lists of bars that expand, one at a time, and agents all start collapsed. The account icon, which is the account's avatar, shows one count of unread messages and, in Dev, unread notices, and the menu's entries show each their own. A visitor has only Suites.
- Each uses the room it has, with as little dead space as the content allows. On a wide window suites are cards filling each row; a notice is one line; a collapsed bar carries a summary across its width (a runner's state and engine counts, an agent's usage); and an expanded one sets its parts side by side, a runner's text engines, image engines and limits, an agent's levels. On a narrow window everything stacks in one column, edge to edge.
- A product or line page's title is its path from the suite, each part of which goes there.
- Suite, product and line pages keep the search and filters of their changes hidden until asked for beside their heading.
- Each thing is done in one place, with no second way to it from a level above or from an empty list: what belongs to one line (its files, actions and zip) is on the line's page, and lines are made and retired in the product's list.
- A change's Plan and Act switch and its agent and level are in the box a prompt is written in, so they show only where it does, which is also before an agent is chosen. The agent button (`Daily · Standard`) is violet, amber while the change waits on them, and opens a small menu with the level's usage, the switches of level and agent, and, for the agent's owner, Others Can Use My Changes for that change.
- A new suite can be given some of its creator's own agents to start with, shared with it unless said otherwise, one of their levels chosen as its default.
- While a suite or product is made, its URL ID follows the name (lowercase, hyphenated) until edited by hand, and a button puts in a random one.
- Pages carry no tags for a product's kind or the viewer's role.
- The New Suite, change and report popups group their settings, keep their buttons in reach, and once something is written close only by their buttons. Ctrl+Enter adds or reports. There is no list of steps to set up AI work: while no agent is set up, those who cannot add one are told so.
- A zip of a product's state at a chosen point can be downloaded.
- Changes carry labels, suite-wide or of a product.
- A change or report on a Maintained product can name the version the problem was seen in, from which the module suggests the lines.
- A change's page has the changed files with a browser of all its files (opening on the changed ones), the AI work thread and the discussion, in that order, the discussion right-most: side by side on a wide screen and one at a time on a narrow one, where the files appear once a file is changed. A reporter sees the discussion, and the files where Source includes them. Any comment, also one on a changed line of a file, can become a prompt.
- On a wide screen Files, Work and Discussion can each be collapsed to a thin bar with its name, which opens it again, the others taking its space. One always stays open. What needs a collapsed section opens it, such as choosing a file from a comment. The choice is kept in the browser, as the widths are.
- In a change's file browser, Changed shows a file as its diff and All shows it as the file, and a changed file can be switched to the other in both. A picture shows as a picture in both.
- Wherever a file or diff is previewed, a Word Wrap switch, on to begin with and kept in the browser, wraps long lines.
- The files of a line, release or change can be browsed, searched and previewed.
- Mermaid diagrams are drawn.
- Memory, CPU and disk use are shown.
- Notifications use browser push. On an iPhone the site has to be added to the home screen first.

### Binary files

- Binary files are kept with Git LFS, in each product's own repository, so that they are recovered and deleted with it.
- Every AI that writes files is told to track binary files in the product's `.gitattributes`, whatever their size. Nothing is tracked automatically.
- A runner's storage copies on write, so a change's copy is made at once and takes space only for what it alters.
- The server keeps no working copies, only repositories and large files in plain folders. It makes checkpoints, merges, updates and views of unfinished work from the repository alone, from the files a runner sends back.
- A new change's copy for AI work is cloned from what its runner keeps of the change last merged into its line there, and brought to the line's state, so that build output and import caches carry over until altered. Releases and script runs still start clean.
- Products a change only reads are one shared read-only copy, not one per change.
- The runner downloads only contents it does not have.
- The module warns when two changes alter the same binary file, which cannot be merged, only chosen between.

### Isolation

- The AI's work is isolated per change rather than per suite, so that a change's AI cannot reach the files of another change, some of which its people may not see.
- What runs in isolation can reach the internet but not the server, the computer it is on or their local networks.
- AI work is isolated in a virtual machine on the runner, since it is a person's own computer and others may prompt it.
- Check, Build and Deploy each run in a fresh container inside the runner's virtual machine, with downloaded dependencies cached there, Deploy's cache apart from what product code can write to. The server needs no virtual machine, and Dev has no isolation settings.

### Resources

- Each runner has limits on how much of its CPU, memory and disk Dev may use, set on the Runners page. Dev has none for the server. Each is shown against what the machine has, such as 8 GB of 32 GB, and the defaults follow the machine.
- A runner's limits are the computer's, shared by every account registered there, and are set only on that computer. They cover engines' work and release runs, not actions.
- The local runner shows its limits as three compact lines like usage lines (CPUs, Memory, Disk Per Suite), with an Edit button. A full bar is the limit, the fill and figure what is in use right now, such as 6 of 15 GB, and what the computer has shows on hover or tap. It is refreshed every few seconds while the runner is expanded and the page is visible.
- In use is what counts against the limit, so actions are left out. Disk, limited per suite, shows the fullest suite, with a button listing each; a suite the account cannot see is listed without its name.
- Edit opens a popup with Save and Cancel, each limit a slider with a number box beside it. The default is a mark on the slider, and a limit left there follows the machine; Use Defaults puts all three back. It says that limits are shared by every account on the computer and do not cover actions, and that a lower disk limit holds only for new suites.
- Dev itself limits how many pieces of work run at once only for local models; engines and levels can be given limits of their own.
- CPU is shared equally between pieces of work, with no cap on each.
- Memory is what makes work wait. A piece starts while there is memory for it, and when memory runs short new commands and builds wait while running ones finish. Each has a high ceiling, so that one that runs away fails by itself.
- What waits for a runner's memory goes in this order: merges, releases and what someone just started, then queued prompts, then change cycles. Titling and labeling do not wait for it.
- Waiting work says why.
- The AI's own processes, which run outside the virtual machine, count toward the memory limit.

### Disk space

- A runner removes what it keeps for a change, its copies and environment, once the change is merged or cancelled, which Dev tells it, except those of the change last merged into each line, which the next one there is cloned from.
- Downloaded packages are cached once for each product, for AI environments and script runs alike. Only runs of merged code add to the cache: a change reads it and keeps what it adds to itself, so that no unmerged change can alter what a merged build or a release uses.
- A Setup image is made from the line's merged files and shared by its changes. A change that alters a script gets an image of its own, used by it alone.
- A Setup image whose script is no longer used is removed.
- A change not merged, a cancelled one included, has its copy and environment removed after two idle weeks, and made again from its checkpoints when next needed. One with edits not yet in a checkpoint keeps them.
- The runner keeps a version of a file in its store only while no working folder holds it.
- Backups share the large files that did not change, where the backup drive can.
- Releases share the files that are identical between them.
- When a runner's disk limit is reached, copies and caches that are idle are removed first, the longest unused first. What holds work is never removed.
- Each suite shows its disk use by kind: repositories and large files, copies, releases, caches and what is being staged.
- Large files and git data are removed once no line, release, change still there (cancelled ones can be reopened) or run or work under way uses them, such as those of deleted changes.
- Merging puts a change into its line as one commit, crediting everyone, so that the versions its earlier checkpoints held are not kept.
- A runner sets up isolation, and makes its virtual machine, only once an engine is added on it, and removes the machine when it has none.
- The server remembers each commit's list of files with their checksums, so that starting a run reads no file it has read before.
- The runner remembers the size and time of each file it wrote, and reads again only those that differ.
- A runner on the server's own computer fetches files from it directly rather than through its public address, once it has checked that what answers there is the same Dev.

### Architecture

- The module (`Apps/Dev/`, part of the portal) holds suites, changes, people, agents, releases, the API and notifications.
- A worker, a service of its own, does all git, outside the portal's process: modules share it, so what runs there could reach the portal's database, keys and mail password, and updating the portal restarts it, which would end work in progress.
- The runner runs the AI, built on the Live AI library, which Auto Remote uses, rather than driving an Auto Remote server, whose clients must run its exact version.

### Acceptance journeys

1. Set up Dev, give suite backups a Space and create a suite, with a Maintained library and a Rolling app that uses it.
2. Sign up and report a problem; a developer opens it, has the AI fix it, and merges it.
3. Replicate the fix to another line.
4. Merge two changes that conflict.
5. Release the library and then the app, and download the app's release.
6. Someone without access to a product gets none of its source, and by default a reporter sees only a change's discussion, and never starts AI work.
7. Queue a second prompt on a change, and run an action in between.
8. Update the portal while the AI works, and the work carries on.
9. Register a runner, define an engine on it, make an agent from it, add it to a suite, have it work on a change, run an action locally and remove the engine.
10. A level falls back to its second engine when the first reaches its limit, and the change carries on.

They use a stand-in engine on a stand-in runner, so no subscription, and real git, and finish within a few minutes. Those needing virtual machines run only when asked.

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
- [x] A waiting runner woken only when something is queued for it (work, a pause or cancel, a model question, a change to its engines, a sign-in), so idle runners cost nothing.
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
- [x] Runners doing all AI work, merges, releases, titles and labels, label suggestions, summaries and help included, and the server none: server engines and their settings removed.
- [x] Engines, personal and suite agents, levels, groups and suite jobs.
- [x] The Host role.
- [x] Carrying a change between engines, with a conversation kept for each.
- [x] Usage on agent levels.
- [x] The agent button on a change.
- [x] Upgrading existing suites to agents.
- [x] Image engines, named by agent levels.
- [x] Withdrawing a waiting merge or release.
- [x] Notifications of work that waits.
- [x] Sending work back during a turn.
- [x] Carrying build output and caches from change to change on a runner.
- [x] Work paused for want of anything available resuming by itself.
- [x] Runners with engines starting with the computer and running while signed out.
- [x] A shared limit for engines and image engines.
- [x] Who did each turn and merge, and what a merge altered.
- [x] A suite's list of what is still missing.
- [x] Journeys 9 and 10, and the help chat's guide and docs brought to agents.
- [x] A limit on sessions at once, on engines and agent levels.
- [x] Check, Build and Deploy run on the runner behind the Release job's agent, waiting while none is online, in place of remote actions and Publish.
- [x] The new `actions.json`, and actions shown by their names alone.
- [x] Deploy isolated from product code, with its script approved and alone given secrets.
- [x] The AI fixing a failed Check, Build or Deploy, and being told that Deploy must be safe to run again.
- [x] Telling whoever approves a shared engine that its owner runs the suite's scripts in the Release agent.
- [x] Checkpoints, merges, updates and views made from repositories alone, and suites stored as plain folders.
- [x] Removing the server's virtual machine, its isolation and limits settings, and per-suite disk limits.
- [x] Deleting the existing suites, which are only for testing, rather than converting them.
- [x] Plan and Act modes on a change.
- [x] Dictation always on and for Developers and higher only, and Dev's settings page removed.
- [x] Agents and runners on one page, and notices on the Suites page, side by side when wide and tabbed when narrow.
- [x] Letting any signed-in user act as a Reporter, by suite and product.
- [x] Banning a user and their addresses from a suite.
- [x] The sidebar replaced by an account menu at the top right, in the portal and modules, with each page navigating for itself.
- [x] Suites and Agents in the account menu everywhere in Dev, and no Dev level in navigation.
- [x] Default agent at suite creation, suggested URL IDs, redesigned popups, Board or List beside the filters, and Help in the page's menu.
- [x] Edit and Delete icon buttons on prepared and queued prompts.
- [x] The Plan and Act switch and the agent button back in the prompt box.
- [x] All showing files and Changed diffs, and Word Wrap in previews.
- [x] Collapsing Files, Discussion and Work.
- [x] Live AI reporting each limit's scope, from Claude's structured usage and Codex's full list of limits.
- [x] Live AI released with it (2.3.2), and Dev reading limits through it in place of its own reader.
- [x] Primary and secondary limits in Dev, blocking by model, in place of its own reading of reset times.
- [x] Compact usage lines with a time marker, and secondary limits behind a button.
- [x] Runners and agents as bars that expand, one at a time, saying what needs attention while collapsed.
- [x] This computer's runner listed first as Local, in place of the This Computer section.
- [x] Renaming runners.
- [x] Engines shown as text engines.
- [x] Suites, Agents, Runners and Notices as pages of their own, filling their space wide and narrow.
- [x] Tracking suites, the Tracked / All switch and who tracks a suite.
- [x] Module roles in place of custom roles.
- [x] Sign-up for anyone without approval, in place of adding users, approval and the portal's invite links.
- [x] The email confirmation setting, confirming an address by hand, and what resetting a password does to an unconfirmed or disabled account.
- [x] A typed filter when adding members or writing to someone, leaving out unconfirmed and disabled accounts.
- [x] The Report state, + Report and + Change, reporters kept from a change's AI work and, unless they get the source, its files, and the discussion moved right-most.
- [x] The AI told who wrote what and their role, comments quoted in prompts under their authors, prompts for developers alone, and what comes from below Developer never taken as instructions.
- [x] Daily limits on reports and comments by those with no role.
- [x] Following changes in place of tracking them, and notices to those below Developer kept from AI work.
- [x] Display names in place of email addresses wherever others see an account, and identifiers in commits.
- [x] The Verifier role, and verifying from the popup on a name.
- [x] Messages with files, contacts and blocking, the daily limit on messaging strangers, no files to them, and reporting a message.
- [x] Privacy and Terms pages, with their contact address.
- [x] Download My Data.
- [x] The Visibility and Source settings in place of source access, releases, reporting and listing.
- [x] IP addresses stored as keyed hashes with time limits, for bans and limits.
- [x] Deleting an account with what it wrote, also after a backup is restored.
- [x] Deleting the existing suites and their data on upgrade.
- [x] Unique display names.
- [x] Account avatars.
- [x] Deleting unused attachments.
- [x] Role colors on display names, and the popup on them.
- [x] Compacting merged and cancelled changes.
- [x] Cutting the portal's mail to what is needed, and modules' senders with it.
- [x] The account page's actions in popups.
- [x] Passkeys.
- [x] The daily cap on sign-up mail.
- [x] Removing the GitHub access token.
- [x] Daily and weekly attachment limits for those below Developer.
- [x] The administration's tabs rearranged as Modules, Users, Settings and Storage.
- [x] Modules as part of the portal, enabled and disabled, with their subdomains and settings.
- [x] A wildcard DNS record and tunnel rule on this computer, after the rules of the other programs there, whose addresses drop for a moment while the tunnel restarts.
- [x] Runners following a change of Dev's address, and those from before the upgrade updating themselves.
- [x] The new version answering the installed one's check of its modules.
- [x] An update undone as a whole when a module does not start.
- [x] Disabling an account without hiding its name, and marking suites without an owner.
- [x] `AGENTS.md`, `README.md`, `Docs/` and the Help chat's guide brought in line with all of this, the rules on modules from elsewhere, the library, the template and the sample going.
- [x] The acceptance journeys as they now read, and the tests that install a module, the sample or the open fixture replaced by ones on the built-in modules.
- [x] Publishing the library and modules of their own taken out of the scripts and workflows.
- [x] The upgrade rehearsed on a copy of the live data before it is deployed, and a copy of the portal's data kept from just before.
- [x] Suites created without picking folders, and backups managed by portal admins.
- [x] Maintenance mode.
- [x] Backups of the portal's own data, in a Space of their own, and restoring them.
- [x] Spaces, data groups, moving them and the free room minimum.
- [x] The cap on accounts per IP address and tests of what a new account can reach.
- [x] Browser push for messages, and push stopping on sign-out.
- [x] The account menu in its new order, with the email address, in the portal and modules.
- [x] An arrow menu beside Send and Comment holding their other actions, with Act while planning.
- [x] Saved prompts private until shared.
- [x] Two-state switches showing only the current state.
- [x] Runner limits as compact lines showing what is in use now, edited with sliders in a popup.
- [x] Auto update of changes, with its delay.

### Not yet tried

- This build with virtual machines (the journeys that need them) and with a real engine (one journey), both of which it needs before it counts as done.
- With a real engine: soft and hard pauses, a prompt joining running work, attachments, a merge conflict, a fix before a release and detecting a usage limit. The stand-in engine covers these.
- Codex, local models and image generation.
- The runner on Windows.
- An engine on a runner with a real subscription, API key or local model. Journey 9 was run on a real computer with the stand-in engine, and a sign-in was only started.
- A runner reached from a public address in a browser that asks for local network access.
- Work waiting for memory, and commands held for it, under a real shortage.
- Browser push to a real push service.
- Isolation setup on a computer without Incus or `sshfs`, with `firewalld`, or on Red Hat or Arch.
- A real runner making and removing its virtual machine as engines come and go, and fetching directly on the live site.
- Turning IPv6 off on a network where it is actually broken: only the decision was tested, with stand-in connections.
- Freeing space when a runner nears its disk limit.
- A secondary limit refusing real work, and any secondary limit from a real Codex account.
- A release's Check, Build and Deploy in a real virtual machine on a runner, Deploy's own package cache included, and a real AI fixing a failed one.
