namespace Markwardt.Portal.Dev;

/// <summary>Requests about the help chat, which developers and up have in a suite whose help job or default has an agent.</summary>
/// <param name="store">The state.</param>
/// <param name="access">The roles.</param>
/// <param name="agents">The agents.</param>
/// <param name="desk">Has questions answered.</param>
/// <param name="guide">What the AI is told about Dev.</param>
/// <param name="time">The clock.</param>
internal sealed class HelpHandlers(IStore store, IAccess access, IAgents agents, IHelpDesk desk, IHelpGuide guide, TimeProvider time) : IHandlers
{
    private readonly int mostAsked = 4000;

    private readonly int mostKept = 100;

    // What of the conversation goes along with a question, which every answer pays for again.
    private readonly int mostSent = 20;

    private readonly int mostSentLength = 20_000;

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetHelp, HelpView>(View);
        rpc.Do<AskHelp>(Ask);
        rpc.Do<ClearHelp>(Clear);
    }

    // Developers and up, in the suite or on any of its products.
    private SuiteState? Allowed(string suiteId, Caller caller)
        => store.Suite(suiteId) is { } suite && access.Has(suite.Data, caller.Id, PermissionKeys.Develop) ? suite : null;

    private bool HasAgent(SuiteState suite)
        => agents.Job(suite, SuiteJobKind.Help, null).SelectMany(group => group).Any(pick => agents.Level(suite, pick) is not null);

    private HelpView View(GetHelp request, Caller caller)
    {
        if (Allowed(request.SuiteId, caller) is not { } suite || !HasAgent(suite))
        {
            return new();
        }

        bool isAnswering = desk.IsAnswering(suite.Id, caller.Id!);
        HelpData? chat = suite.Help.Find(caller.Id);
        return new()
        {
            IsAvailable = true,
            IsAnswering = isAnswering,
            Messages = [.. chat?.Messages.Select(message => new HelpMessage { IsAnswer = message.IsAnswer, Text = message.Text, Time = message.Time }) ?? []],
            // A question left by a restart has nobody answering it.
            Problem = isAnswering ? null : chat?.Problem ?? (chat?.Messages is [.., { IsAnswer: false }] ? "That was not answered. Ask again." : null),
        };
    }

    private void Ask(AskHelp request, Caller caller)
    {
        string userId = caller.Require().Id;
        SuiteState suite = Allowed(request.SuiteId, caller) ?? throw DevException.Forbidden("You may not do that.");
        if (!HasAgent(suite))
        {
            throw new DevException("The suite has no agent to answer with.");
        }

        string text = request.Text.Trim();
        if (text.Length == 0 || text.Length > mostAsked)
        {
            throw new DevException($"Ask something of up to {mostAsked} characters.");
        }

        if (desk.IsAnswering(suite.Id, userId))
        {
            throw new DevException("Wait for the answer first.");
        }

        IReadOnlyList<IReadOnlyList<AgentPick>> picks = agents.Job(suite, SuiteJobKind.Help, null);
        AgentUse use = new() { IsAside = true };
        Assignment choice = agents.Choose(suite, picks, use, nameof(SuiteJobKind.Help))
            ?? throw new DevException(agents.Why(suite, picks.SelectMany(group => group).First(), use));
        HelpData chat = suite.Help.Find(userId) ?? suite.Help.Add(new() { Id = userId });
        chat.Problem = null;
        chat.Messages.Add(new() { Text = text, Time = time.GetUtcNow() });
        chat.Messages.RemoveRange(0, Math.Max(0, chat.Messages.Count - mostKept));
        desk.Answer(suite.Id, userId, choice.Leaf, Conversation(chat), guide.Instructions(access.RoleOf(suite.Data, userId)));
    }

    private void Clear(ClearHelp request, Caller caller)
    {
        string userId = caller.Require().Id;
        SuiteState suite = Allowed(request.SuiteId, caller) ?? throw DevException.Forbidden("You may not do that.");
        desk.Stop(suite.Id, userId);
        suite.Help.Remove(userId);
    }

    // The question with as much of what came before it as is worth sending.
    private string Conversation(HelpData chat)
    {
        List<string> earlier = [];
        int length = 0;
        foreach (HelpEntryData message in chat.Messages.SkipLast(1).Reverse().Take(mostSent))
        {
            length += message.Text.Length;
            if (length > mostSentLength)
            {
                break;
            }

            earlier.Insert(0, $"{(message.IsAnswer ? "You" : "Them")}: {message.Text}");
        }

        string question = chat.Messages[^1].Text;
        return earlier.Count == 0 ? question : $"The conversation so far:\n\n{string.Join("\n\n", earlier)}\n\nAnswer their next question:\n\n{question}";
    }
}
