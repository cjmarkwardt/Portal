# Accounts

`AccountService`, `JoinService`, `InviteService`, the stores beside them, `Passkeys`, `LoginThrottle`,
`SignUpPolicy`, `AccessService`, `AccountDeletion`, `DeletionList` and `DataExport`.

The portal handles everything about accounts; modules keep none of their own.

## Sessions

A signed-in browser is never asked for the password again, not after time away and not before changing modules
or updating the portal. A session ends only when somebody ends it: signing out (here or everywhere), changing
or resetting the password, or disabling or deleting the account. So whoever holds an administrator's
signed-in browser can install code on the machine.

Browsers drop a cookie after 400 days at most, so the portal gives its cookie again, at most daily, when it
is visited. A page opened on a module whose session is 30 days old goes by way of the portal, which renews
both. Module sessions hang under a portal session and go with it. Only hashes of cookie values and link tokens
are stored.

## Local admin

`PortalSite` treats a request on the local port as an administrator with no user and no session, serving only
the home and admin pages and their API. It refuses a `Host` other than a loopback name, which stops a website
whose name points at this computer, and any proxy header, which shows that something is forwarding to the
port.

## Making accounts

Anyone signs up, choosing the password, with no approval and no setting that turns sign-up off; a module's invite
link leads to the same form. Administrators add no accounts, and the portal has no invite links of its own: the
first administrator signs up and is given the Admin role through local admin, or is made by the `admin` command on
the machine. A new account has no role, and signing in alone earns nothing that a module would not give a stranger.
Visitors write nothing: every report, in Dev too, comes from an account. Tests try every administration request,
and every Dev request, as a new account, so that a new one is refused until it is meant to be open.

Where addresses are confirmed (the standard, for a changed address too), an account is unconfirmed until its
mailed link is followed **with its password**, or an administrator confirms it by hand, so that mail is not needed
for that. The password keeps the owner of an address from completing an account someone else made with it. While
mail is not set up, the mark on the **Users** tab counts the accounts waiting for an administrator, since nothing
else tells of them. An unconfirmed account is deleted after two days, and signing up again replaces it with a new
one and mails a new link, so that nothing it was given passes on. An unconfirmed account can do nothing that others
would see, and is in no list to pick people from.

Nothing then tells whether an address has an account: sign-up answers the same, hashes the password either
way, counts against the same limits and sends the owner of a taken address nothing. The name of such a
sign-up is held for two days like a new account's, so that whether a name becomes taken tells nothing either.
Signing in gives one answer for a wrong password, a disabled and an unconfirmed account. Sign-up, a reset
request and a change of address answer no sooner than a fixed time, since what each writes and mails differs.

With confirmation off, an account signs in at once and is marked as unproven: nothing ever showed that the
address is its own. Sign-up then has to say that an address is taken. Changing the setting leaves existing accounts
alone, so turning it on locks out nobody already in.

Sign-ups are limited per day by IP address (5 accounts) and by mail sent (50), both of which can be turned off. The
mail limit keeps sign-ups from using up the mail server's allowance and stopping password links; past it, sign-up
says to try later.

## IP addresses

They serve against abuse alone, for limits and bans, and are stored only as keyed hashes that nobody is shown, each
no longer than what it is kept for needs (a week for a limit). An IPv6 address counts by its /64, the block one
connection commonly has, everywhere. Sign-in guesses, sign-up mail and new accounts are counted in memory alone.
The Privacy page says what is kept, why and for how long.

## Password links

| Link | Works for | Made by |
|---|---|---|
| Confirm account | 2 days | sign-up |
| Reset password | 1 hour | the sign-in page, not for administrators or disabled accounts |
| Password link | 1 day | an administrator, to pass on by hand |
| New address | 1 day | the account page, confirmed while signed in to that account |

Using either password link confirms the address and signs the account out everywhere. Where the address was
not confirmed or was unproven, it also removes the passkeys and has modules end what else acts for the
account (Dev removes its runners and push subscriptions), so that whoever made an account with someone
else's address keeps no way in. A disabled account gets no link, and no link enables one. A change of address
warns the old one and answers the same when the new one is another account's.

## Passkeys

An account can add, name and remove passkeys, and sign in with one in place of its password, which stays as the
fallback. ASP.NET Core's passkey handler checks them, without the rest of Identity. They belong to the configured
domain, not the portal's subdomain, so moving the portal keeps them, and only the portal's own origin is
accepted: a module's host shares the domain but cannot use them. User verification and a discoverable
credential are required. A challenge lives five minutes in memory, is good once and is bound to its purpose,
account and session.

Adding one asks who it is again, so that a borrowed browser cannot add a lasting way in. Whatever asks for the
password takes a passkey instead; the API checks it and hands `AccountService` a `Proof`.

## Names, avatars and checkmarks

An account has a display name, asked for at sign-up, which is how everyone else sees it: only administrators' user
pages show others its email address. A changed name shows everywhere at once, in modules too. Display names are
unique, compared in a compatibility form without letter case, and refused when they hold
characters that show as nothing. Uniqueness is checked in code, not by an index, which the previous version
of the portal on the same database would trip over. Of accounts that already share a name, the newer ones are
asked for another, as are accounts without one.

An avatar is shown beside the display name everywhere, modules included; until one is uploaded, the initials are.
The browser cuts it square and makes it small; the server takes only a PNG, JPEG or WebP of 16 to 512
pixels and at most 200 KB, read from the file itself. Administrators can remove one.

A checkmark beside a display name says the account is who it claims to be, and shows everywhere. Administrators and
holders of Verifier give and remove it. It is given to the name that was looked at, is lost when the name or
address changes, and is apart from confirming the email address, which only an administrator can do by hand.

## Roles

The portal has Admin, which can do anything, and Verifier; everything else is a role a module declares, and there
are no custom roles. Administrators give users any number of them on the user's page. Old custom roles and their
grants stay in the database: on upgrade a user gets the module roles whose permissions they all had, so that
nobody gains any. Accounts that waited for approval are let in only once the update is confirmed.

## Limiting guesses

Failures count per account and address (5 in 15 minutes), per address (30) and per account (50). An address
that has signed in to an account before is not held by the account's limit, so strangers cannot lock the
owner out. What takes the current password has its own count per session. An attempt is taken before it is
checked, so that many made at once cannot all pass.

## Invites

An invite link belongs to a module and grants no role; Dev uses them to bring people straight into a suite.
Whoever has no account signs up on the way, and where addresses are confirmed the mailed link leads on to where the
invite goes. A use is taken when the account is confirmed, not at
sign-up, and one who signed up in time still joins after the link expired. Following a link again after
joining by it works even when its uses are gone.

## Disabling and the last administrator

Disabling signs out everywhere, ends the account's links and tells the running modules
(`IPortalModuleHooks.SetDisabled`), which stop its work (Dev stops its engines' work and what it set to happen
later). Everything of it stays until it is enabled again. The account is still shown by its name, but is in no list
to pick people from. While local admin is off, nothing
that would leave no administrator able to sign in is carried out: disabling, deleting or removing the role. It
can only be turned off when such an account exists.

## Deleting an account

The account itself, or an administrator for it, chooses whether what it wrote goes too. Either way go the account
with its avatar, passkeys, sessions, push subscriptions, contacts, blocks, upload records (with their address
hashes), unsent files and the mail to it. What it wrote stays, shown as a deleted user's, unless that choice is
made; then its messages go for both sides. Reports keep their copies until settled. Before deleting, the running
modules say what it would leave behind (`IPortalModuleHooks.DeletionWarnings`, such as Dev naming the suites left
without an owner), and afterwards each removes its own (`DeleteAccount`): Dev its engines, agents, runner
registrations and Help conversations, and with the choice its words. Address hashes under a ban stay until it
lifts. A module that was disabled or failed then is asked again when it starts and every hour.

Every deletion is listed in the database, and a copy of the list can be kept in a folder beside backups
(`DeletionList.KeepCopy`), written after each deletion and never shortened by an older database. Backups lose what
was deleted as they age out. A restore brings deleted accounts back, so whatever restores merges that copy into the
list and then has `AccountDeletion.Replay` delete them again, along with address hashes whose time is up.

## Download My Data

A zip of the account's details, avatar, contacts, blocks, messages and their files, reports it made and records of
mail to it (without bodies, which hold links), plus `modules/<id>/`, written by each running module's
`IPortalModuleHooks.Export`. Nothing of others is in it but their display names and what they sent the account,
and no address hashes. It is built in a file that is unlinked at once, one at a time for each account.

## Mail

The portal mails only what an account needs: confirmation, password reset, a new address and the notice to the old
one, plus an administrator's test. Nothing is mailed to say that an account already exists: the sign-up answer says
to reset the password if nothing arrives. Modules send none, and mail they had queued before is never sent. Records
are kept for 30 days.

## Privacy and Terms

`/privacy` and `/terms` are public, linked from the home and sign-up pages. Their text is a draft in `LegalDrafts`
until an administrator saves another under **Settings**, with `{site}` standing for the domain, so an unchanged
draft follows later versions of the portal. The drafts name the site and no person, and the pages give a contact
address that administrators set, **Settings** warning while there is none. The Privacy draft describes what the
portal and its modules keep, send (display names and what people write to AI providers among it) and delete, and
changes with the code.
