namespace Markwardt.Portal.Modules;

/// <summary>
/// The zip a module writes what it holds about an account into, for Download My Data.
/// </summary>
public interface IPortalExport
{
    /// <summary>Starts a file in the zip. The stream of the one before must be closed first.</summary>
    /// <param name="path">The path in the zip, with forward slashes, under a folder of the module's own.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>
    /// The stream to write the file into. It leads straight to whoever downloads the zip, so it is only written to and
    /// closed asynchronously.
    /// </returns>
    Task<Stream> Create(string path, CancellationToken cancellation = default);
}
