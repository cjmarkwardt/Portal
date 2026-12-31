# API

Modules are written against the `Markwardt.Portal.Modules` and `Markwardt.Portal.Modules.Ui` projects and the
`portal-app.json` manifest. An app is a module: an ASP.NET Core web app in the portal's repository that the portal
runs inside itself. It treats the signed-in portal user as its own.

## Shape

A module has one class implementing `IPortalModule`, with a constructor without parameters: `Add` registers
its services and `Use` adds its middleware and endpoints. Its `Program` is only
`PortalModule.Run<TModule>(args)`, which runs it outside the portal.

Both get an ordinary `WebApplicationBuilder` and `WebApplication`, with these already set up: authentication
and authorization, data protection keys, settings, and an `IPortal` service for what only the portal can do
(user directory, invites, the app's own address, the data folder and the worker's socket).

What concerns the current request comes with the request: the `PortalUser` (also a minimal API parameter,
and `HttpContext.User`) and the `PortalIdentity`, which adds the addresses and the other apps the user may
open. What concerns the portal as a whole is asked of `IPortal`.

## Manifest

`portal-app.json` sits at the root of the project.

```json
{
  "id": "notes",
  "name": "Notes",
  "description": "Shared notes.",
  "publicPaths": ["/shared/*"],
  "open": false,
  "worker": null,
  "permissions": [{ "id": "edit", "name": "Edit notes", "description": "" }],
  "roles": [{ "id": "writer", "name": "Writer", "description": "", "permissions": ["edit"] }],
  "settings": [{ "id": "title", "name": "Title", "description": "", "default": "Notes", "secret": false }],
  "dataGroups": [{ "id": "files", "name": "Files", "isOptional": false }]
}
```

- `id` never changes: data, settings and role grants hang on it. Lowercase letters, digits and hyphens.
- `publicPaths` are exact paths, or prefixes ending in `/*`, that need no sign-in.
- `open` and `worker` are described below.
- `permissions` are what the app checks. `roles` are what administrators give users, each holding some of them.
  A module that is not open is opened by holders of one of its roles; one declaring none has a plain Access
  role.
- `settings` are filled in by an administrator and read as `Configuration["Settings:title"]`. Saving them
  restarts the module. A `secret` one is never shown again.
- `dataGroups` are its kinds of large data, described under Large data.

## Adding a module

A module is a project in `Apps/<Name>/` with the Web SDK that references the module library and imports
`Modules/build/Markwardt.Portal.Modules.targets`, which packs its static web files (also those of a referenced
Blazor WebAssembly project), its worker, `portal-app.json` and `appsettings.json` into its assembly. The portal
references the project, names its assembly in `ModuleCatalog`, and is released with it: a module has no version
or release of its own.

## Web app

A module's pages can be a Blazor WebAssembly project that the module references. `app.MapPortalClient()`
serves its files, and its `index.html` for every address nothing else answers, with a content security policy
that allows only the module's own scripts and WebAssembly. `index.html` loads
`_framework/blazor.webassembly.js` by that plain name: the policy allows no import map. Since the names stay
the same across versions, the files are sent as `private, no-cache`: the browser asks about them on every load,
and a proxy such as Cloudflare does not stretch that into hours.

`Markwardt.Portal.Modules.Ui` has the frame (`PortalShell`), dialogs, icons, tips and styles the portal itself
uses, `AccountAvatar` (an account's picture or initials) and `PersonLink` (a name that opens a card with the
checkmark, a message button and verifying; the module may pass a role label and a class for the name). They
take an account's identifier and ask the portal for the rest, under `/_portal/`.

The account menu also asks the portal who is looking, so a module passes only what it offers itself (`Menu`,
with counts) and `Unread` for the badge. Its parameters about the viewer stand in outside the portal.

## Open modules

`"open": true` is for a module that lets anyone in and decides itself what each may do. Every path reaches it,
with no user for a visitor. Any account that can sign in is given to it as a user, without a role being
needed for access; permissions still come from roles. A page opened by someone signed in to the portal
recognizes them by itself, and `/_portal/signin?return=/path` on the module's host signs a visitor in, which
is what `PortalHeader` links to.

## Invites

`IPortal.Invites` makes links that bring people to the module: how many may use one, until when, and the path
that whoever joins is sent to. Anyone can sign up, so a link needs no permission of its own to make accounts.
`List` says who joined by each, once confirmed. An invite grants no role, so for a module that is not open, an
administrator still gives one.

## Worker

A module can bring one program that runs as a process of its own, for what must not live inside the portal,
such as long jobs that outlast a portal restart. `"worker": "Notes.Worker.dll"` in the manifest names its
assembly, and `<PortalWorkerProject>Worker/Notes.Worker.csproj</PortalWorkerProject>` in the module's project
(which excludes that folder from its own files) packs it, published for Linux.

It is started and stopped with the module, and replaced when the portal's version changes. It serves HTTP on
the Unix socket named by `PORTAL_WORKER_SOCKET`, which the module reaches at `IPortal.WorkerSocket`, and
keeps its files in `PORTAL_WORKER_DATA`, inside the module's data folder. Under systemd it is a unit of its
own that keeps running while the portal restarts, so the two sides must stay compatible with each other's
previous version.

## Inside the portal

- Each app has its own services, configuration, middleware and copies of its packages, but shares the
  process: environment variables, the current directory, the thread pool and anything else the whole process
  has.
- The portal is the server. Addresses and server options the app sets have no effect.
- The environment is Production and the content root holds only what was packed. Write to
  `IPortal.DataFolder` and nowhere else.
- Disabling, enabling or changing settings builds a new web app from code that stays loaded, so static
  fields keep their values. Background work ends with the web app (hosted services,
  `IHostApplicationLifetime`), and so should long requests and whatever holds a file open, such as a database
  connection pool.
- An exception nothing catches, on a thread or in an `async void`, ends the whole portal.

## Requests

For each request the portal decides whether the visitor may pass, then hands it to the app with the
identity. The app checks permissions of its own with `RequirePermission`, `[Permission("edit")]` or
`user.Can("edit")`. Administrators pass all of them.

On a public path the user is `null` unless the visitor is signed in to this app and may open it.

## Permissions

Access to the app is checked by the portal; everything finer is the app's to check. A permission that a new
version adds to no role is only an administrator's.

## Users

`IPortal.Users.List` lists the active users: confirmed, able to sign in and not disabled. `Get` returns any
account there is, a disabled or unconfirmed one with `IsDisabled` or without roles, so that it can still be
shown by name. Store the `Id`, since the email address and name can change. Modules send no mail.

## Settled

A module registers an `IPortalModuleHooks` to be asked things by the portal. `Settled` is called once the running
version is staying: after an update, only when every module has started and it can no longer be undone.
`IPortal.IsSettled` tells the same. Until then, do not change or delete anything the previous version could not
work with. `SetDisabled` is called when an account is disabled or enabled; only running modules hear it, so
check `IsDisabled` before acting for an account later.

## Deleted accounts and Download My Data

`DeletionWarnings` says what deleting an account would leave behind. `DeleteAccount` removes what belonged to it,
and what it wrote when `withContent` is set. It is called again until it succeeds, and after a restore, so it must
be safe to repeat. `Export` writes what the module holds about an account into the account's download, and nothing
of anyone else's.

## Sign-ins

`IPortal.Sessions.IsSignedIn` tells whether the sign-in a request came with still stands. Ask it before sending
anything to a browser later, such as a push notification.

## Addresses

IP addresses are never stored or shown. `IPortal.Addresses.Hash` gives the keyed hash to count or ban one by, kept
no longer than that needs.

## Header

`PortalHeader`, a Blazor component or `PortalHeader.Render(context)` for plain HTML, adds the app switcher,
the account and signing out. On a phone it takes two rows, which needs the page to declare
`<meta name="viewport" content="width=device-width,initial-scale=1">`.

## Data

`IPortal.DataFolder` is the app's own folder. Updates never touch it, and disabling the module keeps it. The
portal does not convert it: a version that changes a format converts it itself, and keeps in mind that the portal
goes back to the previous version when the new one does not start. A portal backup holds only what `Backup`
writes into the module's folder of it, so write consistent copies there (a database through its backup API).
`Restore` takes them back during maintenance, after which the module is restarted.

## Large data

Data that can grow large goes in data groups, which portal admins assign to Spaces. `IPortal.Spaces.Folder` gives
the folder of a group, or of one item of it: ask each time it is needed, since it moves. It is `null` for an
optional group without a Space, and throws `PortalSpaceException` while the Space cannot be reached; never fall
back to another place. An item is a name that can be a folder's. Call `CheckRoom` before taking in much new data,
and show `Warning` where it matters. `Items` finds what is there in any Space, such as after a restore.

`DataItems` names what admins can assign one by one, with the groups that move together and, apart, the group of
its backups.

## Maintenance

`EnterMaintenance` is called on the running module: pause work and let go of files. The module is then restarted
with `IPortal.InMaintenance` true, its worker stopped and no requests reaching it. Start without background work
and write nothing until a later start says otherwise, but do start, since updates are still checked that way.

## Running outside the portal

In the Development environment (`dotnet run`, through `Properties/launchSettings.json`), a stand-in user is
signed in, data goes to `.portal-data/` and settings take their defaults.
Configuration changes the stand-in: `Portal:Dev:Email`, `Portal:Dev:Admin` (default `true`),
`Portal:Dev:Permissions` and `Portal:Dev:WorkerSocket`, the socket of a worker started by hand. In any other environment nobody is signed in, so a misplaced deployment grants
nothing.
