namespace Markwardt.Portal.Dev.Shared;

/// <summary>The names and limits of the files that go with a request for images, which are the same at every stop.</summary>
public static class ImageFiles
{
    /// <summary>Gets how many images a request may make.</summary>
    public static int MostMade { get; } = 4;

    /// <summary>Gets how many images a request may give to edit, the mask aside.</summary>
    public static int MostGiven { get; } = 16;

    /// <summary>Gets the largest image that may be given, in bytes.</summary>
    public static long LargestGiven { get; } = 5 * 1024 * 1024;

    /// <summary>Gets the largest image that is taken back, in bytes.</summary>
    public static long LargestMade { get; } = 50 * 1024 * 1024;

    /// <summary>Gets the name of the mask.</summary>
    public static string Mask { get; } = "mask";

    /// <summary>Names an image given to edit.</summary>
    /// <param name="index">Its place, from 0.</param>
    /// <returns>The name.</returns>
    public static string Given(int index)
        => $"given-{index}";

    /// <summary>Names an image made.</summary>
    /// <param name="index">Its place, from 0.</param>
    /// <returns>The name.</returns>
    public static string Made(int index)
        => $"made-{index}";

    /// <summary>Whether a name is one of what is given: an image to edit or the mask.</summary>
    /// <param name="name">The name.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsGiven(string name)
        => name == Mask || Enumerable.Range(0, MostGiven).Any(index => Given(index) == name);

    /// <summary>Whether a name is one of an image made.</summary>
    /// <param name="name">The name.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsMade(string name)
        => Enumerable.Range(0, MostMade).Any(index => Made(index) == name);
}
