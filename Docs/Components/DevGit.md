# Dev's git access

A product's source can be cloned and fetched with git, read only: `GitEndpoints` answers in the module,
`GitRepositories` and `GitTokens` decide what and for whom, and the server's worker runs git (`GitServer`).

## Addresses

A product's page address with `.git`: `<suite>.git` or `<suite>/<product>.git`, by URL ID or permanent identifier,
`-` standing for the product that has the suite's URL ID. Only git's smart HTTP and Git LFS downloads are served;
push is refused. A browser asking for the bare address gets the app, which shows the product's front page there; git
only asks for paths below it.

The refs are made for each request: a branch for each line (`main` on a rolling product, else `major.minor`; the
newest active one is the head), one `changes/<number>` for each change not merged or released, and a tag for each
published release's version.

## Who may

Whoever may see the product's source, which for source open to everyone is anyone. Others give a personal access
token as the password of HTTP Basic, under any user name. The login cookie is never used, so that no web page can act
through it. Without a token, a refusal is the same challenge whether or not there is anything there.

A token is made on a product's **Clone** panel, shown once and kept as a hash, at most 20 to an account. It gives what
the account's roles give at the time, and only while the account can log in. Deleting the account removes it, and it is
listed in Download My Data.

## Serving

The worker builds a throwaway bare repository for the request, holding only those refs and borrowing the product's
objects, and runs `git upload-pack` in it with no hooks and no global or system settings. The module passes the
traffic through. Nothing of the client reaches git's arguments or environment. Git LFS files are sent by the module
from the same repository, also from a place in the middle, so that a download goes on where it broke off.

A request is limited in size, and none is served in maintenance. An answer may go on as long as it is taken at a usable
speed: one that averages less than 10 KB a second over any 5 minutes of sending is cut, so that nobody holds a place by
trickling. Preparing has 10 minutes, given anew only after as much was sent as 5 minutes need. Without a token, only a few clones and file
downloads run at once, fewer per address, and others wait briefly before being refused; bad tokens are limited per
address.
