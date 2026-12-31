# Notices

`Notices`, `NoticeStore`, `NoticeKinds`, `AdminNotices`, `Screens`, `PushService`, `PushSender` and
`PushDelivery` in `App/src/Notices`, served by `NoticeApi` to the Notices dialog. Modules send theirs through
`IPortal.Notices`.

The portal keeps one list of notices per account, with one set of preferences and one push subscription per
browser, so that modules need none of their own.

## Kinds

Every notice has a kind, which each account turns on or off. The portal's are for administrators: waiting
accounts, reported messages, low storage and portal backup failures (on to start with) and available updates
(off). A module declares its own in its manifest. Only the kinds of what the account can open are offered. A kind
that is off makes no notice at all, except where the account asked to follow the thing (`IsAsked`).

## One per thing

A notice is about a thing, and leads to a path at its module's address. An account has at most one unread notice
of a thing, which a newer one replaces, and keeps at most 100. Nothing is made for what one of the account's tabs
currently shows (a page reports what it shows, which holds for 45 seconds unless renewed), and looking at a thing
marks its notices read.

## Withdrawing

A notice that no longer holds is taken back: a waiting account's on confirming it, a report's on settling it,
those naming a deleted account, and those a lost role let the account get. The administrators' standing ones
(update, backup, storage) are checked hourly and on **Check For Updates**: they are not repeated while what they
say is unchanged, and go once it is over.

## Push

A notice, and a new message, is also sent as browser push, unless the thing is on screen. The portal signs its own
VAPID pushes with a key it makes on first use, so no service account is needed. A browser subscribes in **Notice
Preferences**, apart at each address, since browsers allow push per address; a login gets each push once,
preferably at the address it leads to. The subscription belongs to the session: logging out, everywhere or by a
new password, ends it. A message's push names the sender, not what was written.

The push service is chosen by the browser, so pushes go only over HTTPS to addresses on the public internet,
without proxy or redirects, which keeps a made-up subscription from making the portal call into its own network.
Sending is queued, so that a slow push service never holds up what caused it.
