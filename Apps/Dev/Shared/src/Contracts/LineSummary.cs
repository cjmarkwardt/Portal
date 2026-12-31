namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A line.
/// </summary>
public sealed record LineSummary
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Such as 1.2, or the product's name for a rolling one.</summary>
    public required string Name { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>The address of its files within Dev.</summary>
    public required string FilesAddress { get; init; }

    /// <summary>The major number of a maintained line.</summary>
    public int? Major { get; init; }

    /// <summary>The minor number of a maintained line.</summary>
    public int? Minor { get; init; }

    /// <summary>The newest release's version.</summary>
    public string? LatestVersion { get; init; }

    /// <summary>Whether it is in use. A product's retirement is not counted here.</summary>
    public LifeState State { get; init; } = LifeState.Active;
}
