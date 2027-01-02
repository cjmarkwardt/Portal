namespace Markwardt.Portal.Dev;

/// <summary>
/// Makes missions of the cycles that had a prompt and an owner: the prompt becomes what was first said to the planner,
/// agents that are not shared go, and nobody owns it any more.
/// </summary>
internal interface ICycleUpgrade
{
    /// <summary>Carries a suite over, once, after its agents.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="global">What is kept for all of Dev, which is only read.</param>
    void Apply(SuiteState suite, GlobalState global);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class CycleUpgrade(TimeProvider time) : ICycleUpgrade
{
    /// <summary>Gets the version of a suite's cycles once it is carried over.</summary>
    public static int Version { get; } = 1;

    /// <inheritdoc />
    public void Apply(SuiteState suite, GlobalState global)
    {
        SuiteData data = suite.Data;
        if (data.CyclesVersion >= Version)
        {
            return;
        }

        bool IsShared(string agentId)
            => data.Agents.Any(agent => agent.Id == agentId) || (data.Added.GetValueOrDefault(agentId)?.IsShared == true && global.Agents.Find(agentId) is not null);

        foreach (ProductData product in suite.Products.Where(product => product.Cycles.Count > 0))
        {
            foreach (CycleData cycle in product.Cycles)
            {
                List<ChangeData> made = [.. suite.Changes.Where(change => change.CycleId == cycle.Id).OrderBy(change => change.Created)];
                cycle.Number = ++product.NextCycle;
                cycle.AgentIds = [.. cycle.AgentIds.Select(group => group.Where(IsShared).ToList()).Where(group => group.Count > 0)];

                // One that had stopped, such as since its owner lost a permission, does not start again by losing its owner.
                cycle.IsPaused |= cycle.Problem is not null;
                cycle.AutoMerge &= cycle.Problem is null;
                cycle.PauseReason = cycle.Problem?.TrimEnd('.');
                suite.CycleRuns.Add(new()
                {
                    Id = cycle.Id,
                    ProductId = product.Id,
                    Picks = [.. made.Select(change => new CyclePickData { ChangeId = change.Id, Number = change.Number, Title = change.Title, Time = change.Created })],
                });
                ChatData planner = new() { Id = cycle.Id, CycleId = cycle.Id, LineId = cycle.LineId, IsShared = true };
                if (!string.IsNullOrWhiteSpace(cycle.Text))
                {
                    planner.Entries.Add(new() { Id = Ids.New(), AuthorId = cycle.UserId, AuthorRole = cycle.Role, Text = cycle.Text, Time = made.FirstOrDefault()?.Created ?? time.GetUtcNow() });
                }

                suite.Chats.Add(planner);
                cycle.Text = "";
                cycle.UserId = "";
                cycle.Role = Role.None;
                cycle.Problem = null;
                cycle.LastChangeId = null;
            }
        }

        data.CyclesVersion = Version;
    }
}
