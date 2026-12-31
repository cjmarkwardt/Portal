namespace Markwardt.Portal.Api;

/// <summary>A kind of notice, and whether an account has it on.</summary>
public sealed record NoticeKindRow
{
    /// <summary>Gets the module it is of, empty for the portal.</summary>
    public required string Module { get; init; }

    /// <summary>Gets its identifier within the module.</summary>
    public required string Id { get; init; }

    /// <summary>Gets its name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a value indicating whether it is on.</summary>
    public bool IsOn { get; init; }
}
