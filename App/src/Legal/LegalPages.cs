namespace Markwardt.Portal;

/// <summary>
/// The Privacy and Terms pages: their text, which administrators edit from plain drafts, and the contact address
/// they give. A draft left as it is is not saved, so that a later version's draft takes its place.
/// </summary>
internal interface ILegalPages
{
    /// <summary>Reads the texts and the contact address as they are.</summary>
    Task<LegalSettingsView> Settings(CancellationToken cancellation = default);

    /// <summary>Saves them; an empty text puts the draft back.</summary>
    Task Save(LegalSettingsView changed, CancellationToken cancellation = default);

    /// <summary>Gets a page as anyone reads it, or <see langword="null" /> when there is none of that name.</summary>
    Task<LegalView?> Page(string which, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class LegalPages(ISettingsStore settings, PortalConfig config) : ILegalPages
{
    private readonly string privacySetting = "legal.privacy";

    private readonly string termsSetting = "legal.terms";

    private readonly string contactSetting = "legal.contact";

    private readonly int longest = 40_000;

    private readonly string privacy = LegalDrafts.Privacy;

    private readonly string terms = LegalDrafts.Terms;

    /// <inheritdoc />
    public async Task<LegalSettingsView> Settings(CancellationToken cancellation = default)
        => new()
        {
            Privacy = await settings.Get(privacySetting, cancellation) ?? privacy,
            Terms = await settings.Get(termsSetting, cancellation) ?? terms,
            Contact = await settings.Get(contactSetting, cancellation) ?? string.Empty,
        };

    /// <inheritdoc />
    public async Task Save(LegalSettingsView changed, CancellationToken cancellation = default)
    {
        string contact = changed.Contact.Trim();
        if (contact.Length > 0 && !EmailAddress.IsValid(contact))
        {
            throw new PortalException("That is not an email address.");
        }

        await Save(privacySetting, changed.Privacy, privacy, cancellation);
        await Save(termsSetting, changed.Terms, terms, cancellation);
        await settings.Set(contactSetting, contact.Length == 0 ? null : contact, cancellation);
    }

    /// <inheritdoc />
    public async Task<LegalView?> Page(string which, CancellationToken cancellation = default)
    {
        LegalSettingsView current = await Settings(cancellation);
        string? text = which switch
        {
            "privacy" => current.Privacy,
            "terms" => current.Terms,
            _ => null,
        };
        return text is null
            ? null
            : new LegalView { Text = text.Replace("{site}", config.Domain, StringComparison.Ordinal), Contact = current.Contact.Length == 0 ? null : current.Contact };
    }

    private async Task Save(string setting, string text, string draft, CancellationToken cancellation)
    {
        string body = text.ReplaceLineEndings("\n").Trim();
        if (body.Length > longest)
        {
            throw new PortalException($"A page is at most {longest} characters.");
        }

        await settings.Set(setting, body.Length == 0 || body == draft.ReplaceLineEndings("\n").Trim() ? null : body, cancellation);
    }
}
