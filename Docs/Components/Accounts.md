# Accounts

`AccountService`, `JoinService`, `Codes`, `CodeLimits`, `InviteService`, the stores beside them, `Passkeys`,
`LoginThrottle`, `SignUpPolicy`, `AccessService`, `AccountDeletion`, `DeletionList` and `DataExport`.

The portal handles everything about accounts; modules keep none of their own.

## Sessions

One login holds at the bare `www` address and every module's: the session cookie is set for the whole domain
(only for its own host where the domain has a single label, such as `localhost`). So the browser also sends it to
anything else served at a subdomain of the domain.

A logged-in browser is never asked for the password again, not after time away and not before changing modules
or updating the portal. A session ends only when somebody ends it: logging out (here or everywhere), changing
or resetting the password, or disabling or deleting the account. Ending one also cuts its open requests and
WebSockets. So whoever holds an administrator's logged-in browser can install code on the machine.

Browsers drop a cookie after 400 days at most, so the portal gives its cookie again, at most daily, at whatever
address it is visited. Only hashes of cookie values, link tokens and codes are stored.

## Local admin

`PortalSite` treats a request on the local port as an administrator with no user and no session, serving only
the cover page, the Admin dialog and their API; no module is there. It refuses a `Host` other than a loopback
name, which stops a website whose name points at this computer, and any proxy header, which shows that something
is forwarding to the port.

## Making accounts

Anyone registers, choosing the password, with no approval and no setting that turns registration off; a module's
invite link leads to the same form. Administrators add no accounts, and the portal has no invite links of its own:
the first administrator registers and is given the Admin role through local admin, or is made by the `admin`
command on the machine. A new account has no role, and logging in alone earns nothing that a module would not give
a stranger. Visitors write nothing: every report, in Dev too, comes from an account. Tests try every administration
request, and every Dev request, as a new account, so that a new one is refused until it is meant to be open.

Where addresses are confirmed (the standard, for a changed address too), an account is unconfirmed until the code
mailed to it is entered where it was made, or an administrator confirms it by hand, so that mail is not needed for
that. While mail is not set up, administrators get a notice and the mark on the **Users** tab counts the accounts
waiting. An unconfirmed account is deleted after two days, and registering again replaces it with a new one and
mails a new code, so that nothing it was given passes on. An unconfirmed account can do nothing that others would
see, and is in no list to pick people from.

Nothing then tells whether an address has an account: registration answers the same, hashes the password either
way, counts against the same limits and sends the owner of a taken address nothing. The name of such an attempt is
held for two days like a new account's, so that whether a name becomes taken tells nothing either. Logging in gives
one answer for a wrong password, a disabled and an unconfirmed account. Registration, a reset request and a change
of address answer no sooner than a fixed time, since what each writes and mails differs.

With confirmation off, an account logs in at once and is marked as unproven: nothing ever showed that the
address is its own. Registration then has to say that an address is taken. Changing the setting leaves existing
accounts alone, so turning it on locks out nobody already in.

Registrations are limited per day by IP address (5 accounts) and by mail sent (50), both of which can be turned
off. The mail limit keeps them from using up the mail server's allowance; past it, registration says to try later.

## Codes and the password link

Mail never carries a link. Finishing registration, resetting a forgotten password and moving to a new address
each mail a 6-digit code, entered in the dialog that asked for it. A code works for 10 minutes and 5 tries, and
only in the browser that asked, which holds a secret of its own for it in a cookie (a new address also only in the
same login). Asking for codes and trying them are limited per account and per address. Where nothing may be mailed,
such as for an unknown address, a code that nothing can match is stored, so that all else is the same.

The one link left is **Password Link**, which an administrator makes and passes on by hand; it works for a day.

A reset, by code or link, confirms the address and logs the account out everywhere. Where the address was not
confirmed or was unproven, it also removes the passkeys and has modules end what else acts for the account (Dev
removes its runners), so that whoever made an account with someone else's address keeps no way in. One that finishes
an unconfirmed account logs that browser in.
Administrators cannot reset by mail, a disabled account gets nothing, and nothing enables one. A change of address
warns the old one and answers the same when the new one is another account's.

## Passkeys

An account can add, name and remove passkeys, and log in with one in place of its password, which stays as the
fallback. ASP.NET Core's passkey handler checks them, without the rest of Identity. They belong to the configured
domain, not the portal's subdomain, so moving the portal keeps them, and they are accepted at the portal's address
and the modules' subdomains only. User verification and a discoverable credential are required. A challenge lives
five minutes in memory, is good once and is bound to its purpose, account and session.

Adding one asks who it is again, so that a borrowed browser cannot add a lasting way in. Whatever asks for the
password takes a passkey instead; the API checks it and hands `AccountService` a `Proof`.

## Names, avatars and checkmarks

An account has a display name, asked for at registration, which is how everyone else sees it: only administrators'
user pages show others its email address. A changed name shows everywhere at once, in modules too. Display names are
unique, compared in a compatibility form without letter case, and refused when they hold characters that show as
nothing. Uniqueness is checked in code, not by an index. An account without a name, or with one that an older
account also has, is asked to choose one.

An avatar is shown beside the display name everywhere, modules included; until one is uploaded, the initials are.
The browser cuts it square and makes it small; the server takes only a PNG, JPEG or WebP of 16 to 512
pixels and at most 200 KB, read from the file itself. Administrators can remove one.

A checkmark beside a display name says the account is who it claims to be, and shows everywhere. Administrators and
holders of Verifier give and remove it. It is given to the name that was looked at, is lost when the name or
address changes, and is apart from confirming the email address, which only an administrator can do by hand.

## Roles

The portal has Admin, which can do anything, and Verifier; everything else is a role a module declares, and there
are no custom roles. Administrators give users any number of them on the user's page. Losing a role withdraws the
notices it let the account get.

## Limiting guesses

Failed logins count per account and address (5 in 15 minutes), per address (30) and per account (50). An address
that has logged in to an account before is not held by the account's limit, so strangers cannot lock the
owner out. What takes the current password has its own count per session. An attempt is taken before it is
checked, so that many made at once cannot all pass.

## Invites

An invite link belongs to a module and grants no role; Dev uses them to bring people straight into a suite. It
opens the invite dialog at the module's address, where whoever has no account registers, and once confirmed goes on
to where the invite leads. A use is taken when the account is confirmed, not at registration, and one who
registered in time still joins after the link expired. Following a link again after joining by it works even when
its uses are gone.

## Disabling and the last administrator

Disabling logs out everywhere, ends the account's codes and links and tells the running modules
(`IPortalModuleHooks.SetDisabled`), which stop its work (Dev stops its engines' work and what it set to happen
later). Everything of it stays until it is enabled again. The account is still shown by its name, but is in no list
to pick people from. While local admin is off, nothing that would leave no administrator able to log in is carried
out: disabling, deleting or removing the role. It can only be turned off when such an account exists.

## Deleting an account

The account itself, or an administrator for it, chooses whether what it wrote goes too. Either way go the account
with its avatar, passkeys, sessions, notices, push subscriptions, contacts, blocks, upload records (with their
address hashes), unsent files and the mail to it, and in Dev its access tokens. What it wrote stays, shown as a
deleted user's, unless that choice is made; then its messages go for both sides. Reports keep their copies until
settled. Before deleting, the running modules say what it would leave behind
(`IPortalModuleHooks.DeletionWarnings`, such as Dev naming the suites left without an owner), and afterwards each
removes its own (`DeleteAccount`): Dev its engines, agents, runner registrations and Help conversations, and with
the choice its words. Address hashes under a ban stay until it lifts. A module that was disabled or failed then is
asked again when it starts and every hour.

Every deletion is listed in the database, and a copy of the list can be kept in a folder beside backups
(`DeletionList.KeepCopy`), written after each deletion and never shortened by an older database. Backups lose what
was deleted as they age out. A restore brings deleted accounts back, so whatever restores merges that copy into the
list and then has `AccountDeletion.Replay` delete them again, along with address hashes whose time is up.

## IP addresses

They serve against abuse alone, for limits and bans, and are stored only as keyed hashes that nobody is shown, each
no longer than what it is kept for needs (a week for a limit). An IPv6 address counts by its /64, the block one
connection commonly has, everywhere. Login guesses, codes, registration mail and new accounts are counted in memory
alone. The Privacy page says what is kept, why and for how long.

## Download My Data

A zip of the account's details, avatar, contacts, blocks, messages and their files, notices and which kinds it
gets, reports it made and records of mail to it (without bodies, which hold codes), plus `modules/<id>/`, written
by each running module's `IPortalModuleHooks.Export`. Nothing of others is in it but their display names and what
they sent the account, and no address hashes. It is sent as it is made, one at a time for each account. What the
database holds is collected first, so that a failure there is still answered as one; a later one cuts the download
off without the zip's end.

## Mail

The portal mails only what an account needs: the codes and the warning to the old address, plus an administrator's
test. Nothing is mailed to say that an account already exists: registering says to reset the password if nothing
arrives. Modules send none. A message's text is removed once sent, and records are kept for 30 days.

## Privacy and Terms

`/privacy` and `/terms` are public, linked from the cover page and the registration form. Their text is a draft in
`LegalDrafts` until an administrator saves another under **Settings**, with `{site}` standing for the domain, so an
unchanged draft follows later versions of the portal. The drafts name the site and no person, and the pages give a
contact address that administrators set, **Settings** warning while there is none. The Privacy draft describes what
the portal and its modules keep, send (display names and what people write to AI providers among it) and delete,
and changes with the code.
