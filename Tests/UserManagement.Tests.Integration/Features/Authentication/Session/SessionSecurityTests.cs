using System.Net;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using UserManagement.Application.Common;
using UserManagement.Application.Features.Users.Commands.Create;
using UserManagement.Application.Features.Users.Commands.Delete;
using UserManagement.Application.Features.Users.Commands.Update;
using UserManagement.Application.Features.Users.Queries.GetAll;

namespace UserManagement.Tests.Integration.Features.Authentication.Session;

public sealed class SessionSecurityTests : IAsyncLifetime
{
  private readonly ManualClock clock = new();
  private readonly UserAuthorizationFixture fixture;

  public SessionSecurityTests() => fixture = new UserAuthorizationFixture(clock);

  public Task InitializeAsync() => fixture.InitializeAsync();
  public Task DisposeAsync() => fixture.DisposeAsync();

  [Theory]
  [InlineData("/users/new", "/users/new")]
  [InlineData("/login", "/users")]
  [InlineData("/", "/users")]
  [InlineData("/login?returnUrl=%2Flogin", "/users")]
  [InlineData("/?failed=1", "/users")]
  [InlineData("/LOGIN/#form", "/users")]
  [InlineData("~/login", "/users")]
  [InlineData("~/", "/users")]
  [InlineData("/users/../login", "/users")]
  [InlineData("/%6Cogin", "/users")]
  [InlineData("/users/new?next=%2Flogin#profile", "/users/new?next=%2Flogin#profile")]
  [InlineData("/users/new#profile", "/users/new#profile")]
  [InlineData("/users/%zz", "/users")]
  [InlineData("/%2Fexternal.example.test", "/users")]
  [InlineData("~/users/new", "/users/new")]
  [InlineData("https://external.example.test/", "/users")]
  [InlineData("//external.example.test/", "/users")]
  [InlineData("/\\external.example.test/", "/users")]
  [InlineData("relative", "/users")]
  [InlineData("/users\r\nInvalid", "/users")]
  public async Task SignIn_RedirectsOnlyWithinTheApplication(string requested, string expected)
  {
    using var client = fixture.CreateClient();
    using var response = await new LoginClient(client).SignInAsync(LoginRequests.Valid(), requested);
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    Assert.Equal(expected, response.Headers.Location?.OriginalString);
  }

  [Theory]
  [InlineData("/login", "/login", "/users")]
  [InlineData("/", "/", "/users")]
  [InlineData("/login", "/LOGIN/?failed=1#form", "/users")]
  [InlineData("/", "~/login", "/users")]
  [InlineData("/login", "/users/new?next=%2Flogin", "/users/new?next=%2Flogin")]
  public async Task AuthenticatedLoginPage_RedirectsOnceToTheValidatedDestination(
    string page, string requested, string expected)
  {
    using var client = fixture.CreateClient();
    await AuthSession.SignInAsTestUserAsync(client);
    using var response = await client.GetAsync($"{page}?returnUrl={Uri.EscapeDataString(requested)}");
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    var location = Assert.IsType<Uri>(response.Headers.Location);
    var destination = new Uri(client.BaseAddress!, location);
    Assert.Equal(client.BaseAddress!.GetLeftPart(UriPartial.Authority), destination.GetLeftPart(UriPartial.Authority));
    Assert.Equal(expected, destination.PathAndQuery);
    using var target = await client.GetAsync(destination);
    Assert.Equal(HttpStatusCode.OK, target.StatusCode);
  }

  [Theory]
  [InlineData("/")]
  [InlineData("/login?returnUrl=%2Flogin")]
  public async Task FailedSignIn_DropsLoginPageDestinations(string requested)
  {
    using var client = fixture.CreateClient();
    using var response = await new LoginClient(client).SignInAsync(LoginRequests.WrongCredentials(), requested);
    AssertGenericFailure(response);
  }

  [Fact]
  public async Task FailedSignInRetainsOnlyTheValidatedLocalDestination()
  {
    using var client = fixture.CreateClient();
    const string target = "/users/new";
    using var failed = await new LoginClient(client).SignInAsync(LoginRequests.WrongCredentials(), target);
    Assert.Equal(HttpStatusCode.Redirect, failed.StatusCode);
    var failedLocation = Assert.IsType<Uri>(failed.Headers.Location);
    var failedPage = new Uri(client.BaseAddress!, failedLocation);
    Assert.Equal("/login", failedPage.AbsolutePath);
    var parameters = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(failedPage.Query);
    Assert.Equal("1", parameters["failed"].ToString());
    Assert.Equal(target, parameters["returnUrl"].ToString());

    using var outside = await new LoginClient(client).SignInAsync(LoginRequests.WrongCredentials(), "https://external.example.test/");
    Assert.Equal("/login?failed=1", outside.Headers.Location?.OriginalString);
  }

  [Fact]
  public async Task ASessionCannotBeUsedWithAMismatchedPrincipalName()
  {
    using var client = fixture.CreateClient();
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var principal = await AuthSession.AuthenticateAsync(scope.ServiceProvider, cookie);
    var claims = principal.Claims.Where(claim => claim.Type != ClaimTypes.Name).ToList();
    claims.Add(new Claim(ClaimTypes.Name, "different-user"));
    AuthSession.SetCircuitPrincipal(scope.ServiceProvider, new ClaimsPrincipal(new ClaimsIdentity(claims,
      principal.Identity!.AuthenticationType)));

    var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new GetUsersQuery());
    Assert.Equal(ErrorType.Unauthorized, result.Error?.Type);
  }

  [Fact]
  public async Task CookieChanges_RequireAnAntiforgeryTokenForTheCurrentBrowser()
  {
    using var client = fixture.CreateClient();
    var credentials = LoginRequests.Valid();
    using var unprotectedSignIn = MultipartContentFactory.BuildLoginMultipart(credentials.UserName, credentials.Password);
    using var rejectedSignIn = await client.PostAsync("/auth/signin", unprotectedSignIn);
    Assert.Equal(HttpStatusCode.BadRequest, rejectedSignIn.StatusCode);
    Assert.False(HasAuthCookie(rejectedSignIn));

    using var anotherClient = fixture.CreateClient();
    var anotherToken = await AuthSession.ReadAntiforgeryTokenAsync(anotherClient, "/login");
    await AuthSession.SignInAsTestUserAsync(client);
    using var wrongForm = new FormUrlEncodedContent(new Dictionary<string, string>
    {
      [AuthSession.TokenField] = anotherToken
    });
    using var rejectedSignOut = await client.PostAsync("/auth/signout", wrongForm);
    Assert.Equal(HttpStatusCode.BadRequest, rejectedSignOut.StatusCode);
    Assert.False(HasAuthCookie(rejectedSignOut));
    using var stillAuthenticated = await client.GetAsync("/users");
    Assert.Equal(HttpStatusCode.OK, stillAuthenticated.StatusCode);
  }

  [Fact]
  public async Task SignOut_ClosesThePreviouslyAuthenticatedCircuitSession()
  {
    using var client = fixture.CreateClient();
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    await using var circuit = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureCircuitAsync(circuit.ServiceProvider, cookie);
    Assert.True((await sender.Send(new GetUsersQuery())).IsSuccess);

    var token = await AuthSession.ReadAntiforgeryTokenAsync(client, "/users");
    using var post = new FormUrlEncodedContent(new Dictionary<string, string> { [AuthSession.TokenField] = token });
    using var signedOut = await client.PostAsync("/auth/signout", post);
    Assert.Equal(HttpStatusCode.OK, signedOut.StatusCode);
    Assert.Contains("\"ok\":true", await signedOut.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    await AssertDeniedAsync(client, sender);
  }

  [Fact]
  public async Task Session_ExpiresAtThirtyMinutesOfInactivity()
  {
    using var client = fixture.CreateClient();
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    await using var circuit = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureCircuitAsync(circuit.ServiceProvider, cookie);

    clock.Advance(TimeSpan.FromMinutes(29));
    Assert.True((await sender.Send(new GetUsersQuery())).IsSuccess);
    clock.Advance(TimeSpan.FromMinutes(29));
    using var activePage = await client.GetAsync("/users");
    Assert.Equal(HttpStatusCode.OK, activePage.StatusCode);

    clock.Advance(TimeSpan.FromMinutes(30));
    await AssertDeniedAsync(client, sender);
  }

  [Fact]
  public async Task Session_ExpiresAtEightHoursDespiteCircuitActivity()
  {
    using var client = fixture.CreateClient();
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    await using var circuit = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureCircuitAsync(circuit.ServiceProvider, cookie);

    for (var period = 0; period < 16; period++)
    {
      clock.Advance(TimeSpan.FromMinutes(29));
      Assert.True((await sender.Send(new GetUsersQuery())).IsSuccess);
    }

    clock.Advance(TimeSpan.FromMinutes(16));
    await AssertDeniedAsync(client, sender);
  }

  [Fact]
  public async Task BlazorTransport_DoesNotExtendTheIdleDeadline()
  {
    using var client = fixture.CreateClient();
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    await using var circuit = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureCircuitAsync(circuit.ServiceProvider, cookie);

    clock.Advance(TimeSpan.FromMinutes(29));
    using var transport = await client.GetAsync("/_blazor/initializers");
    Assert.Equal(HttpStatusCode.OK, transport.StatusCode);

    clock.Advance(TimeSpan.FromMinutes(1));
    await AssertDeniedAsync(client, sender);
  }

  [Fact]
  public async Task CredentialChangeAndDeletion_RevokeHttpAndPreviouslyAuthenticatedCircuit()
  {
    using var operatorClient = fixture.CreateClient();
    var operatorCookie = await AuthSession.SignInAsTestUserAsync(operatorClient);
    await using var operatorCircuit = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureCircuitAsync(operatorCircuit.ServiceProvider, operatorCookie);

    var user = new CreateUserCommand(Guid.NewGuid(), "session-target", "session-target@example.test", "Synthetic-Session-8!",
      "Session", "Target", new DateOnly(1990, 1, 1), "Szeged", "Szeged");
    Assert.True((await sender.Send(user)).IsSuccess);

    using var editedClient = fixture.CreateClient();
    using var initialLogin = await new LoginClient(editedClient).SignInAsync(new LoginRequest(user.UserName, user.Password));
    await using var editedCircuit = fixture.Factory.Services.CreateAsyncScope();
    var editedSender = await CaptureCircuitAsync(editedCircuit.ServiceProvider, AuthSession.ReadAuthCookie(initialLogin));
    using var editedHttpClient = fixture.CreateClient();
    using var initialHttpLogin = await new LoginClient(editedHttpClient).SignInAsync(new LoginRequest(user.UserName, user.Password));
    Assert.Equal("/users", initialHttpLogin.Headers.Location?.OriginalString);

    var update = new UpdateUserCommand(user.UserId, user.UserName, user.Email, "", user.FirstName, user.LastName,
      user.BirthDate, user.BirthPlace, "Debrecen", "Session Target");
    Assert.True((await sender.Send(update)).IsSuccess);
    Assert.True((await editedSender.Send(new GetUsersQuery())).IsSuccess);
    using var beforePasswordChange = await editedClient.GetAsync("/users");
    Assert.Equal(HttpStatusCode.OK, beforePasswordChange.StatusCode);

    const string replacement = "Synthetic-Session-9!";
    Assert.True((await sender.Send(update with { Password = replacement })).IsSuccess);
    await AssertDeniedAsync(editedHttpClient, editedSender);

    using var afterChange = fixture.CreateClient();
    using var newLogin = await new LoginClient(afterChange).SignInAsync(new LoginRequest(user.UserName, replacement));
    await using var newCircuit = fixture.Factory.Services.CreateAsyncScope();
    var updatedSender = await CaptureCircuitAsync(newCircuit.ServiceProvider, AuthSession.ReadAuthCookie(newLogin));
    using var afterChangeHttp = fixture.CreateClient();
    using var newHttpLogin = await new LoginClient(afterChangeHttp).SignInAsync(new LoginRequest(user.UserName, replacement));
    Assert.Equal("/users", newHttpLogin.Headers.Location?.OriginalString);
    Assert.True((await updatedSender.Send(new GetUsersQuery())).IsSuccess);
    Assert.True((await sender.Send(new DeleteUserCommand(user.UserId))).Value);
    await AssertDeniedAsync(afterChangeHttp, updatedSender);
  }

  [Fact]
  public async Task FiveFailedAttempts_LimitTheAccountForFiveMinutesWithoutRevealingExistence()
  {
    using var client = fixture.CreateClient();
    var login = LoginRequests.Valid();
    var wrong = login with { Password = "Synthetic-Wrong-8!" };
    var api = new LoginClient(client);

    for (var attempt = 0; attempt < 5; attempt++)
    {
      using var failed = await api.SignInAsync(wrong with
      {
        UserName = attempt % 2 == 0 ? login.UserName.ToUpperInvariant() : login.UserName
      });
      AssertGenericFailure(failed);
    }

    using var unknown = await api.SignInAsync(wrong with { UserName = "missing-user@example.test" });
    using var blocked = await api.SignInAsync(login);
    AssertGenericFailure(unknown);
    AssertGenericFailure(blocked);
    Assert.Equal(await unknown.Content.ReadAsStringAsync(), await blocked.Content.ReadAsStringAsync());

    clock.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1));
    using var justBeforeExpiry = await api.SignInAsync(login);
    AssertGenericFailure(justBeforeExpiry);

    clock.Advance(TimeSpan.FromSeconds(1));
    using var recovered = await api.SignInAsync(login);
    Assert.Equal("/users", recovered.Headers.Location?.OriginalString);
    Assert.True(HasAuthCookie(recovered));
  }

  [Fact]
  public async Task IpLimit_UsesForwardedAddressOnlyFromConfiguredPeer()
  {
    const string proxy = "192.0.2.10";
    await using var factory = fixture.Factory.WithWebHostBuilder(builder =>
      builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
        new Dictionary<string, string?> { ["Web:TrustedProxies:0"] = proxy })));
    var server = factory.Server;

    for (var attempt = 0; attempt < 10; attempt++)
    {
      Assert.Equal(400, await FormlessRequestAsync(server, "192.0.2.20", $"198.51.100.{attempt + 1}"));
      Assert.Equal(400, await FormlessRequestAsync(server, proxy, "203.0.113.1"));
    }

    Assert.Equal(429, await FormlessRequestAsync(server, "192.0.2.20", "198.51.100.11"));
    Assert.Equal(429, await FormlessRequestAsync(server, proxy, "203.0.113.1"));
    Assert.Equal(400, await FormlessRequestAsync(server, proxy, "203.0.113.2"));
    clock.Advance(TimeSpan.FromMinutes(1));
    Assert.Equal(400, await FormlessRequestAsync(server, proxy, "203.0.113.1"));
  }

  private static async Task<int> FormlessRequestAsync(TestServer server, string peer, string client)
  {
    var response = await server.SendAsync(context =>
    {
      context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
      context.Request.Scheme = "https";
      context.Request.Host = new HostString("localhost");
      context.Request.Method = HttpMethods.Post;
      context.Request.Path = "/auth/signin";
      context.Request.Headers["X-Forwarded-For"] = client;
    });
    return response.Response.StatusCode;
  }

  private static async Task<ISender> CaptureCircuitAsync(IServiceProvider services, string cookie)
  {
    AuthSession.SetCircuitPrincipal(services, await AuthSession.AuthenticateAsync(services, cookie));
    return services.GetRequiredService<ISender>();
  }

  private static async Task AssertDeniedAsync(HttpClient client, ISender sender)
  {
    using var response = await client.GetAsync("/users");
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    var challenge = Assert.IsType<Uri>(response.Headers.Location);
    Assert.Equal("/login", new Uri(client.BaseAddress!, challenge).AbsolutePath);
    Assert.Equal(ErrorType.Unauthorized, (await sender.Send(new GetUsersQuery())).Error?.Type);
  }

  private static bool HasAuthCookie(HttpResponseMessage response) =>
    response.Headers.TryGetValues("Set-Cookie", out var cookies) &&
    cookies.Any(cookie => cookie.StartsWith(".AspNetCore.Cookies=", StringComparison.Ordinal));

  private static void AssertGenericFailure(HttpResponseMessage response)
  {
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    Assert.Equal("/login?failed=1", response.Headers.Location?.OriginalString);
    Assert.False(HasAuthCookie(response));
  }

  private sealed class ManualClock : TimeProvider
  {
    private readonly DateTimeOffset started = DateTimeOffset.UtcNow;
    private long elapsedTicks;

    public override DateTimeOffset GetUtcNow() => started.AddTicks(Interlocked.Read(ref elapsedTicks));

    public void Advance(TimeSpan span) => Interlocked.Add(ref elapsedTicks, span.Ticks);
  }
}
