# Dev's isolation

What the AI and remote actions run is code nobody has read, so it all runs inside a virtual machine, managed through
Incus, with a rootless container for each change and for each run: AI work in one on the runner of its engine, since
that is a person's own computer and others may prompt it, and remote actions and release builds in one on the server. A
flaw in a container then still leaves a machine boundary before the computer and, on the server, the portal.

- The machine's network reaches the internet but nothing of its computer or local networks.
- A change's container holds its copy, and the products it uses read-only.
- The AI's file tools work on the computer, so the copy is mounted there with `sshfs`, served from a container
  that holds only that folder and has no network. A link the AI makes can lead nowhere else.
- A run gets a fresh container, and secrets are given only to runs.
- Each container has a high memory ceiling, so that one that runs away fails by itself.
- A product's Setup script (from its `actions.json`) makes a container image from the line's merged files, which
  its changes share until a script changes; a change that alters it gets an image of its own. Images no longer used
  are removed.
- Downloaded packages are cached once for each product. Only runs of merged code add to the cache; a change reads it
  and keeps what it adds to itself, so no unmerged change alters what a merged build or a release uses.
- Each suite has a disk image in its folder, attached to the machine and formatted btrfs, so that copies share
  what they have not altered whatever the drive's own file system. Space freed inside it is given back to the drive.

When the machine's or a suite's disk is nearly full, idle caches and copies are removed first, the longest unused
first; a copy with edits not yet in a checkpoint stays.

The worker checks what the computer lacks and sets it up itself with passwordless `sudo`, or else shows the
command to run once. It never changes a virtual machine it did not make.
