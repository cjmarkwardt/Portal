# Modules

`ModuleCatalog`, `ModuleHost`, `ModulePortal`, `ModuleFiles`, `ModuleLogs` and `ModuleMatcherPolicy` make the
module projects the portal references part of its one application.

## The catalog

The portal loads its modules' assemblies like any other of its own, and `ModuleCatalog` names them: a new module
needs a project reference in the portal and its assembly's name there. Tests replace the catalog with their
fixture modules.

## One application

Every module's services are registered in the portal's container and its endpoints in the portal's routing,
enabled or not. Each endpoint is marked with its module, and `ModuleMatcherPolicy` only matches it for a request
that `PortalSite` handed to that module, so modules may use the same paths. What a module gets as its own is
keyed by its id: `IPortal`, its hooks and its background work.

## Starting and stopping

Starting loads the module's settings, starts its hosted services and its worker, and only then does the module
take requests, all within a time limit. Stopping refuses new requests, cancels `IPortal.Stopping` so that long
requests can end, waits briefly for the rest and stops the hosted services. Saved settings apply without either.

## Worker files

A worker is embedded in its module's assembly under `portal/worker/` resource names, by the module library's
build targets, so that the portal stays one file. It is unpacked into a folder for the portal's version and the
assembly's build, so that a worker that outlives the portal keeps its files.

## Large files

What is in front of the portal may refuse a large request (Cloudflare's free plan stops at 100 MB), so a file over
8 MB is sent in parts of that size: message files, Dev's attachments and what its runners send. The query adds an
identifier the sender chose, the part's offset and the file's size to the usual request, and each part but the last is
answered with how much has arrived. A part that does not start there is passed over and answered the same way, so
a send that breaks off goes on from the last part that arrived, also after a restart of the portal.

`IPartUploads`, in the module library, only puts the parts together, in a `parts` folder where the file will go, and
hands over the whole file there, to be moved into place after the same checks as one sent at once. Who may send it is checked with every part.
Unfinished files count against what the sender may still send, at most 50 of them, and one without a part for a day
is dropped when another upload comes. A smaller file is sent at once, as is any file from a page or runner that knows no parts.
