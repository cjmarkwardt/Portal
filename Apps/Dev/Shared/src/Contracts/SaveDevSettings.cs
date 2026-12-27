namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Saves it.
/// </summary>
public sealed record SaveDevSettings : IRequest<Done>
{
    /// <summary>The settings.</summary>
    public required DevSettings Settings { get; init; }
}
