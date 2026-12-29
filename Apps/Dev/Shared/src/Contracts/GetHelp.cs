namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The viewer's help chat in a suite.
/// </summary>
public sealed record GetHelp : IRequest<HelpView>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
