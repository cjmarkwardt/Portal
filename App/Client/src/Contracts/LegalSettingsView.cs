namespace Markwardt.Portal.Api;

/// <summary>
/// The texts of the Privacy and Terms pages and the contact address.
/// </summary>
public sealed record LegalSettingsView
{
    /// <summary>Gets the text of the Privacy page.</summary>
    public string Privacy { get; init; } = string.Empty;

    /// <summary>Gets the text of the Terms page.</summary>
    public string Terms { get; init; } = string.Empty;

    /// <summary>Gets the contact address.</summary>
    public string Contact { get; init; } = string.Empty;
}
