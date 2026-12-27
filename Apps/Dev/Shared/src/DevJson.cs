namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// How Dev's interfaces write JSON.
/// </summary>
public static class DevJson
{
    /// <summary>Camel case names and enums as their names.</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
}
