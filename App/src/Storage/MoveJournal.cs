namespace Markwardt.Portal;

/// <summary>
/// What is noted of a move before anything of it is done, so that one that is cut off can be undone or finished.
/// </summary>
internal sealed record MoveJournal
{
    /// <summary>Gets the phase in which copies are made beside their places: the old data is the data.</summary>
    public static string Copying { get; } = "copy";

    /// <summary>Gets the phase in which checked copies, and what is renamed, are put in their places: the old place is still the data's.</summary>
    public static string Placing { get; } = "place";

    /// <summary>Gets the phase in which the old data is deleted: the new data is the data.</summary>
    public static string Cleaning { get; } = "clean";

    /// <summary>Gets the identifier, which names the folders copies are made in.</summary>
    public required string Id { get; init; }

    /// <summary>Gets how far it is.</summary>
    public required string Phase { get; init; }

    /// <summary>Gets what moves.</summary>
    public required IReadOnlyList<MovePart> Parts { get; init; }

    /// <summary>Gets what is chosen once it has.</summary>
    public required IReadOnlyList<MoveChoice> Choices { get; init; }

    /// <summary>Gets the name of the folder copies are made in, within each target.</summary>
    public string Staging => $".moving-{Id}";
}
