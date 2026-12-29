# Dev's runner

`Apps/Dev/Runner/` runs on a person's own computer. It is built into the module, installed by a script Dev serves,
starts with the computer's session and updates itself from Dev. It asks Dev for work, so nothing needs to reach the
computer from outside.

## Reaching it from the browser

Running actions and managing the runner of the computer one is at must not depend on an account, so Dev's page talks to
the runner directly, on a fixed set of loopback ports. The runner answers only requests from Dev's own origin, naming a
loopback host, from a connection of the operating system user it runs as. The browser may first ask the person to allow
the site local network access, which the page needs.

Registering the computer to an account starts there too: the page gets a short-lived pairing code from Dev and hands it
to the runner. A local action is handed over the same way, as a ticket that signs in for that one run, so it works on a
runner registered to no account.

A registration's sign-in can only fetch what its user may see and send back the results of its own jobs, since the
scripts it runs could read it.

## Work

It keeps its own copies, one for each line used and each unmerged change, fetching only contents it does not have.
Actions run in them with the user's rights.

For a local engine it runs the same worker the server does, isolated the same way, brings the change's files to it and
sends what the AI altered back to Dev. It installs the tool an engine's provider needs, and keeps each engine's sign-in
or API key on the computer. CPU, memory and disk limits are the computer's, set on it and shared by every registration.
Local engines need Linux; on Windows the runner only runs actions.
