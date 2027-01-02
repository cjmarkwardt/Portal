namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Takes in a state a runner sent as a pack of git, once it is checked: it must be built on the commit its job was given
/// and hold nothing that git or a computer would take for something else. It is kept beside the change until the next.
/// </summary>
public sealed record TakePush : IRequest<PushReceived>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The change, or what stands for it.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The commit the job was given, or null for what the change has now.</summary>
    public string? Base { get; init; }

    /// <summary>The commit sent.</summary>
    public required string Commit { get; init; }

    /// <summary>The pack, a file on the server.</summary>
    public required string Pack { get; init; }
}
