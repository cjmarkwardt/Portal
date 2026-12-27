# Project

Documentation for this repository's own tooling and workflow.

## Layout

- `App/` - the portal. `App/Client/` is its web app; the records it and the portal's API exchange are in
  `App/Client/src/Contracts/`, compiled into both.
- `Modules/` - `Markwardt.Portal.Modules`, the library apps are built with, including the build targets that
  pack an app into one file.
- `Modules.Ui/` - `Markwardt.Portal.Modules.Ui`, the components and styles the portal and modules share.
- `Apps/` - the modules released with the portal, one project each in `Apps/<Name>/`. `Apps/Dev/` holds further
  projects beside its module: `Client/` (web app), `Worker/`, `Runner/`, `Shared/` and `Protocol/` (the records
  of its web app, runner and worker) and `Tests/`.
- `Sample/` - an app using the library's features, also run by the integration tests.
- `Template/` - the `dotnet new portal-app` template.
- `Tests/` - unit and integration tests. `Tests/Fixture/` is a module that fails on demand,
  `Tests/OpenFixture/` an open module with a worker.
- `Plans/` - designs and progress of large features that are not released yet, kept apart from the documentation of
  what exists.

Dev's tests are their own project, `Apps/Dev/Tests/`, and are run beside `Tests/`. The one that needs virtual
machines and a real AI only runs with `DEV_VM_TESTS=1`; it needs Incus and uses a Claude subscription.

## Scripts

`Scripts/` holds file-based C# apps (`dotnet run Scripts/<Name>.cs`, from the root).

- `Scripts/Publish.cs` - cuts a release (see Publishing below). A manual, human-only action.
- `Scripts/Run.cs` - runs a development portal at `http://portal.localhost:5080`, managed at
  `http://localhost:5081`, with its data in `Scripts/Support/Data/`; apps are at
  `http://<subdomain>.localhost:5080`.

## Publishing

Run `Scripts/Publish.cs` locally to cut a release:

1. It prompts for the version to publish (e.g. `1.2.3`). The projects carry no `<Version>` of their own.
2. It creates the GitHub Release (and its underlying tag) for that version locally via `gh release create`.
3. It dispatches `build.yml` with the version. The workflow verifies the dispatcher has Admin permission,
   refuses to run from anything but `main`, publishes the portal as `Markwardt.Portal` and each module under
   `Apps/` as `<id>.dll`, labelled with its name, and uploads them with the notices as release assets.
4. It waits for that run, rolling the release and tag back if it fails.

Installed portals offer the release once it is the latest one of the repository. `Sample/` is not released.

The module libraries are published only while the repository variable `PUBLISH_LIBRARY` is `true`: the
workflow then packs both, pushes the packages to GitHub Packages and nuget.org, and adds them to the release. The nuget.org
push needs a Trusted Publishing policy for this repository and `build.yml`, and a `NUGET_USER` secret.

The template makes a module for `Apps/` with `--inRepo`. Without it, the module refers to a published version
of the libraries (`Template/PortalApp.csproj` and `Template/Client/`); raise it when new modules should start
from a newer one. A module
built with it needs a portal of at least that version.

## Workflows

- `.github/workflows/build.yml` - builds, verifies formatting and runs the tests on every push and pull
  request to `main`; its `publish` job runs only on `workflow_dispatch`.
- `.github/workflows/codeql.yml` - CodeQL analysis on push and pull request to `main` and weekly.
