using System.Runtime.Versioning;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Isidor.Components;
using Isidor.Services;

[assembly: SupportedOSPlatform("browser")]

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddSingleton<Settings>();
builder.Services.AddSingleton<VideoCache>();
builder.Services.AddSingleton<YouTubeClient>();

await BrowserStorage.Load();
await CommentSearch.Load();
await builder.Build().RunAsync();
