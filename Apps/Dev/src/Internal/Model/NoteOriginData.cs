namespace Markwardt.Portal.Dev;

/// <summary>What is kept of a deleted change for the notes that came from it.</summary>
internal sealed record NoteOriginData
{
    /// <summary>Its number.</summary>
    public int Number { get; set; }

    /// <summary>Its product.</summary>
    public string ProductId { get; set; } = "";

    /// <summary>What that product was called, for when it is gone too.</summary>
    public string ProductName { get; set; } = "";

    /// <summary>Where it stood.</summary>
    public NoteOriginState State { get; set; }

    /// <summary>The line it was merged into.</summary>
    public string? LineName { get; set; }
}
