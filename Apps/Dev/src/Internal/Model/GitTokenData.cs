namespace Markwardt.Portal.Dev;

/// <summary>A personal access token git logs in with, which is the account's and holds only what the account does.</summary>
internal sealed record GitTokenData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Whose.</summary>
    public string UserId { get; set; } = "";

    /// <summary>What it is for.</summary>
    public string Name { get; set; } = "";

    /// <summary>When it was made.</summary>
    public DateTimeOffset Created { get; set; }

    /// <summary>The token's hash.</summary>
    public string Hash { get; set; } = "";
}
