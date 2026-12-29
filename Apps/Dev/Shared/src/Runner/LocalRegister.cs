namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Has the runner of this computer register under the account that made the code.
/// </summary>
public sealed record LocalRegister : IRequest<IdResult>
{
    /// <summary>The code.</summary>
    public required string Code { get; init; }
}
