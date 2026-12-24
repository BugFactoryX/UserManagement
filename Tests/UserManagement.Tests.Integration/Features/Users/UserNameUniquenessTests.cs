using System.Security.Cryptography;
using MediatR;
using UserManagement.Application.Common;
using UserManagement.Application.Features.Users.Commands.Create;
using UserManagement.Application.Features.Users.Commands.Update;
using UserManagement.Infrastructure.Authentication.Passwords;

namespace UserManagement.Tests.Integration.Features.Users;

public sealed class UserNameUniquenessTests(UserAuthorizationFixture fixture) : IClassFixture<UserAuthorizationFixture>
{
  [Fact]
  public async Task CaseInsensitiveCreateAndRename_AllowOnlyOneConcurrentWrite()
  {
    using var client = fixture.CreateClient();
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureSenderAsync(scope.ServiceProvider, cookie);

    var name = $"parallel-{Guid.NewGuid():N}";
    var first = BuildUser(name);
    var second = BuildUser(name.ToUpperInvariant());
    var created = await Task.WhenAll(sender.Send(first), sender.Send(second));
    Assert.Single(created, result => result.IsSuccess);
    Assert.Single(created, result => result.Error?.Type == ErrorType.Conflict);

    var renameSource = BuildUser($"rename-{Guid.NewGuid():N}");
    Assert.True((await sender.Send(renameSource)).IsSuccess);
    var kept = created[0].IsSuccess ? first : second;
    Assert.True((await sender.Send(BuildUpdate(kept, kept.UserName))).IsSuccess);

    var newName = $"new-name-{Guid.NewGuid():N}";
    var renamed = await Task.WhenAll(
      sender.Send(BuildUpdate(kept, newName)),
      sender.Send(BuildUpdate(renameSource, newName.ToUpperInvariant())));
    Assert.Single(renamed, result => result.IsSuccess);
    Assert.Single(renamed, result => result.Error?.Type == ErrorType.Conflict);

    var db = scope.ServiceProvider.GetRequiredService<IFileDbContext>();
    var rows = await db.ReadCredentialsAsync(CancellationToken.None);
    var record = Assert.Single(rows, row => row.UserName.Equals(newName, StringComparison.OrdinalIgnoreCase));
    using var loginClient = fixture.CreateClient();
    using var signIn = await new LoginClient(loginClient).SignInAsync(new LoginRequest(record.UserName.ToLowerInvariant(), kept.Password));
    Assert.Equal("/users", signIn.Headers.Location?.OriginalString);
  }

  [Fact]
  public async Task LegacyCollision_DeniesBothCredentialsAndCanBeResolvedByAuthorizedRename()
  {
    using var client = fixture.CreateClient();
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureSenderAsync(scope.ServiceProvider, cookie);
    var first = BuildUser($"legacy-{Guid.NewGuid():N}");
    var second = BuildUser($"legacy-{Guid.NewGuid():N}") with { Password = "Synthetic-Duplicate-9!" };
    Assert.True((await sender.Send(first)).IsSuccess);
    Assert.True((await sender.Send(second)).IsSuccess);

    var db = scope.ServiceProvider.GetRequiredService<IFileDbContext>();
    await db.WithWriteLockAsync(state =>
    {
      var credential = state.Credentials.Single(row => row.UserId == second.UserId);
      state.Credentials[state.Credentials.IndexOf(credential)] = credential with { UserName = first.UserName.ToUpperInvariant() };
      return Task.FromResult(true);
    }, CancellationToken.None);
    var before = await db.ReadStateAsync(CancellationToken.None);

    using var loginClient = fixture.CreateClient();
    var api = new LoginClient(loginClient);
    using var firstLogin = await api.SignInAsync(new LoginRequest(first.UserName, first.Password));
    using var secondLogin = await api.SignInAsync(new LoginRequest(first.UserName, second.Password));
    Assert.Equal("/login?failed=1", firstLogin.Headers.Location?.OriginalString);
    Assert.Equal("/login?failed=1", secondLogin.Headers.Location?.OriginalString);
    var after = await db.ReadStateAsync(CancellationToken.None);
    Assert.Equal(before.Credentials, after.Credentials);
    Assert.Equal(before.Users, after.Users);

    Assert.True((await sender.Send(BuildUpdate(second, second.UserName))).IsSuccess);
    using var resolved = await api.SignInAsync(new LoginRequest(first.UserName, first.Password));
    Assert.Equal("/users", resolved.Headers.Location?.OriginalString);
  }

  [Fact]
  public void PasswordHasher_WritesNewCostAndKeepsTheVerificationBoundary()
  {
    const string password = "Synthetic-Boundary-8!";
    var hasher = new PasswordHasher();
    Assert.StartsWith("PBKDF2$600000$", hasher.Hash(password), StringComparison.Ordinal);

    var salt = new byte[16];
    var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, 1_000_000, HashAlgorithmName.SHA256, 32);
    var encoded = $"{Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    Assert.True(hasher.Verify(password, $"PBKDF2$1000000${encoded}"));
    Assert.False(hasher.Verify(password, $"PBKDF2$1000001${encoded}"));
  }

  private static async Task<ISender> CaptureSenderAsync(IServiceProvider services, string cookie)
  {
    AuthSession.SetCircuitPrincipal(services, await AuthSession.AuthenticateAsync(services, cookie));
    return services.GetRequiredService<ISender>();
  }

  private static CreateUserCommand BuildUser(string name) =>
    new(Guid.NewGuid(), name, $"{name}@example.test", "Synthetic-Duplicate-8!",
      "Name", "Test", new DateOnly(1990, 1, 1), "Szeged", "Szeged");

  private static UpdateUserCommand BuildUpdate(CreateUserCommand user, string name) =>
    new(user.UserId, name, user.Email, "", user.FirstName, user.LastName,
      user.BirthDate, user.BirthPlace, user.City, "Name Test");
}
