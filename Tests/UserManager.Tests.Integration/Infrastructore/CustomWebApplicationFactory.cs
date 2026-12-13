using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;

namespace UserManager.Tests.Integration.Infrastructore;

public class CustomWebApplicationFactory(
  string dataDirectory,
  string environmentName = "Test",
  TimeProvider? clock = null) : WebApplicationFactory<WebAssemblyMarker>
{
  protected override void ConfigureWebHost(IWebHostBuilder builder)
  {
    if (!Path.IsPathFullyQualified(dataDirectory))
      throw new ArgumentException("Integration tests require an absolute data directory.", nameof(dataDirectory));

    builder.UseEnvironment(environmentName);
    builder.ConfigureAppConfiguration((_, configuration) =>
    {
      configuration.AddInMemoryCollection(new Dictionary<string, string?>
      {
        ["FileDb:Delimiter"] = ";",
        ["FileDb:Encoding"] = "utf-8",
        ["FileDb:CredentialsPath"] = Path.Combine(dataDirectory, "credentials.csv"),
        ["FileDb:UsersPath"] = Path.Combine(dataDirectory, "users.csv"),
        ["FileDb:UserAuditPath"] = Path.Combine(dataDirectory, "user_audit.csv")
      });
    });
    builder.ConfigureTestServices(services =>
    {
      services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDirectory, "key-ring")));
      if (clock is not null)
      {
        services.AddSingleton(clock);
      }
    });
  }
}
