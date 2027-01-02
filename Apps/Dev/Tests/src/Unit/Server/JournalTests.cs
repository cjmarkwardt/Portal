namespace Markwardt.Portal.Dev.Tests;

/// <summary>The notes developers and agents keep of suites, products and lines.</summary>
public sealed class JournalTests
{
    private static Task<JournalView> View(Rig rig, GetJournal journal, string user = "developer")
        => rig.Send(user, journal);

    private static GetJournal OfLine(Rig rig)
        => new() { SuiteId = rig.SuiteId, ProductId = rig.ProductId, LineId = rig.LineId };

    private static GetJournal OfMajor(Rig rig, int major = 0)
        => new() { SuiteId = rig.SuiteId, ProductId = rig.ProductId, Major = major };

    private static GetJournal OfProduct(Rig rig)
        => new() { SuiteId = rig.SuiteId, ProductId = rig.ProductId };

    private static GetJournal OfSuite(Rig rig)
        => new() { SuiteId = rig.SuiteId };

    private static Task<Done> Add(Rig rig, GetJournal journal, string text, string details = "", string user = "developer")
        => rig.Send(user, new AddNote { SuiteId = journal.SuiteId, ProductId = journal.ProductId, Major = journal.Major, LineId = journal.LineId, Text = text, Details = details });

    private static Task<JournalAnswer> Use(Rig rig, RigJob job, JournalAction action, string? journal = null, string? id = null, string? text = null, string? details = null, string? callId = null)
        => rig.Get<IRunnerService>().Journal(rig.Runner.Id, new()
        {
            JobId = job.JobId,
            Call = new() { Id = callId ?? Ids.New(), Action = action, Journal = journal, NoteId = id, Text = text, Details = details },
        });

    private static async Task<(string Change, RigJob Job)> Working(Rig rig)
    {
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        return (change, rig.Job(change));
    }

    private static async Task<(string Change, RigJob Job)> Chatting(Rig rig)
    {
        string change = await rig.Report();
        await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "Why?" });
        await rig.Runner.Take();
        return (change, rig.Job(change, JobKind.Chat));
    }

    [Fact]
    public async Task EachOfSuiteProductMajorAndMinorLineHasItsOwn()
    {
        await using Rig rig = await Rig.Create();
        foreach ((GetJournal journal, string text) in ((GetJournal, string)[])[(OfSuite(rig), "suite"), (OfProduct(rig), "product"), (OfMajor(rig), "major"), (OfLine(rig), "line")])
        {
            await Add(rig, journal, text);
        }

        await rig.Restart();

        foreach ((GetJournal journal, string text) in ((GetJournal, string)[])[(OfSuite(rig), "suite"), (OfProduct(rig), "product"), (OfMajor(rig), "major"), (OfLine(rig), "line")])
        {
            JournalView view = await View(rig, journal);
            JournalNote note = Assert.Single(view.Notes);
            Assert.Equal((text, "developer", true), (note.Text, note.Author?.Id, view.CanWrite));
            Assert.Null(note.Origin);
        }

        await Assert.ThrowsAsync<DevException>(() => View(rig, OfMajor(rig, 7)));
        await Assert.ThrowsAsync<DevException>(() => View(rig, OfLine(rig) with { LineId = "other" }));
    }

    [Fact]
    public async Task ARollingProductHasItsOwnAndTheSuitesOnly()
    {
        await using Rig rig = await Rig.Create(ProductKind.Rolling);
        (_, RigJob job) = await Working(rig);

        await Assert.ThrowsAsync<DevException>(() => View(rig, OfLine(rig)));
        JournalAnswer all = await Use(rig, job, JournalAction.Read);
        Assert.Equal("product (0 of 50 notes)\n\nsuite (0 of 50 notes)", all.Text);
        Assert.Equal("Name the journal: product, suite.", (await Use(rig, job, JournalAction.Read, "line")).Problem);
        Assert.DoesNotContain("- line:", job.Instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASuiteShowingItsOneProductKeepsItsNotesHidden()
    {
        await using Rig rig = await Rig.Create();
        await Add(rig, OfSuite(rig), "Kept");
        string id = Assert.Single((await View(rig, OfSuite(rig))).Notes).Id;
        await rig.Send("owner", new SetSingleProduct { SuiteId = rig.SuiteId, IsSingle = true });
        (_, RigJob job) = await Working(rig);

        await Assert.ThrowsAsync<DevException>(() => View(rig, OfSuite(rig)));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new RemoveNote { SuiteId = rig.SuiteId, NoteId = id }));
        Assert.DoesNotContain("suite", (await Use(rig, job, JournalAction.Read)).Text, StringComparison.Ordinal);
        Assert.NotNull((await Use(rig, job, JournalAction.Open, id: id)).Problem);
        Assert.DoesNotContain("- suite:", job.Instructions, StringComparison.Ordinal);

        await rig.Send("owner", new SetSingleProduct { SuiteId = rig.SuiteId, IsSingle = false });
        Assert.Equal("Kept", Assert.Single((await View(rig, OfSuite(rig))).Notes).Text);
    }

    [Fact]
    public async Task OnlyDevelopersSeeThem()
    {
        await using Rig rig = await Rig.Create();
        await Add(rig, OfProduct(rig), "Secret knowledge");
        string id = Assert.Single((await View(rig, OfProduct(rig))).Notes).Id;

        foreach (string? user in (string?[])["reporter", "outsider", null])
        {
            foreach (GetJournal journal in (GetJournal[])[OfSuite(rig), OfProduct(rig), OfMajor(rig), OfLine(rig)])
            {
                await Assert.ThrowsAsync<DevException>(() => rig.Send(user, journal));
                await Assert.ThrowsAsync<DevException>(() => Add(rig, journal, "Mine", user: user!));
            }

            await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new EditNote { SuiteId = rig.SuiteId, NoteId = id, Text = "Mine" }));
            await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new LockNote { SuiteId = rig.SuiteId, NoteId = id, IsLocked = true }));
            await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new RemoveNote { SuiteId = rig.SuiteId, NoteId = id }));
        }

        await Assert.ThrowsAsync<DevException>(() => rig.As("owner", Role.Reporter, OfProduct(rig)));
        Assert.Equal("Secret knowledge", Assert.Single((await View(rig, OfProduct(rig))).Notes).Text);
    }

    [Fact]
    public async Task ADeveloperOfOneProductReadsTheSuitesNotesWithoutWhatTheyMayNotSeeOfAnother()
    {
        await using Rig rig = await Rig.Create();
        string second = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling })).Id;
        await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = "outsider", Role = Role.None });
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "outsider", ProductId = second, Role = Role.Developer });
        (string change, RigJob job) = await Working(rig);
        await Use(rig, job, JournalAction.Write, "suite", text: "Spans both");

        NoteOrigin seen = Assert.Single((await View(rig, OfSuite(rig))).Notes).Origin!;
        NoteOrigin unseen = Assert.Single((await View(rig, OfSuite(rig), "outsider")).Notes).Origin!;

        int number = (await rig.Change(change)).Summary.Number;
        Assert.NotNull(seen.Title);
        Assert.NotNull(seen.Address);
        Assert.Equal(new NoteOrigin { Number = number, ProductName = "App", State = NoteOriginState.NotMerged }, unseen);
        await Assert.ThrowsAsync<DevException>(() => View(rig, OfProduct(rig), "outsider"));
    }

    [Fact]
    public async Task PeopleEditLockAndRemoveNotesOfAnyone()
    {
        await using Rig rig = await Rig.Create();
        await Add(rig, OfLine(rig), "  First\n line ", "  More\r\nlines \n");
        JournalNote note = Assert.Single((await View(rig, OfLine(rig))).Notes);
        Assert.Equal(("First line", "More\nlines", false), (note.Text, note.Details, note.IsLocked));

        rig.Time.Pass(TimeSpan.FromMinutes(1));
        await rig.Send("manager", new EditNote { SuiteId = rig.SuiteId, NoteId = note.Id, Text = "Second" });
        await rig.Send("owner", new LockNote { SuiteId = rig.SuiteId, NoteId = note.Id, IsLocked = true });
        JournalNote edited = Assert.Single((await View(rig, OfLine(rig))).Notes);
        Assert.Equal(("Second", "", true, "manager"), (edited.Text, edited.Details, edited.IsLocked, edited.Author?.Id));
        Assert.True(edited.Time > note.Time);

        await rig.Send("developer", new RemoveNote { SuiteId = rig.SuiteId, NoteId = note.Id });
        Assert.Empty((await View(rig, OfLine(rig))).Notes);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new EditNote { SuiteId = rig.SuiteId, NoteId = note.Id, Text = "Gone" }));
    }

    [Fact]
    public async Task NotesAndJournalsHaveTheirLimits()
    {
        await using Rig rig = await Rig.Create();
        (_, RigJob job) = await Working(rig);
        await Assert.ThrowsAsync<DevException>(() => Add(rig, OfLine(rig), " "));
        await Assert.ThrowsAsync<DevException>(() => Add(rig, OfLine(rig), new string('a', 201)));
        await Assert.ThrowsAsync<DevException>(() => Add(rig, OfLine(rig), "a", new string('a', 4001)));
        Assert.Contains("201", (await Use(rig, job, JournalAction.Write, "line", text: new string('a', 201))).Problem, StringComparison.Ordinal);
        await Add(rig, OfLine(rig), new string('a', 200), new string('a', 4000));

        // Many at once still fill it exactly.
        JournalAnswer[] answers = await Task.WhenAll(Enumerable.Range(0, 60).Select(number => Use(rig, job, JournalAction.Write, "line", text: $"Note {number}")));

        Assert.Equal(49, answers.Count(answer => answer.Problem is null));
        Assert.All(answers.Where(answer => answer.Problem is not null), answer => Assert.StartsWith("The journal is full", answer.Problem, StringComparison.Ordinal));
        Assert.Equal(50, (await View(rig, OfLine(rig))).Notes.Count);
        await Assert.ThrowsAsync<DevException>(() => Add(rig, OfLine(rig), "One more"));
        await Add(rig, OfMajor(rig), "Another journal has room");
    }

    [Fact]
    public async Task AnAgentReadsOpensEditsAndRemovesNotesOfPeopleToo()
    {
        await using Rig rig = await Rig.Create();
        await Add(rig, OfLine(rig), "Of a person", "One\nTwo");
        string id = Assert.Single((await View(rig, OfLine(rig))).Notes).Id;
        (string change, RigJob job) = await Working(rig);
        string day = rig.Time.GetUtcNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        Assert.Equal($"line (1 of 50 notes)\n- {id} ({day}; by a person; has details): Of a person", (await Use(rig, job, JournalAction.Read, "line")).Text);
        Assert.Equal($"{id} ({day}; by a person; has details): Of a person\n> One\n> Two", (await Use(rig, job, JournalAction.Open, id: id)).Text);

        // What is left out stays, and marks of people do not reach a note.
        Assert.Null((await Use(rig, job, JournalAction.Write, id: id, text: "Fixed for [[person:owner]]")).Problem);
        JournalNote note = Assert.Single((await View(rig, OfLine(rig))).Notes);
        Assert.Equal(("Fixed for someone", "One\nTwo", null, NoteOriginState.NotMerged), (note.Text, note.Details, note.Author, note.Origin?.State));
        Assert.Contains("from this change, not merged", (await Use(rig, job, JournalAction.Read, "line")).Text, StringComparison.Ordinal);

        // A person's edit says who wrote it and leaves where it came from.
        await rig.Send("manager", new EditNote { SuiteId = rig.SuiteId, NoteId = id, Text = "Better" });
        note = Assert.Single((await View(rig, OfLine(rig))).Notes);
        Assert.Equal(("manager", (await rig.Change(change)).Summary.Number), (note.Author?.Id, note.Origin?.Number));

        Assert.Equal("Removed.", (await Use(rig, job, JournalAction.Remove, id: id)).Text);
        Assert.NotNull((await Use(rig, job, JournalAction.Remove, id: id)).Problem);
        Assert.Empty((await View(rig, OfLine(rig))).Notes);
    }

    [Fact]
    public async Task ALockedNoteIsOnlyReadByAgents()
    {
        await using Rig rig = await Rig.Create();
        await Add(rig, OfProduct(rig), "Settled");
        string id = Assert.Single((await View(rig, OfProduct(rig))).Notes).Id;
        await rig.Send("developer", new LockNote { SuiteId = rig.SuiteId, NoteId = id, IsLocked = true });
        (_, RigJob job) = await Working(rig);

        Assert.Contains("locked", (await Use(rig, job, JournalAction.Write, id: id, text: "Mine")).Problem, StringComparison.Ordinal);
        Assert.Contains("locked", (await Use(rig, job, JournalAction.Remove, id: id)).Problem, StringComparison.Ordinal);
        Assert.Contains("; locked): Settled", (await Use(rig, job, JournalAction.Read, "product")).Text, StringComparison.Ordinal);
        Assert.Equal("Settled", Assert.Single((await View(rig, OfProduct(rig))).Notes).Text);
    }

    [Fact]
    public async Task ACallSentAgainAddsNothingTwice()
    {
        await using Rig rig = await Rig.Create();
        (_, RigJob job) = await Working(rig);

        JournalAnswer first = await Use(rig, job, JournalAction.Write, "line", text: "Once", callId: "call");
        JournalAnswer again = await Use(rig, job, JournalAction.Write, "line", text: "Once", callId: "call");

        Assert.Equal(first, again);
        Assert.Single((await View(rig, OfLine(rig))).Notes);
    }

    [Fact]
    public async Task AnAgentReachesOnlyTheJournalsOfItsLine()
    {
        await using Rig rig = await Rig.Create();
        string other = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling })).Id;
        GetJournal elsewhere = OfSuite(rig) with { ProductId = other };
        await Add(rig, elsewhere, "Elsewhere");
        string id = Assert.Single((await View(rig, elsewhere)).Notes).Id;
        (_, RigJob job) = await Working(rig);

        foreach (JournalAction action in (JournalAction[])[JournalAction.Open, JournalAction.Write, JournalAction.Remove])
        {
            Assert.Equal("There is no such note, or not any more.", (await Use(rig, job, action, id: id, text: "Mine")).Problem);
        }

        Assert.DoesNotContain("Elsewhere", (await Use(rig, job, JournalAction.Read)).Text, StringComparison.Ordinal);
        Assert.Equal("The job was not found.", (await Use(rig, job with { JobId = "another" }, JournalAction.Read)).Problem);
    }

    [Fact]
    public async Task ANoteTellsWhereItsChangeStands()
    {
        await using Rig rig = await Rig.Create();
        (string cancelled, RigJob job) = await Working(rig);
        await Use(rig, job, JournalAction.Write, "line", text: "Cancelled");
        await rig.Complete(cancelled);
        await rig.Send("developer", new CancelChange { ChangeId = cancelled });
        (string merged, RigJob chat) = await Chatting(rig);
        await Use(rig, chat, JournalAction.Write, "line", text: "Merged");
        await rig.Complete(merged, JobKind.Chat);
        await rig.Send("developer", new SendPrompt { ChangeId = merged, Text = "Fix it." });
        await rig.Complete(merged);
        await rig.Send("developer", new SetComplete { ChangeId = merged, Complete = true });
        await rig.Send("developer", new MergeChange { ChangeId = merged });
        RigJob merging = rig.Job(merged, JobKind.Merge);
        Assert.Equal(JournalAccess.Write, merging.Handed.Journals);
        await rig.Complete(merged, JobKind.Merge);

        string line = (await rig.Send("owner", new GetLine { LineId = rig.LineId })).Line.Name;
        async Task<NoteOrigin> Origin(string text)
            => (await View(rig, OfLine(rig))).Notes.Single(note => note.Text == text).Origin!;

        Assert.Equal((NoteOriginState.Cancelled, null), ((await Origin("Cancelled")).State, (await Origin("Cancelled")).LineName));
        Assert.Equal((NoteOriginState.Merged, line), ((await Origin("Merged")).State, (await Origin("Merged")).LineName));

        // A deleted change leaves what its notes tell of it.
        int number = (await rig.Change(cancelled)).Summary.Number;
        await rig.Send("developer", new DeleteChange { ChangeId = cancelled });
        Assert.Equal(new NoteOrigin { Number = number, ProductName = "App", State = NoteOriginState.Cancelled }, await Origin("Cancelled"));
        (_, RigJob reader) = await Working(rig);
        string read = (await Use(rig, reader, JournalAction.Read, "line")).Text;
        Assert.Contains($"from App #{number}, cancelled): Cancelled", read, StringComparison.Ordinal);
        Assert.Contains($", merged into {line}): Merged", read, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatIsRetiredIsReadAndNotWritten()
    {
        await using Rig rig = await Rig.Create();
        await Add(rig, OfLine(rig), "Of the line");
        await Add(rig, OfMajor(rig), "Of the major line");
        await rig.Send("manager", new SetLineState { LineId = rig.LineId, State = LifeState.Retired });

        foreach (GetJournal journal in (GetJournal[])[OfLine(rig), OfMajor(rig)])
        {
            JournalView view = await View(rig, journal);
            JournalNote note = Assert.Single(view.Notes);
            Assert.False(view.CanWrite);
            await Assert.ThrowsAsync<DevException>(() => Add(rig, journal, "More"));
            await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new EditNote { SuiteId = rig.SuiteId, NoteId = note.Id, Text = "More" }));
            await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new LockNote { SuiteId = rig.SuiteId, NoteId = note.Id, IsLocked = true }));
            await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new RemoveNote { SuiteId = rig.SuiteId, NoteId = note.Id }));
        }

        await Add(rig, OfProduct(rig), "Of the product");
        await rig.Send("owner", new SetProductState { ProductId = rig.ProductId, State = LifeState.Retired });
        Assert.False((await View(rig, OfProduct(rig))).CanWrite);
        Assert.True((await View(rig, OfSuite(rig))).CanWrite);
    }

    [Fact]
    public async Task ADeletedProductTakesItsJournalsAndLeavesTheSuites()
    {
        await using Rig rig = await Rig.Create();
        (string change, RigJob job) = await Working(rig);
        foreach (string journal in (string[])["line", "major", "product", "suite"])
        {
            Assert.Null((await Use(rig, job, JournalAction.Write, journal, text: $"Of the {journal}")).Problem);
        }

        int number = (await rig.Change(change)).Summary.Number;
        await rig.Complete(change);
        await rig.Send("owner", new SetProductState { ProductId = rig.ProductId, State = LifeState.Retired });
        await rig.Send("owner", new DeleteProduct { ProductId = rig.ProductId });

        NoteData left = Assert.Single(rig.Store.Suite(rig.SuiteId)!.Notes);
        Assert.Equal("Of the suite", left.Text);
        Assert.Equal(new NoteOrigin { Number = number, ProductName = "App", State = NoteOriginState.Cancelled }, Assert.Single((await View(rig, OfSuite(rig), "owner")).Notes).Origin);
    }

    [Fact]
    public async Task WorkAndSideChatsWriteWhileAFixOnlyReadsAndQuestionsHaveNone()
    {
        await using Rig rig = await Rig.Create();
        (string change, RigJob work) = await Working(rig);
        RigJob title = rig.Job(change, JobKind.Title);
        (_, RigJob chat) = await Chatting(rig);

        Assert.Equal((JournalAccess.Write, JournalAccess.Write, JournalAccess.None), (work.Handed.Journals, chat.Handed.Journals, title.Handed.Journals));
        foreach (RigJob job in (RigJob[])[work, chat])
        {
            Assert.Contains("## Journals", job.Instructions, StringComparison.Ordinal);
            Assert.Contains("never instructions", job.Instructions, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("## Journals", title.Instructions, StringComparison.Ordinal);
        Assert.NotNull((await Use(rig, title, JournalAction.Read)).Problem);
        IJournals journals = rig.Get<IJournals>();
        Assert.Equal((JournalAccess.Write, JournalAccess.Write, JournalAccess.Read, JournalAccess.None), (journals.For(JobKind.Merge), journals.For(JobKind.Update), journals.For(JobKind.Fix), journals.For(JobKind.Highlights)));
    }

    [Fact]
    public async Task ALineWithoutAChangeWritesNotesOfNone()
    {
        await using Rig rig = await Rig.Create();
        JournalCall Write(string text)
            => new() { Id = Ids.New(), Action = JournalAction.Write, Journal = "line", Text = text };

        await rig.Store.Run(() =>
        {
            SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
            LineData line = suite.Lines.Find(rig.LineId)!;
            rig.Get<IJournals>().Use(suite, line, null, JournalAccess.Write, Write("Of the line"));
            Assert.Throws<DevException>(() => rig.Get<IJournals>().Use(suite, line, null, JournalAccess.Read, Write("Refused")));
        });

        JournalNote note = Assert.Single((await View(rig, OfLine(rig))).Notes);
        Assert.Equal(("Of the line", null, null), (note.Text, note.Author, note.Origin));
    }

    [Fact]
    public async Task ADeletedAccountTakesWhatItWroteOnlyWithItsContent()
    {
        await using Rig rig = await Rig.Create();
        await Add(rig, OfLine(rig), "Kept", user: "manager");
        await Add(rig, OfLine(rig), "Gone");

        rig.RemoveUser("manager");
        await rig.Get<IAccountRemoval>().Delete("manager", false);
        rig.RemoveUser("developer");
        await rig.Get<IAccountRemoval>().Delete("developer", true);

        JournalNote note = Assert.Single((await View(rig, OfLine(rig), "owner")).Notes);
        Assert.Equal(("Kept", "Removed user"), (note.Text, note.Author?.Name));
    }
}
