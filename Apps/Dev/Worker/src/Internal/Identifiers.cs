namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Checks what becomes part of paths, references and names, which only the module chooses but must not lead anywhere else.
/// </summary>
internal static class Identifiers
{
    extension(string value)
    {
        /// <summary>This text as an identifier.</summary>
        /// <returns>The text itself.</returns>
        /// <exception cref="WorkerException">It is not usable as one.</exception>
        public string AsId()
            => value.Length is > 0 and <= 100 && value.All(item => char.IsAsciiLetterOrDigit(item) || item is '-' or '_') ? value : throw new WorkerException($"'{value}' is not an identifier.");

        /// <summary>This text as the name of a folder.</summary>
        /// <returns>The text itself.</returns>
        /// <exception cref="WorkerException">It is not usable as one.</exception>
        public string AsName()
            => value.Length is > 0 and <= 100 && value is not ("." or "..") && value[0] != '-' && value != ".attachments" && !value.Any(item => item is '/' or '\\' or ':' || char.IsControl(item))
                ? value
                : throw new WorkerException($"'{value}' cannot be used as a folder name.");

        /// <summary>This text as a relative path that stays inside the folder it is relative to.</summary>
        /// <returns>The path with forward slashes.</returns>
        /// <exception cref="WorkerException">It leads elsewhere.</exception>
        public string AsRelativePath()
        {
            string path = value.Trim('/');
            string[] parts = path.Split('/');
            return !value.StartsWith('/') && path.Length > 0 && !path.Contains('\0') && parts.All(part => part is not ("" or "." or "..") && !part.Equals(".git", StringComparison.OrdinalIgnoreCase))
                ? path
                : throw new WorkerException($"'{value}' is not a path inside the product.");
        }

        /// <summary>This text quoted for a POSIX shell.</summary>
        /// <returns>The quoted text.</returns>
        public string Quoted()
            => $"'{value.Replace("'", "'\\''", StringComparison.Ordinal)}'";
    }
}
