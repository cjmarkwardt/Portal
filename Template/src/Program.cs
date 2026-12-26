using Markwardt.Portal.Modules;

// Runs the app by itself with `dotnet run`; the portal loads AppModule and does not use this.
await PortalModule.Run<AppModule>(args);
