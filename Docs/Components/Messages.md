# Messages

`MessageService`, `UploadService` and `ReportService` in `App/src/Messages`, served by `MessageApi` and
`MessageAdminApi` to the Messages dialog (`?dialog=messages`).

Accounts send each other text and files. A recipient is picked from every account, narrowed by typing, with saved
contacts listed first.

## Who may write to whom

An account can block and unblock another, which then cannot write to it.

An account that is unconfirmed, disabled, has no password, has blocked the sender or is blocked by them cannot be
picked or written to, and every such case answers the same, so that a refusal does not say which it was. Whoever
blocked is told to unblock first. The picker matches display names only, so that nothing tells whose an email
address is, and lists contacts first.

Messages have no roles: they are between two accounts, and local admin, which is no account, has none.

A **stranger** is someone who has neither written to the sender nor saved them as a contact. To limit spam:

- A sender reaches only so many new strangers in 24 hours (10, set by administrators, or off). The count is kept
  apart from the messages, so that deleting them gives nothing back. Administrators are not held by it.
- Nobody, administrators included, sends a file to a stranger.

## Deleting

Only the sender deletes a message, which removes it and its files for both sides. Deleting an account leaves what
it sent, shown as a deleted user's, unless its words are to go too. Once both sides are gone, so is the
conversation.

## Files

Files, a report's copies too, are the portal's message files group, so they are in whichever Space it is assigned
to. A file is uploaded on its own, as the raw request body, before the message that carries it, so that it streams
to disk, a large one in parts. Until it is sent only its uploader reaches it, taking it off removes it at once, and one left for a day is
removed. It is offered only as a download of unknown type under a sandboxing policy, so that nothing a stranger
uploaded runs on the portal's origin. A download that broke off can go on from there.

A file expires a week after it is sent: the message stays and says so. Limits on size per file, per day and per
week (100, 200 and 500 MB to start with) are counted for the account and, apart, for the hash of the IP address,
and reserved before the file arrives, so that uploads at the same time cannot pass them together. Removing a file
gives nothing back. Administrators have no limits.

## Reports

The recipient can report a message, so that an administrator can disable the sender's account. A report keeps its
own copy of the text and files, so that neither deleting the message nor the account removes the evidence, until an
administrator settles it or for 30 days. Administrators see reported messages only, under **Users**, whose tab
counts them.
