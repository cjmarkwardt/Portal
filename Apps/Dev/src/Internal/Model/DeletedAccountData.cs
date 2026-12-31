namespace Markwardt.Portal.Dev;

/// <summary>A deleted account, kept so that a restored backup has what was deleted deleted again.</summary>
internal sealed record DeletedAccountData
{
    /// <summary>The account's identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Whether what it wrote went too.</summary>
    public bool WithContent { get; set; }
}
