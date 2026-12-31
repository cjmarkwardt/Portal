WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.Services.AddScoped(_ =>
{
    HttpClient http = new() { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) };

    // The portal takes a change only with this header, which no other site can send it.
    http.DefaultRequestHeaders.Add("X-Portal", "1");
    return http;
});
builder.Services.AddScoped<IPortalApi, PortalApi>();
builder.Services.AddScoped<IAccount, Account>();
builder.Services.AddScoped<INotices, Notices>();
builder.Services.AddScoped<IDevice, Device>();
builder.Services.AddScoped<IMessaging, Messaging>();
await builder.Build().RunAsync();
