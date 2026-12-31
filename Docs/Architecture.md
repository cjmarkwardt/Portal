# Architecture

## Apps are modules inside the portal

The apps are many, small and written by one person, so each being a process with its own unit, socket and
proxy hop cost more than it gave. The portal loads each as a module into its own process. A module is still a
web app of its own, with its own services and dependencies, so they do not clash. What is given up: a crash
takes all of them down, and they trust each other completely. Path prefixes (`/notes`) were rejected for
subdomains: every app can then assume it owns its root, and the browser keeps apps apart.

## Modules are part of the portal

The modules are written by the same person in the same repository as the portal, so versions, releases and
compatibility of their own cost more than they gave. They are projects the portal references, released and
updated with it under its one version. A module can still be disabled, and keeps its own web app, services and
settings.

## Updates wait for a restart

.NET cannot be relied on to unload code: one stray reference keeps an old version in memory. So a new version
is only ever loaded by a new process. It is downloaded ahead and test-loads the modules in a process of its
own, and one restart puts it in place. Enabling, disabling and configuring a module need no restart, since none
of them replaces loaded code.

## Requests wait during a restart

systemd holds the portal's ports and hands them to each new process, so what arrives in between waits a few
seconds instead of failing. Open WebSockets are cut.

## Workers are the exception

What has to survive a portal restart, or could take the portal down, cannot live inside it. A module brings
such work as a second program, which systemd runs and restarts on its own, and talks to it over a socket only
the portal's account can reach. It is still the same user and equally trusted.

## One account, trusted apps

The portal and every app are one process of one user. Apps come with the portal and are trusted, so the portal
does not defend itself or its data against them. Visitors are not trusted, so the portal decides
who may reach an app before handing it a request.

## Crashes

A module that does not start stays off. An update is undone as a whole when the portal does not start, or a
module that ran before does not, since a module has no version of its own to go back to. An exception nothing
catches ends the process; the portal notes whose code it came through and, at the next start, disables a module
that keeps doing it. Native crashes, endless recursion and memory leaks cannot be traced to an app this way.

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

## A web app and an API

The portal's pages are a Blazor WebAssembly app in the executable, so that the portal and its modules are
written the same way and look alike through one shared component library. It only shows and asks: every rule
is enforced by the API, and the content security policy allows only the portal's own script and WebAssembly.
A change needs a header of the web app's own and an `Origin` that is the page's, which no other site can
send. The few pages that answer a browser directly, such as a module's host saying it is stopped, are plain
HTML built by an interpolated-string handler that encodes every value.

Desktop and phone get the same markup, laid out by style alone: below 48rem tables marked `stack` become labelled
rows, so each of their cells carries a `data-label`, and cards that sat in two columns are one. There is no sidebar,
no tab bar at the foot of a screen, and no bar at the top: the frame is an account icon in the page's top right
corner, at the end of its first row, whose menu is the way about, and each page has navigation of its own. The menu has
three parts: who is signed in, the places of the site one is in, then what is the same everywhere (the portal,
messages, the account, signing out).
Other modules are not listed: the portal is where they are chosen. A menu that is opened takes no room from what is
worked on, and leaves a page to show the links that fit it. The frame is the module library's, so it changes for every
module at once, and what a module gives it (its sections, the levels above, or without any places its own entry among
the modules) appears in that menu; its title and icon are not shown.

The corner is floated, so that a page's first row, whatever it is, ends before it. A page whose first row is a grid or
a column, which a float would narrow as a whole, places the corner outright and pads that row instead, as Dev does.

## Updates by replacing one file

The portal is a single framework-dependent executable. An update is downloaded next to it, swapped in when
the old version stops, and started by systemd. A script run before each start puts the old file back when
the new one never reported that its modules were up. This is why the database schema only grows.

## Releases, no uploads

The portal is installed from the releases of its public GitHub repository, with the size and checksum checked,
so no token is kept. There is no way to upload a package, so what runs on the machine always has a source and a
version.
