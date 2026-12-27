namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The AI provider of an engine.
/// </summary>
public enum ProviderKind
{
    /// <summary>Claude Code.</summary>
    Claude,

    /// <summary>OpenAI Codex.</summary>
    Codex,

    /// <summary>Local models.</summary>
    Local,

    /// <summary>A scripted stand-in, for tests.</summary>
    StandIn
}
