namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The little of git's own protocol a runner speaks with Dev: it asks for one commit without those before it, naming the
/// commits it has, and is answered with a pack of only what none of them holds. The runner sends the request itself,
/// so that git is never given the runner's token.
/// </summary>
internal interface IPackProtocol
{
    /// <summary>Writes a request.</summary>
    /// <param name="commit">The commit wanted.</param>
    /// <param name="had">The commits there are, each without those before it.</param>
    /// <returns>The body of the request.</returns>
    byte[] Ask(string commit, IReadOnlyList<string> had);

    /// <summary>Gets the pack out of an answer.</summary>
    /// <param name="answer">The body of the answer.</param>
    /// <param name="cancellation">Cancels the reading.</param>
    /// <returns>The pack as it arrives.</returns>
    /// <exception cref="IOException">It is no such answer.</exception>
    Task<Stream> Open(Stream answer, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class PackProtocol : IPackProtocol
{
    /// <inheritdoc />
    public byte[] Ask(string commit, IReadOnlyList<string> had)
    {
        StringBuilder request = new();
        void Line(string text)
            => request.Append(CultureInfo.InvariantCulture, $"{text.Length + 5:x4}{text}\n");

        Line($"want {commit} side-band-64k ofs-delta thin-pack shallow no-progress agent=dev-runner");
        foreach (string known in had)
        {
            Line($"shallow {known}");
        }

        Line("deepen 1");
        request.Append("0000");
        foreach (string known in had)
        {
            Line($"have {known}");
        }

        Line("done");
        return Encoding.ASCII.GetBytes(request.ToString());
    }

    /// <inheritdoc />
    public async Task<Stream> Open(Stream answer, CancellationToken cancellation = default)
    {
        PackStream pack = new(answer);
        await pack.Begin(cancellation);
        return pack;
    }
}
