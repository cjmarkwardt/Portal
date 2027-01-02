namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>Live AI's file program as it ships beside the worker, asked by the library itself. No AI is.</summary>
public sealed class FileProgramTests
{
    [Fact]
    public async Task TheLibraryListsAndCopiesThroughTheProgramThatShips()
    {
        string folder = Directory.CreateTempSubdirectory("devw-").FullName;
        try
        {
            string workspace = Directory.CreateDirectory(Path.Combine(folder, "copy")).FullName;
            string temp = Directory.CreateDirectory(Path.Combine(folder, "passed")).FullName;
            Directory.CreateDirectory(Path.Combine(workspace, "deep"));
            await File.WriteAllTextAsync(Path.Combine(workspace, "deep", "file.txt"), "Something.");
            FileProgram program = new();
            int started = 0;
            Mock<Markwardt.LiveAi.IToolProcessStarter> starter = new();
            starter.Setup(item => item.Start(It.IsAny<Markwardt.LiveAi.PromptToolCommand>()))
                .Returns<Markwardt.LiveAi.PromptToolCommand>(command =>
                {
                    Assert.Equal(program.Command, command.Command);
                    started++;
                    return program.Start(command.WorkspaceFolder, command.TempFolder);
                });
            await using Markwardt.LiveAi.Prompter prompter = new(Path.Combine(folder, "liveai"), environment: new() { ToolProcesses = starter.Object, FileToolCommand = program.Command });
            await using Markwardt.LiveAi.IPromptSession session = await prompter.Create(new Markwardt.LiveAi.ClaudeSetup { WorkspacePath = workspace }, new() { TempFolder = temp });

            List<string> found = [];
            await foreach (Markwardt.LiveAi.StoreEntry entry in session.Workspace.List("", true))
            {
                found.Add(entry.Path);
            }

            await session.Workspace.Copy("deep", ".liveai-temp/copied");

            Assert.Contains(found, path => path.EndsWith("file.txt", StringComparison.Ordinal));
            Assert.Equal("Something.", await File.ReadAllTextAsync(Path.Combine(temp, "copied", "file.txt")));
            Assert.True(started >= 2, $"The program was started {started} times.");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
