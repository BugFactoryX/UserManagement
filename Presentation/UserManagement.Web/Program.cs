using UserManagement.Web.Endpoints;

using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using System.Net;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<ForwardedHeadersOptions>()
  .Configure<IConfiguration>((options, configuration) =>
  {
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    foreach (var address in configuration.GetSection("Web:TrustedProxies").Get<string[]>() ?? [])
    {
      options.KnownProxies.Add(IPAddress.Parse(address));
    }
  });

builder.Services
  .AddRazorComponents()
  .AddInteractiveServerComponents();

builder.Services.AddTelerikBlazor();

builder.Services.AddWeb(builder.Configuration);
builder.Services.AddInfrastructor(builder.Configuration, seedDemoUsers: builder.Environment.IsDevelopment());
builder.Services.AddApplication(builder.Configuration);

var app = builder.Build();

if (app.Configuration.GetValue<bool>("FORWARDEDHEADERS_ENABLED") ||
    string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_FORWARDEDHEADERS_ENABLED"), "true", StringComparison.OrdinalIgnoreCase))
{
  throw new InvalidOperationException("Configure Web:TrustedProxies instead of enabling unrestricted forwarded headers.");
}

if (app.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value.KnownProxies.Count > 0)
{
  app.UseWhen(context => context.Connection.RemoteIpAddress is not null,
    forwarded => forwarded.UseForwardedHeaders());
}

if (!app.Environment.IsDevelopment())
{
  app.UseExceptionHandler("/Error", createScopeForErrors: true);
  app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.MapStaticAssets();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

app.MapAuthEndpoints();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
