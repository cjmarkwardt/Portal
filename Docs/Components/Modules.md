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

## Large files

What is in front of the portal may refuse a large request (Cloudflare's free plan stops at 100 MB), so a file over
8 MB is sent in parts of that size: message files, Dev's attachments and what its runners send. The query adds an
identifier the sender chose, the part's offset and the file's size to the usual request, and each part but the last is
answered with how much has arrived. A part that does not start there is passed over and answered the same way, so
a send that breaks off goes on from the last part that arrived, also after a restart of the portal.

`IPartUploads`, in the module library, only puts the parts together, in a `parts` folder where the file will go, and
hands the whole file to the same code that takes one sent at once. Who may send it is checked with every part.
Unfinished files count against what the sender may still send, at most 50 of them, and one without a part for a day
is dropped when another upload comes. A smaller file is sent at once, as is any file from a page or runner that knows no parts.

## Test-loading

`ModuleCheck` runs the portal executable that is queued to take over with `check <file>`, which builds each
enabled module without starting it, with a temporary data folder and stand-ins for the portal. The command, the
request file and the output line are spoken between different versions of the portal, so they only change
compatibly: a module the new version does not have is no problem, and the request may carry what earlier
portals send.

A test load cannot show what only happens on starting, which is why an update that does not start is still
undone.
