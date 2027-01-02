namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A model an engine offers: one kept at a version, or a family that always runs its newest version.
/// </summary>
public sealed record ModelOption
{
    /// <summary>The model, or a model with its version, such as <c>opus 5.6</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The efforts it may run at.</summary>
    public IReadOnlyList<string> Efforts { get; init; } = [];

    /// <summary>For an image model, whether it cannot make a transparent background.</summary>
    public bool IsOpaque { get; init; }

    /// <summary>The model without its version.</summary>
    [JsonIgnore]
    public string Family => VersionAt is { } space ? Name[..space] : Name;

    /// <summary>The version it is kept at, or null for the newest.</summary>
    [JsonIgnore]
    public string? Version => VersionAt is { } space ? Name[(space + 1)..] : null;

    /// <summary>Gets the effort it runs at: the first of those asked for that it allows, else medium, else its first.</summary>
    /// <param name="wanted">The efforts asked for, the most wanted first.</param>
    /// <returns>The effort, or null when it has none.</returns>
    public string? EffortFor(params IReadOnlyList<string?> wanted)
        => wanted.Append("medium").FirstOrDefault(effort => effort is not null && Efforts.Contains(effort)) ?? (Efforts.Count > 0 ? Efforts[0] : null);

    // A version is a last word that starts with a digit, which no word of a model's own name does.
    private int? VersionAt => Name.LastIndexOf(' ') is > 0 and int space && space + 1 < Name.Length && char.IsAsciiDigit(Name[space + 1]) ? space : null;
}

/// <summary>
/// How models and efforts are shown, and which of them run.
/// </summary>
public static class ModelOptionExtensions
{
    extension(string name)
    {
        /// <summary>Gets a model or effort as it is shown, with its words capitalized.</summary>
        public string Capitalized => string.Join(' ', name.TrimStart(GeneralChoice.Mark).Split(' ').Select(part => string.Join('-', part.Split('-').Select(Word))));
    }

    extension(IReadOnlyList<ModelOption> models)
    {
        /// <summary>Gets what runs on an engine with these models: what is asked for, else the engine's default, as the models allow.</summary>
        /// <param name="model">The model asked for.</param>
        /// <param name="effort">The effort asked for.</param>
        /// <param name="defaultModel">The engine's default model.</param>
        /// <param name="defaultEffort">The engine's default effort.</param>
        /// <returns>The model and effort, which are those asked for when there are no models to go by.</returns>
        public (string? Model, string? Effort) Settings(string? model, string? effort, string? defaultModel, string? defaultEffort)
        {
            if (models.Count == 0)
            {
                return (model, effort);
            }

            ModelOption option = models.FirstOrDefault(item => item.Name == model)
                ?? models.FirstOrDefault(item => item.Name == defaultModel)
                ?? models[0];
            return (option.Name, option.Efforts.Count == 0 ? effort : option.EffortFor(effort, defaultEffort));
        }
    }

    private static string Word(string word)
        => word switch
        {
            "" => word,
            "gpt" => "GPT",
            "xhigh" => "XHigh",
            _ => $"{char.ToUpperInvariant(word[0])}{word[1..]}",
        };
}
