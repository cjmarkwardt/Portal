namespace Markwardt.Portal.Modules;

/// <summary>
/// Puts together files sent in parts. It only holds them until they are whole: who may send what is for the caller to
/// check, with every part.
/// </summary>
public interface IPartUploads
{
    /// <summary>Makes <see cref="IPartUploads" />.</summary>
    public interface IFactory
    {
        /// <summary>Makes one.</summary>
        /// <param name="time">The clock, by which unfinished files are dropped.</param>
        /// <returns>The uploads.</returns>
        IPartUploads Create(TimeProvider time);
    }

    /// <inheritdoc />
    public sealed class Factory : IFactory
    {
        /// <inheritdoc />
        public IPartUploads Create(TimeProvider time)
            => new PartUploads(time);
    }

    /// <summary>
    /// Takes in a part. A part that does not start where the file ends is passed over, and how much is there is
    /// answered, so that a send that broke off goes on from there. A whole file is handed over as it lies on the disk, so
    /// that it can be moved to where it stays, and deleted if it is still there afterwards.
    /// </summary>
    /// <typeparam name="T">What the whole file is answered with.</typeparam>
    /// <param name="part">What the part is of.</param>
    /// <param name="content">The part.</param>
    /// <param name="length">The size of the part, as the request gives it.</param>
    /// <param name="complete">
    /// Takes in the whole file, given its path: it may move the file away. When it is cancelled, a file still there is
    /// kept to be handed over again, so once moved it should not be.
    /// </param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>How much has arrived, or the answer to the whole file.</returns>
    /// <exception cref="PartException">The part is not taken.</exception>
    Task<PartTaken<T>> Take<T>(PartUpload part, Stream content, long? length, Func<string, CancellationToken, Task<T>> complete, CancellationToken cancellation = default)
        where T : class;
}
