namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The change a note comes from.
/// </summary>
public sealed record NoteOrigin
{
    /// <summary>Its number.</summary>
    public required int Number { get; init; }

    /// <summary>The name of its product.</summary>
    public required string ProductName { get; init; }

    /// <summary>Where it stands.</summary>
    public required NoteOriginState State { get; init; }

    /// <summary>The line it was merged into, or null while it is not and for a product without lines of its own.</summary>
    public string? LineName { get; init; }

    /// <summary>Its title, for who may see it.</summary>
    public string? Title { get; init; }

    /// <summary>Its address, for who may see it.</summary>
    public string? Address { get; init; }
}
