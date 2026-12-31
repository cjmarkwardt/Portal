# Modules

`ModuleCatalog`, `ModuleFiles`, `ModuleLoader`, `ModuleHost`, `ModuleRequests` and `ModuleCheck` turn the module
projects the portal references into running web apps. The packing side is the module library's build targets.

## The catalog

The portal loads its modules' assemblies like any other of its own, and `ModuleCatalog` names them: a new module
needs a project reference in the portal and its assembly's name there. Tests replace the catalog with their
fixture modules.

## Packed files

What a module needs as files (static web files, its worker, the manifest and settings files) is embedded in its
assembly under `portal/` resource names, so that modules in one executable do not fight over file names. A
referenced WebAssembly project's files are its publish output, not build output; names that carry a content hash
also get the plain name, and the hashes and import map are taken out of its `index.html`. They are unpacked into
a folder for the portal's version and the assembly's build, so that a worker that outlives the portal keeps its
files.

## Hosting

The module's web app is built like any other, except that the portal registers its server and lifetime after
the module's own registrations, so it never listens or reacts to the process's signals. Starting has a time
limit. Stopping refuses new requests, signals the app's lifetime so that long requests can end, waits briefly
for the rest and disposes the web app.

A request is handed over as a new set of request features: the connection's are shared, while headers are
copied without what only the portal may say, and nothing the portal's own pipeline added, such as its
services, comes along. An exception out of the app becomes a `500` and a line in its log.

## Test-loading

`ModuleCheck` runs the portal executable that is queued to take over with `check <file>`, which builds each
enabled module without starting it, with a temporary data folder and stand-ins for the portal. The command, the
request file and the output line are spoken between different versions of the portal, so they only change
compatibly: a module the new version does not have is no problem, and the request may carry what earlier
portals send.

A test load cannot show what only happens on starting, which is why an update that does not start is still
undone.
