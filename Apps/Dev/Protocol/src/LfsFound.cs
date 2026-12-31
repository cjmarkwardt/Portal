namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The answer to <see cref="FindLfs" />.
/// </summary>
public sealed record LfsFound
{
    /// <summary>The size in bytes of each content that is there, by its SHA-256.</summary>
    public IReadOnlyDictionary<string, long> Sizes { get; init; } = new Dictionary<string, long>();
}
