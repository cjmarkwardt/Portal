# Portal

[![Release](https://img.shields.io/github/v/release/cjmarkwardt/Portal)](https://github.com/cjmarkwardt/Portal/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Build](https://github.com/cjmarkwardt/Portal/actions/workflows/build.yml/badge.svg)](https://github.com/cjmarkwardt/Portal/actions/workflows/build.yml)
![Coverage](.github/badges/badge_linecoverage.svg)

A self-hosted portal of web apps. Anyone can sign up and signs in once; the portal gives each of its modules its
own subdomain, controls who may do what with roles, keeps messages, storage and backups, and updates itself from
its releases. Its modules are ASP.NET Core apps built with the `Markwardt.Portal.Modules` library that are part of
the portal and run inside it. The first is **Dev**, where people collaborate on a suite of products: they discuss
work, have AI do it and release it.
Built on ASP.NET Core, SQLite and MailKit (see [third-party notices](THIRD-PARTY-NOTICES.txt)).

## Requirements

- Linux, x86-64, with systemd.
- The ASP.NET Core 10 runtime.
- A domain whose subdomains reach the machine, with HTTPS provided in front of the portal, such as by a
  Cloudflare Tunnel.

## Installing

Download `Markwardt.Portal` from the latest [Release](https://github.com/cjmarkwardt/Portal/releases)
and, as the account that is to run it:

```sh
chmod +x Markwardt.Portal
./Markwardt.Portal install --domain example.com
```

Then manage it at `http://localhost:5081` in a browser on that computer.

## Documentation

| File | Covers |
| --- | --- |
| [Docs/Api.md](Docs/Api.md) | The module side: writing one, its manifest and what the portal provides. |
| [Docs/Usage.md](Docs/Usage.md) | Installing, running and using the portal. |
| [Docs/Architecture.md](Docs/Architecture.md) | Why it is built the way it is. |
| [Docs/Project.md](Docs/Project.md) | Scripts, publishing and workflows. |
| [Docs/Components/](Docs/Components) | How the parts inside work. |
