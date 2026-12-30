namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The actions of a state of a product, as the <c>actions.json</c> at the root of its files defines them.
/// </summary>
public sealed record ActionsFile
{
    /// <summary>Gets the script that prepares isolated environments, if one is defined.</summary>
    public string? Setup { get; init; }

    /// <summary>Gets the script that checks a release before it is made, if one is defined.</summary>
    public string? Check { get; init; }

    /// <summary>Gets the script that makes a release's files, if one is defined.</summary>
    public string? Build { get; init; }

    /// <summary>Gets the script that sends a release's files elsewhere, if one is defined.</summary>
    public string? Deploy { get; init; }

    /// <summary>Gets the actions people run by hand.</summary>
    public IReadOnlyList<ActionEntry> Actions { get; init; } = [];

    /// <summary>Gets what is wrong with the file, in which case it defines nothing.</summary>
    public string? Problem { get; init; }
}
