namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Turns auto complete and auto merge on or off.
/// </summary>
public sealed record SetAuto : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Auto complete.</summary>
    public required bool AutoComplete { get; init; }

    /// <summary>Auto merge.</summary>
    public required bool AutoMerge { get; init; }
}
