namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// How the module and the worker find each other: the worker serves HTTP on a Unix socket, answering
/// <c>POST rpc/{request type name}</c> with JSON, and both are told where by the variables here.
/// </summary>
public static class WorkerEnvironment
{
    /// <summary>The variable with the path of the Unix socket, set by the portal for the worker.</summary>
    public static readonly string Socket = "PORTAL_WORKER_SOCKET";

    /// <summary>The variable with the folder the worker may write its own data to, set by the portal.</summary>
    public static readonly string Data = "PORTAL_WORKER_DATA";

    /// <summary>
    /// The variable that, set to <c>direct</c>, runs work without isolation on this computer, for tests and
    /// development only.
    /// </summary>
    public static readonly string Sandbox = "DEV_SANDBOX";

    /// <summary>
    /// The variable that, set to <c>1</c>, says the worker does a runner's AI work, in a virtual machine of this computer.
    /// Without it the worker is the server's, which keeps repositories and runs nothing of a product.
    /// </summary>
    public static readonly string Runner = "DEV_RUNNER";

    /// <summary>
    /// The variable that, set to <c>1</c>, has the worker drop the jobs it kept: whoever they were for is gone, and Dev
    /// hands the work out anew.
    /// </summary>
    public static readonly string Fresh = "DEV_RUNNER_FRESH";

    /// <summary>The path of requests.</summary>
    public static readonly string Rpc = "rpc/";

    /// <summary>The path a <see cref="TakeState" /> is posted to on a runner.</summary>
    public static readonly string State = "state";

    /// <summary>The path a <see cref="TakeLfs" /> is posted to on a runner.</summary>
    public static readonly string Lfs = "lfs";

    /// <summary>The path a <see cref="ReadPart" /> is posted to on a runner.</summary>
    public static readonly string Part = "part";

    /// <summary>The path a <see cref="ReadSource"/> is posted to, which answers with the file's bytes.</summary>
    public static readonly string Source = "source";

    /// <summary>The path a <see cref="ZipTree" /> is posted to, which answers with the zip as it is made.</summary>
    public static readonly string Zip = "zip";

    /// <summary>The path a <see cref="ReadTreeFile" /> is posted to for the whole file as it is.</summary>
    public static readonly string File = "file";

    /// <summary>The path a <see cref="GitView" /> is posted to, which answers with the refs as git advertises them.</summary>
    public static readonly string GitRefs = "git/refs";

    /// <summary>
    /// The path a fetch is posted to: the length of a <see cref="GitView" /> as JSON in four bytes, most significant
    /// first, that JSON, then what git sent. Answers with what git answers.
    /// </summary>
    public static readonly string GitUpload = "git/upload";
}
