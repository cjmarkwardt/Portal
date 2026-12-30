namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A deploy script that waits to be approved.
/// </summary>
public sealed record DeployScript
{
    /// <summary>Its path in the product.</summary>
    public required string Path { get; init; }

    /// <summary>Its content.</summary>
    public required string Content { get; init; }

    /// <summary>The checksum of the content, which is what is approved.</summary>
    public required string Hash { get; init; }

    /// <summary>The content approved before, or null when none was.</summary>
    public string? Approved { get; init; }
}
