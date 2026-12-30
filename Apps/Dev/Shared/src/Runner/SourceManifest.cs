namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The files of a copy.
/// </summary>
public sealed record SourceManifest
{
    /// <summary>Every file.</summary>
    public IReadOnlyList<SourceFile> Files { get; init; } = [];

    /// <summary>The files attached to what was asked.</summary>
    public IReadOnlyList<RunnerAttachment> Attachments { get; init; } = [];

    /// <summary>What the work is to be told in place of its own prompt, when only the files made say it.</summary>
    public string? Prompt { get; init; }
}
