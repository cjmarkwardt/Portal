namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The addresses of Dev's HTTP interface, relative to the module's root. All are under <c>_/</c>, as are Dev's own
/// pages: a URL ID cannot hold an underscore, so no suite's or product's address is taken by them.
/// </summary>
public static class DevRoutes
{
    /// <summary>Requests of the web app: POST with a JSON body, followed by the request type's name.</summary>
    public static readonly string Rpc = "_/api/rpc/";

    /// <summary>Requests of runners, with a bearer token: POST with a JSON body, followed by the request type's name.</summary>
    public static readonly string Runner = "_/api/runner/";

    /// <summary>
    /// POST a file as the body with the query <c>suite</c> and <c>name</c>; answers an <see cref="Attachment" />. One
    /// larger than <see cref="PartSize" /> is sent in parts: the query also has <c>upload</c>, <c>offset</c> and
    /// <c>size</c>, and each part but the last is answered with <see cref="PartReceived" />.
    /// </summary>
    public static readonly string Attachments = "_/api/attachments";

    /// <summary>POST recorded audio as the body with the query <c>suite</c>; answers a <see cref="TextResult" />.</summary>
    public static readonly string Dictation = "_/api/dictation";

    /// <summary>GET a zip of what the query names: <c>product</c> with <c>line</c>, <c>release</c> or <c>change</c>.</summary>
    public static readonly string Zip = "_/api/zip";

    /// <summary>GET the content of one of a job's files, followed by the job, then the query <c>sha256</c>.</summary>
    public static readonly string RunnerBlob = "_/api/runner/blob/";

    /// <summary>POST the content of a file a job made, followed by the job, then the query <c>name</c>; in parts as an attachment is.</summary>
    public static readonly string RunnerUpload = "_/api/runner/upload/";

    /// <summary>GET the runner for a platform, followed by <c>linux</c> or <c>windows</c>.</summary>
    public static readonly string RunnerDownload = "_/runner/";

    /// <summary>The schema of <c>actions.json</c>, for editors.</summary>
    public static readonly string ActionsSchema = "_/actions.schema.json";

    /// <summary>The release API, followed by the suite's and the product's identifiers.</summary>
    public static readonly string Releases = "_/api/releases/";

    /// <summary>The size of one part of a file sent in parts, small enough for what stands in front of Dev.</summary>
    public static readonly int PartSize = 8 * 1024 * 1024;

    /// <summary>The header every request of the web app carries, which other sites cannot send.</summary>
    public static readonly string Header = "X-Dev";

    /// <summary>The cookie that holds an <see cref="Assumption" />.</summary>
    public static readonly string AssumptionCookie = "dev-assumption";

    /// <summary>The ports a runner listens on, for the pages of its own computer, at the first free one.</summary>
    public static readonly IReadOnlyList<int> LocalPorts = [47821, 47822, 47823, 47824];
}
