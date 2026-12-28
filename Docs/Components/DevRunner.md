# Dev's runner

`Apps/Dev/Runner/` runs on a person's own computer. It is built into the module, installed by a script Dev
serves, signed in with a short-lived pairing code, and updates itself from Dev. It asks Dev for work, so nothing
needs to reach the computer.

Its sign-in can only fetch what its user may see and send back the results of its own jobs, since the scripts it
runs could read it.

It keeps its own copies, one for each line used and each unmerged change, fetching only contents it does not
have. Actions run in them with the user's rights.

For a local engine it runs the same worker the server does, isolated the same way, brings the change's files to
it and sends what the AI altered back to Dev. This needs Linux; on Windows the runner only runs actions.

The models of a local engine are those of the computer's providers. A question about them, with any API key it
needs, waits in memory until the runner takes it with a poll and answers from its worker.
