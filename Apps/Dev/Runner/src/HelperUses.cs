namespace Markwardt.Portal.Dev.Runner;

/// <summary>Gathers what the helpers of a job used until Dev is told of it.</summary>
internal interface IHelperUses
{
    /// <summary>Gets a value indicating whether there is something Dev was not told.</summary>
    bool HasNews { get; }

    /// <summary>Gets a value indicating whether the engine of a helper wanted a sign-in or a tool, told or not.</summary>
    bool IsUnavailable { get; }

    /// <summary>Adds to it.</summary>
    /// <param name="use">What a helper used.</param>
    void Add(HelperUse use);

    /// <summary>Gives what Dev was not told yet, which it then is.</summary>
    /// <returns>What each helper used.</returns>
    IReadOnlyList<HelperUse> Take();
}

/// <inheritdoc />
internal sealed class HelperUses : IHelperUses
{
    private readonly Dictionary<string, HelperUse> uses = [];

    /// <inheritdoc />
    public bool HasNews => uses.Count > 0;

    /// <inheritdoc />
    public bool IsUnavailable { get; private set; }

    /// <inheritdoc />
    public void Add(HelperUse use)
    {
        IsUnavailable |= use.IsUnavailable;
        uses[use.Name] = !uses.TryGetValue(use.Name, out HelperUse? before) ? use : use with
        {
            Tokens = before.Tokens + use.Tokens,
            Windows = [.. before.Windows.Where(window => use.Windows.All(later => later.Name != window.Name)), .. use.Windows],
            IsLimit = before.IsLimit || use.IsLimit,
            ResetsAt = use.ResetsAt ?? before.ResetsAt,
            IsUnavailable = before.IsUnavailable || use.IsUnavailable,
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<HelperUse> Take()
    {
        HelperUse[] taken = [.. uses.Values];
        uses.Clear();
        return taken;
    }
}
