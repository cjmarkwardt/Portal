namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Whether the AI is asked to plan a change or to do it.
/// </summary>
public enum ChangeMode
{
    /// <summary>The AI does the work.</summary>
    Act,

    /// <summary>The AI discusses and plans, keeping the plan in documents among the product's files.</summary>
    Plan,
}
