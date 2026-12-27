namespace Markwardt.Portal.Api;

/// <summary>
/// Who a module's mail is from.
/// </summary>
public sealed record SenderRequest
{
    /// <summary>Gets the name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the address.</summary>
    public string? Address { get; init; }
}
