namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Turns a suite into a single product suite or back, which answers the address to show then.
/// </summary>
public sealed record SetSingleProduct : IRequest<TextResult>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>Whether it is to show only its one product.</summary>
    public required bool IsSingle { get; init; }
}
