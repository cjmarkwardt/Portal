# Usage

## Installing the portal

Run the portal under an account of its own. Modules run inside it, so they have what that account has.

```sh
sudo useradd --create-home --shell /bin/bash portal
sudo loginctl enable-linger portal
sudo machinectl shell portal@
```

`machinectl shell` (package `systemd-container`) gives a login with a working user systemd, which the
installer needs. In that shell, with the .NET 10 ASP.NET Core runtime installed on the machine:

```sh
curl -LO https://github.com/cjmarkwardt/Portal/releases/latest/download/Markwardt.Portal
chmod +x Markwardt.Portal
./Markwardt.Portal install --domain example.com
```

`install` copies the executable to `~/.local/opt/portal`, writes `~/.config/portal/config.json` and starts
`portal.service`, with `portal.socket` holding its ports so that requests wait while it restarts. It takes `--port` (5080), `--local-port` (5081), `--subdomain` (`portal`), `--config`,
`--install-folder`, `--unit-folder` and `--unit-name`.

The portal is at its subdomain, `https://portal.example.com` with the default, each module at a subdomain of its own,
and `https://example.com` redirects to the portal.

## Local admin

Open `http://localhost:5081` in a browser on the computer and choose **Admin** in the corner menu to manage the portal
without logging in. On a computer without a desktop, forward the port first:
`ssh -L 5081:localhost:5081 you@computer`.

To manage the portal from outside too, register at the portal's public address (so set up what is in front of
the portal first), then, under **Users** here, confirm that account and give it the Admin role. Administrators
can make other administrators.

While local admin is on, everything running on the computer that can reach the port is an administrator. Never
point a tunnel or proxy at it. Once an administrator account exists, **Settings** can turn it off.

A forgotten password is replaced by the link **Password Link** shows on the user, to pass on. With local admin off and
nobody able to log in, `~/.local/opt/portal/Markwardt.Portal admin you@example.com` creates an
administrator, or gives an existing account the role and a new password.

## Reaching it through a Cloudflare Tunnel

Add rules for the bare domain and a wildcard to the tunnel's config, after any rules for names that go elsewhere and
before the catch-all, and restart `cloudflared`.

```yaml
ingress:
  - hostname: other.example.com
    service: https://localhost:8443
  - hostname: example.com
    service: http://localhost:5080
  - hostname: "*.example.com"
    service: http://localhost:5080
  - service: http_status:404
```

Then, in the domain's DNS settings in the Cloudflare dashboard, add proxied `CNAME` records with the names `@` (the
bare domain, which the wildcard does not cover) and `*`, and the target `<tunnel id>.cfargotunnel.com`. A specific DNS
record wins over the wildcard.

## One login for the domain

One login holds at every address of the portal and its modules: its cookie is set for the whole domain, so the browser
also sends it to **every subdomain**, anything else you serve there included, such as `other.example.com` above. Serve
only what you would trust with your users' accounts on this domain.

## Using something else in front

The portal speaks plain HTTP on loopback and can sit behind any reverse proxy that provides HTTPS, keeps the
`Host` header and passes WebSockets. It has to allow requests of 25 MB, which nginx does not to begin with
(`client_max_body_size`): larger files are sent in parts, but a dictated recording goes at once. The config says how visitors reach it:

```json
{
  "domain": "example.com",
  "portalSubdomain": "portal",
  "port": 5080,
  "localPort": 5081,
  "scheme": "https",
  "publicPort": null,
  "clientIpHeader": "X-Real-IP"
}
```

`clientIpHeader` names the header carrying the visitor's address (`CF-Connecting-IP` by default), which
login limits depend on. The proxy must overwrite it, not pass on what the visitor sent.

Other keys: `dataFolder`, `unitFolder`, `updateRepository`, `gitHubApi` and `startTimeoutSeconds`.

Restart the portal after editing the config. After changing `port` or `localPort`, run `install` again, since
systemd holds the ports.

## Sending mail

The portal mails codes to finish registering, reset a password or change an address. Under **Settings**, in **Mail**,
enter any SMTP server and send a test message. The defaults are for Resend: server
`smtp.resend.com`, port `587`, `starttls`, user `resend`, and an API key as the password. Verify the sender's
domain with the provider (it gives the DNS records to add).

## Accounts

Anyone can **Register** with a name, an email address and a password, from the corner menu. **Registration** under
**Settings** says whether addresses are confirmed (**Confirm Email Addresses**, on to start with): the account then
logs in once the 6-digit code mailed to it is entered in the same browser, or once you **Confirm Email** on it under
**Users**, which is how it goes without mail. It also limits registration mail (**Limit Registration Mail**, 50 a day)
and accounts per IP address (**Limit Accounts Per IP Address**, 5 a day). A new account has no role, so it opens only
open modules.

Under **Users**, open someone to change their name, address or roles, confirm or verify them, make a password link,
remove their avatar, disable or delete them. The portal's roles are **Admin**, who can do everything, and **Verifier**,
who gives and removes the checkmark that says an account is who it says; modules bring roles of their own. While local
admin is off, the last administrator stays.

Under **Account**, users change their name, avatar, email address and password, add passkeys to log in without the
password, **Logout Everywhere**, **Download My Data** and **Delete Account**, with **Also Delete What I Wrote** to take
their words along. An administrator can delete an account for someone, either way. **Forgot Password?** on the login
form mails a code; administrators cannot reset by mail.

Modules can make invite links: whoever registers through one joins that module once confirmed.

## Messages and notices

**Messages**, in the account menu, sends text and files between accounts. People are picked by display name; a
conversation's buttons save a contact or block someone, and its recipient can report a message. Files go only to
someone who has written back or saved the sender, and expire after a week.

Under **Settings**, **Messages** sets the file limits (200 MB a day, 500 MB a week and 100 MB a file) and how many
new people an account can write to in a day (10). Administrators are not held by them. Reported messages appear
under **Users** until you **Settle** them, for 30 days at most.

**Notices**, in the account menu, lists what needs attention. **Notice Preferences** there chooses the kinds and turns
on **Push In This Browser**, which also announces new messages, until that browser logs out. On an iPhone, add the site
to the home screen first. Administrators are told of waiting accounts, reported messages, low storage and failed portal
backups, and of available updates if they turn that kind on.

## Privacy and Terms

Under **Settings**, **Privacy And Terms**, set the contact address that both pages show, and check the drafts,
which you can edit. They are not legal advice.

## Modules

The modules come with the portal and are part of it: there is nothing to install. Under **Modules**, open one to
**Enable** or **Disable** it, fill in its settings, read its log or change its subdomain. A disabled module is
closed and does nothing, and keeps its data.

Each module is reached at its own subdomain. Neither the cover page nor the account menu lists modules, so give people
the address or an invite link.

A subdomain is changed there alone, given the wildcard record and rule above. The portal checks that the new
address reaches it first. The old address keeps answering until another module is given it.

## Storage

Large data is kept in **Spaces**, folders on any drive, listed with their free room on the **Storage** tab.
**Default** is in the portal's data folder. **Add Space** takes a name and a folder; if the portal's account cannot
write there, it shows the commands to run. **Change** puts message files, portal backups, a module's large data, or
one item of it such as a suite, in a Space. While a Space has less than **Minimum Free GB** (5), it takes no uploads,
imports, new suites or releases. One that cannot be reached, such as a drive not mounted, makes what is in it
unavailable until it is back; if it is mounted at another path now, add that folder again. A Space can be removed
once nothing is assigned to it or kept in it.

Data that already exists moves only in maintenance. It is copied and checked before anything is removed, and a
move that fails leaves it where it was.

The portal backs itself up daily, keeping 7, once a portal admin gives its **Backups** a Space; choose another drive than the
data's. A backup holds accounts, settings, messages and what modules keep apart from their large data, not message
files or suites, and contains password hashes and the mail password. To go back to one, turn on maintenance and
use **Restore**, with the modules it holds enabled. The portal saves what it has first, then restarts. Accounts deleted since stay deleted.

## Maintenance

**Maintenance** under **Settings** lets only administrators log in and use the portal, shows everyone else your
message, and closes every module to everyone, you included. It lasts through restarts.

## Updating

The portal looks for releases every hour. **Update To** the newer version under **Settings** queues it, modules and
all; then press **Restart**, or **Cancel Update**. The portal is away for a few seconds; requests wait and WebSockets
reconnect if the module does that itself. Open pages offer **Reload** once the new version runs. A queued update also
applies on any other restart, such as a reboot.

The modules are part of the portal, so one that does not start keeps the portal from starting. An update after which it
does not start is undone as a whole, and **Settings** says why.

## Dev

**Dev** is a module of the portal, at its own subdomain. The server needs `git` 2.41 or newer and
`git-lfs` (`sudo apt install git git-lfs`), and Dev's start page says when they are missing. It runs nothing of a
product and needs no virtual machine.

The server runs no AI: it runs on engines that people define on their own computers. A developer registers a runner,
adds an engine on it (logged in to a subscription, given an API key, or pointed at a local model server) and makes an
agent from it on **Agents**. Runners are on **Runners**. A new suite can be given some of one's own agents, one of
them its default; later a Host adds them on the suite's page and shares them.

Developers and up can dictate instead of typing; the server turns speech into text itself.

A suite is stored in the portal's Spaces, which portal admins set under Storage. Suites are backed up once Suite
Backups have a Space there, and portal admins restore them with **Backups** on Dev's Suites page.

**Help**, in the `...` menu of any page inside a suite with an agent to answer, answers the questions of developers and
up about Dev.

A suite is at `/<suite>` and a product at `/<suite>/<product>`, by their **URL IDs**. One follows the name as you type
it, until you write your own or take a random one, and each product numbers its changes from 1. Change a URL ID under
the suite's or product's **Settings**; links using the old one then stop working.

A product's source can be cloned with git, read only: **Clone**, above its files, shows the address
(`<product address>.git`) and makes personal access tokens, which git takes as the password where the source is not open
to everyone. Whoever may see a product's source also reads its changes.

People install its runner from the **Local** entry on the **Runners** page, which shows the command for Linux and for Windows, on their own
computer. A runner that cannot reach Dev or update itself, such as one installed to talk to addresses outside `/_/`,
is installed again the same way. It runs a product's actions there and, on Linux, AI work of engines they define on it. A release checks,
builds and deploys on the runner of an engine in the suite's Release agent, and waits while none is online. The browser
may ask to let Dev reach programs on the local network, which that page needs. Engines need a computer with hardware
virtualization, Incus, `sshfs` and `git`: **Set Up Isolation** sets these up with passwordless `sudo`, or shows the
command to run once. Its virtual machine is there only while it has an engine.
`dotnet ~/.local/share/dev-runner/app/install/dev-runner.dll uninstall` removes the runner and that machine.

That leaves the machine's network and firewall rules. Remove them by hand:

```sh
incus network delete devbr0
incus network acl delete devbr0-isolated
```

and, where `ufw` is used, delete the rules naming `devbr0` that `sudo ufw show added` lists.

## When something is wrong

- A module's page shows its state and the end of its log (`~/.local/share/portal/apps/<id>/app.log`).
- A module's worker logs to `journalctl --user -u portal-worker-<id>`.
- A module that does not start keeps the portal from starting; the portal's log and the module's say why.
- The portal's log: `journalctl --user -u portal`.
- Stopping the portal takes both units, or the next request starts it again:
  `systemctl --user stop portal.socket portal.service`. Workers run on; disabling their modules first, or
  `systemctl --user stop 'portal-worker-*'`, stops them.
- The portal keeps everything in `~/.local/share/portal` (the database, keys and modules) and in the Spaces you
  add. Portal backups leave out keys, message files and large module data, so back up those folders too.
