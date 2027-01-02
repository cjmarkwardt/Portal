# Dev's missions

A mission makes changes on a line by itself: its planner picks what each does, and it keeps as many going as it was told
to. In the code and the database it is a cycle (`Cycles`, `CycleData`).

## Whose it is

A mission belongs to its line and to no person, so nothing of it ends with someone's role or account. What its changes
do is asked for by the mission: it is their reporter, by name also once it is removed, no person is credited for it, and
the AI is told that what a developer says outranks it. A developer who takes part in such a change is credited as on
any other.

It works as a suite job does: on shared agents, suite agents included, on engines of Hosts up to what each allows
others. With none named it uses the Missions default. An agent no longer shared is passed over, and a change already
given to it is paused until a developer resumes it or chooses another. Turning on Auto Merge takes the permission to merge; from then on it is a setting of the
mission, whoever changes another.

## The planner

The planner is a side chat of the line that every developer shares. It reads the line's newest files without altering
them, has the line's journals, and answers what it is told, knowing its picks. A message that nothing can answer yet is
kept and answered once something can.

What developers want reaches the picks as a brief, which a question without files keeps: it takes in what was said since
it was last written, later words overriding earlier ones. So a pick costs the same however long the chat is. Nobody sees
the brief. A pick waits until it has the latest messages. Comments of the discussion are for people, and the planner
sees one only when a developer quotes it, marked with its writer's role.

## Picking

It picks when fewer than At Once of its changes are working, fewer than Max Unmerged are unmerged, it has made fewer
than Max Changes and its interval has passed since it last picked. One question, asked with the line's files, gives a
title and a first prompt for each missing change, and the changes start straight away in Act. It is told the brief, its
latest 30 picks with what became of each, a summary of older ones, and the titles of the line's other open changes, with
reports not yet opened left out. It avoids only a task or feature already picked or under way: changes made at once may
alter the same code, as merging them takes care of that. None picked together may need another of them.

Live AI checks the shape of the answer. How many there is room for is counted again when it arrives, so settings or changes
altered meanwhile never let it go over. The changes, the record of the picks and the end of the question are saved as
one, and a question is only asked while none is open, so a restart makes no pick twice and loses none. A question lost
with its runner, or cut off by a limit, is asked again once something is available. One that fails or cannot be read is
tried again after a minute, then ever later, up to an hour, and the mission says why it waits. An empty answer means that
nothing is worth doing, which pauses it.

Every pick is kept, also once its change is compacted, cancelled or deleted, with the reason of a cancellation, so that
the planner does not propose it again. Settled ones before the latest 30 are folded into the summary along with the
brief.

## Where its changes count

| Status | Changes that are |
| --- | --- |
| Working | working, merging, or waiting for something to become available |
| Needs You | open, ready or complete |
| Stuck | paused otherwise, or failed |
| Merged | merged or released |

Cancelled changes count nowhere, and the first three are unmerged.

## States

- **Running**.
- **Waiting**: at Max Unmerged, or nothing can run the planner.
- **Paused**: by a developer, or nothing was worth doing. This gives up a question being asked and leaves its changes
  alone.
- **Stopped**: three of its changes failed, in their work or their merge, with none becoming ready or merged in between,
  which Hosts are told; or its line is retired or it has no shared agent, until that is put right. A developer's pause
  and a wait for something available are no failures. Resuming starts the count again.
- **Finished**: it has made its Max Changes.

## What is shown

Whoever sees the product's changes sees its missions. The planner, settings, pausing and removal are for developers, and
an engine's words about a failure for who sees the AI's work. A bar for each stands above the changes of its line,
product and suite, until it is finished and its changes are merged or cancelled; then it is behind a link. Its page
(`/<suite>/<product>/missions/<number>`) is laid out as a change's, with its changes, planner and discussion as panes or
tabs (`PanedView`), and its settings in Details. A card of one of its changes has a mark that leads there.

Missions of a restored suite are paused, since their changes that were being worked on are.

Removing a mission deletes its planner and discussion, and gives up what it was asking. Its changes stay.

## Cycles from before

A cycle that had a prompt and an owner is carried over once an update is confirmed (`CycleUpgrade`): its prompt becomes
the first message to the planner, agents that are not shared go, and its changes are its first picks. They keep the
person they were made for. One that had stopped, such as since its owner lost a permission, starts paused and without
Auto Merge.
