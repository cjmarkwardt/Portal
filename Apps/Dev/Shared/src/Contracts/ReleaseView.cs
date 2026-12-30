namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A release's page.
/// </summary>
public sealed record ReleaseView
{
    /// <summary>The release.</summary>
    public required ReleaseSummary Summary { get; init; }

    /// <summary>The product.</summary>
    public required string ProductName { get; init; }

    /// <summary>What the viewer may do on the product.</summary>
    public IReadOnlyList<string> Can { get; init; } = [];

    /// <summary>Notes written by people.</summary>
    public required string Notes { get; init; }

    /// <summary>The AI's bulleted summary.</summary>
    public required string Highlights { get; init; }

    /// <summary>The changes in it.</summary>
    public IReadOnlyList<ReleasedChange> Changes { get; init; } = [];

    /// <summary>Its files, when the viewer may download them.</summary>
    public IReadOnlyList<ReleaseFile> Files { get; init; } = [];

    /// <summary>Linked versions.</summary>
    public IReadOnlyList<VersionLink> Links { get; init; } = [];

    /// <summary>Why it failed.</summary>
    public string? Failure { get; init; }

    /// <summary>What Check, Build and Deploy printed, for those who may see it.</summary>
    public required string Output { get; init; }

    /// <summary>Whether the links can still be edited.</summary>
    public bool CanEditLinks { get; init; } = false;

    /// <summary>Why it waits for a runner, or null when it does not.</summary>
    public string? Waiting { get; init; }

    /// <summary>Whether the viewer may give it up while it waits.</summary>
    public bool CanWithdraw { get; init; } = false;

    /// <summary>Why it is not deployed.</summary>
    public string? DeployFailure { get; init; }

    /// <summary>Whether the viewer may run Deploy again.</summary>
    public bool CanDeploy { get; init; } = false;

    /// <summary>The script that waits to be approved, for those who may see or approve it.</summary>
    public DeployScript? Script { get; init; }

    /// <summary>Whether the viewer may approve it.</summary>
    public bool CanApprove { get; init; } = false;

    /// <summary>The runs of its scripts, oldest first, for those who may see the output.</summary>
    public IReadOnlyList<ReleaseRunInfo> Runs { get; init; } = [];
}
