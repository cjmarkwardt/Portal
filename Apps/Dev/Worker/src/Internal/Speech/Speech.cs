namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Turns recorded speech into text with Whisper on this computer.
/// </summary>
internal interface ISpeech
{
    /// <summary>Turns a recording into text.</summary>
    /// <param name="path">A WAV file.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>The text.</returns>
    Task<string> Transcribe(string path, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="options">How the worker was started.</param>
/// <param name="settings">Says whether dictation is on.</param>
/// <param name="audio">Reads recordings.</param>
internal sealed class Speech(WorkerOptions options, ISettingsStore settings, IWaveReader audio) : ISpeech
{
    private readonly SemaphoreSlim gate = new(1, 1);

    private readonly Regex annotation = new(@"^[\[(].*[\])]$", RegexOptions.Compiled);

    /// <inheritdoc />
    public async Task<string> Transcribe(string path, CancellationToken cancellation = default)
    {
        if (!settings.Current.DictationEnabled)
        {
            throw new WorkerException("Dictation is turned off.");
        }

        float[] samples = await audio.Read(path, cancellation);
        await gate.WaitAsync(cancellation);

        try
        {
            string model = await Model(cancellation);
            using WhisperFactory factory = WhisperFactory.FromPath(model);
            await using WhisperProcessor processor = factory.CreateBuilder().WithLanguage("auto").Build();
            StringBuilder text = new();

            await foreach (SegmentData segment in processor.ProcessAsync(samples, cancellation))
            {
                string part = segment.Text.Trim();

                if (part.Length > 0 && !annotation.IsMatch(part))
                {
                    text.Append(text.Length > 0 ? " " : "").Append(part);
                }
            }

            return text.ToString();
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<string> Model(CancellationToken cancellation)
    {
        string file = Path.Combine(options.Data, "models", "ggml-base.bin");

        if (File.Exists(file))
        {
            return file;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string partial = $"{file}.partial";
        await using (Stream download = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(GgmlType.Base, cancellationToken: cancellation))
        {
            await using FileStream target = File.Create(partial);
            await download.CopyToAsync(target, cancellation);
        }

        File.Move(partial, file, true);
        return file;
    }
}
