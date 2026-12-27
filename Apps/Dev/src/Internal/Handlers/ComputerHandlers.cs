namespace Markwardt.Portal.Dev;

/// <summary>Requests about the viewer's computers.</summary>
/// <param name="store">The state.</param>
/// <param name="pairing">The pairing codes.</param>
/// <param name="runners">The runners.</param>
/// <param name="downloads">The runner packages.</param>
/// <param name="views">The views.</param>
internal sealed class ComputerHandlers(IStore store, IPairing pairing, IRunnerService runners, IRunnerDownloads downloads, IViews views) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetComputers, ComputersView>((_, caller) =>
        {
            string userId = caller.Require().Id;
            return new()
            {
                Computers = [.. store.Global.Computers.Where(computer => computer.UserId == userId).OrderBy(computer => computer.Name).Select(views.Computer)],
                Downloads = [.. downloads.Platforms.Select(platform => new RunnerDownload { Platform = platform, Url = $"{caller.AppUrl.TrimEnd('/')}/{DevRoutes.RunnerDownload}{platform}" })],
            };
        });
        rpc.Run<CreatePairing, PairingCode>((_, caller) =>
        {
            string code = pairing.Create(caller.Require().Id);
            string url = caller.AppUrl.TrimEnd('/');
            string scripts = $"{url}/{DevRoutes.RunnerDownload}";
            return new()
            {
                Code = code,
                Command = $"curl -fsSL '{scripts}install.sh' | sh -s -- '{url}' {code}",
                WindowsCommand = $"& ([scriptblock]::Create((irm '{scripts}install.ps1'))) '{url}' {code}",
            };
        });
        rpc.Do<RemoveComputer>((request, caller) =>
        {
            ComputerData computer = store.Global.Computers.Find(request.ComputerId) is { } found && found.UserId == caller.Require().Id
                ? found
                : throw DevException.Missing("The computer");
            if (store.Suites.Any(suite => suite.Data.Engines.Any(engine => engine.ComputerId == computer.Id)))
            {
                throw new DevException("A local engine runs on it. Remove the engine first.");
            }

            runners.Remove(computer.Id);
        });
    }
}
