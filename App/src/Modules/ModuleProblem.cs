namespace Markwardt.Portal;

/// <summary>
/// A module that does not load.
/// </summary>
internal sealed record ModuleProblem
{
    /// <summary>Gets the identifier of the app.</summary>
    public required string Id { get; init; }

    /// <summary>Gets why.</summary>
    public required string Error { get; init; }
}
