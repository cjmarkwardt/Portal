namespace Markwardt.Portal.Dev;

/// <summary>
/// Journals as developers read and write them.
/// </summary>
/// <param name="guard">Finds what is asked for.</param>
/// <param name="access">The permissions.</param>
/// <param name="journals">The journals.</param>
/// <param name="people">Who wrote what.</param>
/// <param name="addresses">Where changes are.</param>
internal sealed class JournalHandlers(IGuard guard, IAccess access, IJournals journals, IPeople people, IAddresses addresses) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetJournal, JournalView>(Page);
        rpc.Do<AddNote>(Add);
        rpc.Do<EditNote>((request, caller) => Change(request.SuiteId, request.NoteId, caller, (suite, note) => journals.Edit(suite, note, caller.Id!, request.Text, request.Details)));
        rpc.Do<LockNote>((request, caller) => Change(request.SuiteId, request.NoteId, caller, (suite, note) => journals.Lock(suite, note, request.IsLocked)));
        rpc.Do<RemoveNote>((request, caller) => Change(request.SuiteId, request.NoteId, caller, journals.Remove));
    }

    private JournalView Page(GetJournal request, Caller caller)
    {
        (SuiteState suite, JournalRef journal) = Open(request.SuiteId, new(request.ProductId, request.Major, request.LineId), caller);
        ProductData? product = suite.Products.Find(journal.ProductId);
        return new()
        {
            CanWrite = journals.IsActive(suite, journal),
            Notes = [.. journals.Notes(suite, journal).Select(note => new JournalNote
            {
                Id = note.Id,
                Text = note.Text,
                Details = note.Details,
                IsLocked = note.IsLocked,
                Time = note.Time,
                Author = note.AuthorId is null ? null : people.Person(note.AuthorId, suite.Data, product),
                Origin = Origin(suite, note, caller),
            })],
        };
    }

    private void Add(AddNote request, Caller caller)
    {
        (SuiteState suite, JournalRef journal) = Open(request.SuiteId, new(request.ProductId, request.Major, request.LineId), caller);
        journals.Add(suite, journal, caller.Id!, request.Text, request.Details);
    }

    private void Change(string suiteId, string noteId, Caller caller, Action<SuiteState, NoteData> change)
    {
        SuiteState suite = guard.Suite(suiteId, caller);
        if (!access.HasAnywhere(suite, caller.Id, PermissionKeys.Develop) || suite.Notes.Find(noteId) is not { } note)
        {
            throw DevException.Missing("The note");
        }

        Open(suiteId, note.Journal, caller);
        change(suite, note);
    }

    private (SuiteState Suite, JournalRef Journal) Open(string suiteId, JournalRef named, Caller caller)
    {
        SuiteState suite = guard.Suite(suiteId, caller);
        if (named.ProductId is null)
        {
            if (!access.HasAnywhere(suite, caller.Id, PermissionKeys.Develop))
            {
                throw DevException.Forbidden("Journals are for developers.");
            }
        }
        else
        {
            (SuiteState around, ProductData product) = guard.Product(named.ProductId, caller);
            if (around.Id != suite.Id)
            {
                throw DevException.Missing("The product");
            }

            guard.Require(suite, caller, PermissionKeys.Develop, product);
        }

        return (suite, journals.Require(suite, named));
    }

    // The suite's journal is read across products, so a change says more than what it is only to who may see it.
    private NoteOrigin? Origin(SuiteState suite, NoteData note, Caller caller)
    {
        NoteOrigin? origin = journals.Origin(suite, note);
        return origin is not null && suite.Changes.Find(note.ChangeId) is { } change && suite.Products.Find(change.ProductId) is { } product
            && (access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, product) || access.Has(suite.Data, caller.Id, PermissionKeys.Report, product))
            ? origin with { Title = change.Title, Address = addresses.Change(suite, change) }
            : origin;
    }
}
