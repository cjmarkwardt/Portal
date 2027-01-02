namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A runner's answer to what it was asked.
/// </summary>
public sealed record ReportAnswer : IRequest<Done>
{
    /// <summary>The question.</summary>
    public required string QueryId { get; init; }

    /// <summary>What a question waits for, or empty once it no longer does; the answer then follows by itself. Null with an answer.</summary>
    public string? Activity { get; init; }

    /// <summary>The models.</summary>
    public ModelList? Models { get; init; }

    /// <summary>The services linked to the account.</summary>
    public ConnectorList? Connectors { get; init; }

    /// <summary>How the sign-in is.</summary>
    public ProviderState? Account { get; init; }

    /// <summary>What is used of the subscription.</summary>
    public IReadOnlyList<UsageWindow> Usage { get; init; } = [];

    /// <summary>Why it could not be answered.</summary>
    public string? Problem { get; init; }

    /// <summary>The AI's answer.</summary>
    public string? Text { get; init; }

    /// <summary>The model that answered, or null when that is not known.</summary>
    public string? Model { get; init; }

    /// <summary>The tokens it took.</summary>
    public long Tokens { get; init; } = 0;

    /// <summary>The images made, also where a problem says that they could not be sent, as they count all the same.</summary>
    public IReadOnlyList<MadeImage> Images { get; init; } = [];

    /// <summary>The image models named that the service no longer offers.</summary>
    public IReadOnlyList<string> GoneModels { get; init; } = [];
}
