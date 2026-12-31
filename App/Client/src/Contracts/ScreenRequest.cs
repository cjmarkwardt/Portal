namespace Markwardt.Portal.Api;

/// <summary>What an open page shows.</summary>
public sealed record ScreenRequest
{
    /// <summary>Gets what tells the page apart from the account's others.</summary>
    public required string Tab { get; init; }

    /// <summary>Gets what it shows, nothing once it is out of sight.</summary>
    public IReadOnlyList<string> Things { get; init; } = [];
}
