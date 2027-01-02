namespace Markwardt.Portal.Dev.Client;

/// <summary>A target of an agent while it is edited: an engine with its settings, or another agent.</summary>
public sealed class TargetDraft
{
    /// <summary>The engine, or empty when it is an agent.</summary>
    public string EngineId { get; set; } = "";

    /// <summary>The model, or empty for the provider's own choice.</summary>
    public string Model { get; set; } = "";

    /// <summary>The effort, or empty for the provider's own choice.</summary>
    public string Effort { get; set; } = "";

    /// <summary>The agent, or empty when it is an engine.</summary>
    public string AgentId { get; set; } = "";

    /// <summary>The draft of a saved target.</summary>
    /// <param name="target">The target.</param>
    /// <returns>The draft.</returns>
    public static TargetDraft From(AgentTarget target)
        => new()
        {
            EngineId = target.EngineId ?? "",
            Model = target.Model ?? "",
            Effort = target.Effort ?? "",
            AgentId = target.AgentId ?? "",
        };

    /// <summary>Gets what is saved of it.</summary>
    /// <returns>The target, or null when nothing is chosen.</returns>
    public AgentTarget? Saved()
        => EngineId.Length > 0
            ? new() { EngineId = EngineId, Model = Model.Length > 0 ? Model : null, Effort = Effort.Length > 0 ? Effort : null }
            : AgentId.Length > 0 ? new() { AgentId = AgentId } : null;
}
