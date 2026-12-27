namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Where one job's AI works: a folder of this computer for its file tools and a place its shell commands run in.
/// </summary>
internal interface IWorkEnvironment : IAsyncDisposable
{
    /// <summary>Gets the folder of this computer holding the product's folder and what it uses, which the AI's file tools work in.</summary>
    string Folder { get; }

    /// <summary>Gets the path of that folder where shell commands run.</summary>
    string Inside { get; }

    /// <summary>Gets what setting the environment up said when it failed.</summary>
    string? SetupProblem { get; }

    /// <summary>Starts a shell command.</summary>
    /// <param name="workingFolder">The folder to run in, named as this computer or the environment names it.</param>
    /// <param name="command">The command.</param>
    /// <returns>The process.</returns>
    Process Start(string workingFolder, string command);
}
