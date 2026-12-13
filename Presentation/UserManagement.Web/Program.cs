using UserManagement.Web.Endpoints;

using Microsoft.AspNetCore.HttpOverrides;
using System.Net;

var builder = WebApplication.CreateBuilder(args);

builder.Services.PostConfigure<ForwardedHeadersOptions>(options => options.ForwardedHeaders = ForwardedHeaders.None);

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

var trustedProxies = app.Configuration.GetSection("Web:TrustedProxies").Get<string[]>() ?? [];
if (trustedProxies.Length > 0)
{
  var options = new ForwardedHeadersOptions
  {
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    ForwardLimit = 1
  };
  options.KnownIPNetworks.Clear();
  options.KnownProxies.Clear();
  foreach (var address in trustedProxies)
  {
    options.KnownProxies.Add(IPAddress.Parse(address));
  }

  app.UseWhen(context => context.Connection.RemoteIpAddress is not null,
    forwarded => forwarded.UseForwardedHeaders(options));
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
