namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Removes the conversations of versions before Live AI's sessions said themselves whose they are. They are left alone
/// until this version has worked for a day, as the version before would need them if it came back.
/// </summary>
/// <param name="options">Says where the worker keeps its data.</param>
/// <param name="time">The clock.</param>
internal sealed class EarlierConversations(WorkerOptions options, TimeProvider time) : BackgroundService
{
    private readonly TimeSpan patience = TimeSpan.FromDays(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DirectoryInfo current = new(Path.Combine(options.Data, "conversations"));
        if (!current.Exists || time.GetUtcNow() - current.CreationTimeUtc < patience)
        {
            return;
        }

        await Remove(options.Data, new(), stoppingToken);
        DirectoryInfo signIns = new(Path.Combine(options.Data, "sign-ins"));
        foreach (string folder in signIns.Exists ? signIns.EnumerateDirectories().Select(signIn => signIn.FullName) : [])
        {
            await Remove(folder, new() { ClaudeConfigFolder = Path.Combine(folder, "claude"), CodexConfigFolder = Path.Combine(folder, "codex") }, stoppingToken);
        }

        Delete(Path.Combine(options.Data, "sessions"));
    }

    private async Task Remove(string parent, PromptEnvironment environment, CancellationToken cancellation)
    {
        string folder = Path.Combine(parent, "liveai");
        if (!Directory.Exists(folder))
        {
            return;
        }

        try
        {
            // The tools keep each conversation too, which only Live AI finds.
            await using IPrompter prompter = options.Open(folder, environment);
            await prompter.Prune(TimeSpan.Zero, cancellation: cancellation);
        }
        catch (PromptException)
        {
        }

        Delete(folder);
    }

    private void Delete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It is tried again with the next start.
        }
    }
}
