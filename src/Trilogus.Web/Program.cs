using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Trilogus.Core.Linting;
using Trilogus.Web;
using Trilogus.Web.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<IReqPipelinePreflightValidator, StandaloneReqPipelineValidator>();
builder.Services.AddScoped<LlmConnectionSettings>();
builder.Services.AddScoped<MockLlmClient>();
builder.Services.AddScoped<OllamaChatClient>();
builder.Services.AddScoped<ILlmClient, SwitchableLlmClient>();
builder.Services.AddScoped<WorkspaceStorageService>();
builder.Services.AddScoped<WorkspaceStateService>();

await builder.Build().RunAsync();
