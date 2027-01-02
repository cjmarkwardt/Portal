namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The tools an AI reads and writes journals with. Dev keeps them, and checks everything that is asked.
/// </summary>
/// <param name="desk">Is asked for them.</param>
/// <param name="jobId">The job whose AI it is.</param>
/// <param name="access">What it may do with them.</param>
internal sealed class JournalTools(IJournalDesk desk, string jobId, JournalAccess access)
{
    /// <summary>Gets the tools, none where there are no journals.</summary>
    public IReadOnlyList<PromptTool> Tools
        => access switch
        {
            JournalAccess.Read => [Read, Open],
            JournalAccess.Write => [Read, Open, Write, Remove],
            _ => [],
        };

    private PromptTool Read
        => PromptTool.Create<ReadRequest, string>(
            "read_journal",
            "Lists the notes of a journal (line, major, product or suite, as far as you have them), or of all of them when none is named: each with its id, when and from which change it was last written and where that change stands, and its text.",
            (request, cancellation) => Ask(new() { Id = NewId(), Action = JournalAction.Read, Journal = request.Journal }, cancellation));

    private PromptTool Open
        => PromptTool.Create<NoteRequest, string>(
            "open_note",
            "Gives the details of a note that has some.",
            (request, cancellation) => Ask(new() { Id = NewId(), Action = JournalAction.Open, NoteId = request.Id }, cancellation));

    private PromptTool Write
        => PromptTool.Create<WriteRequest, string>(
            "write_note",
            $"Adds a note to a journal or, given an id, edits that note, where what is left out stays. The text is one line of up to {JournalLimits.Text} characters that says enough by itself, the optional details up to {JournalLimits.Details}. A journal holds {JournalLimits.Notes} notes.",
            (request, cancellation) => Ask(new() { Id = NewId(), Action = JournalAction.Write, Journal = request.Journal, NoteId = request.Id, Text = request.Text, Details = request.Details }, cancellation));

    private PromptTool Remove
        => PromptTool.Create<NoteRequest, string>(
            "remove_note",
            "Removes a note for good.",
            (request, cancellation) => Ask(new() { Id = NewId(), Action = JournalAction.Remove, NoteId = request.Id }, cancellation));

    /// <summary>Asks for one thing, as the tools do.</summary>
    /// <param name="call">What is asked.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>What the AI is told.</returns>
    /// <exception cref="InvalidOperationException">It was refused, for the reason given.</exception>
    public async Task<string> Ask(JournalCall call, CancellationToken cancellation = default)
    {
        JournalAnswer answer = await desk.Ask(jobId, call, cancellation);
        return answer.Problem is null ? answer.Text : throw new InvalidOperationException(answer.Problem);
    }

    private string NewId()
        => Guid.NewGuid().ToString("n");

    private sealed record ReadRequest
    {
        /// <summary>Gets the journal, or null for all.</summary>
        public string? Journal { get; init; }
    }

    private sealed record NoteRequest
    {
        /// <summary>Gets the note.</summary>
        public required string Id { get; init; }
    }

    private sealed record WriteRequest
    {
        /// <summary>Gets the note to edit, or null for a new one.</summary>
        public string? Id { get; init; }

        /// <summary>Gets the journal of a new note.</summary>
        public string? Journal { get; init; }

        /// <summary>Gets what it says.</summary>
        public string? Text { get; init; }

        /// <summary>Gets what more there is to say.</summary>
        public string? Details { get; init; }
    }
}
