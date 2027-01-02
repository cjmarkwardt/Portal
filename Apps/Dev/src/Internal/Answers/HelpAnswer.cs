namespace Markwardt.Portal.Dev;

/// <summary>The AI's answer in the help chat.</summary>
internal sealed record HelpAnswer
{
    /// <summary>The answer.</summary>
    [Description("The whole answer to the question, as Markdown.")]
    public required string Answer { get; init; }
}
