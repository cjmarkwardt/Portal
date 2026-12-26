# API

The public API is the `Markwardt.Portal.Modules` package and the `portal-app.json` manifest. An app is a
module: an ASP.NET Core web app that the portal loads and runs inside itself. It treats the signed-in portal
user as its own.

## Shape

A module has one class implementing `IPortalModule`, with a constructor without parameters: `Add` registers
its services and `Use` adds its middleware and endpoints. Its `Program` is only
`PortalModule.Run<TModule>(args)`, which runs it outside the portal.

Both get an ordinary `WebApplicationBuilder` and `WebApplication`, with these already set up: authentication
and authorization, data protection keys, settings, and an `IPortal` service for what only the portal can do
(user directory, mail, the app's own address, the data folder).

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
  "permissions": [{ "id": "edit", "name": "Edit notes", "description": "" }],
  "settings": [{ "id": "title", "name": "Title", "description": "", "default": "Notes", "secret": false }]
}
```

- `id` never changes: data, settings and role grants hang on it. Lowercase letters, digits and hyphens.
- `publicPaths` are exact paths, or prefixes ending in `/*`, that need no sign-in.
- `permissions` are what roles can grant. Every app also has `access`, without which a user cannot open it.
- `settings` are filled in by an administrator and read as `Configuration["Settings:title"]`. Saving them
  restarts the app. A `secret` one is never shown again.

## Packaging

`dotnet publish` makes `app.dll`, the one file of a module: the app's assembly with its packages, their
native libraries for 64-bit Linux, its static web files, `portal-app.json` and `appsettings.json` packed into
it. `-p:PortalBundle=true` packs on a plain build too. .NET and ASP.NET Core are the portal's and are not
packed.

A module in the portal's repository, under `Apps/`, is released with the portal as `<id>.dll` and has its
version. One in a repository of its own has releases of its own with `app.dll`.

## Inside the portal

- Each app has its own services, configuration, middleware and copies of its packages, but shares the
  process: environment variables, the current directory, the thread pool and anything else the whole process
  has.
- The portal is the server. Addresses and server options the app sets have no effect.
- The environment is Production and the content root holds only what was packed. Write to
  `IPortal.DataFolder` and nowhere else.
- Stopping, restarting or changing settings builds a new web app from code that stays loaded, so static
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

## Versions

The portal supplies the module library to every app, so an app built with a newer library than the portal
needs a newer portal, and one built with an older library keeps working.

## Running outside the portal

In the Development environment (`dotnet run`, through `Properties/launchSettings.json`), a stand-in user is
signed in, mail is written to the log, data goes to `.portal-data/` and settings take their defaults.
Configuration changes the stand-in: `Portal:Dev:Email`, `Portal:Dev:Admin` (default `true`) and
`Portal:Dev:Permissions`. In any other environment nobody is signed in, so a misplaced deployment grants
nothing.
