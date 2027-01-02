namespace Markwardt.Portal.Dev;

/// <summary>A change as a planner picked it.</summary>
/// <param name="Title">What it is called.</param>
/// <param name="Prompt">Its first prompt.</param>
internal sealed record PickedChange(string Title, string Prompt);
