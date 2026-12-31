namespace Markwardt.Portal.Api;

/// <summary>
/// What deleting an account would leave behind.
/// </summary>
public sealed record DeletionView
{
    /// <summary>Gets the sentences to show before deleting.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
