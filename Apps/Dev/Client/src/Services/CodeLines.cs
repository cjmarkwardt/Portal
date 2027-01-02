namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Markup of code: spans around escaped text, which is shown line by line.
/// </summary>
internal static class CodeLines
{
    extension(string markup)
    {
        /// <summary>Gets the markup with anything that is not a span of a class escaped, so that it does no harm.</summary>
        public string OnlySpans
        {
            get
            {
                StringBuilder safe = new(markup.Length);
                int at = 0;
                foreach (Match span in Patterns.Span().Matches(markup))
                {
                    safe.Append(markup[at..span.Index].Replace("<", "&lt;", StringComparison.Ordinal)).Append(span.Value);
                    at = span.Index + span.Length;
                }

                return safe.Append(markup[at..].Replace("<", "&lt;", StringComparison.Ordinal)).ToString();
            }
        }

        /// <summary>Splits markup of spans into its lines, each closing the spans it opens and opening those that go on.</summary>
        /// <returns>The lines.</returns>
        public IReadOnlyList<string> SplitLines()
        {
            List<string> lines = [];
            List<string> open = [];
            foreach (string line in markup.Split('\n'))
            {
                string reopened = string.Concat(open);
                foreach (Match span in Patterns.Span().Matches(line))
                {
                    if (span.Value[1] != '/')
                    {
                        open.Add(span.Value);
                    }
                    else if (open.Count > 0)
                    {
                        open.RemoveAt(open.Count - 1);
                    }
                }

                lines.Add(reopened + line + string.Concat(Enumerable.Repeat("</span>", open.Count)));
            }

            return lines;
        }
    }
}

/// <summary>What markup of code is made of.</summary>
internal static partial class Patterns
{
    /// <summary>Gets what opens a span of a class, or closes one.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("<span class=\"[A-Za-z0-9_. -]*\">|</span>")]
    public static partial Regex Span();
}
