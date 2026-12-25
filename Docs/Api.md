# API

The public API is the `Markwardt.Portal.Sdk` package and the `portal-app.json` manifest. An app calls
`AddPortal` on its builder and `UsePortal` on the built app, and from then on treats the signed-in portal
user as its own.

## Shape

`AddPortal` connects the app: where it listens, authentication and authorization, settings, data
protection keys and an `IPortal` service for the things only the portal can do (user directory, mail, the
app's own address, the data folder). `UsePortal` adds the per-request work and the health check, so it goes
before the app's own middleware and endpoints.

What concerns the current request comes with the request: the `PortalUser` (also a minimal API parameter,
and `HttpContext.User`) and the `PortalIdentity`, which adds the addresses and the other apps the user may
open. What concerns the portal as a whole is asked of `IPortal`.

## Manifest

`portal-app.json` sits at the root of the released package.

```json
{
  "id": "notes",
  "name": "Notes",
  "description": "Shared notes.",
  "entry": "Notes.dll",
  "publicPaths": ["/shared/*"],
  "permissions": [{ "id": "edit", "name": "Edit notes", "description": "" }],
  "settings": [{ "id": "title", "name": "Title", "description": "", "default": "Notes", "secret": false }]
}
```

- `id` never changes: data, settings and role grants hang on it. Lowercase letters, digits and hyphens.
- `entry` is the assembly the portal runs with `dotnet`.
- `publicPaths` are exact paths, or prefixes ending in `/*`, that need no sign-in.
- `permissions` are what roles can grant. Every app also has `access`, without which a user cannot open it.
- `settings` are filled in by an administrator and read as `Configuration["Settings:title"]`. Saving them
  restarts the app. A `secret` one is never shown again.

## Flow

1. The portal starts the app with the socket to listen on, the socket and key to reach the portal, its data
   folder and its settings.
2. It waits for the health check, which reports the SDK version the app was built with.
3. For each request it decides whether the visitor may pass, then forwards it with the identity.
4. The app checks permissions of its own with `RequirePermission`, `[Permission("edit")]` or
   `user.Can("edit")`. Administrators pass all of them.

On a public path the user is `null` unless the visitor is signed in to this app and may open it.

## Permissions

Access to the app is checked by the portal; everything finer is the app's to check. A permission that a new
release adds is granted to nobody until an administrator ticks it, and one that a release removes is
forgotten.

## Users and mail

`IPortal.Users` lists the users who can sign in, or looks one up, with their roles and their permissions in
this app. Store the `Id`, since the email address can change. `IPortal.Mail` queues a message to any
address; the portal delivers it, retrying when the mail server is unreachable. The sender is set by the
portal (the app's name unless an administrator chose otherwise), and a reply-to is optional.

## Header

`PortalHeader`, a Blazor component or `PortalHeader.Render(context)` for plain HTML, adds the app switcher,
the account and signing out. On a phone it takes two rows, which needs the page to declare
`<meta name="viewport" content="width=device-width,initial-scale=1">`.

## Data

`IPortal.DataFolder` is the app's own folder. Updates never touch it, and deleting the app keeps it unless
the administrator asks otherwise. The portal does not back it up or convert it: a release that changes a
format converts it itself, and keeps in mind that the portal goes back to the previous release when the new
one does not start.

## Running outside the portal

In the Development environment (`dotnet run`), a stand-in user is signed in, mail is written to the log,
data goes to `.portal-data/` and settings take their defaults. Configuration changes the stand-in:
`Portal:Dev:Email`, `Portal:Dev:Admin` (default `true`) and `Portal:Dev:Permissions`. In any other
environment nobody is signed in, so a misplaced deployment grants nothing.
