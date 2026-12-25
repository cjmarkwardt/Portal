# Accounts

`AccountService`, `SessionStore`, `TokenStore`, `LoginThrottle` and `AccessService`.

## Sessions

A signed-in browser is never asked for the password again, not after time away and not before changing apps
or updating the portal. A session ends only when somebody ends it: signing out (here or everywhere), changing
or resetting the password, disabling or deleting the user, or restoring an administrator on the machine. So
whoever holds an administrator's signed-in browser can install code on the machine.

Browsers drop a cookie after 400 days at most, so the portal gives its cookie again, at most daily, when it
is visited. A page opened on an app whose session is 30 days old goes by way of the portal, which renews both.
App sessions hang under a portal session and go with it. Only hashes of cookie values and link tokens are
stored.

## Local admin

`PortalSite` treats a request on the local port as an administrator with no user and no session, serving only
the home and admin pages. It refuses a `Host` other than a loopback name, which stops a website whose name
points at this computer, and any proxy header, which shows that something is forwarding to the port. Forms
carry no forgery token there; instead the browser's `Origin` must be the page's own.

## Limiting guesses

Failures count per account and address (5 in 15 minutes), per address (30) and per account (50). An address
that has signed in to an account before is not held by the account's limit, so strangers cannot lock the
owner out. IPv6 addresses count by their /64. Changing a password, which needs the current one, has its own
count per session.

## Password links

An invitation works for 7 days and a reset link for one hour. A new link replaces the one before.

## The last administrator

While local admin is off, nothing that would leave no administrator able to sign in is carried out:
disabling, deleting or removing the role. It can only be turned off when such an account exists.
