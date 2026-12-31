namespace Markwardt.Portal.Api;

/// <summary>
/// Turns maintenance mode on or off.
/// </summary>
public sealed record MaintenanceRequest
{
    /// <summary>Gets a value indicating whether it is to be on.</summary>
    public required bool On { get; init; }

    /// <summary>Gets what to tell people, which may be empty.</summary>
    public string Message { get; init; } = string.Empty;
}
