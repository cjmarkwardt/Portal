namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks which of the files a script handed back Dev lacks, which are then uploaded.
/// </summary>
public sealed record OfferFiles : IRequest<FilesWanted>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>The files.</summary>
    public IReadOnlyList<HandedFile> Files { get; init; } = [];
}

/// <summary>
/// The files to upload.
/// </summary>
public sealed record FilesWanted
{
    /// <summary>Their names.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];
}
