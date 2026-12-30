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

## Local admin

Open `http://localhost:5081` in a browser on the computer to manage the portal without signing in. On a
computer without a desktop, forward the port first: `ssh -L 5081:localhost:5081 you@computer`.

To manage the portal from outside too, invite a user with the Admin role under **Users**. The link to choose
a password is at the portal's public address, so set up what is in front of the portal first. Administrators
can make other administrators.

While local admin is on, everything running on the computer that can reach the port is an administrator. Never
point a tunnel or proxy at it. Once an administrator account exists, **System** can turn it off.

A forgotten password is replaced by **Send Password Link** on the user's page. With local admin off and
nobody able to sign in, `~/.local/opt/portal/Markwardt.Portal admin you@example.com` creates an
administrator, or gives an existing account the role and a new password.

## Reaching it through a Cloudflare Tunnel

Add a wildcard rule to the tunnel's config, after any rules for names that go elsewhere and before the
catch-all, and restart `cloudflared`.

```yaml
ingress:
  - hostname: other.example.com
    service: https://localhost:8443
  - hostname: "*.example.com"
    service: http://localhost:5080
  - service: http_status:404
```

Then, in the domain's DNS settings in the Cloudflare dashboard, add a proxied `CNAME` record with the name
`*` and the target `<tunnel id>.cfargotunnel.com`. A specific DNS record wins over the wildcard. When an
module's subdomain does not arrive at the portal, the admin pages say so.

## Using something else in front

The portal speaks plain HTTP on loopback and can sit behind any reverse proxy that provides HTTPS, keeps the
`Host` header and passes WebSockets. The config says how visitors reach it:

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
sign-in limits depend on. The proxy must overwrite it, not pass on what the visitor sent.

Other keys: `dataFolder`, `unitFolder`, `updateRepository`, `gitHubApi` and `startTimeoutSeconds`.

Restart the portal after editing the config. After changing `port` or `localPort`, run `install` again, since
systemd holds the ports.

## Sending mail

Under **Mail**, enter any SMTP server and send a test message. The defaults are for Resend: server
`smtp.resend.com`, port `587`, `starttls`, user `resend`, and an API key as the password. Verify the sender's
domain with the provider (it gives the DNS records to add).

## Adding users and roles

Under **Users**, invite an email address. The user gets a link to choose a password, which the page also
shows for passing on by hand. Under **Roles**, tick what each role may do in each module. The Admin role can do
everything. While local admin is off, the last administrator cannot be removed.

Users can change their name and email address (the new one is confirmed by mail), delete their account, and
ask for a reset link from the sign-in page; administrators cannot reset by mail. **Verify** on a user's page
marks an account as known to be who it says, which modules can see; it goes when the user changes their name
or address.

## Letting people make accounts

- **Invite links**, under **Invites**: set how many accounts one makes, how many days it works and whether
  they need approval, and pass it on. Modules can make invite links of their own.
- **Open Sign-Up**, under **Users**, off by default and needing mail: anyone can make an account, confirming the
  address by mail. Accounts can be made to wait for approval, on the user's page.

Without mail, whoever follows an invite link chooses a password at once, and nothing confirms the address. New
accounts have no role, so they open only open modules until given one.

## Writing and adding a module

In a clone of the portal's repository:

```sh
dotnet new install ./Template
dotnet new portal-app -n Notes -o Apps/Notes --inRepo
dotnet sln Portal.slnx add Apps/Notes/Notes.csproj Apps/Notes/Client/Notes.Client.csproj
dotnet run --project Apps/Notes
```

The name becomes the module's permanent id in lowercase, so use letters, digits and hyphens. Every module under
`Apps/` is part of the next portal release.

In the portal, **Modules** lists under **Available** those of its version that are not installed: choose a
subdomain and press **Install**. **Uninstall**, on a module's page, removes it and its settings, keeping its
data unless **Delete Data Too** is ticked.

A module can also have a repository of its own: create it without `-o` and `--inRepo`, release it with
`dotnet run Scripts/Publish.cs`, which attaches `app.dll`, and enter the repository's URL and a subdomain under
**Add**. It builds only once the module library packages have been published.

**Add** also takes a release address, `https://<host>/api/releases/<suite>/<product>`, with a token if it
asks for one; the token can be replaced on the module's page.

If the portal's repository or a module's is private, first save a read-only GitHub token under **System**.

## Updating

The portal looks for releases every hour. **Update** under **System** queues a newer portal together with the
modules that came with it; a module from its own repository has its own **Update** button. Updating only
queues: queue as many as you like, then press **Restart** on the card that lists them, where each can also be
cancelled. The portal is away for a few seconds; requests wait and WebSockets reconnect if the module does that
itself. Queued updates also apply on any other restart, such as a reboot.

Modules are test-loaded as they are queued, and again with a new portal before restarting, where you can restart
anyway. A module that does not start goes back to its previous version while the other updates stay. A portal
that does not start goes back too, and module updates that need it are dropped.

## Dev

**Dev** is a module released with the portal: install it under **Modules**. The server needs `git` 2.41 or newer and
`git-lfs` (`sudo apt install git git-lfs`), and Dev's start page says when they are missing. It runs nothing of a
product and needs no virtual machine.

The server runs no AI: it runs on engines that people define on their own computers. A developer registers a runner,
adds an engine on it (signed in to a subscription, given an API key, or pointed at a local model server) and makes an
agent from it on **Agents**. A new suite can be given some of one's own agents, and the one that does its releases; later a Host adds them on the suite's
page and shares them.

Developers and up can dictate instead of typing; the server turns speech into text itself.

A suite is stored in a folder you choose, and a backup folder is optional. Both are folders of the server, chosen
in a dialog. Dev uses them as the portal's account, which is normally kept out of other accounts' home folders:
for a folder it may not use, the page shows commands to run on the server, which let the account in with access
lists (package `acl`, on a drive that supports them).

The account icon in the top right corner of every page leads to the portal, your account and signing out, and, below
those, to the places of where you are: **Suites** and **Agents** in Dev, **Admin** in the portal for an administrator.
Other modules are reached through the portal.

**Help**, in the `...` menu of any page inside a suite with an agent to answer, answers the questions of developers and
up about Dev.

A suite or product is found at its **URL ID**, such as `suites/orchard/products/harvest`. It follows the name as you
type it, until you write your own or take a random one, and each product numbers its changes from 1. Change a URL ID
under the suite's or product's **Settings**; links using the old one then stop working.

People install its runner from **This Computer** on the **Agents** page, which shows the command for Linux and for Windows, on their own
computer. It runs a product's actions there and, on Linux, AI work of engines they define on it. A release checks,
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
- A module that takes the portal down while starting, or three times within an hour, is turned off and says so.
  **Start** tries it again.
- The portal's log: `journalctl --user -u portal`.
- Stopping the portal takes both units, or the next request starts it again:
  `systemctl --user stop portal.socket portal.service`. Workers run on; stopping their modules first, or
  `systemctl --user stop 'portal-worker-*'`, stops them.
- Everything the portal keeps is in `~/.local/share/portal`: the database, keys and modules. Back up that folder.
