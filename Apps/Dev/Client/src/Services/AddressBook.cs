namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What addresses of suites and what is in them name. The page and the sidebar ask about the same one at once.
/// </summary>
internal interface IAddressBook
{
    /// <summary>Finds what an address names.</summary>
    /// <param name="path">The path within Dev, without its query.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>What it names.</returns>
    /// <exception cref="DevError">It names nothing the viewer may see, or the server did not answer.</exception>
    Task<ResolvedAddress> Find(string path, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="api">The server.</param>
internal sealed class AddressBook(IDevApi api) : IAddressBook
{
    private string? asked;

    private Task<ResolvedAddress>? answer;

    /// <inheritdoc />
    public async Task<ResolvedAddress> Find(string path, CancellationToken cancellation = default)
    {
        // Only the last is kept: what an address names can change with any renaming.
        // A suite's address opens its product only while it is a single product suite, so that answer is not kept.
        bool isSuite = path.IsSuiteRoot;
        bool isKnown = answer is { IsFaulted: false, IsCanceled: false }
            && ((asked == path && !(isSuite && answer.IsCompleted)) || (!isSuite && answer.IsCompleted && answer.Result.Path == path));
        if (!isKnown)
        {
            (asked, answer) = (path, api.Send(new ResolveAddress { Path = path }, cancellation));
        }

        return await answer!;
    }
}

/// <summary>What a path within Dev says by its form alone.</summary>
internal static class AddressPaths
{
    extension(string path)
    {
        /// <summary>Gets a value indicating whether it may name a suite or what is in one, rather than a page of Dev's own.</summary>
        public bool IsEntity => path.Split('/') is not ([""] or ["_", "agents" or "runners" or "not-found"] or ["_", "runs", _]);

        /// <summary>Gets a value indicating whether it is a suite's address, which opens the suite or its single product.</summary>
        public bool IsSuiteRoot => !path.EndsWith(".git", StringComparison.Ordinal) && path.Split('/') is [{ Length: > 0 } and not "_"] or ["_", "suites", _];
    }
}
