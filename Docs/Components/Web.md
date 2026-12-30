# Web app

`PortalSite`, the API classes in `App/src/Web`, `ClientFiles` and the Blazor app in `App/Client`.

## Files

The client project's published files are embedded in the portal's assembly, so the single executable serves
them with nothing beside it. They are served without asking who is there, and are the only thing that is.

## Admission

`PortalSite` sees every request on the portal's host and the local port first, and decides by path who may go
on: a few pages and API calls are open to visitors, `/api/admin` and `/admin` need an administrator, and a
change needs `X-Portal: 1` and the portal's own `Origin`. A page a visitor may not open redirects to sign-in;
an API call answers `401` or `403`.

## API

A change answers with a message to show and possibly a link to pass on or a page to go to. A refusal is a
`400` with the reason, which is how `PortalException` reaches the page.

## Pages

The account menu of the frame leads to the portal and the account, and for an administrator to administration, which is
one entry there: its pages have a row of tabs between themselves. A visitor on a sign-in page is offered no menu.
