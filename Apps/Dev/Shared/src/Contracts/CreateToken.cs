namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Makes a download token, which is shown once.
/// </summary>
public sealed record CreateToken : IRequest<TextResult>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>What it is for.</summary>
    public required string Name { get; init; }
}
