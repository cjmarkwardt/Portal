namespace Markwardt.Portal.Api;

/// <summary>
/// A message to send.
/// </summary>
public sealed record SendMessageRequest
{
    /// <summary>Gets the text.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the identifiers of the uploaded files that go with it.</summary>
    public IReadOnlyList<string>? Files { get; init; }
}
