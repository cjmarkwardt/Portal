namespace Markwardt.Portal;

/// <summary>
/// Checks the names people give themselves.
/// </summary>
internal static class PersonName
{
    /// <summary>Returns the name without surrounding spaces.</summary>
    /// <exception cref="PortalException">It is too long or more than one line.</exception>
    public static string Of(string? name)
    {
        string trimmed = (name ?? string.Empty).Trim();
        return trimmed.Length <= 80 && !trimmed.Any(char.IsControl) ? trimmed : throw new PortalException("A name is one line of up to 80 characters.");
    }
}
