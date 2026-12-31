# API

Modules are written against the `Markwardt.Portal.Modules` library, and their pages against
`Markwardt.Portal.Modules.Ui`. A module is a part of the portal's one application that answers at its own
subdomain and treats the logged-in portal user as its own.

## Shape

A module's assembly has exactly one class implementing `IPortalModule`, with a constructor without parameters:

- `Manifest` declares what the module is.
- `Add` registers its services in the portal's one container, whether the module is enabled or not.
- `Map` maps its endpoints, which answer only at the module's address. `/_portal/` there is the portal's.

The portal's middleware, configuration and lifetime are not the module's to change. What concerns the portal is
asked of `IPortal`, which each module gets as its own with `[FromKeyedServices("<id>")] IPortal`: users,
invites, notices, the data folder, Spaces, settings and the worker's socket.

What concerns the current request comes with the request: the `PortalUser` (also a minimal API parameter, and
`HttpContext.User`) and the `PortalIdentity`, which adds the addresses of the portal and the module.

Background work is registered as a keyed transient `IHostedService` under the module's id, so that it starts and
stops with the module, anew each time. `IPortalModuleHooks` is registered as a keyed singleton.

## Manifest

```csharp
public PortalManifest Manifest { get; } = new()
{
    Id = "notes",
    Name = "Notes",
    Description = "Shared notes.",
    PublicPaths = ["/shared/*"],
    Permissions = [new() { Id = "edit", Name = "Edit notes" }],
    Roles = [new() { Id = "writer", Name = "Writer", Permissions = ["edit"] }],
    Settings = [new() { Id = "title", Name = "Title", Default = "Notes" }],
    DataGroups = [new() { Id = "files", Name = "Files" }],
    NoticeKinds = [new() { Id = "shared", Name = "Shared With Me", StartsOn = true }],
};
```

- `Id` never changes: data, settings and role grants hang on it. Lowercase letters, digits and hyphens.
- `PublicPaths` are exact paths, or prefixes ending in `/*`, that need no login.
- `Permissions` are what the module checks. `Roles` are what administrators give users, each holding some of
  them. A module that is not open is opened by holders of one of its roles; one declaring none has a plain
  Access role. The permission id `access` is reserved.
- `Settings` are filled in by an administrator and read with `IPortal.Setting`. Saving them applies at once.
  A `Secret` one is never shown again.
- `DataGroups` are its kinds of large data, described under Large data.
- `NoticeKinds` are described under Notices.
- `LoopbackPorts` are ports on the visitor's own computer that the module's pages may call.
- `Open` and `Worker` are described below.

## Adding a module

A module is a library project in `Apps/<Name>/` that references the module library. The portal references the
project and names its assembly in `ModuleCatalog`; a module has no version or release of its own.

Its pages are a Razor class library that the portal's web app (`App/Client`) references and names in
`ModuleClient.Of`, with the layout, the not-found page and the services of those pages. The portal serves that
one web app at every address, showing the module's pages at the module's. A library's `wwwroot` files are
embedded by `App/App.csproj` under `client/_content/<assembly>/`.

`Markwardt.Portal.Modules.Ui` has the frame (`PortalShell`, with its account menu and dialogs), icons, tips and
styles, `AccountAvatar` (an account's picture or initials), `PersonLink` (a name that opens a card with the
checkmark, a message button and verifying), `LoginNeeded` (asks a visitor to log in), `OnScreen` (tells the
portal what a page shows, so that no notice is made of it) and `IPortalViewer` (who is looking). A module passes
`PortalShell` only what it offers itself: `Menu` with counts, and `Trail`.

## Open modules

`Open = true` is for a module that lets anyone in and decides itself what each may do. Every path reaches it,
with no user for a visitor. Any account that can log in is given to it as a user, without a role being needed
for access; permissions still come from roles.

## Requests

For each request the portal decides whether the visitor may pass, then hands it to the module with the
identity. The module checks permissions of its own with `RequirePermission`, `[Permission("edit")]` or
`user.Can("edit")`. Administrators pass all of them. A permission that a new version adds to no role is only an
administrator's.

On a public path the user is `null` unless the visitor is logged in and may open the module. A change or
WebSocket sent with a login from another address, another subdomain included, is refused, or on a public path
treated as a visitor's.

A page address that asks for a dialog (`?dialog=`), or that the visitor may not open, is answered by the web app
instead, and the module never sees it. An exception out of an endpoint becomes a `500` and a line in the
module's log. Everything is served under one content security policy that allows only the portal's own scripts
and WebAssembly.

## Users

`IPortal.Users.List` lists the active users: confirmed, able to log in and not disabled. `Get` returns any
account there is, a disabled or unconfirmed one with `IsDisabled` or without roles, so that it can still be
shown by name. Store the `Id`, since the email address and name can change. Modules send no mail.

## Invites

`IPortal.Invites` makes links that bring people to the module: how many may use one, until when, and the path
that whoever joins is sent to. Anyone can register, so a link needs no permission of its own to make accounts.
`List` says who joined by each, once confirmed. An invite grants no role, so for a module that is not open, an
administrator still gives one.

## Notices

A module declares its kinds in `NoticeKinds`, each with whether it starts on; every user chooses which they get.
`IPortal.Notices.Send` takes a `PortalNotice` and the users it is for:

- `Kind` is one of the declared kinds.
- `Thing` is what it is about. A user has one unread notice of a thing, which a newer one replaces.
- `Path` is where it leads, within the module's address and without a leading slash.
- `Scope` groups things, so that they can be withdrawn together.
- `Names` are the accounts it names; it goes when one of them is deleted.
- `IsAsked` sends it even to one who turned the kind off, for what they asked to follow.

None is made for a user who cannot open the module, or has the thing on screen. `Withdraw` takes back notices of
a thing or a scope once they no longer hold.

## Worker

A module can bring one program that runs as a process of its own, for what must not live inside the portal,
such as long jobs that outlast a portal restart. `Worker = "Notes.Worker.dll"` in the manifest names its
assembly. The module's project imports `Modules/build/Markwardt.Portal.Modules.targets` and sets
`<PortalWorkerProject>Worker/Notes.Worker.csproj</PortalWorkerProject>` (excluding that folder from its own
files), which packs the worker, published for Linux, into the module's assembly.

It is started and stopped with the module, and replaced when the portal's version changes. It serves HTTP on
the Unix socket named by `PORTAL_WORKER_SOCKET`, which the module reaches at `IPortal.WorkerSocket`, and
keeps its files in `PORTAL_WORKER_DATA`, inside the module's data folder. Under systemd it is a unit of its
own that keeps running while the portal restarts, so the two sides must stay compatible with each other's
previous version.

## Inside the portal

- Modules share the process, the container and the server. A module that does not start fails the portal's
  start, and an exception nothing catches, on a thread or in an `async void`, ends the whole portal.
- Write to `IPortal.DataFolder`, or to Spaces, and nowhere else.
- `IPortal.Stopping` is cancelled when the module is disabled, when maintenance begins or ends and when the
  portal stops. Background work, long requests and whatever holds a file open, such as a database connection
  pool, end with it.
- A log entry goes into the module's log when its category is in the module's namespace, or when it is written
  while the module starts, stops, answers a request or is asked something.

## Hooks and settling

A module registers an `IPortalModuleHooks` to be asked things by the portal. `Settled` is called once the running
version is staying: after an update, only when every module has started and it can no longer be undone.
`IPortal.IsSettled` tells the same. Until then, do not change or delete anything the previous version could not
work with. `SetDisabled` is called when an account is disabled or enabled; only running modules hear it, so
check `IsDisabled` before acting for an account later. `ForgetDevices` is called when an account may have been
made by someone without access to its address: end whatever else acts for it.

## Deleted accounts and Download My Data

`DeletionWarnings` says what deleting an account would leave behind. `DeleteAccount` removes what belonged to it,
and what it wrote when `withContent` is set. It is called again until it succeeds, and after a restore, so it must
be safe to repeat. `Export` writes what the module holds about an account into the account's download, and nothing
of anyone else's.

## Addresses

IP addresses are never stored or shown. `IPortal.Addresses.Hash` gives the keyed hash to count or ban one by, kept
no longer than that needs.

## Data

`IPortal.DataFolder` is the module's own folder. Updates never touch it, and disabling the module keeps it. The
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
and write nothing until a later start says otherwise.
