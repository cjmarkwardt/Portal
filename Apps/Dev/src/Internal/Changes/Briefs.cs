namespace Markwardt.Portal.Dev;

/// <summary>What the AI is told and given.</summary>
internal interface IBriefs
{
    /// <summary>The instructions for work on a change.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>The instructions.</returns>
    string Instructions(SuiteState suite, ChangeData change);

    /// <summary>The instructions for work on a line that has no change, such as fixing it before a release.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>The instructions.</returns>
    string Instructions(SuiteState suite, LineData line);

    /// <summary>What the AI is told of a change's mode, with every prompt on it.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The text.</returns>
    string Mode(ChangeMode mode);

    /// <summary>What a suite says of one kind of work, with what the product adds to it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product worked on.</param>
    /// <param name="kind">The kind of work.</param>
    /// <returns>The text, empty when nothing is said.</returns>
    string Guide(SuiteState suite, ProductData product, InstructionKind kind);

    /// <summary>A line as a job sees it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>The source.</returns>
    ProductSource Source(SuiteState suite, LineData line);

    /// <summary>What a line uses, as a job sees it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>The sources.</returns>
    IReadOnlyList<ProductSource> Uses(SuiteState suite, LineData line);

    /// <summary>The line a job of a change works on: its own, or the product's newest.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>The line.</returns>
    LineData LineOf(SuiteState suite, ChangeData change);

    /// <summary>A summary of a change's conversation.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The summary.</returns>
    string Digest(ChangeData change);

    /// <summary>The last turns of a change word for word, to brief an engine that has no conversation of it.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The turns.</returns>
    string Recent(ChangeData change);

    /// <summary>The whole of a change's thread, for an engine to look back into.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The history.</returns>
    string Record(ChangeData change);

    /// <summary>What happened after an entry of the thread, which a conversation that stopped there missed.</summary>
    /// <param name="change">The change.</param>
    /// <param name="entryId">The last entry it saw.</param>
    /// <returns>What it missed, or null for nothing.</returns>
    string? Since(ChangeData change, string? entryId);
}

/// <inheritdoc />
/// <param name="lines">The line rules.</param>
/// <param name="voices">Says who wrote what.</param>
internal sealed class Briefs(ILineRules lines, IVoices voices) : IBriefs
{
    private readonly int mostRecent = 40_000;

    /// <inheritdoc />
    public string Instructions(SuiteState suite, ChangeData change)
        => Instructions(suite, LineOf(suite, change));

    /// <inheritdoc />
    public string Instructions(SuiteState suite, LineData line)
    {
        ProductData product = suite.Products.Find(line.ProductId)!;
        StringBuilder text = new();
        text.AppendLine($"You work on the product {product.Name}, in the folder `{product.FolderName}`.");
        string[] used = [.. lines.Closure(suite, line).Select(item => suite.Products.Find(item.ProductId)!).Select(item => $"{item.Name} (`{item.FolderName}`)")];
        if (used.Length > 0)
        {
            text.AppendLine($"It uses {string.Join(", ", used)}, in the folders named, which you only read and never alter.");
        }

        text.AppendLine("Do all of your work in the foreground, and do not reply before it is finished. Leave nothing running.");
        text.AppendLine($"Write a short status update at least every {Math.Max(1, suite.Data.StatusMinutes)} minutes, saying what you have done and what comes next.");
        text.AppendLine("Never use git: versions and history are managed for you.");
        text.AppendLine("Track binary files (images, audio, video, archives, fonts, models, compiled files and the like, not SVG or other text) with Git LFS, whatever their size. "
            + $"Before adding or altering one, make sure a rule in the .gitattributes at the root of {product.FolderName} matches it, and add one such as "
            + "*.png filter=lfs diff=lfs merge=lfs -text when none does. Only edit that file: do not run git lfs.");
        text.AppendLine("End with a short final summary of what you did.");
        text.AppendLine().AppendLine(voices.Rules).AppendLine();
        text.AppendLine($"The actions of {product.Name} are defined only in actions.json at the root of its files, for example "
            + """{"setup":"Scripts/Setup.cs","check":"Scripts/Check.cs","build":"Scripts/Build.cs","deploy":"Scripts/Deploy.cs","actions":{"Seed Data":"Scripts/Seed.cs"}}. """
            + "Every part is optional. setup prepares the isolated environment, check must pass before a release, build makes a release's files, deploy sends them elsewhere, "
            + "and actions are run by people on their own computer, shown by their names. A script is a single-file C# app, named by its path from that root.");
        text.AppendLine("A script runs in its product's folder, with the products it uses in the folders beside it (their source, or their release files when a release is made), "
            + "except deploy, whose folder holds only the release's files and which has only the standard tools. "
            + "Dev tells it only DEV_OUTPUT (the folder to put the files it hands back in) and DEV_VERSION (the version of the release it is run for, else empty). "
            + "Only deploy gets secrets, as environment variables.");
        text.AppendLine("A deploy script must be safe to run again, skipping what is already sent. It is a single self-contained file, using packages at fixed versions, "
            + "and someone approves it before it runs, again after every change.");
        if (product.Kind == ProductKind.Maintained)
        {
            bool isReleased = suite.Releases.Any(release => release.LineId == line.Id && release.IsPublished);
            if (line.Major == 0)
            {
                text.AppendLine("This line is major version 0, which is pre-release: compatibility with earlier versions does not matter.");
            }
            else if (isReleased)
            {
                text.AppendLine($"This is line {line.Major}.{line.Minor}, which has releases, so a change on it must work both with and against them (a patch). "
                    + "If the change you made does not, and so belongs on a new minor line (backward compatible) or a new major line (not compatible), "
                    + "end your reply with a line of its own saying exactly COMPATIBILITY: minor or COMPATIBILITY: major.");
            }
            else if (line.Minor > 0)
            {
                text.AppendLine($"This is line {line.Major}.{line.Minor}, a minor version, which must stay backward compatible. "
                    + "If the change you made is not, end your reply with a line of its own saying exactly COMPATIBILITY: major.");
            }
        }

        if (Guide(suite, product, InstructionKind.Work) is { Length: > 0 } work)
        {
            text.AppendLine().AppendLine("## Instructions").AppendLine(work);
        }

        return text.ToString();
    }

    /// <inheritdoc />
    public string Mode(ChangeMode mode)
        => mode == ChangeMode.Plan
            ? "This change is in Plan mode: discuss and plan only. Keep the plan in documents among the product's files, not only in this conversation, "
                + "as the product already keeps such documents or else in `Plans/`, and alter nothing else."
            : "This change is in Act mode: do the work.";

    /// <inheritdoc />
    public string Guide(SuiteState suite, ProductData product, InstructionKind kind)
        => string.Join("\n\n", new[] { suite.Data.Guides.GetValueOrDefault(kind), suite.Data.IsSingle ? null : product.Guides.GetValueOrDefault(kind) }.Where(text => !string.IsNullOrEmpty(text)));

    /// <inheritdoc />
    public ProductSource Source(SuiteState suite, LineData line)
        => new() { ProductId = line.ProductId, Name = suite.Products.Find(line.ProductId)!.FolderName, LineId = line.Id };

    /// <inheritdoc />
    public IReadOnlyList<ProductSource> Uses(SuiteState suite, LineData line)
        => [.. lines.Closure(suite, line).Select(used => Source(suite, used))];

    /// <inheritdoc />
    public LineData LineOf(SuiteState suite, ChangeData change)
        => suite.Lines.Find(change.LineId)
            ?? suite.Lines.Where(line => line.ProductId == change.ProductId).OrderByDescending(line => line.Major).ThenByDescending(line => line.Minor).First();

    /// <inheritdoc />
    public string Digest(ChangeData change)
    {
        // The report is of the discussion, which the AI is told only what a prompt quotes of.
        StringBuilder text = new();
        text.AppendLine(Heading(change));
        foreach (ThreadData entry in change.Thread.Where(entry => entry.Kind is ThreadEntryKind.Prompt or ThreadEntryKind.Summary).TakeLast(30))
        {
            text.AppendLine(Turn(entry, Short));
        }

        // What a compacted change keeps of its conversation is all there is of it.
        if (change.IsCompacted && change.History is { Length: > 0 } history)
        {
            text.AppendLine(history);
        }

        return text.ToString();
    }

    /// <inheritdoc />
    public string Recent(ChangeData change)
    {
        List<string> turns = [];
        int length = 0;
        foreach (ThreadData entry in change.Thread.Where(entry => entry.Kind is ThreadEntryKind.Prompt or ThreadEntryKind.Summary).Reverse())
        {
            length += entry.Text.Length;
            if (length > mostRecent && turns.Count > 0)
            {
                break;
            }

            turns.Insert(0, Turn(entry, text => text));
        }

        return $"{Digest(change)}\nThe latest turns, word for word:\n\n{string.Join("\n\n", turns)}";
    }

    /// <inheritdoc />
    public string Record(ChangeData change)
        => string.Join("\n\n", change.Thread.Select(entry => Turn(entry, text => text)).Prepend(Heading(change)));

    /// <inheritdoc />
    public string? Since(ChangeData change, string? entryId)
    {
        List<ThreadData> missed = [.. change.Thread.SkipWhile(entry => entry.Id != entryId).Skip(1)
            .Where(entry => entry.Kind is ThreadEntryKind.Prompt or ThreadEntryKind.Summary)];
        return missed.Count == 0 ? null : string.Join("\n\n", missed.Select(entry => Turn(entry, text => text)));
    }

    private string Heading(ChangeData change)
        => $"Change: {change.Title.ReplaceLineEndings(" ")}";

    private string Turn(ThreadData entry, Func<string, string> cut)
        => entry.Kind switch
        {
            ThreadEntryKind.Prompt => voices.Prompt(new()
            {
                Id = entry.Id,
                Text = cut(entry.Text),
                AuthorId = entry.WriterId ?? entry.AuthorId,
                AuthorRole = entry.AuthorRole,
                Quotes = [.. entry.Quotes.Select(quote => quote with { Text = cut(quote.Text) })],
            }),
            ThreadEntryKind.Summary => $"Done by you:\n{voices.Quoted(cut(entry.Text))}",
            ThreadEntryKind.Status => $"Your status:\n{voices.Quoted(cut(entry.Text))}",
            _ => $"Note of Dev:\n{voices.Quoted(cut(entry.Text))}",
        };

    private string Short(string text)
        => text.Length <= 2000 ? text : text[..2000] + "...";
}
