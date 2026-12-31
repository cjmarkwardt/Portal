namespace Markwardt.Portal;

/// <summary>
/// What holds for every account.
/// </summary>
internal static class AccountRules
{
    /// <summary>Gets how long an account that was never confirmed is kept, and its confirming link works.</summary>
    public static TimeSpan UnconfirmedLifetime { get; } = TimeSpan.FromDays(2);
}
