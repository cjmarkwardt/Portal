namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Settings, isolation, engines, resources and dictation.
/// </summary>
/// <param name="settings">The settings.</param>
/// <param name="isolation">Isolation.</param>
/// <param name="engine">The AI.</param>
/// <param name="sandbox">Measures suites.</param>
/// <param name="queue">The jobs.</param>
/// <param name="speech">Dictation.</param>
/// <param name="accounts">The providers' installs and sign-ins.</param>
/// <param name="asker">Asks engines questions of no change.</param>
/// <param name="changes">Asks engines about changes.</param>
/// <param name="images">The image services.</param>
/// <param name="tools">What the server needs installed.</param>
/// <param name="meter">Measures what is in use.</param>
/// <param name="resources">The machine.</param>
internal sealed class SystemRequests(ISettingsStore settings, IIsolation isolation, IEngine engine, ISandbox sandbox, IJobQueue queue, ISpeechReader speech, IProviderAccounts accounts, IEngineAsker asker, IChangeAsker changes, IResources resources, IImageServices images, IHostTools tools, IUseMeter meter) : IRequestGroup
{
    /// <inheritdoc />
    public void Register(IRoutes routes)
    {
        routes.Add<Configure>((request, cancellation) => settings.Set(request.Settings, cancellation));
        routes.Add<GetMachine, MachineInfo>((_, _) => Task.FromResult(resources.Machine));
        routes.Add<GetInUse, LocalUse>((request, cancellation) => meter.Read(request.Suites, cancellation));
        routes.Add<CheckHost, TextResult>(async (_, cancellation) => new TextResult { Text = await tools.Problem(cancellation) ?? "" });
        routes.Add<CheckIsolation, IsolationSetup>((_, cancellation) => isolation.Check(cancellation));
        routes.Add<SetUpIsolation, IsolationSetup>((_, cancellation) => isolation.SetUp(cancellation));
        routes.Add<RemoveIsolation>((request, cancellation) => isolation.Remove(request.IsKept, cancellation));
        routes.Add<ListProviderModels, ModelList>(engine.Models);
        routes.Add<ListConnectors, ConnectorList>(engine.Connectors);
        routes.Add<RunProviderAction, ProviderState>(accounts.Run);
        routes.Add<AskEngine, EngineAnswer>(asker.Ask);
        routes.Add<AskAbout, EngineAnswer>(changes.Ask);
        routes.Add<GenerateImage, GeneratedImages>(images.Make);
        routes.Add<ListImageServiceModels, ModelList>(images.Models);
        routes.Add<GetUsage, EngineUsage>((request, cancellation) => engine.Usage(request.Engine, cancellation));
        routes.Add<Transcribe, TextResult>(async (request, cancellation) => new TextResult { Text = await speech.Transcribe(request.AudioPath, cancellation: cancellation) });
        routes.Add<GetSuiteResources, ResourceUse>(async (request, cancellation) =>
        {
            ResourceUse use = await sandbox.Measure(request.Suite, cancellation);
            (int running, int queued) = queue.Count(request.Suite);
            return use with { RunningWork = running, QueuedWork = queued };
        });
    }
}
