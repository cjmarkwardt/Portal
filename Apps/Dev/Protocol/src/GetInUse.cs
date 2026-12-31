namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What of the computer engines' work uses now.
/// </summary>
public sealed record GetInUse : IRequest<LocalUse>
{
    /// <summary>The suites kept on the computer, whose disks are measured.</summary>
    public IReadOnlyList<SuiteRef> Suites { get; init; } = [];
}
