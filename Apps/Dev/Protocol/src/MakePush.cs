namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Keeps the files of a change's copy on a runner as a commit built on the one its work started from, packed with only
/// what Dev lacks of it. The pack stays until <see cref="EndPush" />, as it would not be made the same twice.
/// </summary>
public sealed record MakePush : IRequest<PushMade>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether work goes on in the copy, so that a very large file still being written is left for later.</summary>
    public bool IsUnderWay { get; init; } = false;

    /// <summary>Whether Dev no longer has what was pushed before, so that all since the work's start is packed.</summary>
    public bool IsFromStart { get; init; } = false;
}

/// <summary>
/// Gets the pack of a change that was made but never arrived, or none.
/// </summary>
public sealed record FindPush : IRequest<PushMade>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}

/// <summary>
/// Says that a push arrived, or that it is given up.
/// </summary>
public sealed record EndPush : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The commit Dev has now, or null when the pack is given up.</summary>
    public string? Commit { get; init; }
}

/// <summary>
/// A push ready to be sent.
/// </summary>
public sealed record PushMade
{
    /// <summary>The product.</summary>
    public string ProductId { get; init; } = "";

    /// <summary>The commit, or null when nothing differs from what the work started from.</summary>
    public string? Commit { get; init; }

    /// <summary>The commit the work started from.</summary>
    public string Base { get; init; } = "";

    /// <summary>The size of its pack in bytes, zero when Dev has the commit already.</summary>
    public long Size { get; init; }
}
