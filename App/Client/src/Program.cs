WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
Uri address = new(builder.HostEnvironment.BaseAddress);

// Asked before anything is shown: which address this is decides what the app is.
BootView where;
using (HttpClient first = new() { BaseAddress = address })
{
    where = await first.GetFromJsonAsync<BootView>("_portal/boot") ?? throw new InvalidOperationException("The portal did not say where this is.");
}

HttpClient http = new() { BaseAddress = address };

// The portal takes a change only with this header, which no other site can send it.
http.DefaultRequestHeaders.Add("X-Portal", "1");
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.Services.AddSingleton(where);
builder.Services.AddScoped(_ => http);
builder.Services.AddScoped<IPortalApi, PortalApi>();
builder.Services.AddScoped<IAccount, Account>();
builder.Services.AddScoped<IPortalViewer>(services => services.GetRequiredService<IAccount>());
builder.Services.AddScoped<IFlash, Flash>();
builder.Services.AddScoped<IPortalScreen, PortalScreen>();
builder.Services.AddScoped<IPush, Push>();
builder.Services.AddScoped<IDevice, Device>();
builder.Services.AddScoped<IMessaging, Messaging>();
ModuleClient.Of(where.Module)?.Add(builder.Services, http);
await builder.Build().RunAsync();
