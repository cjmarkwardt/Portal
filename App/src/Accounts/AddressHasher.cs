namespace Markwardt.Portal;

/// <summary>
/// Turns IP addresses into the keyed hashes they are kept as, with a secret of the portal's own.
/// </summary>
internal interface IAddressHasher : IPortalAddresses
{
    /// <summary>Reads the secret, making one when there is none.</summary>
    Task Load(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AddressHasher(ISettingsStore settings) : IAddressHasher
{
    private readonly string setting = "address.key";

    private byte[]? key;

    /// <inheritdoc />
    public async Task Load(CancellationToken cancellation = default)
    {
        if (await settings.Get(setting, cancellation) is not { } stored)
        {
            stored = Secrets.New();
            await settings.Set(setting, stored, cancellation);
        }

        key = Convert.FromHexString(stored);
    }

    /// <inheritdoc />
    public string Hash(IPAddress address)
    {
        byte[] bytes = (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).GetAddressBytes();

        // One subscriber commonly holds a whole /64 of IPv6 addresses.
        return Convert.ToHexStringLower(HMACSHA256.HashData(
            key ?? throw new InvalidOperationException("The secret for addresses is not loaded."),
            bytes.AsSpan(0, bytes.Length == 16 ? 8 : bytes.Length)));
    }
}
