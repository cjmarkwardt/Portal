# Modules

`ModuleFile`, `ModuleContext`, `ModuleLoader`, `ModuleHost`, `ModuleRequests` and `ModuleCheck` turn a
module's assembly into a running web app. The packing side is the module library's build targets.

## The file

The build targets embed everything under `portal/` resource names: assemblies and Linux native libraries,
static web files, the worker's published files, the manifest and settings files, and the protocol number.
A referenced WebAssembly project's files are its publish output, not build output; names that carry a content
hash also get the plain name, and the hashes and import map are taken out of its `index.html`. The portal reads the manifest and
references from the file's metadata without loading it, and unpacks it into a folder named after the file's
hash, so that a changed file never meets what was loaded from an older one.

## Loading

Each app and version has its own load context, kept until the process ends. The module library and the
assemblies of .NET and ASP.NET Core come from the portal, so that both sides mean the same types; everything
else comes from the module, including a newer version of a framework assembly than the portal has.

## Hosting

The module's web app is built like any other, except that the portal registers its server and lifetime after
the module's own registrations, so it never listens or reacts to the process's signals. Starting has a time
limit. Stopping refuses new requests, signals the app's lifetime so that long requests can end, waits briefly
for the rest and disposes the web app, not the loaded code.

A request is handed over as a new set of request features: the connection's are shared, while headers are
copied without what only the portal may say, and nothing the portal's own pipeline added, such as its
services, comes along. An exception out of the app becomes a `500` and a line in its log.

## Test-loading

`ModuleCheck` runs the portal executable that is going to run the modules (the queued one, during a portal
update) with `check <file>`, which loads and builds each module without starting it, with a temporary data
folder and stand-ins for the portal. The command, the request file and the output line are spoken between
different versions of the portal, so they only change compatibly.

A test load cannot show what only happens on starting, which is why an update that does not start is still
undone.
