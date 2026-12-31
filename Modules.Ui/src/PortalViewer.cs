namespace Markwardt.Portal.Modules.Ui;

/// <summary>
/// Who is looking, as the web app knows it, for the menu and a module's pages to follow.
/// </summary>
public interface IPortalViewer
{
    /// <summary>Raised when who is looking, or what is known about them, may have changed.</summary>
    event Action? Changed;

    /// <summary>Asks the portal again who is looking.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>When it is known.</returns>
    Task Refresh(CancellationToken cancellation = default);

    /// <summary>Logs out, after which the page is loaded anew.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>When it is done.</returns>
    Task Logout(CancellationToken cancellation = default);
}
