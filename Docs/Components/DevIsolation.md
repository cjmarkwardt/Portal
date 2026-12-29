# Dev's isolation

What the AI and remote actions run is code nobody has read, so on the server it all runs inside one virtual
machine, managed through Incus, with a rootless container for each change and for each run. A flaw in a container
then still leaves a machine boundary before the server and the portal.

- The machine's network reaches the internet but nothing of the server or its local networks.
- A change's container holds its copy, and the products it uses read-only.
- The AI's file tools work on the computer, so the copy is mounted there with `sshfs`, served from a container
  that holds only that folder and has no network. A link the AI makes can lead nowhere else.
- A run gets a fresh container, and secrets are given only to runs.
- Each container has a high memory ceiling, so that one that runs away fails by itself.
- A product's Setup script (from its `actions.json`) makes a container image, reused until the script changes.
  Downloaded packages are cached for each product.
- Each suite has a disk image in its folder, attached to the machine and formatted btrfs, so that copies share
  what they have not altered whatever the drive's own file system.

The same applies to the local engines of a runner, in a virtual machine of its own.

The worker checks what the computer lacks and sets it up itself with passwordless `sudo`, or else shows the
command to run once. It never changes a virtual machine it did not make.
