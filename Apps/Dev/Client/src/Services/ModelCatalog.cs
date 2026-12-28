namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Picking an engine's models from those its provider offers, listed as families, each with its versions.
/// </summary>
internal static class ModelCatalog
{
    extension(IReadOnlyList<ModelOption> offered)
    {
        /// <summary>Gets every family at its newest version with all its efforts, which a new engine starts with.</summary>
        /// <returns>The models.</returns>
        public IReadOnlyList<ModelOption> Newest()
            => [.. offered.Where(option => option.Version is null)];

        /// <summary>Gets the model to add next: a family that is not there yet, else a version that is not.</summary>
        /// <param name="chosen">What is there.</param>
        /// <returns>The model, or null when all are there.</returns>
        public ModelOption? Next(IReadOnlyList<ModelOption> chosen)
            => offered.Where(option => chosen.All(other => other.Name != option.Name))
                .OrderBy(option => chosen.Any(other => other.Family == option.Family))
                .ThenBy(option => option.Version is not null)
                .FirstOrDefault();

        /// <summary>Gets the model a family is switched to: its newest when not there yet, else its first version that is not.</summary>
        /// <param name="chosen">What is there.</param>
        /// <param name="family">The family.</param>
        /// <returns>The model, or null when all of the family are there.</returns>
        public ModelOption? Next(IReadOnlyList<ModelOption> chosen, string family)
            => offered.Where(option => option.Family == family).FirstOrDefault(option => chosen.All(other => other.Name != option.Name));

        /// <summary>Gets another model in place of one, keeping the efforts it has of those chosen; all of them when all were.</summary>
        /// <param name="previous">The model replaced.</param>
        /// <param name="next">The model offered in its place.</param>
        /// <returns>The model.</returns>
        public ModelOption Switch(ModelOption previous, ModelOption next)
        {
            bool hadAll = offered.FirstOrDefault(option => option.Name == previous.Name) is not { } old || old.Efforts.All(previous.Efforts.Contains);
            IReadOnlyList<string> kept = [.. next.Efforts.Where(previous.Efforts.Contains)];
            return hadAll || kept.Count == 0 ? next : next with { Efforts = kept };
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
