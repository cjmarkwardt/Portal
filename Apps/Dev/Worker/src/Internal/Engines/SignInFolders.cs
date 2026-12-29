namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Where each sign-in is kept, so that engines with subscriptions of their own can work at the same time.
/// </summary>
internal interface ISignInFolders
{
    /// <summary>Gets the variables that make a provider's tool use a sign-in.</summary>
    /// <param name="signIn">The sign-in, or null for the machine's own.</param>
    /// <returns>The variables, or null when the tool is left as it is.</returns>
    IReadOnlyDictionary<string, string>? Variables(string? signIn);

    /// <summary>Gets the folder Claude Code keeps a sign-in in.</summary>
    /// <param name="signIn">The sign-in, or null for the machine's own.</param>
    /// <returns>The folder, or null for its usual one.</returns>
    string? Claude(string? signIn);

    /// <summary>Gets the folder Codex keeps a sign-in in.</summary>
    /// <param name="signIn">The sign-in, or null for the machine's own.</param>
    /// <returns>The folder, or null for its usual one.</returns>
    string? Codex(string? signIn);

    /// <summary>Gets the folder Live AI keeps the sessions of a sign-in in.</summary>
    /// <param name="signIn">The sign-in, or null for the machine's own.</param>
    /// <returns>The folder.</returns>
    string Sessions(string? signIn);

    /// <summary>Removes a sign-in with all it keeps.</summary>
    /// <param name="signIn">The sign-in.</param>
    void Delete(string signIn);
}

/// <inheritdoc />
/// <param name="options">Says where the worker keeps its data.</param>
internal sealed class SignInFolders(WorkerOptions options) : ISignInFolders
{
    /// <inheritdoc />
    public IReadOnlyDictionary<string, string>? Variables(string? signIn)
        => signIn is null ? null : new Dictionary<string, string> { ["CLAUDE_CONFIG_DIR"] = Claude(signIn)!, ["CODEX_HOME"] = Codex(signIn)! };

    /// <inheritdoc />
    public string? Claude(string? signIn)
        => signIn is null ? null : Made(signIn, "claude");

    /// <inheritdoc />
    public string? Codex(string? signIn)
        => signIn is null ? null : Made(signIn, "codex");

    /// <inheritdoc />
    public string Sessions(string? signIn)
        => signIn is null ? Path.Combine(options.Data, "liveai") : Made(signIn, "liveai");

    /// <inheritdoc />
    public void Delete(string signIn)
    {
        string folder = Folder(signIn);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    }

    private string Folder(string signIn)
        => Path.Combine(options.Data, "sign-ins", signIn.AsId());

    // Codex refuses a home that is not there, and what is signed in is for this user alone.
    private string Made(string signIn, string name)
    {
        string folder = Path.Combine(Folder(signIn), name);
        if (!Directory.Exists(folder))
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(folder);
            }
            else
            {
                Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        return folder;
    }
}
