using Microsoft.Extensions.Configuration;

namespace UserManagement.Tests.Integration.Features.Persistence;

public sealed class WebStoragePathTests
{
  [Theory]
  [InlineData("CredentialsPath")]
  [InlineData("UsersPath")]
  [InlineData("UserAuditPath")]
  public async Task StartupRejectsPrivateStorageInsideThePublicWebRoot(string pathKey)
  {
    var directory = Directory.CreateTempSubdirectory("UserManagement-public-storage-");
    try
    {
      var publicRoot = Directory.CreateDirectory(Path.Combine(directory.FullName, "public"));
      var privateRoot = Directory.CreateDirectory(Path.Combine(directory.FullName, "private"));
      await using var baseFactory = new CustomWebApplicationFactory(privateRoot.FullName);
      await using var factory = baseFactory.WithWebHostBuilder(builder =>
      {
        builder.UseWebRoot(publicRoot.FullName);
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
          new Dictionary<string, string?> { [$"FileDb:{pathKey}"] = Path.Combine(publicRoot.FullName, "exposed.csv") }));
      });

      var error = Record.Exception(() =>
      {
        using var client = factory.CreateClient();
      });

      Assert.NotNull(error);
      Assert.Contains("FileDb data paths must be outside the public web root.", error.ToString(), StringComparison.Ordinal);
      Assert.Empty(publicRoot.EnumerateFiles());
    }
    finally
    {
      directory.Delete(recursive: true);
    }
  }
}
