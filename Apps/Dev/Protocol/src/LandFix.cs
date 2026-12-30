namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Moves a line to what the AI fixed for a release, unless the line has moved since the fix started.
/// </summary>
public sealed record LandFix : IRequest<ChangeMoved>
{
    /// <summary>Gets the suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>Gets the product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Gets the line.</summary>
    public required string LineId { get; init; }

    /// <summary>Gets the commit that holds the fix.</summary>
    public required string Commit { get; init; }

    /// <summary>Gets the commit of the line the fix started from.</summary>
    public required string Head { get; init; }

    /// <summary>Gets the change the fix is shown as.</summary>
    public required string ChangeId { get; init; }
}
