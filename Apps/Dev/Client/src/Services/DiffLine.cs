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
/// Reads unified diffs, and compares texts.
/// </summary>
internal static class DiffLines
{
    extension(string after)
    {
        /// <summary>Gets all the lines of a text, marked by how they differ from an earlier one.</summary>
        /// <param name="before">The earlier text, or null when there is none to compare with.</param>
        /// <returns>The lines, those taken out among them.</returns>
        public IReadOnlyList<DiffLine> Since(string? before)
        {
            string[] now = after.TrimEnd('\n').Split('\n');
            string[] then = before?.TrimEnd('\n').Split('\n') ?? now;
            int start = 0;
            while (start < then.Length && start < now.Length && then[start] == now[start])
            {
                start++;
            }

            int end = 0;
            while (end < then.Length - start && end < now.Length - start && then[^(end + 1)] == now[^(end + 1)])
            {
                end++;
            }

            int removed = then.Length - start - end;
            int added = now.Length - start - end;

            // The longest run of lines both keep, unless the parts that differ are too large to compare.
            bool isCompared = (long)removed * added <= 4_000_000;
            int[,] kept = new int[isCompared ? removed + 1 : 1, isCompared ? added + 1 : 1];
            for (int i = removed - 1; isCompared && i >= 0; i--)
            {
                for (int j = added - 1; j >= 0; j--)
                {
                    kept[i, j] = then[start + i] == now[start + j] ? kept[i + 1, j + 1] + 1 : Math.Max(kept[i + 1, j], kept[i, j + 1]);
                }
            }

            List<DiffLine> lines = [.. Enumerable.Range(0, start).Select(index => new DiffLine { Kind = ' ', Text = now[index], Old = index + 1, New = index + 1 })];
            int old = 0;
            int current = 0;
            while (old < removed || current < added)
            {
                if (isCompared && old < removed && current < added && then[start + old] == now[start + current])
                {
                    lines.Add(new() { Kind = ' ', Text = now[start + current], Old = start + ++old, New = start + ++current });
                }
                else if (old < removed && (current == added || !isCompared || kept[old + 1, current] >= kept[old, current + 1]))
                {
                    lines.Add(new() { Kind = '-', Text = then[start + old], Old = start + ++old });
                }
                else
                {
                    lines.Add(new() { Kind = '+', Text = now[start + current], New = start + ++current });
                }
            }

            lines.AddRange(Enumerable.Range(0, end).Select(index => new DiffLine { Kind = ' ', Text = now[now.Length - end + index], Old = then.Length - end + index + 1, New = now.Length - end + index + 1 }));
            return lines;
        }
    }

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
