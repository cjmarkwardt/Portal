namespace Markwardt.Portal.Dev.Tests;

/// <summary>A product's repository as Dev serves it to runners, with git itself answering what is fetched.</summary>
internal sealed class DevStand
{
    private readonly string repository;
    private readonly Dictionary<string, byte[]> large = [];
    private string? last;

    /// <summary>Creates one.</summary>
    /// <param name="folder">Where the repository goes.</param>
    public DevStand(string folder)
    {
        repository = folder;
        Mock<IDevClient> client = new();
        client.Setup(item => item.Read(It.IsAny<string>(), It.IsAny<ReadOnlyMemory<byte>?>(), It.IsAny<long>(), It.IsAny<Func<Stream, CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns((string path, ReadOnlyMemory<byte>? request, long offset, Func<Stream, CancellationToken, Task> take, CancellationToken cancellation) => Answer(path, request, offset, take, cancellation));
        Client = client.Object;
        Git(["init", "--bare", "--quiet", folder]).GetAwaiter().GetResult();
    }

    /// <summary>What a runner talks to.</summary>
    public IDevClient Client { get; }

    /// <summary>The bytes sent for each thing asked, in order.</summary>
    public ConcurrentQueue<(string Path, long Offset, long Sent)> Sent { get; } = new();

    /// <summary>How many bytes of the next answer arrive before it is cut off.</summary>
    public int? CutsAfter { get; set; }

    /// <summary>Gets the identifier of a large file's content.</summary>
    public string Id(byte[] content)
        => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Makes a state holding exactly these files.</summary>
    /// <param name="files">The files by path; those beginning with <c>large:</c> are kept by pointer, with <c>link:</c> are links.</param>
    public async Task<SourceState> Commit(params (string Path, string Content)[] files)
    {
        StringBuilder entries = new();
        foreach ((string path, string content) in files)
        {
            string stored = content;
            if (content.StartsWith("large:", StringComparison.Ordinal))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(content["large:".Length..]);
                large[Id(bytes)] = bytes;
                stored = $"version https://git-lfs.github.com/spec/v1\noid sha256:{Id(bytes)}\nsize {bytes.Length}\n";
            }

            string blob = (await Git(["--git-dir", repository, "hash-object", "-w", "--stdin"], stored.StartsWith("link:", StringComparison.Ordinal) ? stored["link:".Length..] : stored)).Trim();
            entries.Append(CultureInfo.InvariantCulture, $"{(stored.StartsWith("link:", StringComparison.Ordinal) ? "120000" : path.EndsWith(".sh", StringComparison.Ordinal) ? "100755" : "100644")} {blob}\t{path}\n");
        }

        string index = Path.Combine(repository, "made");
        File.Delete(index);
        Dictionary<string, string> own = new() { ["GIT_INDEX_FILE"] = index };
        await Git(["--git-dir", repository, "update-index", "--index-info"], entries.ToString(), own);
        string tree = (await Git(["--git-dir", repository, "write-tree"], null, own)).Trim();
        last = (await Git(["--git-dir", repository, "-c", "user.name=d", "-c", "user.email=d@example.com", "commit-tree", tree, "-m", "State", .. last is null ? Array.Empty<string>() : ["-p", last]])).Trim();
        await Git(["--git-dir", repository, "update-ref", $"refs/heads/{last}", last]);
        return new() { ProductId = "product", Name = "App", LineId = "line", Commit = last };
    }

    private async Task Answer(string path, ReadOnlyMemory<byte>? request, long offset, Func<Stream, CancellationToken, Task> take, CancellationToken cancellation)
    {
        byte[] answer = request is { } asked ? await Serve(asked, cancellation) : large[path[(path.LastIndexOf('/') + 1)..]][(int)offset..];
        int sent = Math.Min(answer.Length, CutsAfter ?? answer.Length);
        bool isCut = CutsAfter is not null;
        CutsAfter = null;
        Sent.Enqueue((path, offset, sent));
        await using Cut content = new(answer[..sent], isCut);
        await take(content, cancellation);
    }

    private async Task<byte[]> Serve(ReadOnlyMemory<byte> request, CancellationToken cancellation)
    {
        using Process git = Process.Start(new ProcessStartInfo("git", ["upload-pack", "--stateless-rpc", repository]) { RedirectStandardInput = true, RedirectStandardOutput = true })!;
        await git.StandardInput.BaseStream.WriteAsync(request, cancellation);
        git.StandardInput.Close();
        using MemoryStream answer = new();
        await git.StandardOutput.BaseStream.CopyToAsync(answer, cancellation);
        await git.WaitForExitAsync(cancellation);
        return answer.ToArray();
    }

    private async Task<string> Git(IReadOnlyList<string> arguments, string? input = null, IReadOnlyDictionary<string, string>? environment = null)
    {
        ProcessStartInfo start = new("git", arguments) { RedirectStandardInput = true, RedirectStandardOutput = true };
        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using Process git = Process.Start(start)!;
        await git.StandardInput.WriteAsync(input);
        git.StandardInput.Close();
        string output = await git.StandardOutput.ReadToEndAsync();
        await git.WaitForExitAsync();
        Assert.Equal(0, git.ExitCode);
        return output;
    }

    private sealed class Cut(byte[] content, bool isCut) : MemoryStream(content)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => await base.ReadAsync(buffer, cancellationToken) is > 0 and int count ? count : isCut ? throw new IOException("The connection dropped.") : 0;
    }
}
