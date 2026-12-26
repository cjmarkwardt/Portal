namespace Markwardt.Portal;

/// <summary>
/// What a module's web app is built with.
/// </summary>
internal sealed record ModuleOptions
{
    /// <summary>Gets the name of the module.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the folder of its data.</summary>
    public required string DataFolder { get; init; }

    /// <summary>Gets the values of its settings.</summary>
    public required IReadOnlyDictionary<string, string> Settings { get; init; }

    /// <summary>Gets the portal's services for it.</summary>
    public required IPortal Portal { get; init; }

    /// <summary>Gets where its requests come from.</summary>
    public required IServer Server { get; init; }

    /// <summary>Gets where its log goes, if anywhere.</summary>
    public ILoggerProvider? Log { get; init; }
}
