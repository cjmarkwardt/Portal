namespace Markwardt.Portal.Dev;

/// <summary>The titles and labels the AI gives changes; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IChangeDescriber
{
    /// <summary>What asks the AI for a title and labels with its answer.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>The lines, none of them blank, or nothing when a person has settled both.</returns>
    string Ask(SuiteState suite, ChangeData change);

    /// <summary>Gets the names of the labels the AI chooses from.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>The names, none when it chooses none.</returns>
    IReadOnlyList<string> Labels(SuiteState suite, ChangeData change);

    /// <summary>Gives a change the title and labels of an answer, leaving what a person set.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="title">The title, or null for none.</param>
    /// <param name="labels">The names of the labels, or null when the answer does not say.</param>
    void Apply(SuiteState suite, ChangeData change, string? title, IReadOnlyList<string>? labels);
}

/// <inheritdoc />
/// <param name="voices">Keeps people out of titles.</param>
internal sealed class ChangeDescriber(IVoices voices) : IChangeDescriber
{
    private readonly int mostOfAChange = 3;

    /// <inheritdoc />
    public string Ask(SuiteState suite, ChangeData change)
    {
        IReadOnlyList<string> names = Labels(suite, change);
        List<string> lines =
        [
            .. change.HasOwnTitle ? (string[])[] : ["- title: what the change is, in at most ten words"],
            .. names.Count == 0 ? (string[])[] : [$"- labels: up to {mostOfAChange} of these that fit it, or none: {string.Join(", ", names)}"],
        ];
        return lines.Count == 0 ? "" : string.Join('\n', lines.Prepend("Describe the change as it now stands in your answer:"));
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Labels(SuiteState suite, ChangeData change)
        => MayLabel(change) ? [.. Applicable(suite, change).Select(label => label.Name).Distinct()] : [];

    /// <inheritdoc />
    public void Apply(SuiteState suite, ChangeData change, string? title, IReadOnlyList<string>? labels)
    {
        if (!change.HasOwnTitle && voices.Unnamed(Bare(title ?? "")) is { Length: > 0 } text)
        {
            change.Title = text.Length <= 100 ? text : text[..100];
        }

        if (labels is not null && MayLabel(change))
        {
            change.LabelIds =
            [
                .. labels
                    .Select(name => Applicable(suite, change).FirstOrDefault(label => label.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))?.Id)
                    .OfType<string>()
                    .Distinct()
                    .Take(mostOfAChange),
            ];
            change.OwnLabels = false;
        }
    }

    // Labels a person chose stay, as do those from before it was noted who chose them.
    private bool MayLabel(ChangeData change)
        => change.OwnLabels == false || (change.OwnLabels is null && change.LabelIds.Count == 0);

    private IEnumerable<LabelData> Applicable(SuiteState suite, ChangeData change)
        => suite.Data.Labels.Where(label => label.ProductId is null || label.ProductId == change.ProductId);

    // A title is one plain line.
    private string Bare(string value)
        => value.Trim().Split('\n')[0].Trim(' ', '\t', '\r', '"', '\'', '*', '_', '`', '#', '.');
}
