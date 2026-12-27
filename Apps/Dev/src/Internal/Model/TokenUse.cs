namespace Markwardt.Portal.Dev;

/// <summary>Tokens used at a time.</summary>
internal sealed record TokenUse
{
    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>How many.</summary>
    public long Tokens { get; set; }
}
