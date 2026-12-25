namespace Markwardt.Portal.Sdk;

/// <summary>
/// What an app answers when the portal asks whether it has started.
/// </summary>
public sealed record HealthReport
{
    /// <summary>Gets the version of this library the app was built with.</summary>
    public required string Sdk { get; init; }

    /// <summary>Gets the version of the connection the app speaks.</summary>
    public required int Protocol { get; init; }
}
