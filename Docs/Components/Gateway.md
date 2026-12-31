# Gateway

`AppGateway`, `PortalCookies`, `PublicPaths`, `AuthorizationCodes` and `ConnectionRegistry` handle everything
that arrives on an app's host.

During maintenance every request on an app's host, an administrator's too, gets the maintenance page with `503`.

## Signing in on an app

A visitor without an app session who asks for a page is redirected to `/authorize` on the portal, with a
random `state` also set as a cookie on the app's host. The portal issues a one-time code, valid for a minute,
and redirects to `/_portal/callback`, which requires the matching cookie before it creates the app session.
The cookie stops a link from signing someone in as somebody else. Requests that are not page loads get `401`.

## Open modules

Every path is public. A page load with no app session goes to `/authorize?silent=1`, which answers a browser
the portal does not know without asking it to sign in; a cookie then keeps it from being asked again for a
minute, and when cookies are refused the address says so instead, so that it cannot loop.
`/_portal/signin` drops that cookie and signs in.

## What an app gets

`X-Portal-*`, `X-Forwarded-*` and `Forwarded` from the visitor and the portal's cookies are removed. Who is
signed in travels beside the request, not in it, so a visitor cannot claim it; with it goes an opaque
identifier of the sign-in, which a module can later ask about. An app's `Set-Cookie` loses any
`Domain`, and may not use the portal's names.

## The reserved path

`/_portal/` on a module's host is the portal's, never the module's. Besides signing in, `ReservedApi` answers
there and on the portal's host: who is looking (`me`), avatars (`avatar/{id}`), people by identifier
(`people`, never an email address) and the checkmark (`people/{id}/verify`). So the shared components work in
every module without code of its own. The viewer is whoever the host's own cookie says. A change needs
`X-Portal: 1` and the host's own `Origin`, and responses may not be embedded by other origins.

## Other sites

An unsafe method or an upgrade with a foreign `Origin` is refused, which covers forms, scripts and WebSockets
of other sites, including other apps. On a public path it passes without an identity.

## Public paths

A path that the app might read differently (`..`, `//`, encoded slashes, backslashes) never counts as
public.

## Ending access

Requests handed to apps are registered by user and portal session. Signing out, changing the password,
disabling a user or changing roles aborts them, which is what closes open WebSockets.
