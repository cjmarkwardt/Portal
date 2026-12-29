namespace Markwardt.Portal.Dev;

/// <summary>A question or an answer of a help chat.</summary>
internal sealed record HelpEntryData
{
    /// <summary>Whether the AI wrote it.</summary>
    public bool IsAnswer { get; set; }

    /// <summary>The text.</summary>
    public required string Text { get; set; }

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }
}
