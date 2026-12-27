namespace Markwardt.Portal.Dev;

/// <summary>Turns settings into the worker's form.</summary>
internal static class WorkerForm
{
    extension(DevSettings settings)
    {
        /// <summary>The request that gives the worker these settings.</summary>
        /// <returns>The request.</returns>
        public Configure ToWorker()
            => new()
            {
                Settings = new()
                {
                    VmCpus = settings.VmCpus,
                    VmMemoryGb = settings.VmMemoryGb,
                    VmDiskGb = settings.VmDiskGb,
                    SuiteDiskGb = settings.SuiteDiskGb,
                    MaxConcurrent = settings.MaxConcurrent,
                    DictationEnabled = settings.DictationEnabled,
                    ImageService = settings.ImageService,
                    ImageKey = settings.ImageKey,
                    ImageServer = settings.ImageServer,
                    ImageModel = settings.ImageModel,
                },
            };
    }
}
