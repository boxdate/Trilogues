using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Trilogus.Web;
using Trilogus.Web.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<ILlmClient, MockLlmClient>();
builder.Services.AddScoped<WorkspaceStorageService>();
builder.Services.AddScoped<WorkspaceStateService>();

await builder.Build().RunAsync();
