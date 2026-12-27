namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// How values are written.
/// </summary>
internal static class Formats
{
    extension(DateTimeOffset time)
    {
        /// <summary>Gets the time as the viewer's clock says it.</summary>
        public string Shown
        {
            get
            {
                DateTimeOffset local = time.ToLocalTime();
                string format = local.Date == DateTimeOffset.Now.Date ? "HH:mm" : local.Year == DateTimeOffset.Now.Year ? "d MMM HH:mm" : "d MMM yyyy";
                return local.ToString(format, CultureInfo.InvariantCulture);
            }
        }
    }

    extension(long bytes)
    {
        /// <summary>Gets the size in words.</summary>
        public string Size
            => bytes switch
            {
                < 1024 => $"{bytes} B",
                < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.#} KB"),
                < 1024L * 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0 / 1024:0.#} MB"),
                _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0 / 1024 / 1024:0.#} GB"),
            };
    }

    extension(ChangeState state)
    {
        /// <summary>Gets the style of the state's badge.</summary>
        public string Style
            => state switch
            {
                ChangeState.Working or ChangeState.Merging => "accent",
                ChangeState.Paused => "warn",
                ChangeState.Failed => "bad",
                ChangeState.Ready or ChangeState.Complete or ChangeState.Merged or ChangeState.Released => "good",
                _ => string.Empty,
            };
    }

    extension(RunState state)
    {
        /// <summary>Gets the style of the state's badge.</summary>
        public string Style
            => state switch
            {
                RunState.Running => "accent",
                RunState.Failed => "bad",
                RunState.Succeeded => "good",
                _ => string.Empty,
            };
    }

    extension(IReadOnlyList<string> can)
    {
        /// <summary>Returns whether the viewer may do something.</summary>
        /// <param name="key">The permission.</param>
        /// <returns>Whether it may.</returns>
        public bool May(string key)
            => can.Contains(key, StringComparer.Ordinal);
    }
}
