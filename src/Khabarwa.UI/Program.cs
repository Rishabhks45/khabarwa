using Khabarwa.UI;
using Khabarwa.UI.Services;
using Khabarwa.UI.Auth;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var pageOrigin = new Uri(builder.HostEnvironment.BaseAddress);
var configuredBase = pageOrigin.Scheme == Uri.UriSchemeHttps
    ? builder.Configuration["HttpsApiBaseUrl"] ?? builder.Configuration["ApiBaseUrl"]
    : builder.Configuration["ApiBaseUrl"];
var baseAddress = string.IsNullOrWhiteSpace(configuredBase)
    ? pageOrigin
    : new Uri(configuredBase.TrimEnd('/') + "/", UriKind.Absolute);
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = baseAddress, Timeout = TimeSpan.FromSeconds(10) });
builder.Services.AddScoped<ApiClient>();
builder.Services.AddAuthorizationCore();
builder.Services.AddScoped<SessionAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<SessionAuthenticationStateProvider>());
builder.Services.AddScoped<EditorialApiClient>();
builder.Services.AddScoped<ToastService>();

await builder.Build().RunAsync();
