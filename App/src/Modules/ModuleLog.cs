namespace Markwardt.Portal;

/// <summary>
/// The file one module's log goes to.
/// </summary>
internal interface IModuleLog
{
    /// <summary>Writes an entry.</summary>
    /// <param name="level">How serious it is.</param>
    /// <param name="category">What it comes from.</param>
    /// <param name="message">What happened.</param>
    void Write(string level, string category, string message);
}

/// <inheritdoc />
internal sealed class ModuleLog(string file, TimeProvider time) : IModuleLog
{
    private readonly long largest = 5 * 1024 * 1024;
    private readonly Lock writing = new();

    /// <inheritdoc />
    public void Write(string level, string category, string message)
    {
        lock (writing)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (File.Exists(file) && new FileInfo(file).Length > largest)
                {
                    File.Move(file, $"{file}.1", true);
                }

                File.AppendAllText(file, $"{time.GetUtcNow():u} {level}: {category}: {message}\n");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Logging never gets in the way of what is logged about.
            }
        }
    }
}
