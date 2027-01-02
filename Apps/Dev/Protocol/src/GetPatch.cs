namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What a change altered, as a patch without what binary files hold, cut where it is long.
/// </summary>
public sealed record GetPatch : IRequest<TextResult>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The change's line, from which its files are told apart.</summary>
    public string? LineId { get; init; }
}
