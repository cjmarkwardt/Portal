namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// A line of a diff.
/// </summary>
internal sealed record DiffLine
{
    /// <summary>Gets +, -, a space, or @ for the start of a part.</summary>
    public required char Kind { get; init; }

    /// <summary>Gets the text.</summary>
    public required string Text { get; init; }

    /// <summary>Gets the number in the old file.</summary>
    public int? Old { get; init; }

    /// <summary>Gets the number in the new file.</summary>
    public int? New { get; init; }
}

/// <summary>
/// Reads unified diffs.
/// </summary>
internal static class DiffLines
{
    extension(string diff)
    {
        /// <summary>Gets the lines of the diff's parts, without its headers.</summary>
        public IReadOnlyList<DiffLine> Lines
        {
            get
            {
                List<DiffLine> lines = [];
                int old = 0;
                int current = 0;
                bool inside = false;
                foreach (string line in diff.TrimEnd('\n').Split('\n'))
                {
                    if (line.StartsWith("@@", StringComparison.Ordinal))
                    {
                        string[] parts = line.Split(' ');
                        old = parts.Length > 1 && int.TryParse(parts[1].TrimStart('-').Split(',')[0], CultureInfo.InvariantCulture, out int from) ? from : 0;
                        current = parts.Length > 2 && int.TryParse(parts[2].TrimStart('+').Split(',')[0], CultureInfo.InvariantCulture, out int to) ? to : 0;
                        inside = true;
                        lines.Add(new() { Kind = '@', Text = line });
                    }
                    else if (line.StartsWith("diff --git ", StringComparison.Ordinal))
                    {
                        inside = false;
                    }
                    else if (inside && line.StartsWith('+'))
                    {
                        lines.Add(new() { Kind = '+', Text = line[1..], New = current++ });
                    }
                    else if (inside && line.StartsWith('-'))
                    {
                        lines.Add(new() { Kind = '-', Text = line[1..], Old = old++ });
                    }
                    else if (inside && !line.StartsWith('\\'))
                    {
                        lines.Add(new() { Kind = ' ', Text = line.Length > 0 ? line[1..] : string.Empty, Old = old++, New = current++ });
                    }
                }

                return lines;
            }
        }
    }
}
