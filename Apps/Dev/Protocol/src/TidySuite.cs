namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Removes what a suite's disk and the machine keep that nothing needs any longer, and gives the space back.
/// </summary>
public sealed record TidySuite : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The commits of each product that must stay though no line may reach them, such as those of releases.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Keep { get; init; } = new Dictionary<string, IReadOnlyList<string>>();
}
