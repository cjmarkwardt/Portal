# Portal

[![Release](https://img.shields.io/github/v/release/cjmarkwardt/Portal)](https://github.com/cjmarkwardt/Portal/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Build](https://github.com/cjmarkwardt/Portal/actions/workflows/build.yml/badge.svg)](https://github.com/cjmarkwardt/Portal/actions/workflows/build.yml)
![Coverage](.github/badges/badge_linecoverage.svg)

A self-hosted front door for your own web apps. It signs users in once, gives each app its own
subdomain, controls who may do what with roles, installs and updates apps from their GitHub releases,
and sends mail for them. Apps are ASP.NET Core apps built with the `Markwardt.Portal.Sdk` package.
Built on ASP.NET Core, YARP, SQLite and MailKit (see [third-party notices](THIRD-PARTY-NOTICES.txt)).

## Requirements

- Linux, x86-64, with systemd.
- The ASP.NET Core 10 runtime, which the portal and its apps share.
- A domain whose subdomains reach the machine, with HTTPS provided in front of the portal, such as by a
  Cloudflare Tunnel.

## Installing

Download `Markwardt.Portal` from the latest [Release](https://github.com/cjmarkwardt/Portal/releases)
and, as the account that is to run the portal and its apps:

```sh
chmod +x Markwardt.Portal
./Markwardt.Portal install --domain example.com
```

Then manage it at `http://localhost:5081` in a browser on that computer.

## Writing an app

```sh
dotnet new install ./Template
dotnet new portal-app -n Notes
```

```csharp
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddPortal();

WebApplication app = builder.Build();
app.UsePortal();
app.MapGet("/", (PortalUser user) => $"Hello, {user.Email}");
app.Run();
```

## Documentation

| File | Covers |
| --- | --- |
| [Docs/Api.md](Docs/Api.md) | The app side: manifest, SDK and how the portal and an app talk. |
| [Docs/Usage.md](Docs/Usage.md) | Installing and running the portal, and writing apps. |
| [Docs/Architecture.md](Docs/Architecture.md) | Why it is built the way it is. |
| [Docs/Project.md](Docs/Project.md) | Scripts, publishing and workflows. |
| [Docs/Components/](Docs/Components) | How the parts inside work. |
