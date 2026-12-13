namespace UserManager.Tests.Integration.Features.Authentication.Login;

[Collection(ApiCollection.Name)]
public class LoginTests(UserAuthorizationFixture fixture)
{
  [Fact]
  public async Task SignIn_WithValidCredentials_RedirectsAndSetsCookie()
  {
    using var client = fixture.CreateClient();
    using var response = await new LoginApi(client).SingInAsync(LoginRequests.Valid());
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    Assert.Equal("/users", response.Headers.Location?.OriginalString);
    Assert.True(response.Headers.TryGetValues("Set-Cookie", out var setCookies));
    Assert.True(setCookies.Any(cookie => cookie.StartsWith(".AspNetCore.Cookies=", StringComparison.Ordinal)),
      "The authentication cookie was not set.");
  }

  [Fact]
  public async Task SignIn_WithWrongCredentials_RedirectsToLoginFailed()
  {
    using var client = fixture.CreateClient();
    using var response = await new LoginApi(client).SingInAsync(LoginRequests.WrongCredentials());
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    Assert.NotNull(response.Headers.Location);
    Assert.Equal("/login?failed=1", response.Headers.Location!.OriginalString);

    if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
    {
      Assert.False(setCookies.Any(cookie => cookie.StartsWith(".AspNetCore.Cookies=", StringComparison.Ordinal)),
        "An authentication cookie was issued for invalid credentials.");
    }
  }

  [Fact]
  public async Task Logout_RedirectsToLoginAndClearsAccessToProtectedPages()
  {
    using var client = fixture.CreateClient();
    await AuthSession.SignInAsTestUserAsync(client);
    using var users = await client.GetAsync("/users");
    Assert.Equal(HttpStatusCode.OK, users.StatusCode);

    using var logout = await client.GetAsync("/logout");
    Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
    var loginLocation = Assert.IsType<Uri>(logout.Headers.Location);
    Assert.Equal("/login", new Uri(client.BaseAddress!, loginLocation).AbsolutePath);

    using var protectedPage = await client.GetAsync("/users");
    Assert.Equal(HttpStatusCode.Redirect, protectedPage.StatusCode);
    var challengeLocation = Assert.IsType<Uri>(protectedPage.Headers.Location);
    Assert.Equal("/login", new Uri(client.BaseAddress!, challengeLocation).AbsolutePath);
  }
}
