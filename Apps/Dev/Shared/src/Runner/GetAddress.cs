namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks Dev the address it is at now, which a runner asks at the address it knows. It takes no sign-in, so that a runner
/// registered nowhere can learn it too.
/// </summary>
public sealed record GetAddress : IRequest<CurrentAddress>;

/// <summary>The address Dev is at.</summary>
public sealed record CurrentAddress
{
    /// <summary>The address.</summary>
    public required string Url { get; init; }
}
