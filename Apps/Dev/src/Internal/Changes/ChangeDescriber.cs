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
internal sealed class ChangeDescriber : IChangeDescriber
{
    private readonly Regex titles = new(@"^[ \t*_`]*CHANGE-TITLE:[*_`]*(.*?)\r?$\n?", RegexOptions.Multiline);
    private readonly Regex labels = new(@"^[ \t*_`]*CHANGE-LABELS:[*_`]*(.*?)\r?$\n?", RegexOptions.Multiline);
    private readonly Regex newName = new(@"^[\p{L}\p{N}][\p{L}\p{N} \-/]{0,23}$");
    private readonly string[] colors = ["#dc2626", "#2563eb", "#16a34a", "#d97706", "#7c3aed", "#0891b2", "#db2777", "#64748b"];
    private readonly int mostOfAChange = 3;

    // Past this many the AI only chooses among those there are, so that they do not pile up.
    private readonly int mostToAddTo = 20;

    /// <inheritdoc />
    public string Ask(SuiteState suite, ChangeData change)
    {
        bool title = !change.HasOwnTitle;
        bool label = MayLabel(change);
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
            string known = string.Join(", ", Applicable(suite, change).Select(item => item.Name));
            lines.Add($"CHANGE-LABELS: up to {mostOfAChange} labels that fit it, separated by commas");
            lines.Add(known.Length > 0
                ? $"The labels there are: {known}. Use these, and name a new one only if none fits: a broad kind of change, in a word or two."
                : "There are no labels yet: name broad kinds of change, such as Bug, Feature or Docs, in a word or two.");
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
        if (title is not null && !change.HasOwnTitle && Bare(title.Groups[1].Value) is { Length: > 0 } text)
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

            LabelData? label = Applicable(suite, change).FirstOrDefault(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (label is null && newName.IsMatch(name) && Applicable(suite, change).Count() < mostToAddTo)
            {
                label = new() { Id = Ids.New(), Name = name.Capitalized, Color = colors[suite.Data.Labels.Count % colors.Length], ProductId = change.ProductId };
                suite.Data.Labels.Add(label);
            }

            if (label is not null)
            {
                chosen.Add(label.Id);
            }
        }

        return chosen;
    }

    private string Bare(string value)
        => value.Trim(' ', '\t', '"', '\'', '*', '_', '`', '#', '.');
}
