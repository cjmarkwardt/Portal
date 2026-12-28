namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A lower role someone takes on in a suite for a while, to see what it may do. The browser keeps it and sends it
/// with its requests, which is safe as it can only take rights away.
/// </summary>
public sealed record Assumption
{
    /// <summary>Gets whose it is, which keeps it from whoever signs in next in the same browser.</summary>
    public required string UserId { get; init; }

    /// <summary>Gets the suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>Gets the role, which is the most the user has anywhere in the suite.</summary>
    public required Role Role { get; init; }

    /// <summary>Reads what <see cref="Write" /> wrote.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The assumption, or null when the text is none.</returns>
    public static Assumption? Read(string? value)
        => value?.Split(':') is [{ Length: > 0 } user, { Length: > 0 } suite, var name]
            && Enum.TryParse(name, out Role role) && Enum.IsDefined(role)
                ? new() { UserId = user, SuiteId = suite, Role = role }
                : null;

    /// <summary>Writes it as text, to be kept.</summary>
    /// <returns>The text.</returns>
    public string Write()
        => $"{UserId}:{SuiteId}:{Role}";
}
