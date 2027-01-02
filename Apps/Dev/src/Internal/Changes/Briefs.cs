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

    /// <summary>The kinds of line a change on a line may turn out to belong on instead.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>Of <c>minor</c> and <c>major</c> those that matter.</returns>
    IReadOnlyList<string> Kinds(SuiteState suite, LineData line);

    /// <summary>The instructions for answering questions, which alters nothing.</summary>
    /// <param name="about">What they are about.</param>
    /// <returns>The instructions.</returns>
    string Questions(ChatSubject about);

    /// <summary>What names a line to the AI, with its product.</summary>
    /// <param name="product">The product.</param>
    /// <param name="line">The line.</param>
    /// <returns>The words.</returns>
    string Of(ProductData product, LineData line);

    /// <summary>What a mission's planner is told of who it is and what it reads, whatever it is asked.</summary>
    /// <param name="about">The mission.</param>
    /// <returns>The instructions.</returns>
    string Planning(ChatSubject about);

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

    private readonly string minor = "minor";

    private readonly string major = "major";

    /// <inheritdoc />
    public string Instructions(SuiteState suite, ChangeData change)
        => Instructions(suite, LineOf(suite, change));

    /// <inheritdoc />
    public string Instructions(SuiteState suite, LineData line)
    {
        ProductData product = suite.Products.Find(line.ProductId)!;
        StringBuilder text = new();
        text.AppendLine($"You work on the product {product.Name}, in the folder `{product.FolderName}`.");
        string[] used = Used(suite, line);
        if (used.Length > 0)
        {
            text.AppendLine($"It uses {string.Join(", ", used)}, in the folders named, which you only read and never alter.");
        }

        text.AppendLine("Do all of your work in the foreground, and do not end your reply before it is finished. Leave nothing running.");
        text.AppendLine("Never use git: versions and history are managed for you.");
        text.AppendLine("Track binary files (images, audio, video, archives, fonts, models, compiled files and the like, not SVG or other text) with Git LFS, whatever their size. "
            + $"Before adding or altering one, make sure a rule in the .gitattributes at the root of {product.FolderName} matches it, and add one such as "
            + "*.png filter=lfs diff=lfs merge=lfs -text when none does. Only edit that file: do not run git lfs.");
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
        if (product.Kind == ProductKind.Maintained && line.Major == 0)
        {
            text.AppendLine("This line is major version 0, which is pre-release: compatibility with earlier versions does not matter.");
        }

        IReadOnlyList<string> kinds = Kinds(suite, line);
        if (kinds.Contains(minor))
        {
            text.AppendLine($"This is line {line.Major}.{line.Minor}, which has releases, so a change on it must work both with and against them (a patch). "
                + $"If the change you made does not, and so belongs on a new minor line (backward compatible) or a new major line (not compatible), answer so: line {minor} or {major}.");
        }
        else if (kinds.Count > 0)
        {
            text.AppendLine($"This is line {line.Major}.{line.Minor}, a minor version, which must stay backward compatible. If the change you made is not, answer so: line {major}.");
        }

        if (Guide(suite, product, InstructionKind.Work) is { Length: > 0 } work)
        {
            text.AppendLine().AppendLine("## Instructions").AppendLine(work);
        }

        return text.ToString();
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Kinds(SuiteState suite, LineData line)
        => suite.Products.Find(line.ProductId) is not { Kind: ProductKind.Maintained } || line.Major == 0 ? []
            : suite.Releases.Any(release => release.LineId == line.Id && release.IsPublished) ? [minor, major]
            : line.Minor > 0 ? [major]
            : [];

    /// <inheritdoc />
    public string Questions(ChatSubject about)
    {
        StringBuilder text = new();
        if (about.Cycle is not null)
        {
            text.AppendLine(Planning(about));
            text.AppendLine("Here developers talk with you about what they want of the mission and what you picked. What they say counts from your next pick on, which is asked of you apart from this conversation: "
                + "pick nothing here, and do not say that you started something. Say briefly what you take from what they said, and what you would pick when they ask.");
        }
        else
        {
            text.AppendLine($"You answer questions about {(about.Change is null ? "" : "a change of ")}{Place(about)}");
            text.AppendLine(about.Change is null
                ? "You only read: alter no file, and do not offer to. Your answers go to those who ask and start no work."
                : "You only read: alter no file, and do not offer to. Your answers go to those who ask and not into the work on the change, which an AI of its own does and which may be under way.");
        }

        text.AppendLine($"The files are a copy of {(about.Change is null ? "the newest ones" : "what the change last had")}, made when each question is asked, and may differ from what you read for an earlier one: look again rather than answer from memory.");
        text.AppendLine("Answer what was asked, briefly and plainly, in markdown, and name the files you speak of. Say so when you do not know.");
        text.AppendLine().AppendLine(voices.Rules);
        return text.ToString();
    }

    /// <inheritdoc />
    public string Of(ProductData product, LineData line)
        => product.Kind == ProductKind.Maintained ? $"line {line.Major}.{line.Minor} of the product {product.Name}" : $"the product {product.Name}";

    /// <inheritdoc />
    public string Planning(ChatSubject about)
        => $"You are the planner of a mission called \"{about.Cycle!.Name.ReplaceLineEndings(" ").Replace('"', '\'')}\", which has AI agents make one change after another: every so often you pick what the next changes are, and each is then made by an agent of its own. "
            + "Changes made at the same time may well alter the same files and lines, which merging them takes care of: never hold one back, or put them in an order, for that. Only one that does the same task or feature as another is not to be made. "
            + $"It works on {Place(about)}\nYou only read: alter no file, and do not offer to.";

    /// <inheritdoc />
    public string Mode(ChangeMode mode)
        => mode == ChangeMode.Plan
            ? "This change is in Plan mode: discuss and plan only, even where what is asked for is the work itself. Keep the plan in documents among the product's files, not only in this conversation, "
                + "as the product already keeps such documents or else in `Plans/`, and alter nothing else. "
                + "The plan is all that is wanted of you now: once it is written you have finished, and the work not being done is no failure."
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

    // What a question is about and where its files are, as the end of a sentence.
    private string Place(ChatSubject about)
    {
        string[] used = Used(about.Suite, about.Line);
        string place = $"{(about.Change is null ? Of(about.Product, about.Line) : $"the product {about.Product.Name}")}, whose files are in the folder `{about.Product.FolderName}`.";
        return used.Length > 0 ? $"{place}\nIt uses {string.Join(", ", used)}, in the folders named." : place;
    }

    private string[] Used(SuiteState suite, LineData line)
        => [.. lines.Closure(suite, line).Select(item => suite.Products.Find(item.ProductId)!).Select(item => $"{item.Name} (`{item.FolderName}`)")];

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
                IsOfCycle = entry.IsOfCycle,
                Quotes = [.. entry.Quotes.Select(quote => quote with { Text = cut(quote.Text) })],
                Answers = [.. entry.Answers.Select(answer => answer with { Question = cut(answer.Question), Answer = cut(answer.Answer) })],
            }),
            ThreadEntryKind.Summary => $"Done by you:\n{voices.Quoted(cut(entry.Text))}",
            ThreadEntryKind.Status when entry.Helper is { } helper => $"Handed by you to {(helper.AgentName is { } name ? $"the helper {voices.Unnamed(name).ReplaceLineEndings(" ")}" : "a helper")}:\n{voices.Quoted(cut(entry.Text))}",
            ThreadEntryKind.Status => $"Your status:\n{voices.Quoted(cut(entry.Text))}",
            _ => $"Note of Dev:\n{voices.Quoted(cut(entry.Text))}",
        };

    private string Short(string text)
        => text.Length <= 2000 ? text : text[..2000] + "...";
}
