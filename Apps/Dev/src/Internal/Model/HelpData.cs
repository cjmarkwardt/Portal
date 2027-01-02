namespace Markwardt.Portal.Dev;

/// <summary>One user's help chat in a suite.</summary>
internal sealed record HelpData
{
    /// <summary>The user.</summary>
    public required string Id { get; set; }

    /// <summary>What was asked and answered, oldest first.</summary>
    public List<HelpEntryData> Messages { get; set; } = [];

    /// <summary>What the question being answered waits for.</summary>
    public string? Activity { get; set; }

    /// <summary>Why the last question was not answered.</summary>
    public string? Problem { get; set; }
}
