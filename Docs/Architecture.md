# Architecture

## One application with modules

The modules are many, small and written by one person in the same repository as the portal, so each being a process,
a web app, a release and a version of its own cost more than it gave. They are projects the portal references,
registered into its one application and released with it under its one version. One web app shows their pages and the
portal's. A module can still be disabled, and has its own data, settings and roles. What is given up: a crash takes
all of them down, and they trust each other completely.

## A subdomain for each module

The one application tells what a request is for by its host, and a module is at the root of its own. Path prefixes
(`/notes`) were rejected: every module can assume it owns its root, and the browser keeps them apart.

## Updates wait for a restart

.NET cannot be relied on to unload code: one stray reference keeps an old version in memory. So a new version
is only ever loaded by a new process. It is downloaded ahead, and one restart puts it in place. Enabling, disabling
and configuring a module need no restart, since none of them replaces loaded code.

## Requests wait during a restart

systemd holds the portal's ports and hands them to each new process, so what arrives in between waits a few
seconds instead of failing. Open WebSockets are cut.

## Workers are the exception

What has to survive a portal restart, or could take the portal down, cannot live inside it. A module brings
such work as a second program, which systemd runs and restarts on its own, and talks to it over a socket only
the portal's account can reach. It is still the same user and equally trusted.

## One account, trusted modules

The portal and every module are one process of one user. Modules come with the portal and are trusted, so the portal
does not defend itself or its data against them. Visitors are not trusted, so the portal decides who may reach a
module before handing it a request.

## A broken module is a broken portal

A module has no version of its own to go back to, so one that does not start fails the portal's start, and an update
with one is undone as a whole.

## One login for the whole domain

The session cookie is set for the domain, so that one login holds at every module's address with no redirects between
them. The price is that every subdomain receives it, anything else served on the domain included. Other subdomains
count as other sites: a change or WebSocket that uses the cookie needs the `Origin` of the very address it is sent
to, and the portal's own changes a header of the web app's too.

## Codes rather than links

Registering, resetting a password and changing an address mail a short code that is entered where it was asked for, so
what was on the page stays, and it works only in that browser.

## Local admin has its own port

Whoever is at the computer administers without logging in, which sets the portal up and recovers it. What is
in front of the portal also connects from the computer and controls the `Host` header, so neither tells local
from public. A second port that nothing is forwarded to does. It can do nothing an administrator account
cannot, and can be turned off.

## A web app and an API

The pages are one Blazor WebAssembly app in the executable, so that the portal and its modules are written the same
way and look alike through one shared component library. It only shows and asks: every rule is enforced by the API,
and the content security policy allows only the portal's own scripts and WebAssembly. Login, the account, notices,
messages and Admin are dialogs over the page rather than pages, so that they are had at every address without leaving
what one is doing.

## Updates by replacing one file

The portal is a single framework-dependent executable. An update is downloaded next to it, swapped in when
the old version stops, and started by systemd. A script run before each start puts the old file back when
the new one never reported that its modules were up. This is why the database schema only grows.

## Releases, no uploads

The portal is installed from the releases of its public GitHub repository, with the size and checksum checked,
so no token is kept. There is no way to upload a package, so what runs on the machine always has a source and a
version.
