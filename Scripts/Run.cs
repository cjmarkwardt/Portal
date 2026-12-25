#:package Markwardt.ScriptUtilities@0.2.0
#:property TreatWarningsAsErrors=true

// Runs a portal for development at http://portal.localhost:5080, managed without signing in at http://localhost:5081,
// with apps as child processes and its data in Scripts/Support/Data.
// Run from the repo root: `dotnet run Scripts/Run.cs`.

using Markwardt.ScriptUtilities;

string data = Path.GetFullPath("Scripts/Support/Data");
string config = Path.Combine(data, "config.json");
if (!File.Exists(config))
{
    Directory.CreateDirectory(data);
    File.WriteAllText(config, $$"""
        {
          "domain": "localhost",
          "scheme": "http",
          "port": 5080,
          "localPort": 5081,
          "publicPort": 5080,
          "clientIpHeader": null,
          "runner": "process",
          "dataFolder": "{{data}}/portal",
          "runtimeFolder": "{{data}}/run"
        }
        """);
}

(await Script.Run("dotnet", "run", "--project", "App/App.csproj", "--", "serve", "--config", config)).Verify();
