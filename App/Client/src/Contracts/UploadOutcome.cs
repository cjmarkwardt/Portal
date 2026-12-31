namespace Markwardt.Portal.Api;

/// <summary>
/// What came of uploading the chosen files, as the page's script tells it.
/// </summary>
public sealed record UploadOutcome
{
    /// <summary>Gets the files that were taken.</summary>
    public IReadOnlyList<MessageFileRow> Files { get; init; } = [];

    /// <summary>Gets why one was not.</summary>
    public string? Error { get; init; }
}
