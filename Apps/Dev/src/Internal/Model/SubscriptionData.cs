namespace Markwardt.Portal.Dev;

/// <summary>A browser that gets push messages.</summary>
internal sealed record SubscriptionData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Whose.</summary>
    public string UserId { get; set; } = "";

    /// <summary>Where to send.</summary>
    public string Endpoint { get; set; } = "";

    /// <summary>Its key.</summary>
    public string P256dh { get; set; } = "";

    /// <summary>Its secret.</summary>
    public string Auth { get; set; } = "";

    /// <summary>The portal sign-in it was made in, which ends it when signed out. Empty for one made before that was recorded.</summary>
    public string SessionId { get; set; } = "";
}
