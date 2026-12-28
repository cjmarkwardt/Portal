namespace Markwardt.Portal.Dev;

/// <summary>What actions are read from and run on.</summary>
internal sealed record ActionTarget
{
    /// <summary>The line, or the one the release or change is of.</summary>
    public required LineData Line { get; init; }

    /// <summary>The release, when on one.</summary>
    public ReleaseData? Release { get; init; }

    /// <summary>The state whose files are used.</summary>
    public required TreeRef Tree { get; init; }

    /// <summary>What it is, in words.</summary>
    public required string Name { get; init; }
}
