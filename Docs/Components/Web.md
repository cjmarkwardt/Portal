# Web app

`PortalSite`, the API classes in `App/src/Web`, `ClientFiles` and the Blazor app in `App/Client`.

## Files

The client project's published files are embedded in the portal's assembly, so the single executable serves
them with nothing beside it. They are served without asking who is there, and are the only thing that is.

## Admission

`PortalSite` sees every request on the portal's host and the local port first, and decides by path who may go
on: a few pages and API calls (sign-in, sign-up, Privacy and Terms) are open to visitors, `/api/admin` and `/admin` need an administrator, and a
change needs `X-Portal: 1` and the portal's own `Origin`. A page a visitor may not open redirects to sign-in;
an API call answers `401` or `403`. During maintenance only administrators get past the sign-in page: everyone
else, signed in or not, gets the maintenance page.

## API

A change answers with a message to show and possibly a link to pass on or a page to go to. A refusal is a
`400` with the reason, which is how `PortalException` reaches the page.

## Pages

The account menu of the frame leads to the portal, messages (above the account, with a count of unread ones) and
the account, and for an administrator to administration, which is one entry there. A visitor on a sign-in page is
offered no menu.

Administration has four tabs of equal width:

- **Modules**: every module, enabled or not; its page holds its subdomain, settings and log.
- **Users**: a list narrowed by typing, each user's roles, email confirmation and account, and reported messages.
  The tab counts what waits there.
- **Settings**: the portal's update, Maintenance, Sign-Up, Messages, Privacy And Terms, Mail with its recent
  deliveries, and Local Admin. The tab is marked when an update waits.
- **Storage**: Spaces, what is kept in each, and backups and restoring them.

The account page shows the avatar, display name, email address and roles, the name changed in place, and lists
passkeys. Changing the email address or password, adding a passkey and deleting the account each open a popup of
their own, so that the page has no password fields. Passkeys and cropping a picture are the only script of the web app's own
(`wwwroot/js/account.js`).
