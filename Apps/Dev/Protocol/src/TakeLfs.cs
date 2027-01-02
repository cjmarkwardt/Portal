namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Gives a runner's worker a content fetched from Dev, from where it has it to. Posted to
/// <see cref="WorkerEnvironment.Lfs" /> as a <see cref="TakeState" /> is, with the bytes after it.
/// </summary>
public sealed record TakeLfs
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The content.</summary>
    public required LfsFile Content { get; init; }

    /// <summary>Where in it the bytes start.</summary>
    public required long Offset { get; init; }
}
