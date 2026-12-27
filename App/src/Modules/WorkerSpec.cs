namespace Markwardt.Portal;

/// <summary>
/// The worker of one module: the program the portal runs as a service of its own, and where it listens and writes.
/// </summary>
internal sealed record WorkerSpec
{
    /// <summary>Gets the module.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the assembly to run.</summary>
    public required string Program { get; init; }

    /// <summary>Gets the folder the worker may write to.</summary>
    public required string Data { get; init; }

    /// <summary>Gets the Unix socket the worker listens on.</summary>
    public required string Socket { get; init; }

    /// <summary>Gets the variables the worker is run with.</summary>
    public IReadOnlyDictionary<string, string> Environment
    {
        get
        {
            Dictionary<string, string> variables = new() { ["PORTAL_WORKER_SOCKET"] = Socket, ["PORTAL_WORKER_DATA"] = Data };

            // How the portal was told to treat a worker under test, passed on as it is.
            foreach (string name in (string[])["DEV_SANDBOX", "DEV_STAND_IN"])
            {
                if (System.Environment.GetEnvironmentVariable(name) is { } value)
                {
                    variables[name] = value;
                }
            }

            return variables;
        }
    }

    /// <summary>Gets the dotnet of the runtime the portal itself runs on.</summary>
    public string Runtime => Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet"));
}
