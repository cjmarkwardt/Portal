namespace Markwardt.Portal;

/// <summary>
/// The plain drafts the Privacy and Terms pages start from. The Privacy one says what the portal and its modules
/// keep, send and delete, and is kept true as that changes. <c>{site}</c> stands for the site's domain.
/// </summary>
internal static class LegalDrafts
{
    /// <summary>Gets the draft of the Privacy page.</summary>
    public static string Privacy { get; } = """
        This page says what {site} keeps about you, what it sends elsewhere and when it deletes it.

        ## Your Account

        We keep your email address, your display name, your avatar if you upload one, your roles, whether you are verified, and when the account was made. Your password is kept only as a hash. A passkey is kept as its public key, its name and its date.

        Others see your display name, avatar and checkmark, and anyone logged in can find you by name to send you a message. Your email address is shown only to you and to the site's administrators.

        An account whose address is not confirmed in time is deleted after two days.

        ## Cookies And Your Browser

        We use cookies only to keep you logged in and to remember choices you make, such as viewing a suite with fewer rights. Your browser also keeps some view settings. There are no advertising or tracking cookies, and no analytics.

        ## Messages

        Messages and their files are kept until whoever sent them deletes them, which removes them for both sides. A file also expires a week after it is sent. A file added to a message that is not sent is removed within a day. We keep your contacts, the accounts you block, whom you have written to, and for a day which people you newly messaged.

        Messages are not end-to-end encrypted: whoever runs the server could read them. The site shows administrators only messages that were reported. A report keeps a copy of the message and its files until an administrator settles it, for 30 days at most, even if the message or the sending account is deleted.

        ## Addresses

        IP addresses are used only against abuse, for limits and bans, and are stored only as keyed hashes that cannot be shown to anyone. An IPv6 address counts by its first half. Login guesses, registration mail and new accounts are counted in memory alone, for up to a day. Stored hashes are kept for no longer than they are needed: a week for upload and posting limits, 30 days for the addresses used in a suite (so that a ban can cover them), and 90 days for a banned address.

        The service in front of the site, such as a tunnel or proxy, sees your address and traffic under its own terms. Error logs may name account identifiers, or an address that mail could not be sent to.

        ## Mail And Notifications

        We email only what an account needs: confirming it, resetting its password, confirming a new address and telling the old one. The mail is handed to a mail provider, and a record of it is kept for 30 days.

        If you turn on notifications, we keep your browser's push address and send notices through the browser maker's push service, encrypted. A new message notice names the sender, not the text. Notices to a browser stop when you log out there.

        ## Modules, Suites And AI

        What you write and attach in a suite (reports, comments, prompts, files, labels and settings) is stored with the suite and seen by those the suite lets see it. A public suite shows its releases, and its code where its owners allow that, to anyone.

        Work is done by AI. Your display name, your role and what you write, including prompts, comments quoted in them, attached files and Help questions, are sent to the AI providers of the engines used (such as Anthropic, OpenAI or a model run on someone's own computer), by way of computers that developers register. Your email address is never sent to them. Those computers keep copies of the code and files they work on. What a provider has received is kept under its terms. Images are made by sending the request to an image provider. Dictation is turned into text on the server, and the recording is deleted.

        If you give a suite a git address to import from, the server fetches from it, using an access token once without keeping it.

        ## Backups

        Once administrators set them up, the site and its suites are backed up each day, and the last 7 backups are kept, so deleted data leaves backups as they age out. A deleted suite's backups are kept for 90 days. A list of deleted account identifiers is kept, also beside the backups, so that restoring a backup deletes those accounts again.

        ## Your Choices

        The Account page downloads what the site holds about you, with what you wrote and attached and your messages.

        It also deletes your account: your avatar, passkeys, logins, contacts, blocks, engines, agents, registered computers, Help conversations, mail records and address hashes go, except hashes under a ban, which stay until it lifts. What you wrote stays, no longer shown under your name, unless you choose Also Delete What I Wrote. Then your messages go for both sides, and your comments, reports, prompts, attached files and words in AI conversations go too. A change that was worked on, that others wrote in or that another depends on keeps its title, code and history. Lists of those you uploaded from, used a suite from or banned are cleared as described above.

        You can ask for anything else about your data at the contact address. An administrator can delete an account for you.
        """;

    /// <summary>Gets the draft of the Terms page.</summary>
    public static string Terms { get; } = """
        These terms apply to your use of {site}. By making an account or using the site you agree to them.

        ## Your Account

        Use your own email address and keep your password and passkeys to yourself. You are responsible for what is done with your account. Do not pretend to be someone else. One person may not use accounts to get around limits or a ban.

        ## What You May Not Do

        Do not use the site to break the law, to harass or threaten anyone, to send spam, to share malware or content you have no right to share, to get at data that is not yours, or to disrupt the site or get around its limits.

        ## What You Write

        What you write and upload stays yours. You let the site store it, show it to those the site lets see it, and send it to AI providers to do the work you and others ask for. In a suite, what you write may be used to change its products, which others may release and use under the suite's own terms. Do not upload secrets or other people's personal data without the right to.

        ## AI

        Work done by AI can be wrong. Check it before you rely on it.

        ## Moderation

        Owners and managers of a suite can remove what is written there and ban accounts from it. Administrators can disable or delete an account that breaks these terms, and remove content.

        ## No Warranty

        The site is provided as it is, without warranty. It may change, be unavailable or lose data. As far as the law allows, those who run it are not liable for loss or damage from using it. Keep your own copies of what matters.

        ## Ending And Changes

        You can delete your account at any time on the Account page. These terms may change; using the site afterwards means accepting them. Questions go to the contact address.
        """;
}
