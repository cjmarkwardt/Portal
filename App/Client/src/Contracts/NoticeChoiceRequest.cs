namespace Markwardt.Portal.Api;

/// <summary>Turns a kind of notice on or off.</summary>
public sealed record NoticeChoiceRequest
{
    /// <summary>Gets the module it is of, empty for the portal.</summary>
    public required string Module { get; init; }

    /// <summary>Gets its identifier within the module.</summary>
    public required string Id { get; init; }

    /// <summary>Gets a value indicating whether it is to be on.</summary>
    public required bool IsOn { get; init; }
}
