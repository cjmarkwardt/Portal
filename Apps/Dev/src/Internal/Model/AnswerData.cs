namespace Markwardt.Portal.Dev;

/// <summary>An answer of a side chat with what was asked, as they were when attached to a prompt.</summary>
internal sealed record AnswerData
{
    /// <summary>The answer.</summary>
    public required string Id { get; set; }

    /// <summary>Who asked.</summary>
    public string AskerId { get; set; } = "";

    /// <summary>The role they had when they asked.</summary>
    public Role AskerRole { get; set; }

    /// <summary>The question.</summary>
    public string Question { get; set; } = "";

    /// <summary>The answer.</summary>
    public string Answer { get; set; } = "";

    /// <summary>When the files it was made from were as they were.</summary>
    public DateTimeOffset FilesTime { get; set; }
}
