namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Writes a zip of a state.
/// </summary>
public sealed record ZipTree : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The state.</summary>
    public required TreeRef Tree { get; init; }

    /// <summary>The file to write, on the server.</summary>
    public required string Destination { get; init; }
}
