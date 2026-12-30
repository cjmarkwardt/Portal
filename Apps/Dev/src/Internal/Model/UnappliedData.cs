namespace Markwardt.Portal.Dev;

/// <summary>Files a runner sent back during a turn, which are not taken in unless the turn is cut off.</summary>
internal sealed record UnappliedData
{
    /// <summary>Gets or sets the job that sent them.</summary>
    public required string JobId { get; set; }

    /// <summary>Gets or sets the files altered.</summary>
    public List<SourceFile> Changed { get; set; } = [];

    /// <summary>Gets or sets the files deleted.</summary>
    public List<string> Deleted { get; set; } = [];
}
