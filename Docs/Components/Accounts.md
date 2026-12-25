# Accounts

`AccountService`, `SessionStore`, `TokenStore`, `LoginThrottle`, `Sudo` and `AccessService`.

## Sessions

A session ends after 14 days without use, which the server decides; browsers keep the cookie longer. App
sessions hang under a portal session, live as long as it does and go with it. Only hashes of cookie values
and link tokens are stored.

## Limiting guesses

Failures count per account and address (5 in 15 minutes), per address (30) and per account (50). An address
that has signed in to an account before is not held by the account's limit, so strangers cannot lock the
owner out. IPv6 addresses count by their /64. Confirming or changing a password has its own count per
session.

## Asking for the password again

Adding, updating and deleting apps and updating the portal need a password entered in the last 10 minutes,
which signing in counts as.

## Password links

An invitation works for 7 days and a reset link for one hour. A new link replaces the one before.

## The last administrator

Nothing that would leave no administrator able to sign in is carried out: disabling, deleting or removing
the role. The command on the machine can always restore one.
