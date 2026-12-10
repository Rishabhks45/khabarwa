using Khabarwa.UI;
using Khabarwa.UI.Services;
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

await builder.Build().RunAsync();
