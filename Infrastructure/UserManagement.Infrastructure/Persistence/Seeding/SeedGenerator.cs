namespace UserManagement.Infrastructure.Persistence.Seeding;

internal class SeedGenerator(IFileDbContext _context,
  IPasswordHasher _passwordHasher) : ISeedGenerator
{
  public Task SeedAsync(CancellationToken ct)
    => _context.WithWriteLockAsync(state =>
    {
      if (state.Credentials.Count == 0 && state.Users.Count == 0)
      {
        var users = BuildSeedUsers();
        foreach (var user in users)
          state.Users.Add(user);
        foreach (var credential in BuildSeedCredentials(users, _passwordHasher))
          state.Credentials.Add(credential);
      }

      return Task.FromResult(true);
    }, ct);

  private static IReadOnlyList<UserProfileRecord> BuildSeedUsers()
    => new List<UserProfileRecord>
    {
      new(
        Guid.Parse("3f6b2c7a-9f44-4b6a-8f1c-9a1e6c8d2b47"),
        "admin@example.test",
        "admin",
        "admin",
        new DateOnly(1999, 9, 9),
        "Budapest",
        "Budapest"),
      new(
        Guid.Parse("f9e2b28c-3f92-4a50-9245-5a1bd17a31e4"),
        "anna@example.test",
        "Anna",
        "Kovács",
        new DateOnly(1992, 3, 14),
        "Budapest",
        "Budapest"),
      new(
        Guid.Parse("4c8d0d88-2c2d-4b30-8d57-4d8a5c702a0a"),
        "nagy@example.test",
        "Nagy",
        "Bence",
        new DateOnly(1988, 11, 5),
        "Debrecen",
        "Debrecen"),
      new(
        Guid.Parse("6b85aa4a-9836-4d09-b9d3-768c9f94c284"),
        "szabo@example.test",
        "Szabó",
        "Dóra",
        new DateOnly(1995, 7, 22),
        "Szeged",
        "Szeged")
    };

  private static IReadOnlyList<CredentialRecord> BuildSeedCredentials(
    IEnumerable<UserProfileRecord> users,
    IPasswordHasher passwordHasher)
  {
    var defaultPassword = "Test1234!";
    return users.Select(user => new CredentialRecord(user.UserId, user.Email, passwordHasher.Hash(defaultPassword))).ToList();
  }
}
