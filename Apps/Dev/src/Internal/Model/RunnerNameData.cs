namespace Markwardt.Portal.Dev;

/// <summary>
/// The name an account gave the runner of one computer, kept apart from its registration so that registering again keeps it.
/// </summary>
internal sealed record RunnerNameData
{
    /// <summary>Who named it and which computer, as <see cref="Key" /> writes them.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Writes the identifier of what an account calls a computer.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="machineId">What the computer calls itself.</param>
    /// <returns>The identifier.</returns>
    public static string Key(string userId, string machineId) => $"{userId}/{machineId}";
}
