namespace Markwardt.Portal;

/// <summary>
/// Everything needed to run an app.
/// </summary>
internal sealed record AppLaunch
{
    /// <summary>Gets the identifier of the app.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the <c>dotnet</c> command.</summary>
    public required string Dotnet { get; init; }

    /// <summary>Gets the assembly to run.</summary>
    public required string Entry { get; init; }

    /// <summary>Gets the folder of the release.</summary>
    public required string Folder { get; init; }

    /// <summary>Gets the variables set for the app.</summary>
    public required IReadOnlyDictionary<string, string> Variables { get; init; }

    /// <summary>Gets the file of the environment variables.</summary>
    public required string VariablesFile { get; init; }

    /// <summary>Gets the file output goes to.</summary>
    public required string LogFile { get; init; }
}
