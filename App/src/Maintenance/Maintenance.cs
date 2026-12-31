namespace Markwardt.Portal;

/// <summary>
/// Whether the portal is in maintenance, which lasts through restarts until it is turned off.
/// </summary>
internal interface IMaintenance
{
    /// <summary>Gets a value indicating whether the portal is closed to all but admins, and its modules to all.</summary>
    bool IsClosed { get; }

    /// <summary>Gets a value indicating whether the modules have been told and are to write nothing.</summary>
    bool IsOn { get; }

    /// <summary>Gets the message the admin gave, which may be empty.</summary>
    string Message { get; }

    /// <summary>Gets what people are told.</summary>
    string Notice { get; }

    /// <summary>Reads whether it was on.</summary>
    Task Load(CancellationToken cancellation = default);

    /// <summary>Closes the portal, or changes the message.</summary>
    Task Close(string message, CancellationToken cancellation = default);

    /// <summary>Notes that the modules have been told.</summary>
    void Hold();

    /// <summary>Ends it.</summary>
    Task Open(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Maintenance(ISettingsStore settings) : IMaintenance
{
    private readonly string setting = "maintenance";
    private readonly string messageSetting = "maintenance.message";
    private volatile bool closed;
    private volatile bool on;
    private volatile string message = string.Empty;

    /// <inheritdoc />
    public bool IsClosed => closed;

    /// <inheritdoc />
    public bool IsOn => on;

    /// <inheritdoc />
    public string Message => message;

    /// <inheritdoc />
    public string Notice => message.Length > 0 ? message : "The portal is in maintenance. Try again later.";

    /// <inheritdoc />
    public async Task Load(CancellationToken cancellation = default)
    {
        closed = on = await settings.Get(setting, cancellation) == "on";
        message = await settings.Get(messageSetting, cancellation) ?? string.Empty;
    }

    /// <inheritdoc />
    public async Task Close(string message, CancellationToken cancellation = default)
    {
        string text = message.Trim();
        if (text.Length > 1000)
        {
            throw new PortalException("The message has up to 1000 characters.");
        }

        await settings.Set(messageSetting, text.Length == 0 ? null : text, cancellation);
        await settings.Set(setting, "on", cancellation);
        this.message = text;
        closed = true;
    }

    /// <inheritdoc />
    public void Hold()
        => on = true;

    /// <inheritdoc />
    public async Task Open(CancellationToken cancellation = default)
    {
        await settings.Set(setting, null, cancellation);
        closed = on = false;
    }
}
