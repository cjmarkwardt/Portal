namespace Markwardt.Portal.Dev.Protocol;

/// <summary>What an engine answered to a question.</summary>
public sealed record EngineAnswer
{
    /// <summary>The answer.</summary>
    public string Text { get; init; } = "";

    /// <summary>Why there is none, or null.</summary>
    public string? Problem { get; init; }

    /// <summary>The model that answered, or null when that is not known.</summary>
    public string? Model { get; init; }

    /// <summary>The tokens it took.</summary>
    public long Tokens { get; init; }

    /// <summary>The usage the provider reported with it.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];

    /// <summary>What the helpers used of their engines, which is not in the tokens.</summary>
    public IReadOnlyList<HelperUse> HelperUses { get; init; } = [];

    /// <summary>Whether there is no answer because the engine is at its usage limit.</summary>
    public bool IsLimit { get; init; }

    /// <summary>Whether there is no answer for want of a sign-in or a tool that can be used.</summary>
    public bool IsUnavailable { get; init; }
}
