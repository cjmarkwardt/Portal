#:package Markwardt.ScriptUtilities@0.2.0
#:property TreatWarningsAsErrors=true

// Runs a portal for development at http://www.portal.localhost:5080, its modules at http://<module>.portal.localhost:5080,
// managed without signing in at http://localhost:5081, with its data in Scripts/Support/Data.
// The domain has two labels because no browser takes one login cookie for a whole one-label domain such as localhost.
// Browsers find every *.localhost name on this computer by themselves.
// Run from the repo root: `dotnet run Scripts/Run.cs`.

using Markwardt.ScriptUtilities;

string data = Path.GetFullPath("Scripts/Support/Data");
string config = Path.Combine(data, "config.json");

// One written for an earlier portal has the one-label domain, which no longer works.
if (!File.Exists(config) || File.ReadAllText(config).Contains("\"domain\": \"localhost\""))
{
    Directory.CreateDirectory(data);
    File.WriteAllText(config, $$"""
        {
          "domain": "portal.localhost",
          "portalSubdomain": "www",
          "scheme": "http",
          "port": 5080,
          "localPort": 5081,
          "publicPort": 5080,
          "clientIpHeader": null,
          "dataFolder": "{{data}}/portal"
        }
        """);
}

(await Script.Run("dotnet", "run", "--project", "App/App.csproj", "--", "serve", "--config", config)).Verify();
