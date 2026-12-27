namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A model an engine offers.
/// </summary>
public sealed record ModelOption
{
    /// <summary>The model, or a model with its version.</summary>
    public required string Name { get; init; }

    /// <summary>The efforts it may run at.</summary>
    public IReadOnlyList<string> Efforts { get; init; } = [];
}
