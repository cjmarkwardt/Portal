namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Another change, to link to.
/// </summary>
public sealed record ChangeLink
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Its number.</summary>
    public required int Number { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>Its title.</summary>
    public required string Title { get; init; }
}
