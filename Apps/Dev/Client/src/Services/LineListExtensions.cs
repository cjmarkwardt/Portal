namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What a product's lines, newest first, offer for a choice.
/// </summary>
internal static class LineListExtensions
{
    extension(IReadOnlyList<LineSummary> lines)
    {
        /// <summary>Gets the lines that are not retired.</summary>
        public IReadOnlyList<LineSummary> InUse => [.. lines.Where(line => line.State == LifeState.Active)];

        /// <summary>Gets the newest line in use, or the newest of all where every one is retired.</summary>
        public LineSummary? Newest => lines.FirstOrDefault(line => line.State == LifeState.Active) ?? (lines.Count > 0 ? lines[0] : null);
    }
}
