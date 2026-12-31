# Web app

`PortalSite`, the API classes in `App/src/Web`, `ClientFiles` and the Blazor app in `App/Client`.

## Files

The published files of the client project, and those of the component libraries it references, are embedded in the
portal's assembly, so the single executable serves them with nothing beside it. They are served at every address
without asking who is there.

## Addresses

`PortalSite` sees every request first and decides by host what it is for:

| Host | Serves |
|---|---|
| the portal's subdomain (`www`) | the cover page, `/privacy` and `/terms` |
| a module's subdomain, or one it had before | that module |
| the bare domain | a permanent redirect to the same path and query at the portal's |
| any other subdomain | a page saying there is nothing there |
| the local port, whatever the host | the cover page and Admin |

The portal's own API is under `/_portal/` at every address. A change there needs `X-Portal: 1` and the `Origin` of
the address it is sent to, also without a login. Visitors get only what it takes to log in, register and see who
someone is; `/_portal/admin` needs an administrator. A refusal is a status with the reason.

On a module's address everything else is the module's. The portal decides who passes (a module that is not open
takes holders of its roles, except on its public paths), and refuses a change or WebSocket sent with a login from
another address. A page address that the visitor may not open, or that asks for a dialog, is answered with the
portal's web app, which asks for a login or says there is no access.

During maintenance only administrators can use the portal's API, apart from logging in and out, and every module is
closed to all.

One content security policy covers everything: only the portal's own scripts and WebAssembly, requests to its own
address (and to the loopback ports modules declare), and no framing.

## One app

The web app asks `_portal/boot` which address it is at. At a module's it routes to the pages of that module's
library (`ModuleClient`) under the module's layout; elsewhere to its own. After an update it offers **Reload**,
found by polling `_portal/ping`, and never reloads by itself.

The frame of every page is an account icon in the top right corner, with no bar, sidebar or tabs. Its menu has who
is logged in, the places of the module one is in, then Notices and Messages (with unread counts), Account, Admin and
Logout; a visitor gets Login and Register. Modules are not listed, neither there nor on the cover page: each is
reached at its own address. The frame is the module library's (`PortalShell`), so it changes for every module at
once.

The corner is floated, so that a page's first row, whatever it is, ends before it. A page whose first row is a grid or
a column, which a float would narrow as a whole, places the corner outright and pads that row instead, as Dev does.

Desktop and phone get the same markup, laid out by style alone: below 48rem tables marked `stack` become labelled
rows, so each of their cells carries a `data-label`, and cards that sat in two columns are one.

## Dialogs

Login, registration, a forgotten password, the password link, invites, the account, notices, messages and Admin are
not pages but large popups over whatever page is open, chosen by the `dialog` query key (`?dialog=login`), so every
address has them and links can lead to them. Going back closes one. Those that need a login show Login first.
Further keys say where in it: `to` (a conversation), `at` (a place in Admin), `step` (entering a code), `code` and
`token`.

Admin has four tabs: **Modules** (each one's subdomain, settings and log), **Users** (with reported messages;
marked with what waits), **Settings** (marked when an update waits) and **Storage** (marked when something is wrong).

## Cover page

`/` on the portal's address is a fixed page with the domain's name, links to Privacy and Terms, and the maintenance
notice. The few pages the portal answers a browser with directly, such as a module's saying it is disabled, are
plain HTML built by an interpolated-string handler that encodes every value.
