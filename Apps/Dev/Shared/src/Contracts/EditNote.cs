namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Writes a note of a journal anew.
/// </summary>
public sealed record EditNote : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The note.</summary>
    public required string NoteId { get; init; }

    /// <summary>What it says.</summary>
    public required string Text { get; init; }

    /// <summary>What more there is to say.</summary>
    public string Details { get; init; } = "";
}
