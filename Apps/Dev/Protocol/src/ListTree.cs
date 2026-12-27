namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Files of a folder.
/// </summary>
public sealed record ListTree : IRequest<FileList>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The state.</summary>
    public required TreeRef Tree { get; init; }

    /// <summary>The folder.</summary>
    public string Path { get; init; } = "";
}
