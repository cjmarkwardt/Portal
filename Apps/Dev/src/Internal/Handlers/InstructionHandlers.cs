namespace Markwardt.Portal.Dev;

/// <summary>
/// Instructions the AI is given for each kind of work, of a suite and what a product adds to them.
/// </summary>
internal sealed class InstructionHandlers(IGuard guard, IAccess access) : IHandlers
{
    private readonly int limit = 20_000;

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetInstructions, InstructionsView>(Page);
        rpc.Do<SaveInstruction>(Save);
    }

    private InstructionsView Page(GetInstructions request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        ProductData? product = Product(suite, request.ProductId, caller);
        bool canEdit = MayEdit(suite, caller, product);
        if (!canEdit && !access.HasAnywhere(suite, caller.Id, PermissionKeys.RunAi))
        {
            throw DevException.Forbidden("The instructions are for those who run AI work or edit them.");
        }

        return new()
        {
            Texts = new Dictionary<InstructionKind, string>(product?.Guides ?? suite.Data.Guides),
            Suite = product is null ? new Dictionary<InstructionKind, string>() : new Dictionary<InstructionKind, string>(suite.Data.Guides),
            CanEdit = canEdit,
        };
    }

    private void Save(SaveInstruction request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        ProductData? product = Product(suite, request.ProductId, caller);
        if (!MayEdit(suite, caller, product))
        {
            throw DevException.Forbidden("You may not edit these instructions.");
        }

        guard.Active(suite, product);
        if (!Enum.IsDefined(request.Kind) || request.Text.Length > limit)
        {
            throw new DevException($"Instructions are up to {limit} characters.");
        }

        // The AI on a product follows what is written here, so writing it needs sight of that product's files.
        IEnumerable<ProductData> applied = product is null ? suite.Products.Where(item => item.State == LifeState.Active) : [product];
        if (applied.Any(item => !access.Has(suite.Data, caller.Id, PermissionKeys.SeeFiles, item)))
        {
            throw DevException.Forbidden("They apply to a product whose files you may not see.");
        }

        Dictionary<InstructionKind, string> texts = product?.Guides ?? suite.Data.Guides;
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            texts.Remove(request.Kind);
        }
        else
        {
            texts[request.Kind] = request.Text.Trim();
        }
    }

    // A single product suite has one set of instructions, the suite's.
    private ProductData? Product(SuiteState suite, string? productId, Caller caller)
    {
        if (productId is null || suite.Data.IsSingle)
        {
            return null;
        }

        return suite.Products.Find(productId) is { } product && access.Sees(suite.Data, caller.Id, product) ? product : throw DevException.Missing("The product");
    }

    private bool MayEdit(SuiteState suite, Caller caller, ProductData? product)
        => product is null
            ? access.Has(suite.Data, caller.Id, PermissionKeys.EditInstructions)
            : access.Has(suite.Data, caller.Id, PermissionKeys.ProductInstructions, product);
}
