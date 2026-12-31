namespace Markwardt.Portal.Dev;

/// <summary>An account Dev has seen, so that one disabled since is still shown by its name.</summary>
internal sealed record AccountData
{
    /// <summary>The account's identifier.</summary>
    public required string Id { get; set; }
}
