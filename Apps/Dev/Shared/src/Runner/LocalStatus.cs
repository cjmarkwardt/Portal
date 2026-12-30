namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The runner of the computer a page is on, as it says itself.
/// </summary>
public sealed record LocalStatus
{
    /// <summary>Its version.</summary>
    public required string Version { get; init; }

    /// <summary>What it calls itself, by which Dev tells which registrations are of this computer.</summary>
    public required string MachineId { get; init; }

    /// <summary>The computer's name.</summary>
    public required string Name { get; init; }

    /// <summary>linux or windows.</summary>
    public required string Platform { get; init; }

    /// <summary>The registrations it holds.</summary>
    public IReadOnlyList<string> Registrations { get; init; } = [];

    /// <summary>Whether local engines can run here.</summary>
    public bool IsIsolationReady { get; init; } = false;

    /// <summary>What is missing for them.</summary>
    public string? IsolationProblem { get; init; }

    /// <summary>A command to run once in a terminal to set isolation up, or null.</summary>
    public string? ManualCommand { get; init; }

    /// <summary>Whether it works on something now.</summary>
    public bool IsBusy { get; init; } = false;

    /// <summary>Gets whether the virtual machine of local engines is being prepared.</summary>
    public bool IsPreparing { get; init; } = false;

    /// <summary>What the computer has, where local engines can run.</summary>
    public MachineInfo? Machine { get; init; }

    /// <summary>How much of it they may use.</summary>
    public RunnerLimits Limits { get; init; } = new();

    /// <summary>Whether it has local engines, which is when isolation is needed.</summary>
    public bool IsIsolationNeeded { get; init; } = false;

    /// <summary>The command to run once so that the runner starts with the computer and runs while signed out.</summary>
    public string? StartupCommand { get; init; }
}
