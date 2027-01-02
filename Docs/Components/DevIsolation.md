# Dev's isolation

What the AI and a release's scripts run is code nobody has read, so on a runner it all runs inside a virtual machine,
managed through Incus, since that is a person's own computer and others may prompt or release: a rootless container
for each change, and a fresh one for each script. It is per change rather than per suite, so that one change's AI cannot
reach the files of another, which some of its people may not see. A flaw in a container then still leaves a machine
boundary before the computer. The server runs nothing of a product and has no virtual machine, and actions people run by
hand on their own computer are not isolated.

- The machine's network reaches the internet but nothing of its computer or local networks.
- A change's container holds its copy, and the products it uses read-only, one checkout of a version serving every
  change that uses it.
- The AI's file tools work on the computer, so the copy is mounted there with `sshfs`, served from a container
  that holds only that folder and has no network. A link the AI makes can lead nowhere else. A side chat's has the
  copy read-only and is all it gets.
- Finding, searching and copying files would bring all of them over that mount, so Live AI's file program does it in the
  same container. It ships with the runner, which puts it into the machine once for each version, where the AI cannot
  write.
- What the AI passes between its file tools and its commands goes through a folder of the change's own outside the copy
  (`LIVEAI_TEMP`), which both containers hold. It is emptied before and after each run. It is mounted on the computer too,
  served from a third container without the copy, since emptying it from there follows the links in it.
- Secrets are given only to a release's Deploy script.
- Each container has a high memory ceiling, so that one that runs away fails by itself.
- A product's Setup script (from its `actions.json`) makes a container image from the line's merged files, which
  its changes share until a script changes; a change that alters it gets an image of its own. Images no longer used
  are removed.
- Downloaded packages are cached once for each product. Only scripts run on merged code add to the cache; a change
  reads it and keeps what it adds to itself, so no unmerged change alters what a merged build or a release uses.
- Deploy runs on the plain base image, with no Setup, in a folder holding only the release's files, and with a package
  cache of its own that no other script writes, so that nothing product code left behind reaches the secrets.
- Each suite of a runner has a disk image in its folder, attached to the machine and formatted btrfs, so that copies share
  what they have not altered whatever the drive's own file system. Space freed inside it is given back to the drive.

When the machine's or a suite's disk is nearly full, idle caches and copies are removed first, the longest unused
first; a copy with edits not yet in a checkpoint stays.

The worker checks what the computer lacks and sets it up itself with passwordless `sudo`, or else shows the
command to run once. It never changes a virtual machine it did not make.
