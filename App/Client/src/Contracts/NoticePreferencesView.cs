namespace Markwardt.Portal.Api;

/// <summary>The kinds of notices an account can turn on or off.</summary>
public sealed record NoticePreferencesView
{
    /// <summary>Gets them.</summary>
    public IReadOnlyList<NoticeKindRow> Kinds { get; init; } = [];
}
