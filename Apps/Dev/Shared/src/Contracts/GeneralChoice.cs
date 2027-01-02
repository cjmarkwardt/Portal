namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The models and efforts chosen by what they are for, which every provider has one of its own for. They are kept and
/// sent like names, told apart by their mark.
/// </summary>
public static class GeneralChoice
{
    /// <summary>What a general choice starts with, which no name of a provider does.</summary>
    public static char Mark => '@';

    /// <summary>The model that runs where nothing is chosen.</summary>
    public static string DefaultModel => "@balanced";

    /// <summary>The models, the lightest first.</summary>
    public static IReadOnlyList<string> Models { get; } = ["@fast", "@balanced", "@strong", "@max"];

    /// <summary>The efforts, the lowest first.</summary>
    public static IReadOnlyList<string> Efforts { get; } = ["@low", "@medium", "@high", "@max"];

    extension(string? name)
    {
        /// <summary>Whether a model or effort is a general choice rather than a name.</summary>
        public bool IsGeneral => name?.StartsWith(Mark) == true;
    }
}
