namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Runs a custom action.
/// </summary>
public sealed record RunAction : IRequest<IdResult>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The action's name in the <c>actions.json</c> of what it runs on.</summary>
    public required string Name { get; init; }

    /// <summary>On the newest state of a line.</summary>
    public string? LineId { get; init; }

    /// <summary>On a release.</summary>
    public string? ReleaseId { get; init; }

    /// <summary>On a change's checkpoint.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The computer for a local action.</summary>
    public string? ComputerId { get; init; }
}
