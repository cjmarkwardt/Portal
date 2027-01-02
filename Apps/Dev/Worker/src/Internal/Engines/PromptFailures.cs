namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What a failure of the AI means to Dev.
/// </summary>
internal static class PromptFailures
{
    extension(PromptFailure failure)
    {
        /// <summary>Gets a value indicating whether work goes on once the provider has room again.</summary>
        public bool IsLimit => failure.Kind is PromptFailureKind.UsageLimit or PromptFailureKind.RateLimit;

        /// <summary>Gets a value indicating whether nothing works until someone signs in or updates the tool.</summary>
        public bool IsUnavailable => failure.Kind is PromptFailureKind.Authentication or PromptFailureKind.ToolMissing;
    }
}
