namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// How much journals hold.
/// </summary>
public static class JournalLimits
{
    /// <summary>The most notes of one journal.</summary>
    public static int Notes { get; } = 50;

    /// <summary>The most characters of a note's text.</summary>
    public static int Text { get; } = 200;

    /// <summary>The most characters of a note's details.</summary>
    public static int Details { get; } = 4000;
}
