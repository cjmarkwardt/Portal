namespace Markwardt.Portal.Sdk;

/// <summary>
/// The contents of <c>portal-app.json</c>, which describes an app to the portal.
/// </summary>
public sealed partial record PortalManifest
{
    /// <summary>Gets the permanent identifier of the app: lowercase letters, digits and hyphens, starting with a letter.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name shown to users.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a short description shown to users.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Gets the file name of the assembly to run.</summary>
    public required string Entry { get; init; }

    /// <summary>Gets the paths anyone may open without signing in: exact paths, or prefixes ending in <c>/*</c>.</summary>
    public IReadOnlyList<string> PublicPaths { get; init; } = [];

    /// <summary>Gets the permissions roles can grant.</summary>
    public IReadOnlyList<ManifestPermission> Permissions { get; init; } = [];

    /// <summary>Gets the settings the administrator fills in.</summary>
    public IReadOnlyList<ManifestSetting> Settings { get; init; } = [];

    /// <summary>
    /// Reads and checks a manifest.
    /// </summary>
    /// <param name="json">The text of the file.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="FormatException">The text is not a valid manifest.</exception>
    public static PortalManifest Parse(string json)
    {
        PortalManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<PortalManifest>(json, new JsonSerializerOptions(PortalProtocol.Json) { AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip })
                ?? throw new FormatException("The manifest is empty.");
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The manifest is not valid: {exception.Message}", exception);
        }

        manifest.Validate();
        return manifest;
    }

    [GeneratedRegex(@"^[a-z][a-z0-9-]{0,39}\z")]
    private static partial Regex Identifier();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,150}\.dll\z")]
    private static partial Regex AssemblyName();

    private void Validate()
    {
        if (Id is null || !Identifier().IsMatch(Id))
        {
            throw new FormatException("The id must be up to 40 lowercase letters, digits and hyphens, starting with a letter.");
        }

        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 80)
        {
            throw new FormatException("The name is required and can have up to 80 characters.");
        }

        if (Entry is null || !AssemblyName().IsMatch(Entry))
        {
            throw new FormatException("The entry must be the file name of a .dll at the root of the package.");
        }

        if (Description is null || PublicPaths is null || Permissions is null || Settings is null)
        {
            throw new FormatException("Lists and the description cannot be null.");
        }

        if (PublicPaths.Any(path => path is null || !path.StartsWith('/') || (path.Contains('*') && (!path.EndsWith("/*", StringComparison.Ordinal) || path.IndexOf('*') != path.Length - 1))))
        {
            throw new FormatException("A public path starts with / and may only end with /*.");
        }

        CheckIds("permission", Permissions.Select(permission => permission?.Id));
        CheckIds("setting", Settings.Select(setting => setting?.Id));
        if (Permissions.Any(permission => permission.Id == "access"))
        {
            throw new FormatException("The permission id 'access' is reserved: every app has it.");
        }

        if (Permissions.Any(permission => string.IsNullOrWhiteSpace(permission.Name)) || Settings.Any(setting => string.IsNullOrWhiteSpace(setting.Name)))
        {
            throw new FormatException("Every permission and setting needs a name.");
        }
    }

    private void CheckIds(string kind, IEnumerable<string?> ids)
    {
        HashSet<string> seen = [];
        foreach (string? id in ids)
        {
            if (id is null || !Identifier().IsMatch(id) || !seen.Add(id))
            {
                throw new FormatException($"Each {kind} needs a unique id of lowercase letters, digits and hyphens.");
            }
        }
    }
}
