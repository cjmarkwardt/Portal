# Dev's people

## Roles

Members are portal users, and Dev keeps suite membership itself, since portal roles cover a whole module. Creating a
suite takes Dev's Creator role, its only portal role, and makes one its first owner. A portal admin can make
themselves an owner of any suite.

The five roles are fixed and ordered; each may do all that those before it may, and nothing else about permissions can
be edited. So what may be done is one map from each action to the lowest role that may do it.

| Role      | Adds                                                                                                 |
| --------- | ---------------------------------------------------------------------------------------------------- |
| Reporter  | See changes, discussions and releases, report, comment, attach files                                 |
| Developer | Add and open changes, edit prompts, run AI work, merge, triage, replicate, cancel, delete, moderate  |
| Host      | Add own agents to the suite and share them, make suite agents, set defaults, remove agents           |
| Manager   | Releases, download tokens, lines, instructions, labels, secrets, members, bans, resource use         |
| Owner     | Create, retire and delete products, Visibility, Source, report limits, suite settings and retirement |

A member has a suite role, holding in all its products, or none. A role set on a product (higher, lower or none)
replaces it there. Managers add, invite, remove and set the role of only those below them, and give only roles below
their own; a manager of one product sets roles on that product alone. A member is picked from every account by typing.
An invite link names the role, is good for a number of uses until a date, and dies once its maker may no longer give
that role. Whoever registers through it joins once their account is confirmed. Owners set any role, their own too, even
on a product they are set lower on. A suite keeps a suite owner, unless its last one deletes their account.

## Who sees what

Two settings, on a suite and followed by each product unless it sets its own:

- **Visibility**: Private (members only, the default), Public (listed, and anyone, logged in or not, downloads
  releases) or Open (Public, and any logged-in user is at least a Reporter on it, member or not, so no request treats
  them apart).
- **Source**: Developers (the default), Members (Reporters too) or Everyone (logged in or not; needs Public or Open).
  Developers and up always have it. Making something Private narrows Everyone to Members, said before saving.

Source governs viewing and downloading files, of lines and changes, running actions, and reading changes and their
discussions, which Reporters see whatever it says; taking part in them takes a role. A private product's releases take a
role or a download token. Changes' AI work, prompts and why they paused or failed, and journals, take Developer: the
views, searches and notices leave these out on the server, so a Reporter sees the state alone, with the reason of a
cancellation. Who lacks a product's source never gets it, through a change, the AI, a runner or a zip, beyond what
comments quote. An open suite's Reporters have nothing at suite level: the suite shows because a product in it does.

Each request finds its suite, product or change through one guard, which answers for what a person may not see as
though it were not there.

What is a person's own stays theirs: account, engines, personal agents and, while they may report on the product,
their reports and comments, which they edit; they delete their comments, and cancel a report until it is opened. What
was set to happen later (a queued prompt, timed resume, auto complete or merge, invite link) happens only while
its maker may still do it, their agent included. Auto update and missions belong to nobody.

Viewing as a lower role (any below one's highest in the suite, none too) is a cap that the browser keeps in a session
cookie and sends with every request, downloads too; every page says so until it is stopped. Trusting it is safe, as it
can only take away, so the server keeps no state for it. The cap applies to the asking user's own roles for that
request alone. What is done meanwhile is real. Checks of what was saved earlier (queued prompts, loops, auto merge,
invite links, who to notify, who gets a used product's source) go by the real role even when such a request runs them,
or looking would cancel or revoke the user's work. It also sets aside what a portal admin may do around roles in that
suite.

## Names

Others see an account by display name only, never its email address, managers included. Commits credit accounts by
identifier, so deleting an account leaves nothing of it in the code's history, and notes and notices show the current
name. A name and the ring around its avatar take the color of the person's role in the product at hand, wherever they
show: Reporter green, Developer blue, Host violet, Manager orange, Owner red, plain for none. The portal's card on a
name says the role.

## Limits

Someone with no role makes 5 reports and 20 comments a day unless owners change or lift that, counted for the account
and for the IP address over the whole suite, except that a product with limits of its own counts by itself.

Whoever is below Developer in a suite, or has no role there, attaches at most 200 MB a day and 500 MB a week over all
suites, counted for the account and the address, whichever runs out first. Portal admins set both on Dev's module page.
A file has up to 100 MB. Admins have none of these limits. Deleting a file gives nothing back.

## Bans

A Manager can ban someone below them from a suite. The account loses its role and all access, invite links included,
what it has under way there stops, and what it wrote stays until moderated. A ban is a list of accounts and of
addresses, and the same permission checks refuse both, so that no way in has to remember to: a banned account
everything, and a banned address everything to whoever has no role there, public releases and download tokens
included, so that members sharing an address are not shut out.

Addresses are held only as the portal's keyed hashes. The ones each account used are noted as requests are let into a
suite, at most once an hour each, since a write makes every page read again, and kept a month; a banned one is kept
three, after which its ban lifts, since addresses change hands. This computer's own address is never noted. Managers
see banned accounts and, apart, how many addresses are banned with each and when each was last used, and lift any one
by itself. Unbanning gives no role back, and a portal admin who takes a suite over is unbanned from it.

## Finding suites

The Suites page lists **Tracked** suites or **All**: those one has a role in and those Public or Open or with such a
product. A visitor sees the latter, with no switch. A portal admin's All lists every suite; what opening one shows still
goes by roles and settings. Creating a suite, being added, accepting an invite and visiting it or anything in it track
it; Untrack holds until the next visit. Tracking grants nothing and changes no notices. Managers see who tracks a
suite, with its members.

## Notices

Only its Follow button makes someone follow a change, which takes a role. (Following is for changes, tracking for
suites.) Dev's kinds of the portal's notices are what needs one (work waiting, paused by another or failed, a Deploy
script to approve, an engine logged out), how what one started ended, failed suite backups, new reports for those who
triage, and activity on changes one reported, which followers get whatever they chose. Nobody banned is told anything,
and removing or banning someone takes the suite's notices back.

## Accounts

Deleting an account deletes what is its own: engines, agents, runner registrations and names, Help conversations,
memberships and follows, access tokens, its invite links and the prompts it never shared. With its content, its comments, prompts,
attachments, journal notes, quoted words and what AI conversations and summaries say of it go too, as do reports nobody else built on.
A change that was worked on, that others wrote in or that something depends on stays without those words, and an
engine conversation that held them is dropped, so the next turn is briefed from what is left. Deletions are noted,
beside the suite backups too, and done again to whatever is restored.

A disabled account keeps its name and roles but is offered in no list of people to pick. Its engines are not used,
and what it set to happen later is stopped. A suite with no owner who can log in is marked for portal admins.
