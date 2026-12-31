namespace Markwardt.Portal.Dev;

/// <summary>The personal access tokens of accounts; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IGitTokens
{
    /// <summary>An account's tokens.</summary>
    /// <param name="userId">The account.</param>
    /// <returns>The tokens, newest first.</returns>
    IReadOnlyList<GitTokenData> Of(string userId);

    /// <summary>Makes one, keeping only its hash.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="name">What it is for.</param>
    /// <returns>The token, which nothing can tell again.</returns>
    /// <exception cref="DevException">It has no name, or the account has as many as it may.</exception>
    string Create(string userId, string name);

    /// <summary>Revokes one of an account's tokens.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="id">The token.</param>
    /// <exception cref="DevException">The account has no such token.</exception>
    void Revoke(string userId, string id);

    /// <summary>Revokes every token of an account.</summary>
    /// <param name="userId">The account.</param>
    void Forget(string userId);

    /// <summary>Whose a token is, whether or not that account may still log in.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The account, or null for a token that is not in force.</returns>
    string? Owner(string token);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="time">The clock.</param>
internal sealed class GitTokens(IStore store, TimeProvider time) : IGitTokens
{
    private readonly string start = "devgit_";
    private readonly int most = 20;

    /// <inheritdoc />
    public IReadOnlyList<GitTokenData> Of(string userId)
        => [.. store.Global.GitTokens.Where(token => token.UserId == userId).OrderByDescending(token => token.Created).ThenBy(token => token.Name, StringComparer.OrdinalIgnoreCase)];

    /// <inheritdoc />
    public string Create(string userId, string name)
    {
        string purpose = name.Trim();
        if (purpose.Length is 0 or > 80)
        {
            throw new DevException("Give the token a name of at most 80 characters.");
        }

        if (Of(userId).Count >= most)
        {
            throw new DevException($"An account has at most {most} tokens. Revoke one first.");
        }

        string token = start + Ids.Secret();
        store.Global.GitTokens.Add(new() { Id = Ids.New(), UserId = userId, Name = purpose, Created = time.GetUtcNow(), Hash = Ids.Hash(token) });
        return token;
    }

    /// <inheritdoc />
    public void Revoke(string userId, string id)
    {
        if (store.Global.GitTokens.Find(id)?.UserId != userId)
        {
            throw DevException.Missing("The token");
        }

        store.Global.GitTokens.Remove(id);
    }

    /// <inheritdoc />
    public void Forget(string userId)
    {
        foreach (GitTokenData token in Of(userId))
        {
            store.Global.GitTokens.Remove(token.Id);
        }
    }

    /// <inheritdoc />
    public string? Owner(string token)
    {
        if (!token.StartsWith(start, StringComparison.Ordinal) || token.Length > 100)
        {
            return null;
        }

        string hash = Ids.Hash(token);
        return store.Global.GitTokens.FirstOrDefault(item => item.Hash == hash)?.UserId;
    }
}
