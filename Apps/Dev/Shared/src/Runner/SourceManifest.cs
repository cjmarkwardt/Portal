namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a job works on.
/// </summary>
public sealed record SourceManifest
{
    /// <summary>The products its folders hold, the first being the one worked on.</summary>
    public IReadOnlyList<SourceState> Sources { get; init; } = [];

    /// <summary>The files attached to what was asked.</summary>
    public IReadOnlyList<RunnerAttachment> Attachments { get; init; } = [];

    /// <summary>What the work is to be told in place of its own prompt, when only the files made say it.</summary>
    public string? Prompt { get; init; }
}
