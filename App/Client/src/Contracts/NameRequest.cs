namespace Markwardt.Portal.Api;

/// <summary>
/// A name.
/// </summary>
public sealed record NameRequest
{
    /// <summary>Gets the name.</summary>
    public string Name { get; init; } = string.Empty;
}
