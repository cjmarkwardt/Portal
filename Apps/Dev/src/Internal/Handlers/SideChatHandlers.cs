namespace Markwardt.Portal.Dev;

/// <summary>
/// Requests about side chats. Whoever may run AI work on a change or a line starts them and sees the shared ones; a private one
/// is to all but its owner as if it were not there.
/// </summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="chats">Has questions answered.</param>
/// <param name="people">The users.</param>
/// <param name="views">What is shown of chats.</param>
/// <param name="briefs">Finds the line of a change.</param>
/// <param name="time">The clock.</param>
/// <param name="agents">The agents.</param>
/// <param name="agentViews">What is shown of agents.</param>
internal sealed class SideChatHandlers(IStore store, IGuard guard, IAccess access, ISideChats chats, IPeople people, IChatViews views, IBriefs briefs, TimeProvider time, IAgents agents, IAgentViews agentViews) : IHandlers
{
    private readonly int mostAsked = 20_000;

    private readonly int longestTitle = 100;

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetSideChats, SideChatList>(List);
        rpc.Run<GetSideChat, SideChatView>(View);
        rpc.Run<AskSideChat, IdResult>(Ask);
        rpc.Do<RetrySideChat>(Retry);
        rpc.Do<StopSideChat>((request, caller) =>
        {
            (ChatSubject about, ChatData chat) = Find(request.ChatId, caller);
            chats.Stop(about.Suite, chat, "Stopped.");
        });
        rpc.Do<ShareSideChat>((request, caller) =>
        {
            ChatData chat = Find(request.ChatId, caller).Chat;
            chat.IsShared = chat.OwnerId == caller.Id || chat.IsShared ? true : throw DevException.Forbidden("Only whoever started it shares it.");
        });
        rpc.Do<DeleteSideChat>((request, caller) =>
        {
            (ChatSubject about, ChatData chat) = Find(request.ChatId, caller);
            chats.Delete(about.Suite, chat);
        });
        rpc.Do<SeeSideChat>((request, caller) => Find(request.ChatId, caller).Chat.Seen[caller.Require().Id] = time.GetUtcNow());
    }

    private ChatSubject Askable(string? changeId, string? lineId, Caller caller)
    {
        ChatSubject about;
        if (changeId is not null)
        {
            (SuiteState suite, ProductData product, ChangeData change) = guard.Change(changeId, caller);
            about = new() { Suite = suite, Product = product, Line = briefs.LineOf(suite, change), Change = change };
        }
        else
        {
            (SuiteState suite, ProductData product, LineData line) = guard.Line(lineId ?? "", caller);
            about = new() { Suite = suite, Product = product, Line = line };
        }

        guard.Require(about.Suite, caller, PermissionKeys.RunAi, about.Product);
        return about;
    }

    private (ChatSubject About, ChatData Chat) Find(string chatId, Caller caller)
    {
        string userId = caller.Require().Id;
        ChatData chat = store.Suites.Select(suite => suite.Chats.Find(chatId)).OfType<ChatData>().FirstOrDefault() is { CycleId: null } found && found.IsSeenBy(userId)
            ? found
            : throw DevException.Missing("The side chat");
        return (Askable(chat.LineId is null ? chat.ChangeId : null, chat.LineId, caller), chat);
    }

    private SideChatList List(GetSideChats request, Caller caller)
    {
        ChatSubject about = Askable(request.ChangeId, request.LineId, caller);
        string userId = caller.Require().Id;

        // A change's page names its agents itself.
        bool isOfLine = about.Change is null;
        return new()
        {
            Agents = isOfLine ? agentViews.Choices(about.Suite, new() { UserId = userId, Product = about.Product, Line = about.Line }) : [],
            DefaultAgentIds = isOfLine ? agents.For(about.Suite, DefaultUse.SideChats, about.Product) : [],
            Chats = [.. about.Suite.Chats.Peek().Where(chat => about.Holds(chat) && chat.IsSeenBy(userId)).Select(chat => Summary(about, chat, userId)).OrderByDescending(chat => chat.Updated)],
        };
    }

    private SideChatView View(GetSideChat request, Caller caller)
    {
        (ChatSubject about, ChatData chat) = Find(request.ChatId, caller);
        string userId = caller.Require().Id;
        return new()
        {
            Summary = Summary(about, chat, userId),
            Messages = views.Messages(about.Suite, about.Product, chat, caller),

            // A job that is gone, such as with its engine, leaves its question unanswered.
            Problem = chats.IsAnswering(about.Suite, chat) || chat.Entries is not [.., { IsAnswer: false }] ? null : chat.Problem ?? "That was not answered.",
            AgentId = chat.AgentId,
            CanShare = !chat.IsShared && chat.OwnerId == userId,
        };
    }

    private SideChatSummary Summary(ChatSubject about, ChatData chat, string userId)
    {
        string title = chat.Entries.FirstOrDefault()?.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        return new()
        {
            Id = chat.Id,
            Title = title.Length <= longestTitle ? title : $"{title[..longestTitle]}...",
            Owner = people.Person(chat.OwnerId, about.Suite.Data, about.Product),
            IsShared = chat.IsShared,
            IsAnswering = chats.IsAnswering(about.Suite, chat),
            Activity = chat.DueFor is null ? about.Suite.Jobs.Find(chat.JobId)?.Activity : "Waiting for an agent",
            IsUnread = chat.IsUnreadBy(userId),
            Updated = chat.Entries.LastOrDefault()?.Time ?? default,
        };
    }

    private void RequireFiles(ChatSubject about)
    {
        guard.Active(about.Suite, about.Product, about.Change is null ? about.Line : about.Suite.Lines.Find(about.Change.LineId));
        if (about.Change?.State == ChangeState.Report)
        {
            throw new DevException("Open it first.");
        }

        if (about.Change is { LineId: null })
        {
            throw new DevException("Choose a line first.");
        }
    }

    private IdResult Ask(AskSideChat request, Caller caller)
    {
        ChatSubject about = Askable(request.ChangeId, request.LineId, caller);
        string userId = caller.Require().Id;
        RequireFiles(about);
        string text = request.Text.Trim();
        if (text.Length == 0 || text.Length > mostAsked)
        {
            throw new DevException($"Ask something of up to {mostAsked} characters.");
        }

        ChatData? known = request.ChatId is null ? null : Find(request.ChatId, caller).Chat;
        if (known is not null && !about.Holds(known))
        {
            throw DevException.Missing("The side chat");
        }

        ChatData chat = known ?? new() { Id = Ids.New(), ChangeId = about.Change?.Id ?? "", LineId = about.Change is null ? about.Line.Id : null, OwnerId = userId };
        if (chats.IsAnswering(about.Suite, chat))
        {
            throw new DevException("Wait for the answer first.");
        }

        ChatEntryData entry = new() { Id = Ids.New(), AuthorId = userId, AuthorRole = access.Actual(() => access.RoleOf(about.Suite.Data, userId, about.Product)), Text = text, Time = time.GetUtcNow() };
        string? before = chat.AgentId;
        chat.AgentId = request.AgentId ?? before;
        chat.Entries.Add(entry);
        try
        {
            chats.Ask(about, chat, userId);
        }
        catch (DevException)
        {
            // Nothing was asked, and what was typed is still with whoever typed it.
            chat.Entries.Remove(entry);
            chat.AgentId = before;
            throw;
        }

        chat.Seen[userId] = time.GetUtcNow();
        if (known is null)
        {
            about.Suite.Chats.Add(chat);
        }

        return new() { Id = chat.Id };
    }

    private void Retry(RetrySideChat request, Caller caller)
    {
        (ChatSubject about, ChatData chat) = Find(request.ChatId, caller);
        RequireFiles(about);
        if (chat.Entries is [.., { IsAnswer: false }] && !chats.IsAnswering(about.Suite, chat))
        {
            chats.Ask(about, chat, caller.Require().Id);
        }
    }
}
