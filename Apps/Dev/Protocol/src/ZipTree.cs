namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Asks for a zip of a state, which is answered as bytes while it is made rather than as a request's answer.
/// </summary>
public sealed record ZipTree
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The state.</summary>
    public required TreeRef Tree { get; init; }
}
