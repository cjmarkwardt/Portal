namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets who gets a product's source and releases.
/// </summary>
public sealed record SetProductAccess : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The lowest role that gets the source, or null for the suite's.</summary>
    public Role? SourceRole { get; init; }

    /// <summary>Whether everyone gets its releases, or null for the suite's.</summary>
    public bool? IsPublic { get; init; }

    /// <summary>Whether any signed-in user acts as a Reporter on it, or null for the suite's.</summary>
    public bool? IsOpen { get; init; }
}
