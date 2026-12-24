using Microsoft.Extensions.Configuration;
using UserManagement.Application.Abstractions.Persistence;
using UserManagement.Application.Common;
using UserManagement.Domain.Entities;
using UserManagement.Infrastructure.DependencyInjection;
using FileAuthentication = UserManagement.Application.Abstractions.Authentication.IAuthenticationService;

namespace UserManagement.Tests.Integration.Features.Persistence;

public sealed class LegacyIdentityTests : IDisposable
{
  private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("UserManagement-legacy-id-");

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task DuplicateProfileOrCredentialIdCannotSelectAnIdentity(bool duplicateProfile)
  {
    using var services = OpenStore();
    using var scope = services.CreateScope();
    var repository = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var credentialRepository = scope.ServiceProvider.GetRequiredService<IFileCredentialRepository>();
    var authentication = scope.ServiceProvider.GetRequiredService<FileAuthentication>();
    var context = services.GetRequiredService<IFileDbContext>();
    const string password = "Synthetic-Legacy-42!";
    var user = NewUser("legacy-target", services.GetRequiredService<IPasswordHasher>().Hash(password));
    await repository.CreateAsync(user, CancellationToken.None);

    await context.WithWriteLockAsync(state =>
    {
      if (duplicateProfile)
      {
        state.Users.Add(state.Users.Single() with { Email = "other@example.test" });
      }
      else
      {
        state.Credentials.Add(state.Credentials.Single() with { UserName = "another-name" });
      }

      return Task.FromResult(true);
    }, CancellationToken.None);
    var before = await context.ReadStateAsync(CancellationToken.None);

    Assert.Null(await authentication.LoginAsync(user.Credential.UserName, password, CancellationToken.None));
    Assert.Null(await repository.GetByIdAsync(user.Id, CancellationToken.None));
    if (!duplicateProfile)
    {
      Assert.Null(await credentialRepository.GetByUserIdAsync(user.Id, CancellationToken.None));
      Assert.Null(await credentialRepository.GetByUsernameAsync(user.Credential.UserName, CancellationToken.None));
      Assert.Null(await authentication.LoginAsync("another-name", password, CancellationToken.None));
    }

    var listError = await Assert.ThrowsAsync<FormatException>(() => repository.GetAllAsync(CancellationToken.None));
    Assert.Contains("duplicate", listError.Message);
    user.Profile.City = "Debrecen";
    var rejected = await repository.UpdateAsync(user.Profile, user.Credential.UserName, null, CancellationToken.None);
    Assert.Equal(ErrorType.NotFound, rejected.Error?.Type);
    Assert.False(await repository.DeleteByIdAsync(user.Id, CancellationToken.None));
    await Assert.ThrowsAsync<InvalidOperationException>(() =>
      credentialRepository.UpdatePasswordHashAsync(user.Id, "replacement-synthetic-record", CancellationToken.None));
    var after = await context.ReadStateAsync(CancellationToken.None);
    Assert.Equal(before.Users, after.Users);
    Assert.Equal(before.Credentials, after.Credentials);
  }

  [Fact]
  public async Task LegacyEmptyIdCannotAuthenticateEvenWithAValidHash()
  {
    using var services = OpenStore();
    using var scope = services.CreateScope();
    var context = services.GetRequiredService<IFileDbContext>();
    var authentication = scope.ServiceProvider.GetRequiredService<FileAuthentication>();
    const string password = "Synthetic-Empty-Id-42!";
    var hash = services.GetRequiredService<IPasswordHasher>().Hash(password);
    await context.WithWriteLockAsync(state =>
    {
      state.Credentials.Add(new CredentialRecord(Guid.Empty, "empty-id", hash));
      state.Users.Add(new UserProfileRecord(Guid.Empty, "empty@example.test", "Empty", "Id",
        new DateOnly(1990, 1, 1), "Budapest", "Budapest"));
      return Task.FromResult(true);
    }, CancellationToken.None);
    var before = await context.ReadStateAsync(CancellationToken.None);

    Assert.Null(await authentication.LoginAsync("empty-id", password, CancellationToken.None));
    var after = await context.ReadStateAsync(CancellationToken.None);
    Assert.Equal(before.Users, after.Users);
    Assert.Equal(before.Credentials, after.Credentials);
  }

  private ServiceProvider OpenStore()
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["FileDb:CredentialsPath"] = Path.Combine(directory.FullName, "credentials.csv"),
      ["FileDb:UsersPath"] = Path.Combine(directory.FullName, "users.csv"),
      ["FileDb:UserAuditPath"] = Path.Combine(directory.FullName, "audit.csv"),
      ["FileDb:Delimiter"] = ";"
    }).Build();
    return new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
  }

  private static User NewUser(string name, string hash)
  {
    var id = Guid.NewGuid();
    return new User
    {
      Id = id,
      Credential = new UserCredential { UserId = id, UserName = name, PasswordHash = hash },
      Profile = new UserProfile
      {
        UserId = id,
        Email = "legacy@example.test",
        FirstName = "Legacy",
        LastName = "User",
        BirthDate = new DateOnly(1990, 1, 1),
        BirthPlace = "Budapest",
        City = "Szeged"
      }
    };
  }

  public void Dispose() => directory.Delete(recursive: true);
}
