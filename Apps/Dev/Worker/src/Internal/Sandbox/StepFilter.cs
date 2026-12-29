namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Takes the marks of a run's steps out of what it prints, telling of each as it comes.
/// </summary>
internal sealed class StepFilter(Action<string>? written, Action<string>? step)
{
    private readonly char mark = '\u0001';

    private readonly int longest = 40;

    private readonly Lock gate = new();

    private StringBuilder? name;

    /// <summary>Removes the marks of a whole text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without them.</returns>
    public static string Strip(string text)
        => Regex.Replace(text, "\u0001[^\u0001\n]{0,40}\u0001", "");

    /// <summary>Passes on the next of what was printed.</summary>
    /// <param name="text">The text.</param>
    public void Pass(string text)
    {
        lock (gate)
        {
            StringBuilder passed = new(text.Length);

            foreach (char letter in text)
            {
                if (name is null && letter == mark)
                {
                    name = new();
                }
                else if (name is null)
                {
                    passed.Append(letter);
                }
                else if (letter == mark)
                {
                    Flush(passed);
                    step?.Invoke(name.ToString());
                    name = null;
                }
                else
                {
                    name.Append(letter);

                    // Not a mark after all.
                    if (letter == '\n' || name.Length > longest)
                    {
                        passed.Append(mark).Append(name);
                        name = null;
                    }
                }
            }

            Flush(passed);
        }
    }

    private void Flush(StringBuilder passed)
    {
        if (passed.Length > 0)
        {
            written?.Invoke(passed.ToString());
            passed.Clear();
        }
    }
}
