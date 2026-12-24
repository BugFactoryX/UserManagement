using System.Text.Json;
using MediatR;
using UserManagement.Application.Abstractions.Persistence;
using UserManagement.Application.Features.Users.Commands.Create;
using UserManagement.Application.Features.Users.Commands.Delete;
using UserManagement.Application.Features.Users.Commands.Update;
using UserManagement.Application.Features.Users.Queries.ExportUsersXml;
using UserManagement.Application.Features.Users.Queries.GetById;
using UserManagement.Domain.Entities;
using UserManagement.Web.Features.Users;

namespace UserManagement.Tests.Integration.Features.Users;

public sealed class UserIdentityTests : IAsyncLifetime
{
  private readonly UserAuthorizationFixture fixture = new();
  private const string InitialPassword = "Synthetic-Identity-8!";
  private const string ReplacementPassword = "Synthetic-Identity-9!";

  public Task InitializeAsync() => fixture.InitializeAsync();

  public Task DisposeAsync() => fixture.DisposeAsync();

  [Fact]
  public async Task Create_AssignsDistinctIdsAndLinksBothRecords()
  {
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await GetAuthorizedSenderAsync(scope.ServiceProvider);
    var first = await CreateUserAsync(sender);
    var second = await CreateUserAsync(sender);
    Assert.NotEqual(first.UserId, second.UserId);

    var duplicate = await sender.Send(second with { UserId = first.UserId });
    Assert.False(duplicate.IsSuccess);
    Assert.Equal(UserManagement.Application.Common.ErrorType.Conflict, duplicate.Error?.Type);

    var db = scope.ServiceProvider.GetRequiredService<IFileDbContext>();
    var profiles = await db.ReadUsersAsync(CancellationToken.None);
    var credentials = await db.ReadCredentialsAsync(CancellationToken.None);
    foreach (var user in new[] { first, second })
    {
      var profile = Assert.Single(profiles, item => item.UserId == user.UserId);
      var credential = Assert.Single(credentials, item => item.UserId == user.UserId);
      Assert.Equal(user.Email, profile.Email);
      Assert.Equal(user.UserName, credential.UserName);
    }

    await AssertLoginAsync(first.UserName, first.Password, expectSuccess: true);
    await AssertLoginAsync(second.UserName, second.Password, expectSuccess: true);
  }

  [Fact]
  public async Task Repository_RejectsEmptyOrMismatchedUserIds()
  {
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var repository = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var id = Guid.NewGuid();

    var user = new User
    {
      Id = Guid.Empty,
      Profile = new UserProfile(),
      Credential = new UserCredential()
    };

    await Assert.ThrowsAsync<ArgumentException>(() => repository.CreateAsync(user, CancellationToken.None));

    user.Id = id;
    user.Profile.UserId = id;
    await Assert.ThrowsAsync<ArgumentException>(() => repository.CreateAsync(user, CancellationToken.None));
    Assert.Null(await repository.GetByIdAsync(id, CancellationToken.None));
  }

  [Fact]
  public async Task ProfileSave_PreservesIdentityAndExistingPassword()
  {
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var legacyLogin = LoginRequests.Valid();

    // Independent test vector for the original PBKDF2 layout and the synthetic fixture password.
    const string legacyHash = "PBKDF2$100000$AAECAwQFBgcICQoLDA0ODw==$2VP1mjWEBBswamreOWTRuDYFZKJJVc+YdlbAZfja0YM=";
    var credentialRepository = scope.ServiceProvider.GetRequiredService<IFileCredentialRepository>();
    await credentialRepository.UpdatePasswordHashAsync(SeedUsers.TestUserId, legacyHash, CancellationToken.None);
    await AssertLoginAsync(legacyLogin.UserName, legacyLogin.Password, expectSuccess: true);

    var sender = await GetAuthorizedSenderAsync(scope.ServiceProvider);
    var originalProfile = (await sender.Send(new GetUserByIdQuery(SeedUsers.TestUserId))).Value!;
    var credentialBefore = await ReadCredentialAsync(scope.ServiceProvider, originalProfile.UserId);
    var model = originalProfile.ToUserModel();
    Assert.True(string.IsNullOrEmpty(model.Password), "The edit model prefilled a credential.");
    model.City = "Debrecen";

    var saved = await sender.Send(model.ToUpdateUserCommand(originalProfile.BirthDate));
    Assert.True(saved.IsSuccess);
    Assert.Equal(originalProfile.UserId, saved.Value!.UserId);
    var savedProfile = (await sender.Send(new GetUserByIdQuery(originalProfile.UserId))).Value!;
    Assert.Equal(model.City, savedProfile.City);

    var credentialAfter = await ReadCredentialAsync(scope.ServiceProvider, savedProfile.UserId);
    Assert.Equal(originalProfile.UserId, credentialAfter.UserId);
    Assert.True(credentialBefore.PasswordHash == credentialAfter.PasswordHash, "Profile save changed the stored hash.");
    await AssertLoginAsync(legacyLogin.UserName, legacyLogin.Password, expectSuccess: true);
  }

  [Fact]
  public async Task ConcurrentEditsFromOneProfileVersionCommitOnlyTheWinningChanges()
  {
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await GetAuthorizedSenderAsync(scope.ServiceProvider);
    var user = await CreateUserAsync(sender);
    var query = new GetUserByIdQuery(user.UserId);
    var original = (await sender.Send(query)).Value!;
    var edit = original.ToUserModel().ToUpdateUserCommand(original.BirthDate) with
    {
      ExpectedProfileVersion = original.ProfileVersion
    };

    var results = await Task.WhenAll(
      sender.Send(edit with { City = "Pécs" }),
      sender.Send(edit with { City = "Debrecen" }));

    var winner = Assert.Single(results, result => result.IsSuccess);
    var rejected = Assert.Single(results, result => !result.IsSuccess);
    Assert.Equal(UserManagement.Application.Common.ErrorType.Conflict, rejected.Error?.Type);
    var saved = (await sender.Send(query)).Value!;
    Assert.Equal(results[0].IsSuccess ? "Pécs" : "Debrecen", saved.City);
    Assert.Equal(winner.Value!.ProfileVersion, saved.ProfileVersion);
    Assert.NotEqual(original.ProfileVersion, saved.ProfileVersion);
  }

  [Fact]
  public async Task PasswordChange_RejectsOldPasswordAndSurvivesAStaleProfileSave()
  {
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await GetAuthorizedSenderAsync(scope.ServiceProvider);
    var repository = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var user = await CreateUserAsync(sender);
    var staleProfile = (await repository.GetByIdAsync(user.UserId, CancellationToken.None))!.Profile;
    var previousCredential = await ReadCredentialAsync(scope.ServiceProvider, user.UserId);

    var changed = await sender.Send(BuildUpdate(user, ReplacementPassword));
    Assert.True(changed.IsSuccess);
    Assert.Equal(user.UserId, changed.Value!.UserId);
    var changedCredential = await ReadCredentialAsync(scope.ServiceProvider, user.UserId);
    Assert.False(previousCredential.PasswordHash == changedCredential.PasswordHash, "Password change did not replace the hash.");

    staleProfile.City = "Pecs";
    await repository.UpdateAsync(staleProfile, user.UserName, newPasswordHash: null, CancellationToken.None);
    var profile = (await sender.Send(new GetUserByIdQuery(user.UserId))).Value!;
    Assert.Equal(staleProfile.City, profile.City);
    var savedCredential = await ReadCredentialAsync(scope.ServiceProvider, user.UserId);
    Assert.True(changedCredential.PasswordHash == savedCredential.PasswordHash, "Profile save replaced the newer hash.");

    await AssertLoginAsync(user.UserName, user.Password, expectSuccess: false);
    await AssertLoginAsync(user.UserName, ReplacementPassword, expectSuccess: true);
  }

  [Fact]
  public async Task ProfilePageExportAndAudit_DoNotExposeCredentials()
  {
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await GetAuthorizedSenderAsync(scope.ServiceProvider);
    var user = await CreateUserAsync(sender);
    var oldCredential = await ReadCredentialAsync(scope.ServiceProvider, user.UserId);

    using var client = CreateClient();
    using var login = await new LoginClient(client).SignInAsync(new LoginRequest(user.UserName, user.Password));
    Assert.Equal("/users", login.Headers.Location?.OriginalString);
    using var profilePage = await client.GetAsync($"/users/{user.UserId}");
    Assert.Equal(HttpStatusCode.OK, profilePage.StatusCode);
    var html = await profilePage.Content.ReadAsStringAsync();
    Assert.True(html.Contains("type=\"password\"", StringComparison.Ordinal), "The edit password field is not masked.");
    AssertCredentialFree(html, user.Password, oldCredential.PasswordHash);

    var profile = (await sender.Send(new GetUserByIdQuery(user.UserId))).Value!;
    AssertCredentialFree(JsonSerializer.Serialize(profile), user.Password, oldCredential.PasswordHash);
    var exported = await sender.Send(new ExportUsersXmlQuery(
      [new UserExportRow(profile.UserId, profile.UserName, profile.Email, profile.BirthDate,
        profile.BirthPlace, profile.City, profile.FullName)]));
    Assert.True(exported.IsSuccess);
    AssertCredentialFree(Encoding.UTF8.GetString(exported.Value!.Content), user.Password, oldCredential.PasswordHash);

    Assert.True((await sender.Send(BuildUpdate(user, ReplacementPassword))).IsSuccess);
    var newCredential = await ReadCredentialAsync(scope.ServiceProvider, user.UserId);
    Assert.True((await sender.Send(new DeleteUserCommand(user.UserId))).IsSuccess);

    var options = scope.ServiceProvider.GetRequiredService<IOptions<FileDbOptions>>().Value;
    var auditRows = await File.ReadAllLinesAsync(options.UserAuditPath, options.Encoding);
    var userAudit = auditRows.Skip(1)
      .Select(line => line.Split(options.Delimiter))
      .Where(fields => fields[1] == user.UserId.ToString()).ToArray();
    Assert.Equal(new[] { "Create", "UpdateProfile", "ChangePassword", "DeleteUser" },
      userAudit.Select(fields => fields[4]));
    Assert.All(userAudit, fields => Assert.Equal(LoginRequests.Valid().UserName, fields[3]));
    var snapshots = userAudit
      .SelectMany(fields => fields.Skip(5).Take(2))
      .Where(cell => cell.Length > 0)
      .Select(cell => Encoding.UTF8.GetString(Convert.FromBase64String(cell)))
      .ToList();
    Assert.Equal(6, snapshots.Count);
    foreach (var snapshot in snapshots)
    {
      AssertCredentialFree(snapshot, user.Password, ReplacementPassword, oldCredential.PasswordHash, newCredential.PasswordHash);
      using var document = JsonDocument.Parse(snapshot);
      Assert.Equal(user.UserId, document.RootElement.GetProperty("Id").GetGuid());
      Assert.Equal(user.UserName, document.RootElement.GetProperty("Credential").GetProperty("UserName").GetString());
    }
  }

  [Fact]
  public async Task MalformedCredentialsRow_DiagnosticsExcludeTheRowContent()
  {
    var isolatedFixture = new UserAuthorizationFixture();
    try
    {
      await isolatedFixture.InitializeAsync();
      await using var scope = isolatedFixture.Factory.Services.CreateAsyncScope();
      var options = scope.ServiceProvider.GetRequiredService<IOptions<FileDbOptions>>().Value;
      const string rowMarker = "synthetic-incomplete-row";
      await File.WriteAllTextAsync(options.CredentialsPath, rowMarker, options.Encoding);

      var db = scope.ServiceProvider.GetRequiredService<IFileDbContext>();
      var error = await Assert.ThrowsAsync<FormatException>(() => db.ReadCredentialsAsync(CancellationToken.None));
      Assert.False(error.ToString().Contains(rowMarker, StringComparison.Ordinal), "Diagnostics exposed the credential row.");
    }
    finally
    {
      await isolatedFixture.DisposeAsync();
    }
  }

  private HttpClient CreateClient() => fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions
  {
    BaseAddress = new Uri("https://localhost"),
    AllowAutoRedirect = false
  });

  private async Task AssertLoginAsync(string userName, string password, bool expectSuccess)
  {
    using var client = CreateClient();
    using var response = await new LoginClient(client).SignInAsync(new LoginRequest(userName, password));
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    Assert.Equal(expectSuccess ? "/users" : "/login?failed=1", response.Headers.Location?.OriginalString);
    var setsAuthCookie = response.Headers.TryGetValues("Set-Cookie", out var cookies) &&
      cookies.Any(cookie => cookie.StartsWith(".AspNetCore.Cookies=", StringComparison.Ordinal));
    Assert.Equal(expectSuccess, setsAuthCookie);
  }

  private async Task<ISender> GetAuthorizedSenderAsync(IServiceProvider services)
  {
    using var client = CreateClient();
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    var principal = await AuthSession.AuthenticateAsync(services, cookie);
    AuthSession.SetCircuitPrincipal(services, principal);
    return services.GetRequiredService<ISender>();
  }

  private static async Task<CreateUserCommand> CreateUserAsync(ISender sender)
  {
    var name = $"identity-{Guid.NewGuid():N}";
    var command = new CreateUserCommand(Guid.Empty, name, $"{name}@example.test", InitialPassword,
      "Identity", "Test", new DateOnly(1990, 1, 1), "Budapest", "Szeged");
    var result = await sender.Send(command);
    Assert.True(result.IsSuccess);
    var id = result.Value!.UserId;
    Assert.NotEqual(Guid.Empty, id);
    return command with { UserId = id };
  }

  private static UpdateUserCommand BuildUpdate(CreateUserCommand user, string password) =>
    new(user.UserId, user.UserName, user.Email, password, user.FirstName, user.LastName,
      user.BirthDate, user.BirthPlace, "Debrecen", $"{user.FirstName} {user.LastName}");

  private static async Task<CredentialRecord> ReadCredentialAsync(IServiceProvider services, Guid userId)
  {
    var db = services.GetRequiredService<IFileDbContext>();
    var credentials = await db.ReadCredentialsAsync(CancellationToken.None);
    return credentials.Single(credential => credential.UserId == userId);
  }

  private static void AssertCredentialFree(string text, params string[] credentials)
  {
    Assert.False(text.Contains("PasswordHash", StringComparison.OrdinalIgnoreCase), "A hash field was exposed.");
    Assert.False(credentials.Any(secret => text.Contains(secret, StringComparison.Ordinal)), "A credential value was exposed.");
  }
}
