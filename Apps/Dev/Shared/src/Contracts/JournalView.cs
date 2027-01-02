namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A journal as developers see it.
/// </summary>
public sealed record JournalView
{
    /// <summary>The notes, the one written last first.</summary>
    public IReadOnlyList<JournalNote> Notes { get; init; } = [];

    /// <summary>Whether notes can be written, which those of what is retired cannot.</summary>
    public bool CanWrite { get; init; } = false;
}
