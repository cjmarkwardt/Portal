namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A file.
/// </summary>
public sealed record ReadTreeFile : IRequest<FileContent>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The state.</summary>
    public required TreeRef Tree { get; init; }

    /// <summary>The file.</summary>
    public required string Path { get; init; }
}
