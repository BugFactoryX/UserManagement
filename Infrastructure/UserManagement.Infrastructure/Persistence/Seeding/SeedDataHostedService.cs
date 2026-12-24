namespace UserManagement.Infrastructure.Persistence.Seeding;

internal sealed class SeedDataHostedService(
  IServiceScopeFactory scopeFactory, bool seedDemoUsers) : IHostedService
{
  public async Task StartAsync(CancellationToken cancellationToken)
  {
    await using var scope = scopeFactory.CreateAsyncScope();
    if (seedDemoUsers)
    {
      var seedGenerator = scope.ServiceProvider.GetRequiredService<ISeedGenerator>();
      await seedGenerator.SeedAsync(cancellationToken);
    }
    else
    {
      var context = scope.ServiceProvider.GetRequiredService<IFileDbContext>();
      await context.ReadStateAsync(cancellationToken);
    }
  }

  public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
