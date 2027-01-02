namespace Markwardt.Portal.Dev;

/// <summary>
/// Gives image engines the two models they have since an agent no longer names one: the one an engine named becomes both.
/// </summary>
internal interface IImageModelUpgrade
{
    /// <summary>Carries the image engines over, after the personal agents; does nothing to those that are.</summary>
    /// <param name="global">What is kept for all of Dev.</param>
    void Apply(GlobalState global);
}

/// <inheritdoc />
internal sealed class ImageModelUpgrade : IImageModelUpgrade
{
    /// <inheritdoc />
    public void Apply(GlobalState global)
    {
        ILookup<string, string?> named = global.Agents.Peek().Where(agent => agent.ImageEngineId is not null).ToLookup(agent => agent.ImageEngineId!, agent => agent.ImageModel);
        foreach (string id in global.ImageEngines.Peek().Where(engine => engine.Model is not null || named[engine.Id].Any(model => model is not null)).Select(engine => engine.Id).ToList())
        {
            ImageEngineData engine = global.ImageEngines.Find(id)!;
            if (engine is { FastModel: null, StrongModel: null })
            {
                engine.FastModel = engine.StrongModel = engine.Model ?? Agreed(engine, [.. named[id]]);
            }

            engine.Model = null;
        }

        foreach (string id in global.Agents.Peek().Where(agent => agent.ImageModel is not null).Select(agent => agent.Id).ToList())
        {
            global.Agents.Find(id)!.ImageModel = null;
        }
    }

    // What agents named stands in for an engine that left it to them: with OpenAI, whose default goes on as Automatic, only
    // where all named the same, and for a local server, which has no Automatic, what most did.
    private string? Agreed(ImageEngineData engine, IReadOnlyList<string?> models)
        => engine.IsLocal ? models.OfType<string>().GroupBy(model => model).OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).FirstOrDefault()?.Key
            : models.Distinct().Count() == 1 ? models[0]
            : null;
}
