namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Deletes everything the worker keeps of a suite, detaching its disk.
/// </summary>
public sealed record DeleteSuiteData : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }
}
