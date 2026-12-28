namespace Markwardt.Portal.Dev;

/// <summary>Requests about the suite's AI instructions.</summary>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="views">The views.</param>
/// <param name="addresses">The readable addresses.</param>
internal sealed class InstructionHandlers(IGuard guard, IAccess access, IViews views, IAddresses addresses) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetInstructions, InstructionsView>(Page);
        rpc.Run<SaveInstruction, IdResult>(Save);
        rpc.Do<RemoveInstruction>((request, caller) =>
        {
            SuiteState suite = guard.Suite(request.SuiteId, caller);
            guard.Require(suite, caller, PermissionKeys.EditInstructions);
            if (suite.Data.Instructions.RemoveAll(item => item.Id == request.InstructionId) == 0)
            {
                throw DevException.Missing("The instruction");
            }
        });
        rpc.Do<SwitchInstruction>(Switch);
    }

    private InstructionsView Page(GetInstructions request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        SuiteData data = suite.Data;
        bool canEdit = access.Has(data, caller.Id, PermissionKeys.EditInstructions);
        if (!canEdit && !access.HasAnywhere(suite, caller.Id, PermissionKeys.RunAi) && !access.HasAnywhere(suite, caller.Id, PermissionKeys.SwitchInstructions))
        {
            throw DevException.Forbidden("The instructions are for those who run AI work, switch them or edit them.");
        }

        List<(ProductData Product, LineData Line)> lines = [.. suite.Products
            .Where(product => product.State == LifeState.Active && access.Sees(data, caller.Id, product))
            .OrderBy(product => product.Name)
            .SelectMany(product => suite.Lines.Where(line => line.ProductId == product.Id && line.State == LifeState.Active).OrderByDescending(line => line.Major).ThenByDescending(line => line.Minor).Select(line => (product, line)))];
        HashSet<string> shown = [.. lines.Select(item => item.Line.Id)];
        return new()
        {
            Items = [.. data.Instructions.Select(item => new Instruction
            {
                Id = item.Id,
                Name = item.Name,
                Text = item.Text,
                DefaultOn = item.DefaultOn,
                MajorRules = [.. item.MajorRules.Where(rule => suite.Products.Find(rule.ProductId) is { } product && access.Sees(data, caller.Id, product))],
                OffLineIds = [.. item.OffLineIds.Where(shown.Contains)],
            })],
            Lines = [.. lines.Select(item => new InstructionLine
            {
                LineId = item.Line.Id,
                ProductId = item.Product.Id,
                Name = item.Product.Kind == ProductKind.Rolling ? item.Product.Name : $"{item.Product.Name} {views.Line(suite, item.Line).Name}",
                Address = addresses.Line(suite, item.Line),
                Major = item.Line.Major,
                CanSwitch = access.Has(data, caller.Id, PermissionKeys.SwitchInstructions, item.Product),
            })],
            CanEdit = canEdit,
        };
    }

    // The AI on a product follows the instructions on there, so writing them needs sight of its files.
    private void RequireSight(SuiteState suite, Caller caller, ProductData product)
    {
        if (!access.Has(suite.Data, caller.Id, PermissionKeys.SeeFiles, product))
        {
            throw DevException.Forbidden("It would be on for a product whose files you may not see.");
        }
    }

    private IdResult Save(SaveInstruction request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Require(suite, caller, PermissionKeys.EditInstructions);
        guard.Active(suite);
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 100 || string.IsNullOrWhiteSpace(request.Text))
        {
            throw new DevException("An instruction needs a name of up to 100 characters and a text.");
        }

        InstructionData? item = suite.Data.Instructions.FirstOrDefault(other => other.Id == request.InstructionId);
        if (request.InstructionId is not null && item is null)
        {
            throw DevException.Missing("The instruction");
        }

        item ??= new() { Id = Ids.New() };

        // A new item is on everywhere.
        foreach (ProductData product in suite.Products.Where(product => suite.Lines.Any(line => line.ProductId == product.Id && !item.OffLineIds.Contains(line.Id))))
        {
            RequireSight(suite, caller, product);
        }

        if (!suite.Data.Instructions.Contains(item))
        {
            suite.Data.Instructions.Add(item);
        }

        item.Name = request.Name.Trim();
        item.Text = request.Text;
        item.DefaultOn = request.DefaultOn;
        // The rules of products the caller may not see are not shown to them, so they stay.
        bool IsSeen(MajorRule rule)
            => suite.Products.Find(rule.ProductId) is { } product && access.Sees(suite.Data, caller.Id, product);
        item.MajorRules = [.. item.MajorRules.Where(rule => !IsSeen(rule)), .. request.MajorRules.Where(IsSeen)];
        return new() { Id = item.Id };
    }

    private void Switch(SwitchInstruction request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        InstructionData item = suite.Data.Instructions.FirstOrDefault(other => other.Id == request.InstructionId) ?? throw DevException.Missing("The instruction");
        LineData line = suite.Lines.Find(request.LineId) ?? throw DevException.Missing("The line");
        ProductData product = suite.Products.Find(line.ProductId)!;
        guard.Require(suite, caller, PermissionKeys.SwitchInstructions, product);
        guard.Active(suite, product, line);
        if (request.On)
        {
            RequireSight(suite, caller, product);
            item.OffLineIds.Remove(line.Id);
        }
        else
        {
            item.OffLineIds.Add(line.Id);
        }
    }
}
