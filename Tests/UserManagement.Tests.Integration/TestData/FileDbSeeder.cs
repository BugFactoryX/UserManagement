namespace UserManagement.Tests.Integration.TestData;

internal sealed class FileDbSeeder(IFileDbContext context)
{
  public Task SeedIfEmptyAsync(CancellationToken ct)
    => context.WithWriteLockAsync(state =>
    {
      if (state.Credentials.Count == 0 && state.Users.Count == 0)
      {
        foreach (var user in SeedUsers.BuildUsers())
          state.Users.Add(user);
        foreach (var credential in SeedUsers.BuildCredentials())
          state.Credentials.Add(credential);
      }

      return Task.FromResult(true);
    }, ct);
}
