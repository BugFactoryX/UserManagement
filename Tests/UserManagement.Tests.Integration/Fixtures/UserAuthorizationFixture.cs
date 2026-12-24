namespace UserManagement.Tests.Integration.Fixtures;

public sealed class UserAuthorizationFixture : IAsyncLifetime
{
  private readonly DirectoryInfo _dataDirectory = Directory.CreateTempSubdirectory("UserManagement-authorization-");

  public UserAuthorizationFixture() : this(null)
  {
  }

  internal UserAuthorizationFixture(TimeProvider? clock)
  {
    Factory = new CustomWebApplicationFactory(_dataDirectory.FullName, clock: clock);
  }

  public CustomWebApplicationFactory Factory { get; }

  public HttpClient CreateClient() => Factory.CreateClient(new WebApplicationFactoryClientOptions
  {
    BaseAddress = new Uri("https://localhost"),
    AllowAutoRedirect = false,
  });

  public async Task InitializeAsync()
  {
    await using var scope = Factory.Services.CreateAsyncScope();
    var fileDb = scope.ServiceProvider.GetRequiredService<IFileDbContext>();
    await new FileDbSeeder(fileDb).SeedIfEmptyAsync(CancellationToken.None);
  }

  public async Task DisposeAsync()
  {
    await Factory.DisposeAsync();
    _dataDirectory.Delete(recursive: true);
  }
}
