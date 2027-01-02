namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Takes requests for images between the local worker and Dev, both those of work that runs here and those for an image
/// engine that is here. The images go as files, as they are too large for a message.
/// </summary>
internal interface IImageRelay
{
    /// <summary>Has images made that the AI of a job asks for, wherever its image engine is.</summary>
    /// <param name="client">Talks to Dev.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="image">What is asked for.</param>
    /// <param name="folder">The worker's folder with the files given for it, where those made are put too.</param>
    /// <param name="cancellation">Ends it, as when the job has.</param>
    /// <returns>A task that completes once the worker has the answer.</returns>
    Task Pass(IDevClient client, string jobId, ImageRequest image, string folder, CancellationToken cancellation = default);

    /// <summary>Makes images with an image engine of this runner.</summary>
    /// <param name="client">Talks to Dev.</param>
    /// <param name="query">What Dev asks for.</param>
    /// <param name="key">The engine's API key.</param>
    /// <param name="cancellation">Ends it.</param>
    /// <returns>The answer for Dev, which has the files by then.</returns>
    Task<ReportAnswer> Make(IDevClient client, RunnerQuery query, string? key, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="worker">The local worker.</param>
internal sealed class ImageRelay(RunnerPaths paths, ILocalWorker worker) : IImageRelay
{
    /// <inheritdoc />
    public async Task Pass(IDevClient client, string jobId, ImageRequest image, string folder, CancellationToken cancellation = default)
    {
        ImageAnswer answer;
        try
        {
            foreach (string name in image.Files)
            {
                await client.UploadImage(jobId, image.Id, name, Path.Combine(folder, name), cancellation);
            }

            // It takes longer than a request may, so Dev is asked again until it is done.
            do
            {
                answer = await client.Send(new MakeImages { JobId = jobId, Image = image }, cancellation);
            }
            while (!answer.IsDone);

            for (int index = 0; answer.Problem is null && index < answer.Images.Count; index++)
            {
                await client.DownloadImage(jobId, image.Id, ImageFiles.Made(index), Path.Combine(folder, ImageFiles.Made(index)), cancellation);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            answer = new() { IsDone = true, Problem = exception.Message };
        }

        await worker.Send(new AnswerImage { JobId = jobId, RequestId = image.Id, Images = answer.Images, Problem = answer.Problem }, cancellation);
        try
        {
            await client.Send(new DropImages { JobId = jobId, RequestId = image.Id }, cancellation);
        }
        catch (HttpRequestException)
        {
            // What is left goes with the job.
        }
    }

    /// <inheritdoc />
    public async Task<ReportAnswer> Make(IDevClient client, RunnerQuery query, string? key, CancellationToken cancellation = default)
    {
        ImageRequest image = query.Image!;
        string folder = paths.Within(paths.Temporary, $"{query.Id}-images");
        Directory.CreateDirectory(folder);
        try
        {
            foreach (string name in image.Files)
            {
                await client.DownloadImage(query.ImageJobId!, image.Id, name, Path.Combine(folder, name), cancellation);
            }

            GeneratedImages made = await worker.Send(new GenerateImage { Image = image, Service = query.ImageService!, Folder = folder, ApiKey = key }, cancellation);
            string? problem = made.Problem;
            try
            {
                for (int index = 0; index < made.Images.Count; index++)
                {
                    await client.UploadImage(query.ImageJobId!, image.Id, ImageFiles.Made(index), Path.Combine(folder, ImageFiles.Made(index)), cancellation);
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException)
            {
                problem = $"The image was made, but could not be sent: {exception.Message}";
            }

            return new() { QueryId = query.Id, Images = made.Images, GoneModels = made.GoneModels, Problem = problem };
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
