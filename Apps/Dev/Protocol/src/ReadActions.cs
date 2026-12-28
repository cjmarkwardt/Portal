namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Reads the actions a state of a product defines.
/// </summary>
public sealed record ReadActions : IRequest<ActionsFile>
{
    /// <summary>Gets the suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>Gets the state.</summary>
    public required TreeRef Tree { get; init; }
}
