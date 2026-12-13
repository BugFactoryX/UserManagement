using MediatR;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using UserManagement.Application.Common;
using UserManagement.Application.Features.Users.Commands.Add;
using UserManagement.Application.Features.Users.Commands.Delete;
using UserManagement.Application.Features.Users.Commands.Update;
using UserManagement.Application.Features.Users.Queries.ExportUsersXml;
using UserManagement.Application.Features.Users.Queries.GetAll;
using UserManagement.Application.Features.Users.Queries.GetById;

namespace UserManager.Tests.Integration.Features.Authentication.Authorization;

public sealed class UserAuthorizationTests(UserAuthorizationFixture fixture) : IClassFixture<UserAuthorizationFixture>
{
  public static TheoryData<string, string> UserPages => new()
  {
    { "/users", "Refresh" },
    { "/users/new", "New user" },
    { $"/users/{SeedUsers.TestUserId}", "First name" },
  };

  [Theory]
  [MemberData(nameof(UserPages))]
  public async Task UserPage_WithoutCookie_RedirectsToLogin(string path, string pageText)
  {
    using var client = CreateClient();
    using var response = await client.GetAsync(path);
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

    var location = Assert.IsType<Uri>(response.Headers.Location);
    Assert.Equal("/login", new Uri(client.BaseAddress!, location).AbsolutePath);
    var body = await response.Content.ReadAsStringAsync();
    Assert.False(body.Contains(pageText, StringComparison.Ordinal));
  }

  [Theory]
  [MemberData(nameof(UserPages))]
  public async Task UserPage_AfterRealSignIn_RendersForUserWithoutRole(string path, string pageText)
  {
    using var client = CreateClient();

    using var loginPage = await client.GetAsync("/login");
    Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);

    using var signIn = await new LoginApi(client).SingInAsync(LoginRequests.Valid());
    Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
    Assert.Equal("/users", signIn.Headers.Location?.OriginalString);

    using var response = await client.GetAsync(path);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    var body = await response.Content.ReadAsStringAsync();
    Assert.True(body.Contains(pageText, StringComparison.Ordinal), $"Expected the user page at {path} to render.");
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task UserRequests_WithoutAuthenticatedPrincipal_AreDenied(bool initializeAnonymousState)
  {
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    if (initializeAnonymousState)
    {
      SetServerPrincipal(scope.ServiceProvider, new ClaimsPrincipal(new ClaimsIdentity()));
    }

    var fileDb = scope.ServiceProvider.GetRequiredService<IFileDbContext>();
    var usersBefore = await fileDb.ReadUsersAsync(CancellationToken.None);
    var credentialsBefore = await fileDb.ReadCredentialsAsync(CancellationToken.None);
    var sender = scope.ServiceProvider.GetRequiredService<ISender>();
    var newUser = BuildNewUser();
    var existingUser = newUser with { UserId = SeedUsers.TestUserId };

    AssertDenied(await sender.Send(new GetUsersQuery()));
    AssertDenied(await sender.Send(new GetUserByIdQuery(existingUser.UserId)));
    AssertDenied(await sender.Send(BuildExport(existingUser)));
    AssertDenied(await sender.Send(newUser));
    AssertDenied(await sender.Send(newUser with { UserName = "" }));
    AssertDenied(await sender.Send(BuildUpdate(existingUser)));
    AssertDenied(await sender.Send(new DeleteUserCommand(existingUser.UserId)));

    Assert.True(usersBefore.SequenceEqual(await fileDb.ReadUsersAsync(CancellationToken.None)),
      "Unauthorized requests changed the user records.");
    Assert.True(credentialsBefore.SequenceEqual(await fileDb.ReadCredentialsAsync(CancellationToken.None)),
      "Unauthorized requests changed the credential records.");
  }

  [Fact]
  public async Task UserRequests_WithAuthenticatedPrincipalWithoutRole_ReachTheirHandlers()
  {
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var identity = new ClaimsIdentity(
      [new Claim(ClaimTypes.NameIdentifier, SeedUsers.TestUserId.ToString())],
      CookieAuthenticationDefaults.AuthenticationScheme);
    SetServerPrincipal(scope.ServiceProvider, new ClaimsPrincipal(identity));

    var sender = scope.ServiceProvider.GetRequiredService<ISender>();
    var user = BuildNewUser();
    var created = await sender.Send(user);
    Assert.True(created.IsSuccess);
    Assert.Equal(user.UserId, created.Value!.guid);

    var listed = await sender.Send(new GetUsersQuery());
    Assert.True(listed.IsSuccess);
    Assert.Contains(listed.Value!, row => row.UserId == user.UserId);

    var profile = await sender.Send(new GetUserByIdQuery(user.UserId));
    Assert.True(profile.IsSuccess);
    Assert.Equal(user.City, profile.Value!.City);

    var exported = await sender.Send(BuildExport(user));
    Assert.True(exported.IsSuccess);
    Assert.Equal("application/xml", exported.Value!.ContentType);
    Assert.Contains(user.UserId.ToString(), Encoding.UTF8.GetString(exported.Value.Content));

    var update = BuildUpdate(user);
    Assert.True((await sender.Send(update)).IsSuccess);
    var updatedProfile = await sender.Send(new GetUserByIdQuery(user.UserId));
    Assert.True(updatedProfile.IsSuccess);
    Assert.Equal(update.City, updatedProfile.Value!.City);

    var deleted = await sender.Send(new DeleteUserCommand(user.UserId));
    Assert.True(deleted.IsSuccess);
    Assert.True(deleted.Value);
    var missingProfile = await sender.Send(new GetUserByIdQuery(user.UserId));
    Assert.Equal(ErrorType.NotFound, missingProfile.Error?.Type);
  }

  private HttpClient CreateClient() => fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions
  {
    BaseAddress = new Uri("https://localhost"),
    AllowAutoRedirect = false,
  });

  private static void SetServerPrincipal(IServiceProvider services, ClaimsPrincipal principal)
  {
    var provider = services.GetRequiredService<AuthenticationStateProvider>();
    var host = Assert.IsAssignableFrom<IHostEnvironmentAuthenticationStateProvider>(provider);
    host.SetAuthenticationState(Task.FromResult(new AuthenticationState(principal)));
  }

  private static void AssertDenied<T>(Result<T> result)
  {
    Assert.False(result.IsSuccess);
    Assert.Equal(ErrorType.Unauthorized, result.Error?.Type);
  }

  private static AddUserCommand BuildNewUser() =>
    new(Guid.NewGuid(), "authorization.test", "authorization@example.test", "Synthetic-Test-8!",
      "Access", "Test", new DateOnly(1990, 1, 1), "Budapest", "Szeged");

  private static UpdateUserCommand BuildUpdate(AddUserCommand user) =>
    new(user.UserId, user.UserName, user.Email, "", user.FirstName, user.LastName,
      user.BirthDate, user.BirthPlace, "Debrecen", $"{user.FirstName} {user.LastName}");

  private static ExportUsersXmlQuery BuildExport(AddUserCommand user) =>
    new([new UserExportRow(user.UserId, user.UserName, user.Email, user.BirthDate, user.BirthPlace,
      user.City, $"{user.FirstName} {user.LastName}")]);
}
