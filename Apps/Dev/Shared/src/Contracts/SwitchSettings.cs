namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Switches model and effort, pausing and resuming work under way.
/// </summary>
public sealed record SwitchSettings : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The model.</summary>
    public string? Model { get; init; }

    /// <summary>The effort.</summary>
    public string? Effort { get; init; }
}
