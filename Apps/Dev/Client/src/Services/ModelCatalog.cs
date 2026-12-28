namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// An engine's models as a list of those its provider offers, each switched on or off.
/// </summary>
internal static class ModelCatalog
{
    extension(IReadOnlyList<ModelOption> offered)
    {
        /// <summary>Gets every family at its newest version with all its efforts, which a new engine starts with.</summary>
        /// <returns>The models.</returns>
        public IReadOnlyList<ModelOption> Newest()
            => [.. offered.Where(option => option.Version is null)];

        /// <summary>Gets what can be switched, family by family in the provider's order: what it offers, and what the engine has beside it.</summary>
        /// <param name="kept">The engine's models, which stay listed when the provider has them no more.</param>
        /// <returns>The models.</returns>
        public IReadOnlyList<ModelOption> Listed(IReadOnlyList<ModelOption> kept)
        {
            List<ModelOption> all = [.. offered, .. kept.Where(model => offered.All(option => option.Name != model.Name)).DistinctBy(model => model.Name)];
            List<string> families = [.. all.Select(model => model.Family).Distinct()];
            return [.. all.OrderBy(model => families.IndexOf(model.Family))];
        }

        /// <summary>Gets the engine's models with one switched on, at all its efforts, or off.</summary>
        /// <param name="chosen">The models switched on.</param>
        /// <param name="model">The model, as listed.</param>
        /// <param name="isOn">Whether the engine is to have it.</param>
        /// <returns>The models switched on, as listed.</returns>
        public IReadOnlyList<ModelOption> Enable(IReadOnlyList<ModelOption> chosen, ModelOption model, bool isOn)
        {
            List<string> order = [.. offered.Listed(chosen).Select(option => option.Name)];
            IEnumerable<ModelOption> others = chosen.Where(other => other.Name != model.Name);
            return [.. (isOn ? others.Append(model) : others).OrderBy(option => order.IndexOf(option.Name) is >= 0 and int at ? at : order.Count)];
        }

        /// <summary>Gets a model with an effort allowed or not, in the order the provider has them.</summary>
        /// <param name="model">The model.</param>
        /// <param name="effort">The effort.</param>
        /// <param name="isAllowed">Whether it may run at it.</param>
        /// <returns>The model.</returns>
        public ModelOption Allow(ModelOption model, string effort, bool isAllowed)
        {
            IReadOnlyList<string> all = offered.FirstOrDefault(option => option.Name == model.Name)?.Efforts ?? model.Efforts;
            return model with { Efforts = [.. all.Where(item => item == effort ? isAllowed : model.Efforts.Contains(item))] };
        }
    }
}
