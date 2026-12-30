namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A release in a list.
/// </summary>
public sealed record ReleaseSummary
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The version.</summary>
    public required string Version { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>When.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Whether being made, published or failed.</summary>
    public required RunState State { get; init; }

    /// <summary>Whether retired.</summary>
    public bool IsRetired { get; init; } = false;

    /// <summary>Where its deploy is.</summary>
    public DeployState Deploy { get; init; } = DeployState.None;
}
