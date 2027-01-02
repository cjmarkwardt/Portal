namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Names what is kept apart for each suite.
/// </summary>
internal static class SuiteKeys
{
    extension(SuiteRef suite)
    {
        /// <summary>
        /// The suite as one account of this computer has it: two accounts working in the same suite keep it in folders of
        /// their own, so neither may be given the other's disk.
        /// </summary>
        public string Key => $"{suite.Id.AsId()}-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(suite.Location)))))[..12]}";

        /// <summary>Gets whether another is the same suite of the same account.</summary>
        /// <param name="other">The other.</param>
        /// <returns>Whether it is.</returns>
        public bool IsSame(SuiteRef other)
            => suite.Key == other.Key;
    }
}
