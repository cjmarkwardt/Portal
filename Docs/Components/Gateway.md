# Gateway

`AppGateway`, `ForwardTransformer`, `PortalCookies`, `PublicPaths`, `AuthorizationCodes` and
`ConnectionRegistry` handle everything that arrives on an app's host.

## Signing in on an app

A visitor without an app session who asks for a page is redirected to `/authorize` on the portal, with a
random `state` also set as a cookie on the app's host. The portal issues a one-time code, valid for a minute,
and redirects to `/_portal/callback`, which requires the matching cookie before it creates the app session.
The cookie stops a link from signing someone in as somebody else. Requests that are not page loads get `401`.

## What is forwarded

`X-Portal-*`, `X-Forwarded-*` and `Forwarded` from the visitor are dropped and written anew, and the portal's
cookies are removed. An app's `Set-Cookie` loses any `Domain`, and may not use the portal's names.

## Other sites

An unsafe method or an upgrade with a foreign `Origin` is refused, which covers forms, scripts and WebSockets
of other sites, including other apps. On a public path it passes without an identity.

## Public paths

A path that the app might read differently (`..`, `//`, encoded slashes, backslashes) never counts as
public.

## Ending access

Forwarded requests are registered by user and portal session. Signing out, changing the password, disabling
a user or changing roles aborts them, which is what closes open WebSockets.
