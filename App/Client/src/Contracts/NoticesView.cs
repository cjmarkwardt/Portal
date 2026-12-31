namespace Markwardt.Portal.Api;

/// <summary>The notices of an account.</summary>
public sealed record NoticesView
{
    /// <summary>Gets them, the newest first.</summary>
    public IReadOnlyList<NoticeRow> Notices { get; init; } = [];
}
