namespace Markwardt.Portal.Dev;

/// <summary>The titles and labels the AI gives changes; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IChangeDescriber
{
    /// <summary>What asks the AI to end its reply with a title and labels.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>The lines, none of them blank, or nothing when a person has settled both.</returns>
    string Ask(SuiteState suite, ChangeData change);

    /// <summary>Gives a change the title and labels a reply ends with, leaving what a person set.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="reply">The AI's reply.</param>
    /// <returns>The reply without those lines, which is the reply itself when it has none, and whether the title was taken.</returns>
    (string Text, bool Titled) Apply(SuiteState suite, ChangeData change, string reply);
}

/// <inheritdoc />
/// <param name="voices">Keeps people out of titles.</param>
internal sealed class ChangeDescriber(IVoices voices) : IChangeDescriber
{
    private readonly Regex titles = new(@"^[ \t*_`]*CHANGE-TITLE:[*_`]*(.*?)\r?$\n?", RegexOptions.Multiline);
    private readonly Regex labels = new(@"^[ \t*_`]*CHANGE-LABELS:[*_`]*(.*?)\r?$\n?", RegexOptions.Multiline);
    private readonly int mostOfAChange = 3;

    /// <inheritdoc />
    public string Ask(SuiteState suite, ChangeData change)
    {
        bool title = !change.HasOwnTitle;
        bool label = MayLabel(change) && Applicable(suite, change).Any();
        if (!title && !label)
        {
            return "";
        }

        List<string> lines = ["End your final reply with these lines, each on its own, describing the change as it now stands:"];
        if (title)
        {
            lines.Add("CHANGE-TITLE: what the change is, in at most ten words");
        }

        if (label)
        {
            lines.Add($"CHANGE-LABELS: up to {mostOfAChange} of the labels there are that fit it, separated by commas, or none");
            lines.Add($"The labels there are: {string.Join(", ", Applicable(suite, change).Select(item => item.Name))}. Name no others.");
        }

        return string.Join('\n', lines);
    }

    /// <inheritdoc />
    public (string Text, bool Titled) Apply(SuiteState suite, ChangeData change, string reply)
    {
        Match? title = titles.Matches(reply).LastOrDefault();
        Match? named = labels.Matches(reply).LastOrDefault();
        if (title is null && named is null)
        {
            return (reply, false);
        }

        bool titled = false;
        if (title is not null && !change.HasOwnTitle && voices.Unnamed(Bare(title.Groups[1].Value)) is { Length: > 0 } text)
        {
            change.Title = text.Length <= 100 ? text : text[..100];
            titled = true;
        }

        if (named is not null && MayLabel(change))
        {
            change.LabelIds = Chosen(suite, change, named.Groups[1].Value);
            change.OwnLabels = false;
        }

        return (labels.Replace(titles.Replace(reply, ""), "").TrimEnd(), titled);
    }

    // Labels a person chose stay, as do those from before it was noted who chose them.
    private bool MayLabel(ChangeData change)
        => change.OwnLabels == false || (change.OwnLabels is null && change.LabelIds.Count == 0);

    private IEnumerable<LabelData> Applicable(SuiteState suite, ChangeData change)
        => suite.Data.Labels.Where(label => label.ProductId is null || label.ProductId == change.ProductId);

    private HashSet<string> Chosen(SuiteState suite, ChangeData change, string names)
    {
        HashSet<string> chosen = [];
        foreach (string name in names.Split(',').Select(Bare).Where(name => name.Length > 0 && !name.Equals("none", StringComparison.OrdinalIgnoreCase)))
        {
            if (chosen.Count == mostOfAChange)
            {
                break;
            }

            if (Applicable(suite, change).FirstOrDefault(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } label)
            {
                chosen.Add(label.Id);
            }
        }

        return chosen;
    }

    private string Bare(string value)
        => value.Trim(' ', '\t', '"', '\'', '*', '_', '`', '#', '.');
}
