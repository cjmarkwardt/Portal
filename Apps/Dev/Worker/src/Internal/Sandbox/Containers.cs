namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The images of the rootless containers in the virtual machine: one with the standard tools, and one for each version
/// of a product's Setup script.
/// </summary>
internal interface IContainerImages
{
    /// <summary>Gets the image with the standard tools, built when it is not there.</summary>
    /// <param name="machine">The virtual machine.</param>
    /// <param name="cancellation">Cancels the build.</param>
    /// <returns>Its tag.</returns>
    Task<string> Base(IMachine machine, CancellationToken cancellation = default);

    /// <summary>Gets a product's image, built by its Setup script when the script is new.</summary>
    /// <param name="run">The product and the folder holding it; nothing secret is given to its Setup script.</param>
    /// <param name="cancellation">Cancels the build.</param>
    /// <returns>The image, the standard one when there is no script or it failed, and then what it said.</returns>
    Task<(string Image, string? Problem)> Product(ActionRun run, CancellationToken cancellation = default);

    /// <summary>Gets the tag of the image a Setup script makes.</summary>
    /// <param name="standard">The tag of the standard image.</param>
    /// <param name="productId">The product.</param>
    /// <param name="script">The script's content.</param>
    /// <param name="changeId">The change whose own image it is, or null for one shared.</param>
    /// <returns>The tag.</returns>
    string Tag(string standard, string productId, string script, string? changeId);
}

/// <inheritdoc />
/// <param name="sources">Finds what Setup runs on.</param>
/// <param name="setups">Puts that in place.</param>
internal sealed class ContainerImages(ISetupSources sources, ISetupFolders setups) : IContainerImages
{
    private readonly SemaphoreSlim gate = new(1, 1);

    private readonly string definition = """
        FROM mcr.microsoft.com/dotnet/sdk:10.0
        RUN apt-get update && apt-get install -y --no-install-recommends openssh-sftp-server git procps curl && rm -rf /var/lib/apt/lists/*
        ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
        """;

    /// <inheritdoc />
    public async Task<string> Base(IMachine machine, CancellationToken cancellation = default)
    {
        string tag = $"localhost/dev-base:{Short(definition)}";
        await gate.WaitAsync(cancellation);

        try
        {
            await machine.Shell("podman image exists \"$1\" && exit 0; folder=$(mktemp -d) && printf '%s\\n' \"$2\" > \"$folder/Containerfile\" && podman build -q -t \"$1\" \"$folder\"; code=$?; rm -rf \"$folder\"; exit $code", [tag, definition], cancellation);
            return tag;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public string Tag(string standard, string productId, string script, string? changeId)
        => $"localhost/dev-env:{Short($"{standard}\n{productId}\n{script}{(changeId is null ? "" : $"\n{changeId}")}")}";

    /// <inheritdoc />
    public async Task<(string Image, string? Problem)> Product(ActionRun run, CancellationToken cancellation = default)
    {
        IMachine machine = run.Space.Machine;
        string standard = await Base(machine, cancellation);
        SetupSource source = await sources.Find(run, cancellation);

        if (source.Script is not { } script)
        {
            return (standard, source.Problem);
        }

        string tag = Tag(standard, run.ProductId, source.Content, source.ChangeId);
        await gate.WaitAsync(cancellation);

        try
        {
            if ((await machine.Run(new MachineCommand { Arguments = ["podman", "image", "exists", tag] }, cancellation)).IsSuccess)
            {
                return (tag, null);
            }

            string name = $"devb-{Short(tag)}";
            string copy = run.Space.Build($"setup-{Short(tag)}");

            try
            {
                await machine.Run(new MachineCommand { Arguments = ["podman", "rm", "-f", name] }, cancellation);
                await setups.Fill(run, source, copy, cancellation);
                List<string> arguments = ["podman", "run", "--name", name, "-v", $"{copy}:/work"];

                foreach (UsedFolder used in run.Uses)
                {
                    arguments.AddRange(["-v", $"{used.Folder}:/work/{used.Name.AsName()}:ro"]);
                }

                arguments.AddRange(run.Variables("/work/.output").SelectMany(variable => (string[])["-e", $"{variable.Key}={variable.Value}"]));
                arguments.AddRange([standard, "sh", "-c", "cd \"$1\" && exec dotnet run --file \"$2\"", "sh", $"/work/{run.Name}", script.AsRelativePath()]);
                CommandResult result = await machine.Run(new MachineCommand { Arguments = arguments, Written = run.Written }, cancellation);

                if (!result.IsSuccess)
                {
                    return (standard, result.Tail);
                }

                await machine.Must(new MachineCommand { Arguments = ["podman", "commit", "-q", "--change", $"LABEL dev.product={run.ProductId}", name, tag] }, cancellation);
                return (tag, null);
            }
            finally
            {
                await machine.Run(new MachineCommand { Arguments = ["podman", "rm", "-f", name] }, CancellationToken.None);
                await setups.Remove(run.Space, copy);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private string Short(string text)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
