namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The shape the AI's answer to a question must have, which is checked before the answer is handed back as JSON.
/// </summary>
public sealed record AnswerShape
{
    /// <summary>The JSON Schema of the answer, whose root is an object.</summary>
    public required JsonElement Schema { get; init; }

    /// <summary>The only values that texts of the answer may have, by the path of the property.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Allowed { get; init; } = new Dictionary<string, IReadOnlyList<string>>();
}
