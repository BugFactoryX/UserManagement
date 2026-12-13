namespace UserManager.Tests.Integration.Common.Auth;

using Microsoft.Net.Http.Headers;

public static class AuthSession
{
  public static async Task<string> SignInAsTestUserAsync(HttpClient client)
  {
    using var response = await new LoginApi(client).SingInAsync(LoginRequests.Valid());
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    Assert.Equal("/users", response.Headers.Location?.OriginalString);

    var cookies = SetCookieHeaderValue.ParseList(response.Headers.GetValues(HeaderNames.SetCookie).ToList());
    var cookie = Assert.Single(cookies, value => value.Name.Value == ".AspNetCore.Cookies");
    return $"{cookie.Name}={cookie.Value}";
  }
}
