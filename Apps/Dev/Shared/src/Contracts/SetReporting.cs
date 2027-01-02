namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets how the AI of a change reports, from its next prompt on. What is null stays as it is.
/// </summary>
public sealed record SetReporting : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>About how many minutes lie between its reports while it works, 0 for none.</summary>
    public int? StatusMinutes { get; init; }

    /// <summary>Whether it first says what it understood of a prompt.</summary>
    public bool? ConfirmsPrompts { get; init; }
}
