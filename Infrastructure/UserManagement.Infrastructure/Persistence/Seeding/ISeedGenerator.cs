namespace UserManagement.Infrastructure.Persistence.Seeding;

internal interface ISeedGenerator
{
  Task SeedAsync(CancellationToken ct);
}
