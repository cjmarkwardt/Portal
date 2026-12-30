namespace Markwardt.Portal.Dev;

/// <summary>That the provider refuses work with one model until a time, while the engine does other work.</summary>
internal sealed record ModelBlock
{
    /// <summary>Gets or sets what the full limit is limited to, as the provider names it.</summary>
    public required string Scope { get; set; }

    /// <summary>Gets or sets until when.</summary>
    public required DateTimeOffset Until { get; set; }
}
