namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a secret.
/// </summary>
public sealed record RemoveSecret : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The secret.</summary>
    public required string SecretId { get; init; }
}
