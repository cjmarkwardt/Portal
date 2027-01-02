namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks the last question of a side chat again, when it was not answered.
/// </summary>
public sealed record RetrySideChat : IRequest<Done>
{
    /// <summary>The chat.</summary>
    public required string ChatId { get; init; }
}
