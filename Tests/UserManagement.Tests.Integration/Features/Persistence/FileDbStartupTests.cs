using System.Text.Json;
using Microsoft.Extensions.Configuration;
using UserManagement.Infrastructure.DependencyInjection;

namespace UserManagement.Tests.Integration.Features.Persistence;

public sealed class FileDbStartupTests
{
  [Theory]
  [InlineData("Development", true, false)]
  [InlineData("Production", false, false)]
  [InlineData("Production", false, true)]
  public async Task ValidIsolatedConfigurationStartsWithTheExpectedSeed(string environment, bool expectDemoUsers,
    bool interruptedFirstWrite)
  {
    var directory = Directory.CreateTempSubdirectory("UserManagement-startup-");
    try
    {
      if (interruptedFirstWrite)
      {
        var credentialsPath = Path.Combine(directory.FullName, "credentials.csv");
        var usersPath = Path.Combine(directory.FullName, "users.csv");
        var pending = new { CredentialsPath = credentialsPath, UsersPath = usersPath, Credentials = (byte[]?)null, Users = (byte[]?)null };
        await File.WriteAllBytesAsync(credentialsPath + ".pair.pending", JsonSerializer.SerializeToUtf8Bytes(pending));
        await File.WriteAllTextAsync(credentialsPath, "Interrupted first write");
      }

      await using var factory = new CustomWebApplicationFactory(directory.FullName, environment);
      using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
      {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
      });

      if (!expectDemoUsers)
        Assert.Empty(directory.EnumerateFiles());

      using var response = await client.GetAsync("/login");
      Assert.Equal(HttpStatusCode.OK, response.StatusCode);
      var state = await factory.Services.GetRequiredService<IFileDbContext>().ReadStateAsync(CancellationToken.None);
      if (expectDemoUsers)
      {
        Assert.NotEmpty(state.Users);
        Assert.Equal(state.Users.Select(user => user.UserId).Order(),
          state.Credentials.Select(credential => credential.UserId).Order());
        Assert.Equal(state.Credentials.Count, state.Credentials.Select(credential => credential.PasswordHash).Distinct().Count());
      }
      else
      {
        Assert.Empty(state.Users);
        Assert.Empty(state.Credentials);
      }
    }
    finally
    {
      directory.Delete(recursive: true);
    }
  }

  [Fact]
  public async Task PathBelowAnOrdinaryFileFailsWithTheConfiguredKey()
  {
    var directory = Directory.CreateTempSubdirectory("UserManagement-invalid-path-");
    try
    {
      var file = Path.Combine(directory.FullName, "ordinary-file");
      await File.WriteAllTextAsync(file, string.Empty);
      var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
      {
        ["FileDb:CredentialsPath"] = Path.Combine(file, "credentials.csv"),
        ["FileDb:UsersPath"] = Path.Combine(directory.FullName, "users.csv"),
        ["FileDb:UserAuditPath"] = Path.Combine(directory.FullName, "audit.csv"),
        ["FileDb:Delimiter"] = ";"
      }).Build();
      await using var services = new ServiceCollection().AddInfrastructure(config).BuildServiceProvider();

      var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<FileDbOptions>>().Value);
      Assert.Contains("FileDb:CredentialsPath must name a valid file path.", error.Failures);
    }
    finally
    {
      directory.Delete(recursive: true);
    }
  }
}
