namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What the stand-in engine keeps of a conversation.
/// </summary>
internal sealed record StandInState
{
    /// <summary>The prompts given.</summary>
    public List<string> Prompts { get; init; } = [];

    /// <summary>The directives not carried out yet.</summary>
    public List<string> Pending { get; init; } = [];

    /// <summary>What it will say at the end.</summary>
    public List<string> Said { get; init; } = [];

    /// <summary>The compatibility to report.</summary>
    public string? Compatibility { get; set; }
}
