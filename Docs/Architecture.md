# Architecture

## Apps are processes behind a proxy

Each app is its own process on a unix socket, and the portal forwards requests to it with YARP's forwarder.
Loading apps into the portal as plugins would share one process, so an update or crash of one would take all
of them down, and their dependencies would clash. Path prefixes (`/notes`) were rejected for subdomains:
every app can then assume it owns its root, and the browser keeps apps apart.

## systemd runs the apps

Apps are user units, so they go on while the portal restarts or updates, are restarted when they crash and
start with the machine. A child-process runner exists for development and tests, where apps end with the
portal.

## One account, trusted apps

The portal and every app run as one user. Apps are installed by an administrator and trusted, so the portal
does not defend its files against them: identity is a plain header, which is safe because only the portal
can open an app's socket. Per-app accounts and signed tokens would add setup and code for a threat that is
accepted.

## Each host has its own cookie

One cookie for the whole domain would hand the portal session to every app, and to anything else on the
domain. Instead the portal session stays on the portal's host and each app host gets its own session, made
by a short redirect through the portal. App sessions hang under the portal session, so signing out ends all
of them.

## Local admin has its own port

Whoever is at the computer administers without signing in, which sets the portal up and recovers it. What is
in front of the portal also connects from the computer and controls the `Host` header, so neither tells local
from public. A second port that nothing is forwarded to does. It can do nothing an administrator account
cannot, and can be turned off.

## Server-rendered pages without script

The portal's pages are plain HTML forms, built by an interpolated-string handler that encodes every value.
There is no front-end build and the content security policy can forbid script.

Desktop and phone get the same markup, laid out by style alone. From 48rem wide the menu is a sidebar and
cards sit in two columns where there is room; below that the menu is a tab bar at the bottom, and tables
marked `stack` become labelled rows, so each of their cells carries a `data-label`.

## Updates by replacing one file

The portal is a single framework-dependent executable. An update is downloaded next to it, swapped in after
the old version stops, and started by systemd. A script run before each start puts the old file back when
the new one never reported that it was up. This is why the database schema only grows.

## Releases from GitHub, no uploads

Apps and the portal are installed from GitHub releases, with the size and checksum checked. There is no way
to upload a package, so what runs on the machine always has a source and a version.
