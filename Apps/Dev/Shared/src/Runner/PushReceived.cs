namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The answer to a push: Dev has the state, and wants these contents of it before it is used.
/// </summary>
public sealed record PushReceived
{
    /// <summary>The contents the state names that Dev was not sent.</summary>
    public IReadOnlyList<LfsFile> Wanted { get; init; } = [];
}
