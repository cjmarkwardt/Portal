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

    /// <summary>The engine used when none is named.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <returns>The engine, or null.</returns>
    EngineData? DefaultEngine(SuiteState suite, ProductData product);

    /// <summary>The engine of a change: the one it is locked to, or the default.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>The engine, or null.</returns>
    EngineData? EngineOf(SuiteState suite, ChangeData change);

    /// <summary>The model and effort of a piece of work: what is asked, else the engine's default, as the engine allows.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="model">The model asked for.</param>
    /// <param name="effort">The effort asked for.</param>
    /// <returns>The model and effort.</returns>
    (string? Model, string? Effort) Settings(EngineData engine, string? model, string? effort);

    /// <summary>Refuses a model or effort the engine does not allow.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="model">The model asked for.</param>
    /// <param name="effort">The effort asked for.</param>
    /// <exception cref="DevException">It does not allow it.</exception>
    void RequireAllowed(EngineData engine, string? model, string? effort);
}

/// <inheritdoc />
/// <param name="lines">The line rules.</param>
/// <param name="engines">The suite's engines.</param>
internal sealed class Briefs(ILineRules lines, IEngines engines) : IBriefs
{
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
        text.AppendLine($"The actions of {product.Name} are defined only in actions.json at the root of its files, for example "
            + """{"setup":{"script":"Scripts/Setup.cs"},"check":{"script":"Scripts/Check.cs"},"publish":{"script":"Scripts/Publish.cs"},"actions":[{"name":"Seed Data","script":"Scripts/Seed.cs","server":true}]}. """
            + "Every part is optional. setup prepares the isolated environment, check must pass before a release, publish makes a release's files, and actions are run by people, "
            + "on the server or (\"server\": false) on their own computer. A script is a single-file C# app, named by its path from that root.");
        text.AppendLine("A script runs in its product's folder, with the products it uses in the folders beside it (their source, or their release files when a release is made). "
            + "Dev tells it only DEV_OUTPUT (the folder to put the files it hands back in), DEV_VERSION (the version of the release it is run for, else empty) "
            + "and DEV_REBUILD (1 when a retired release is being rebuilt, when nothing is to be published outside Dev, else empty). Secrets come as environment variables.");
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
        StringBuilder text = new();
        text.AppendLine($"Change: {change.Title}");
        if (change.Report.Length > 0)
        {
            text.AppendLine($"Report: {Short(change.Report)}");
        }

        foreach (ThreadData entry in change.Thread.Where(entry => entry.Kind is ThreadEntryKind.Prompt or ThreadEntryKind.Summary).TakeLast(30))
        {
            text.AppendLine($"{(entry.Kind == ThreadEntryKind.Prompt ? "Asked" : "Done")}: {Short(entry.Text)}");
        }

        return text.ToString();
    }

    /// <inheritdoc />
    public EngineData? DefaultEngine(SuiteState suite, ProductData product)
        => engines.Find(suite, product.DefaultEngineId) ?? engines.Find(suite, suite.Data.DefaultEngineId);

    /// <inheritdoc />
    public EngineData? EngineOf(SuiteState suite, ChangeData change)
        => change.EngineId is not null
            ? engines.Find(suite, change.EngineId)
            : DefaultEngine(suite, suite.Products.Find(change.ProductId)!);

    /// <inheritdoc />
    public (string? Model, string? Effort) Settings(EngineData engine, string? model, string? effort)
        => engine.Models.Settings(model, effort, engine.DefaultModel, engine.DefaultEffort);

    /// <inheritdoc />
    public void RequireAllowed(EngineData engine, string? model, string? effort)
    {
        if (engine.Models.Count == 0)
        {
            return;
        }

        if (model is not null && engine.Models.All(option => option.Name != model))
        {
            throw new DevException($"{engine.Name} does not allow the model {model.Capitalized}.");
        }

        if (effort is not null && !engine.Models.Where(option => model is null || option.Name == model).Any(option => option.Efforts.Count == 0 || option.Efforts.Contains(effort)))
        {
            throw new DevException($"{engine.Name} does not allow the effort {effort.Capitalized}.");
        }
    }


    private string Short(string text)
        => text.Length <= 2000 ? text : text[..2000] + "...";
}
