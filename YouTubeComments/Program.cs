using Google.Apis.Services;
using Google.Apis.YouTube.v3;
using YouTubeComments.Components;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddSingleton(_ => new YouTubeService(new BaseClientService.Initializer
{
    ApiKey = builder.Configuration["YouTube:ApiKey"],
    ApplicationName = "YouTubeComments"
}));

var app = builder.Build();

if (string.IsNullOrWhiteSpace(app.Configuration["YouTube:ApiKey"]))
{
    app.Logger.LogWarning("No YouTube API key configured, only cached videos can be viewed. " +
                          "Set \"YouTube:ApiKey\" via user-secrets or the YouTube__ApiKey environment variable.");
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();