# Project

Documentation for this repository's own tooling and workflow.

## Layout

- `App/` - the portal. `App/Client/` is its web app; the records it and the portal's API exchange are in
  `App/Client/src/Contracts/`, compiled into both. `App/build/Web.targets` embeds the web app in the portal.
- `Modules/` - `Markwardt.Portal.Modules`, the library modules are built with, including the build targets that
  pack a module's worker into its assembly.
- `Modules.Ui/` - `Markwardt.Portal.Modules.Ui`, the components and styles the web app and modules' pages share.
- `Apps/` - the portal's modules, one project each in `Apps/<Name>/`, which `App/` references. `Apps/Dev/` holds further
  projects beside its module: `Client/` (its pages), `Worker/`, `Runner/`, `Shared/` and `Protocol/` (the records
  of its web app, runner and worker) and `Tests/`.
- `Tests/` - unit and integration tests. `Tests/Fixture/` and `Tests/OpenFixture/` are modules only tests give
  the portal: one that does what a test asks, and fails on demand, and an open one with a worker.
- `Plans/Pending.md` - the one plan of pending changes, which are built together. It is deleted once they are built,
  and how they then work is described in `Docs/`.

The browser tests (`Tests/src/Integration/BrowserTests.cs`) run the web app over HTTPS in headless Chromium: one login
and passkeys across `www` and a module's address, and the refusal of another subdomain's requests. They need
Playwright's Chromium, installed once with `pwsh playwright.ps1 install --only-shell chromium` in the tests' build
output; the failure says how to do it without PowerShell.

Dev's tests are their own project, `Apps/Dev/Tests/`, and are run beside `Tests/`. `Apps/Dev/StandIn/` is what both
give a runner in place of the AI. The one test that needs virtual machines and a real AI only runs with `DEV_VM_TESTS=1`; it needs Incus and uses a Claude subscription.

## Scripts

`Scripts/` holds file-based C# apps (`dotnet run Scripts/<Name>.cs`, from the root).

- `Scripts/Publish.cs` - cuts a release (see Publishing below). A manual, human-only action.
- `Scripts/Run.cs` - runs a development portal at `http://www.portal.localhost:5080`, managed at
  `http://localhost:5081`, with its data in `Scripts/Support/Data/`; modules are at
  `http://<subdomain>.portal.localhost:5080`.

## Publishing

Run `Scripts/Publish.cs` locally to cut a release:

1. It prompts for the version to publish (e.g. `1.2.3`). The projects carry no `<Version>` of their own.
2. It creates the GitHub Release (and its underlying tag) for that version locally via `gh release create`.
3. It dispatches `build.yml` with the version. The workflow verifies the dispatcher has Admin permission,
   refuses to run from anything but `main`, publishes the portal, with its modules, as `Markwardt.Portal` and
   uploads it with the notices as release assets.
4. It waits for that run, rolling the release and tag back if it fails.

Installed portals offer the release once it is the latest one of the repository.

## Workflows

- `.github/workflows/build.yml` - builds, verifies formatting and runs the tests on every push and pull
  request to `main`; its `publish` job runs only on `workflow_dispatch`.
- `.github/workflows/codeql.yml` - CodeQL analysis on push and pull request to `main` and weekly.
