namespace Markwardt.Portal;

/// <summary>
/// Answers that may not tell by how long they took what was done for them, such as whether an address has an account
/// and so was mailed.
/// </summary>
internal static class Steady
{
    /// <summary>Gives the result of some work, no sooner than it takes at its slowest.</summary>
    public static async Task<IResult> Take(Task<IResult> work)
    {
        Task least = Task.Delay(TimeSpan.FromMilliseconds(750));
        IResult result = await work;
        await least;
        return result;
    }
}
