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

    /// <summary>GET one file of what the query names as for <see cref="Zip" />, with its <c>path</c>, as it is.</summary>
    public static readonly string File = "_/api/file";

    /// <summary>
    /// POST a fetch of git with its first protocol, followed by the job, a slash and the product; answers what git does.
    /// Only the commits the job was given can be asked for.
    /// </summary>
    public static readonly string RunnerFetch = "_/api/runner/fetch/";

    /// <summary>
    /// GET a content that a state of the job names, in part when asked with <c>Range</c>, or POST one Dev asked for after
    /// a push, in parts with the query <c>offset</c> and <c>size</c>; followed by the job, the product and the content's
    /// checksum with slashes between.
    /// </summary>
    public static readonly string RunnerLfs = "_/api/runner/lfs/";

    /// <summary>
    /// POST a pack of git in parts with the query <c>commit</c>, <c>upload</c>, <c>offset</c> and <c>size</c>, followed by
    /// the job; answers a <see cref="PushReceived" /> once it is whole.
    /// </summary>
    public static readonly string RunnerPush = "_/api/runner/push/";

    /// <summary>GET a file attached to what a job was asked, or a release file it was given, followed by the job, then the query <c>id</c>.</summary>
    public static readonly string RunnerBlob = "_/api/runner/blob/";

    /// <summary>POST the content of a file a job made, followed by the job, then the query <c>name</c>; in parts as an attachment is.</summary>
    public static readonly string RunnerUpload = "_/api/runner/upload/";

    /// <summary>
    /// GET or POST a file of a request for images, followed by the job, the request and the file's name as
    /// <see cref="ImageFiles" /> gives it, with slashes between; sent in parts as an attachment is.
    /// </summary>
    public static readonly string RunnerImage = "_/api/runner/image/";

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
