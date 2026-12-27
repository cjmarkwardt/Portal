namespace Markwardt.Portal.Dev;

/// <summary>A download token.</summary>
internal sealed record TokenData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>What it is for.</summary>
    public string Name { get; set; } = "";

    /// <summary>When.</summary>
    public DateTimeOffset Created { get; set; }

    /// <summary>The token's hash.</summary>
    public string Hash { get; set; } = "";
}
