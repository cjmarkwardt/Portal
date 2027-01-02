namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Reads what git writes as it arrives, so that no answer is held whole, however long it is.
/// </summary>
internal static class GitReadingExtensions
{
    extension(IGit git)
    {
        /// <summary>Runs git with what it writes taken as it arrives, ending it once enough was taken.</summary>
        /// <param name="space">The suite.</param>
        /// <param name="call">The call.</param>
        /// <param name="sink">Takes what it writes.</param>
        /// <param name="cancellation">Stops it.</param>
        /// <returns>How it ended, which is well when it was ended for enough was taken.</returns>
        public Task<CommandResult> Pour(SuiteSpace space, GitCall call, SinkStream sink, CancellationToken cancellation = default)
            => sink.Run(stop => git.Try(space, call with { Output = sink }, stop), cancellation);

        /// <summary>Runs git, which must succeed, handing out what it writes part by part.</summary>
        /// <param name="space">The suite.</param>
        /// <param name="call">The call.</param>
        /// <param name="separators">What ends the first part, the second and so on, over and over.</param>
        /// <param name="take">Takes a part, and says whether more is wanted.</param>
        /// <param name="cancellation">Stops it.</param>
        /// <returns>A task that completes once all is taken.</returns>
        /// <exception cref="WorkerException">It failed.</exception>
        public async Task Parts(SuiteSpace space, GitCall call, string separators, Func<string, bool> take, CancellationToken cancellation = default)
        {
            // No path comes near this.
            await using PartStream parts = new(separators, 64 * 1024, take);
            (await git.Pour(space, call, parts, cancellation)).Check(call);
        }

        /// <summary>Runs git, which must succeed, and gets the start of what it writes, ending it there.</summary>
        /// <param name="space">The suite.</param>
        /// <param name="call">The call.</param>
        /// <param name="limit">How many bytes.</param>
        /// <param name="cancellation">Stops it.</param>
        /// <returns>The text, and whether there may be more of it.</returns>
        /// <exception cref="WorkerException">It failed.</exception>
        public async Task<(string Text, bool IsCut)> Start(SuiteSpace space, GitCall call, int limit, CancellationToken cancellation = default)
        {
            await using LimitStream kept = new(limit);
            (await git.Pour(space, call, kept, cancellation)).Check(call);
            return (kept.Text, kept.IsCut);
        }
    }

    extension(CommandResult result)
    {
        private void Check(GitCall call)
        {
            if (!result.IsSuccess)
            {
                throw new WorkerException($"git {call.Arguments[0]} failed: {result.Tail}");
            }
        }
    }
}
