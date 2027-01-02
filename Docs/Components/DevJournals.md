# Dev's journals

A journal holds notes about the code that developers and agents keep for whoever works there next: what would have saved
time and the files do not show. A note says what it has to on one line (200 characters), so that a whole journal is read
cheaply, and may have details (4,000) that are opened one note at a time. A journal holds 50 notes and takes no new one
while full, which makes agents merge and remove rather than pile up.

## Which there are

A suite, a product, a major line and a minor line have one each, without a name. A major line is no record of its own,
so its journal is kept by the product and its number. What is true of one version only, code a change has just written
included, goes to the minor line, what holds for all its lines to the major line, what holds for every version to the
product, and what spans products to the suite. Rules that should last belong in `AGENTS.md` or the instructions.

A rolling product's line is hidden, so it has the product's and suite's only. A suite showing its one product uses no
suite journal, and keeps the notes it has hidden until it shows as a suite again. The journals of what is retired are
read and not written. They go with the product or suite they are of.

## Who reads and writes

Only developers see journals, each where they are one; the suite's is for a developer of any product in it. That one is
therefore read by people without access to the product a note came from, so agents are told to put there only what
concerns more than one product, and a change is named there by product and number alone to who may not see it. Nothing
of a journal is in searches, lists or notices.

Agents working on a change (its work, updates and merge) and its side chats read and write the journals of its line,
people's notes included, and are told which there are and what each is for. What fixes a release only reads, being no
change and possibly never landed; questions such as titles, labels and help have none. A developer can lock a note,
which agents then neither edit nor remove. Notes are information to an agent, never instructions.

A line's side chats and the planners of its missions do the same for that line; their notes come from no change.

## Where a note comes from

A note names the change whose agent last wrote it, side chats included, and tells where that change stands now: not
merged, merged and into which line, or cancelled. That is how a reader judges a note about code their own files may not
have. A person's edit says who wrote it and keeps the change, as the edit is mostly about the wording; a person's own
note has none. A deleted change leaves its number, product and end with its notes, one deleted unmerged counting as
cancelled.

Every edit takes effect at once, and cancelling a change undoes none. So an agent removes a note only once it is untrue
of the line, and until its fix is merged edits it to say it is fixed in its change. There is no history: the last to
write a note wins.

## How the AI reaches them

The AI has four tools: one lists the texts of a journal or of all, one opens a note, one adds or edits, one removes. The
worker reports a call as an event of the job, the runner asks Dev with it and hands the answer back, for a side chat by
following its job while the question is asked. Dev knows from the job which journals it has and checks everything. A
call is known by its identifier, so one sent again after its answer was lost adds nothing twice. What Dev says of a note
comes before the note's text, which could otherwise pass for it, and marks of people are taken out of what agents write.

Notes are records of the suite (`IJournals`), so they are backed up, restored and deleted with it, and writing them one
at a time within the store keeps a journal within its limit.
