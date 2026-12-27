namespace Markwardt.Portal.Dev;

/// <summary>Hands jobs of changes to the worker, or to the runner of a local engine; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IJobs
{
    /// <summary>Starts a job.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="job">The job, with its prompt and settings.</param>
    void Submit(SuiteState suite, ChangeData change, JobData job);

    /// <summary>Joins a prompt to a job under way.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <param name="prompt">The prompt.</param>
    void Send(SuiteState suite, JobData job, PromptData prompt);

    /// <summary>Asks a job to pause.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <param name="hard">Whether to cut it off.</param>
    /// <returns>False when the job had not begun to be handed out and is gone without a word.</returns>
    bool Pause(SuiteState suite, JobData job, bool hard);

    /// <summary>Stops a job and forgets it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    void Cancel(SuiteState suite, JobData job);

    /// <summary>Has the worker delete a change's copy.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    void Forget(SuiteState suite, ChangeData change);

    /// <summary>The request that starts a worker job, from what the job holds.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="job">The job.</param>
    /// <returns>The request.</returns>
    StartJob Request(SuiteState suite, ChangeData change, JobData job);

    /// <summary>The job as a runner gets it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="job">The job.</param>
    /// <returns>The job.</returns>
    RunnerJob ForRunner(SuiteState suite, ChangeData change, JobData job);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="briefs">What the AI is given.</param>
/// <param name="lines">The line rules.</param>
/// <param name="people">The users.</param>
internal sealed class Jobs(IStore store, IOutbox outbox, IBriefs briefs, ILineRules lines, IPeople people) : IJobs
{
    /// <inheritdoc />
    public void Submit(SuiteState suite, ChangeData change, JobData job)
    {
        suite.Jobs.Add(job);
        if (job.ComputerId is null)
        {
            outbox.Add(Request(suite, change, job), job.Id);
        }
        else
        {
            job.Activity = $"Waiting for {store.Global.Computers.Find(job.ComputerId)?.Name ?? "a computer"}";
        }
    }

    /// <inheritdoc />
    public void Send(SuiteState suite, JobData job, PromptData prompt)
    {
        string text = prompt.Text;
        if (job.ComputerId is null)
        {
            job.Joined.Add(prompt);
            outbox.Add(new SendToJob { JobId = job.Id, Text = text, Attachments = Attachments(suite, prompt.AttachmentIds) }, changeId: job.ChangeId, joined: prompt);
        }
        else if (job.Delivered is null)
        {
            job.Prompt = $"{job.Prompt}\n\n{text}";
        }
        else
        {
            Control(suite, job, RunnerJobKind.Send, text);
        }
    }

    /// <inheritdoc />
    public bool Pause(SuiteState suite, JobData job, bool hard)
    {
        if (job.ComputerId is null)
        {
            if (!job.IsSent && outbox.Withdraw(job.Id))
            {
                suite.Jobs.Remove(job.Id);
                return false;
            }

            outbox.Add(new PauseJob { JobId = job.Id, Hard = hard });
        }
        else if (job.Delivered is null)
        {
            suite.Jobs.Remove(job.Id);
            return false;
        }
        else
        {
            Control(suite, job, hard ? RunnerJobKind.Stop : RunnerJobKind.Pause, null);
        }

        return true;
    }

    /// <inheritdoc />
    public void Cancel(SuiteState suite, JobData job)
    {
        if (job.ComputerId is null)
        {
            if (job.IsSent || !outbox.Withdraw(job.Id))
            {
                outbox.Add(new CancelJob { JobId = job.Id });
            }
        }
        else if (job.Delivered is not null)
        {
            Control(suite, job, RunnerJobKind.Cancel, null);
        }

        suite.Jobs.Remove(job.Id);
    }

    /// <inheritdoc />
    public void Forget(SuiteState suite, ChangeData change)
    {
        if (change.WorkedOn)
        {
            outbox.Add(new DeleteCopy { Suite = suite.Ref, ChangeId = change.Id });
        }
    }

    /// <inheritdoc />
    public StartJob Request(SuiteState suite, ChangeData change, JobData job)
    {
        LineData line = briefs.LineOf(suite, change);
        ProductData product = suite.Products.Find(change.ProductId)!;
        EngineData engine = suite.Data.Engines.First(item => item.Id == job.EngineId);
        return new()
        {
            JobId = job.Id,
            Kind = job.Kind,
            Suite = suite.Ref,
            ChangeId = change.Id,
            Product = briefs.Source(suite, line),
            Uses = briefs.Uses(suite, line),
            Engine = new() { EngineId = engine.Id, Provider = engine.Provider, ApiKey = engine.ApiKey, Server = engine.Server, Model = job.Model, Effort = job.Effort },
            Prompt = job.Prompt ?? "",
            Instructions = job.Instructions ?? "",
            Attachments = Attachments(suite, job.AttachmentIds),
            History = job.History,
            Title = change.Title,
            Credits = people.Contributors(change.CreditIds.Append(job.UserId)),
            SetupScript = product.Actions.FirstOrDefault(action => action.Kind == ActionKind.Setup)?.Script,
            Continue = job.Continue,
        };
    }

    /// <inheritdoc />
    public RunnerJob ForRunner(SuiteState suite, ChangeData change, JobData job)
    {
        LineData line = briefs.LineOf(suite, change);
        ProductData product = suite.Products.Find(change.ProductId)!;
        EngineData engine = suite.Data.Engines.First(item => item.Id == job.EngineId);
        return new()
        {
            Id = job.Id,
            Kind = RunnerJobKind.Work,
            SuiteId = suite.Id,
            ProductId = product.Id,
            ProductName = product.Name,
            LineName = product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}",
            CopyKey = $"change-{change.Id}",
            Products = [product.Name, .. lines.Closure(suite, line).Select(used => suite.Products.Find(used.ProductId)!.Name)],
            Prompt = job.Prompt,
            Instructions = job.Instructions,
            Provider = engine.Provider.ToString().ToLowerInvariant(),
            ApiKey = engine.ApiKey,
            Server = engine.Server,
            Model = job.Model,
            Effort = job.Effort,
            SessionKey = $"{change.Id}-{engine.Id}",
            History = job.History,
        };
    }

    private IReadOnlyList<JobAttachment> Attachments(SuiteState suite, IReadOnlyList<string> ids)
        => [.. ids.Select(suite.Attachments.Find).OfType<AttachmentData>()
            .Select(file => new JobAttachment { Name = file.Name, Path = Path.Combine(suite.Location, "attachments", file.Id) })];

    private void Control(SuiteState suite, JobData job, RunnerJobKind kind, string? text)
    {
        string id = Ids.New();
        ChangeData change = suite.Changes.Find(job.ChangeId)!;
        store.Global.Controls.Add(new()
        {
            Id = id,
            Order = store.Global.NextOrder(),
            ComputerId = job.ComputerId!,
            Job = new()
            {
                Id = id,
                Kind = kind,
                TargetJobId = job.Id,
                SuiteId = suite.Id,
                ProductId = change.ProductId,
                ProductName = suite.Products.Find(change.ProductId)!.Name,
                LineName = "",
                CopyKey = $"change-{change.Id}",
                Prompt = text,
            },
        });
    }
}
