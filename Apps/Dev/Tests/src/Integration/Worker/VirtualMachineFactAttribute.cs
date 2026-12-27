namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>
/// A test that boots a virtual machine, which runs only when <c>DEV_VM_TESTS</c> is 1.
/// </summary>
public sealed class VirtualMachineFactAttribute : FactAttribute
{
    public VirtualMachineFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("DEV_VM_TESTS") != "1")
        {
            Skip = "Boots a virtual machine; set DEV_VM_TESTS=1 to run it.";
        }
    }
}
