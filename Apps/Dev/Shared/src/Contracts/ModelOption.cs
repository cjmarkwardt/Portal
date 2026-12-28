namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A model an engine offers: one kept at a version, or a family that always runs its newest version.
/// </summary>
public sealed record ModelOption
{
    /// <summary>The model, or a model with its version, such as <c>opus 5.6</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The efforts it may run at.</summary>
    public IReadOnlyList<string> Efforts { get; init; } = [];

    /// <summary>The model without its version.</summary>
    [JsonIgnore]
    public string Family => VersionAt is { } space ? Name[..space] : Name;

    /// <summary>The version it is kept at, or null for the newest.</summary>
    [JsonIgnore]
    public string? Version => VersionAt is { } space ? Name[(space + 1)..] : null;

    /// <summary>Gets the effort it runs at: the first of those asked for that it allows, else medium, else its first.</summary>
    /// <param name="wanted">The efforts asked for, the most wanted first.</param>
    /// <returns>The effort, or null when it has none.</returns>
    public string? EffortFor(params IReadOnlyList<string?> wanted)
        => wanted.Append("medium").FirstOrDefault(effort => effort is not null && Efforts.Contains(effort)) ?? (Efforts.Count > 0 ? Efforts[0] : null);

    // A version is a last word that starts with a digit, which no word of a model's own name does.
    private int? VersionAt => Name.LastIndexOf(' ') is > 0 and int space && space + 1 < Name.Length && char.IsAsciiDigit(Name[space + 1]) ? space : null;
}
