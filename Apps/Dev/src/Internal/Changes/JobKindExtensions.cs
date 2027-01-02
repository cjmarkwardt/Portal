namespace Markwardt.Portal.Dev;

/// <summary>What sets kinds of jobs apart.</summary>
internal static class JobKindExtensions
{
    extension(JobKind kind)
    {
        /// <summary>Gets a value indicating whether it is given files that it only reads.</summary>
        public bool ReadsOnly => kind is JobKind.Chat or JobKind.Pick;

        /// <summary>Gets a value indicating whether it is a question that is given no files.</summary>
        public bool IsAsk => kind is JobKind.Title or JobKind.Highlights or JobKind.Brief;

        /// <summary>Gets a value indicating whether it alters no change, so that nothing has to wait for it.</summary>
        public bool IsAside => kind is JobKind.Title or JobKind.Brief || kind.ReadsOnly;

        /// <summary>Gets a value indicating whether it is for a mission's planner alone.</summary>
        public bool IsPlanning => kind is JobKind.Pick or JobKind.Brief;
    }
}
