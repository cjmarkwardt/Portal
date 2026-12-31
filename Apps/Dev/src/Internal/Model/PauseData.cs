namespace Markwardt.Portal.Dev;

/// <summary>Why a change is paused.</summary>
internal sealed record PauseData
{
    /// <summary>In words.</summary>
    public string Reason { get; set; } = "";

    /// <summary>Work failed.</summary>
    public bool IsFailure { get; set; }

    /// <summary>Resume at.</summary>
    public DateTimeOffset? ResumeAt { get; set; }

    /// <summary>Resume below this usage.</summary>
    public double? BelowUsage { get; set; }

    /// <summary>Paused at a usage limit.</summary>
    public bool IsLimit { get; set; }

    /// <summary>Paused for maintenance, and goes on by itself after it.</summary>
    public bool IsMaintenance { get; set; }

    /// <summary>Whose authority resuming has.</summary>
    public string? UserId { get; set; }
}
