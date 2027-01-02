namespace Markwardt.Portal.Dev.Client;

/// <summary>A helper of an agent while it is edited.</summary>
internal sealed class HelperDraft
{
    /// <summary>The draft of a saved helper.</summary>
    /// <param name="helper">The helper.</param>
    /// <returns>The draft.</returns>
    public static HelperDraft From(AgentHelper helper)
        => new() { AgentId = helper.AgentId, Purpose = helper.Purpose };

    /// <summary>The agent that helps, or empty for none.</summary>
    public string AgentId { get; set; } = "";

    /// <summary>What to use it for.</summary>
    public string Purpose { get; set; } = "";

    /// <summary>Gets what is saved of it.</summary>
    /// <returns>The helper, or null when no agent is chosen.</returns>
    public AgentHelper? Saved()
        => AgentId.Length > 0 ? new() { AgentId = AgentId, Purpose = Purpose.Trim() } : null;
}
