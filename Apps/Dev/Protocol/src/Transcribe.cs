namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Turns recorded speech into text.
/// </summary>
public sealed record Transcribe : IRequest<TextResult>
{
    /// <summary>A WAV file on the server.</summary>
    public required string AudioPath { get; init; }
}
