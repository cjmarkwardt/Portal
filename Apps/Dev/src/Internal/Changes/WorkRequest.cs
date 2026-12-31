namespace Markwardt.Portal.Dev;

/// <summary>What one piece of work is started with.</summary>
internal sealed record WorkRequest
{
    /// <summary>Gets the prompt, without a writer when Dev asks for the work itself.</summary>
    public required PromptData Prompt { get; init; }

    /// <summary>Gets who it is for.</summary>
    public required string UserId { get; init; }

    /// <summary>Gets a value indicating whether it continues interrupted work.</summary>
    public bool Continue { get; init; }

    /// <summary>Gets what goes first when work waits: the lower.</summary>
    public int Priority { get; init; }
}
