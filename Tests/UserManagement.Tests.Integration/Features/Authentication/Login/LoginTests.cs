namespace UserManagement.Tests.Integration.Features.Authentication.Login;

[Collection(WebHostCollection.Name)]
public class LoginTests(UserAuthorizationFixture fixture)
{
  [Fact]
  public async Task SignIn_WithValidCredentials_RedirectsAndSetsCookie()
  {
    using var client = fixture.CreateClient();
    using var response = await new LoginClient(client).SignInAsync(LoginRequests.Valid());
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
    using var response = await new LoginClient(client).SignInAsync(LoginRequests.WrongCredentials());
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    var location = Assert.IsType<Uri>(response.Headers.Location);
    Assert.Equal("/login?failed=1", location.OriginalString);

    if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
    {
      Assert.False(setCookies.Any(cookie => cookie.StartsWith(".AspNetCore.Cookies=", StringComparison.Ordinal)),
        "An authentication cookie was issued for invalid credentials.");
    }

    using var loginPage = await client.GetAsync(location);
    Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
    var page = await loginPage.Content.ReadAsStringAsync();
    Assert.True(page.Contains("Sign-in failed. Check your username and password.", StringComparison.Ordinal),
      "The login page did not show a generic failure message.");
  }

  [Fact]
  public async Task Logout_RedirectsToLoginAndClearsAccessToProtectedPages()
  {
    using var client = fixture.CreateClient();
    await AuthSession.SignInAsTestUserAsync(client);
    using var users = await client.GetAsync("/users");
    Assert.Equal(HttpStatusCode.OK, users.StatusCode);

    var token = await AuthSession.ReadAntiforgeryTokenAsync(client, "/logout");
    using var stillAuthenticated = await client.GetAsync("/users");
    Assert.Equal(HttpStatusCode.OK, stillAuthenticated.StatusCode);

    using var form = new FormUrlEncodedContent(new Dictionary<string, string>
    {
      [AuthSession.TokenField] = token,
      ["ReturnToLogin"] = "1"
    });
    using var logout = await client.PostAsync("/auth/signout", form);
    Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
    var loginLocation = Assert.IsType<Uri>(logout.Headers.Location);
    Assert.Equal("/login", new Uri(client.BaseAddress!, loginLocation).AbsolutePath);

    using var protectedPage = await client.GetAsync("/users");
    Assert.Equal(HttpStatusCode.Redirect, protectedPage.StatusCode);
    var challengeLocation = Assert.IsType<Uri>(protectedPage.Headers.Location);
    Assert.Equal("/login", new Uri(client.BaseAddress!, challengeLocation).AbsolutePath);
  }
}
