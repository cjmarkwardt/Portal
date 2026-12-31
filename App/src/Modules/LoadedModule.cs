namespace Markwardt.Portal;

/// <summary>
/// A module whose files are in place.
/// </summary>
internal sealed record LoadedModule
{
    /// <summary>Gets the module.</summary>
    public required BuiltInModule Module { get; init; }

    /// <summary>Gets the folder its files were written to.</summary>
    public required string Folder { get; init; }

    /// <summary>Gets the folder of its files, such as settings and static files.</summary>
    public string Files => Path.Combine(Folder, "files");

    /// <summary>Gets the folder of its worker's program, when it has one.</summary>
    public string Worker => Path.Combine(Folder, "worker");
}
