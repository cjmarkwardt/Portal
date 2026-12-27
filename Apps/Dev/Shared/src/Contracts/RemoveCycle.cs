namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a change cycle.
/// </summary>
public sealed record RemoveCycle : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The cycle.</summary>
    public required string CycleId { get; init; }
}
