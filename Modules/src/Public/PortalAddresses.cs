namespace Markwardt.Portal.Modules;

/// <summary>
/// IP addresses as they are kept: only as keyed hashes, which nobody can be shown.
/// </summary>
public interface IPortalAddresses
{
    /// <summary>Gets the keyed hash of an address. An IPv6 address counts by its /64, the block one connection commonly has.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The hash.</returns>
    string Hash(System.Net.IPAddress address);
}
