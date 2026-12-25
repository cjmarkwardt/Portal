namespace Markwardt.Portal.Sdk;

/// <summary>
/// What the portal tells an app about a request.
/// </summary>
public sealed record PortalIdentity
{
    /// <summary>Gets the signed-in user, or <see langword="null" /> for a visitor on a public path.</summary>
    public PortalUser? User { get; init; }

    /// <summary>Gets the address of the portal.</summary>
    public required string PortalUrl { get; init; }

    /// <summary>Gets the address of the app.</summary>
    public required string AppUrl { get; init; }

    /// <summary>Gets the apps the user can open.</summary>
    public IReadOnlyList<PortalAppLink> Apps { get; init; } = [];

    /// <summary>
    /// Reads a header value.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The identity, or <see langword="null" /> when the value is not one.</returns>
    public static PortalIdentity? Decode(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PortalIdentity>(Convert.FromBase64String(value), PortalProtocol.Json);
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the identity as a header value.
    /// </summary>
    /// <returns>The value.</returns>
    public string Encode()
        => Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(this, PortalProtocol.Json));
}
