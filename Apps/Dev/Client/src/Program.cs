WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Markwardt.Portal.Dev.Client.App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.Services.AddScoped(_ =>
{
    HttpClient http = new() { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress), Timeout = TimeSpan.FromMinutes(10) };

    // Dev takes a request only with this header, which no other site can send it.
    http.DefaultRequestHeaders.Add(DevRoutes.Header, "1");
    return http;
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IClock, Clock>();
builder.Services.AddScoped<IDevApi, DevApi>();
builder.Services.AddScoped<IDevState, DevState>();
builder.Services.AddScoped<IAddressBook, AddressBook>();
builder.Services.AddScoped<IPlaces, Places>();
builder.Services.AddScoped<IViewChoices, ViewChoices>();
builder.Services.AddScoped<IWordWrap, WordWrap>();
builder.Services.AddScoped<IMarkdown, MarkdownRenderer>();
builder.Services.AddScoped<IDevScripts, DevScripts>();
builder.Services.AddScoped<IDiagrams, Diagrams>();
builder.Services.AddScoped<ILocalRunner, LocalRunner>();
await builder.Build().RunAsync();
