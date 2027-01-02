# Dev's web app

`Client/` is a library of Blazor components that the portal's web app shows at Dev's address: the only client, with
desktop and mobile layouts. It sends requests as JSON to `_/api/rpc/<request>`, with the records of `Shared/` compiled into both sides. One request
waits for all that is open (`DevState`): each part of a page says what it watches (`LiveView`), and is read again only
when that changed. Every rule is enforced by the module.

## Getting around

The addresses of suites and what is in them all lead to one page (`Entity`), which asks the module what the address
names and shows that, at its readable address.

Navigation is the suite, its products, then a maintained product's lines. Dev is no level of its own: nothing stands
for it, and the suite is the top of a page's path, with the list of suites reached through the account menu. Each page's
own navigation is what fits it. Where the viewer is (suite, unless a single product suite, product, line of a
maintained product, change, each inside the one before) and what the page's menu offers are worked out from the address
alone (`Places`), apart from the page. Releases and runs are shown inside the level they belong to.

Agents and engines are a person's own, so they are beside the suites, not inside one. Suites, Agents (the personal
agents) and Runners are each a page of their own with an entry in the frame's account menu, wherever one is in Dev; a
visitor has only Suites. A page says what it shows (`OnScreen`), so that no notice is made of what is being looked at,
and one that needs a login asks for it (`LoginNeeded`).

A page inside a suite starts with the same head (`PageHead`): the way up, what it is with its state, and its actions.
On a suite, product or line the way up is a path, each part a link (`TitlePath`), from the suite down, so a suite's is
its name alone. Elsewhere it is an arrow to the level above. Only what is done next is a button there; the rest is in a
menu beside them (`More`). The way up is a component of its own, because the place changes before a page has read what
it shows, and the rest of the head must not render between. No tags say a product's kind or the viewer's role.

## Layout

Pages use the room there is, with as little dead space as the content allows: on a wide window suites are cards filling
each row, a notice is one line, and on a narrow one everything stacks in one column, edge to edge. Agents are tiles,
each with its providers and models under its name and its usage under those. Runners are bars of which one is open at a
time. Closed, each sums up across its width what it holds
or has used and what needs attention; open, its text engines, image engines and limits are side
by side. The runner of the computer one is at comes first, tagged Local, with its setup and install
command there, before there is one too. A runner is named after its computer until its owner renames it, and keeps the name
when it registers again. The local one's bar starts open, reading Not Set Up before there is a runner, and a closed
bar flags Logged Out, Key Missing, Models Missing or Setup Needed. Users are shown engines as text engines, beside image engines.

A window from 48rem wide has the room to show a suite, product or line at once, so their pages are full width, with
what belongs together side by side: a suite its products and changes; a maintained product its lines, changes and
releases; a line (which for a rolling product is the product's own page) its changes and past releases. A narrower one
shows them one at a time, chosen by tabs under the head: a suite's products or changes, a product's overview or
changes, a line's changes or releases. The rest, which is managed rather than watched, is on any window in a menu in
the page's corner (`SectionMenu`).

What that menu opens (members, agents, settings, journals, a line's uses, the files of a line, release or change, a run's output
and so on) is a large popup (`Panel`) over the page it was opened from, not a page of its own, so closing it loses no
place. It still has its own address (`?tab=` or `/files`), so links and the back button reach it. A screen whose edits
are saved together registers them with its panel, which then has the one Save button and asks before throwing unsaved
edits away. Other screens save each action as it is made. Releases and changes are things rather than screens, so they
stay pages. A narrow change view shows one section at a time, and its files are one of them rather than a popup,
offered once the change has altered a file, as before that they are only the line's; the address of the whole of them
shows the change until then.

A control has one place. What belongs to one line (its files, actions, zip and instructions) is on the line's page,
and lines are made and retired in the product's list, so no page repeats another's control, and an empty list has no
button of its own beside the one above it.

## Lists

The changes of a suite, product or line are had as a board or as a list of all of them, finished ones too, by a switch
beside the filters, which the browser remembers for each. Both are searched and filtered alike, except that a board's
columns are states: reports, open, in progress (paused and failed too), ready, complete (merging too) and unreleased. A
line, and so a rolling product, starts with its board, since that is what it is opened for; a suite and a maintained
product start with the list. Search and filters stay hidden until asked for beside the heading. The
module filters, once typing pauses, and gives the newest of each column or of the list with how many there are, more on
request. A maintained product's page has its newest changes alone.

A maintained product's list of lines has a switch of the same kind, between active and retired, the retired looking set
aside, and choosers elsewhere offer only active ones. Minor lines are listed under their major line, where one is added,
and a line or a whole major line is retired or restored. The major line's journal opens from there too
(`?tab=journal&major=`), as it has no page of its own.

## Changes

A change is worked on with its files, AI work and discussion, in that order, together, so a wide window shows them as
panes filling it, each scrolling on its own, with what is written next at the foot of its pane and separators to drag
between them, whose widths the browser keeps as shares of the window. Each pane can be collapsed to a bar, at least one
staying open, which the browser keeps too; what needs a collapsed one opens it. The files pane lists what was altered,
flat, or on request everything there is, as the tree, beside the diff or file chosen, whose diff is fetched as it is opened and again only
once that file changed: from the altered list a file opens as its diff, from
all of them as the file, and an altered one switches to the other. Word Wrap, on until turned off, is one choice for
every file and diff. A narrow window's files are a section that likewise opens on what was altered (`?tab=files`, its
diffs) and switches to the browser of all of them (`/files`). The AI's work opens on what was said last, the discussion
on the report. The change's facts are behind a button, as a further column where the window is wider still and sliding
over the panes otherwise; its labels also stand beside its state. A narrow window shows one section at a time, picked by
tabs (`?tab=`). Which of the two it is is asked of the browser (`MediaWatch`) rather than left to the style sheet, so
that only what is shown reads the files, and both conversations are the same components either way, so what is typed
survives a resize.

Side Chats is a second tab of the work pane (`?tab=chats&chat=`), marked while an answer is unread; the prompt being
written stays as it was when switching. An answer's icon button attaches it: it shows on the prompt box as a file
would, and as a count on the Work tab. A line's side chats are the same parts in a popup, opened from its menu, which
carries the mark; answers picked out there go along into the new change dialog.

Any comment, one on a changed line of a file too, can be made into a prompt. A change's Plan or Act switch and the one
button of its agent are in the box prompts are written in, where the next prompt is decided, also before an
agent is chosen; a prompt has no choice of its own. The button is violet, amber while the change waits on the agent and
plain while it has none of its own. It opens the agents there are to switch to, each with its models and usage, and,
for the agent's owner, Others Can Use My Changes. A button that sends a prompt or posts a comment has an arrow beside it
(`SplitButton`) with the box's other actions, so only the mode and agent stand apart from it. While the change is in
Plan the arrow also has Act, which in one request switches the change and sends the AI a prompt to implement the plan,
with what is written added. A switch between two things shows only the one that is on, and pressing it changes to the
other (`StateSwitch`).

## Files

The files of a line, release or change can be browsed, searched and previewed, and a zip of them downloaded, named by
the product's current name and the line, version or change. **Clone** there gives the product's git address and the
viewer's access tokens.

One browser shows files everywhere: a tree (`FileNavigator`, `FileTreeView`) whose folders are each read when opened,
beside the open file (`OpenFile`). A link or search hit opens the tree at its file, and the file and line are in the
address (`?file=&at=`), so they can be linked.

The change's browser also shows what its actions left beside its files on the computer one is at, which the page asks
of the runner there (Dev never receives them): in place in the tree, dimmed and marked **Local**, opened like any file,
and never among the changed files or in search. The page asks only where the browser already allows it the local network,
so that reading a change never prompts for it. The runner notes which change and checkpoint a folder last ran, so only
such a folder is shown, and the page says when it is from an older checkpoint; a folder belongs to the line, so what
earlier runs left can be among them unless the run started clean. The runner only reads, follows no link, and copies one
to the user's Downloads folder to download it, where what runs hand back goes too.

A file is shown as it reads (`FileView`): markdown with its mermaid diagrams and the pictures it takes from the same
files, pictures and SVGs as pictures. One that is also text has a Source / Preview switch and opens in Preview, unless
a line of it is asked for. Links in a markdown file to other files and folders open them in the browser, section links
go to their heading, and single line breaks are joined, as a document is written. Code is highlighted by its language
with highlight.js, kept with the module as the CSP allows only own script; a language it does not know is plain. A
picture from anywhere else stays a link, since loading it would tell its host who reads the page.

Every file can be downloaded, also one too large or not text to be shown. It is streamed from the worker
(`/_/api/file`), following a Git LFS pointer, as an attachment in a CSP sandbox, so that nothing a product holds runs
at the portal's address.

The git address opened in a browser is a read-only front page of the product (`Front`), reached otherwise only from the
product's menu: a picker of active lines and their releases, the clone command and zip of what is picked, its files
with the README open, and the line's releases with the downloads of the picked or newest one. The picks are in the
query, so a link opens the same view, and one to something retired or missing opens the starting view. Without the
source it has only the lines and releases.

## Creating

A new suite can start with some of its creator's agents, shared with it unless said otherwise, one of them
its New Changes agent; without any that may be used, its page says so to those who cannot add one, and there is no list of setup
steps. The popups that make something with many settings (a suite, a change, a report) lay them out in groups, keep
their buttons in reach while the fields scroll, and once something is written close only by their buttons. Ctrl+Enter
adds or reports.

## Home screen

Dev has a web app manifest, so it can be added to a home screen, which an iPhone needs before it allows push.
