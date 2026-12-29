namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Gives up a prepared update, leaving the change as it was.
/// </summary>
public sealed record AbortUpdate : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
