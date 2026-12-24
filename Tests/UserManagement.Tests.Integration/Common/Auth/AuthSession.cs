namespace UserManagement.Tests.Integration.Common.Auth;

using Microsoft.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using System.Text.RegularExpressions;

public static class AuthSession
{
  public const string TokenField = "__RequestVerificationToken";

  public static async Task<string> SignInAsTestUserAsync(HttpClient client)
  {
    using var response = await new LoginClient(client).SignInAsync(LoginRequests.Valid());
    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    Assert.Equal("/users", response.Headers.Location?.OriginalString);

    return ReadAuthCookie(response);
  }

  public static string ReadAuthCookie(HttpResponseMessage response)
  {
    var cookies = SetCookieHeaderValue.ParseList(response.Headers.GetValues(HeaderNames.SetCookie).ToList());
    var cookie = Assert.Single(cookies, value => value.Name.Value == ".AspNetCore.Cookies");
    return $"{cookie.Name}={cookie.Value}";
  }

  public static async Task<string> ReadAntiforgeryTokenAsync(HttpClient client, string path)
  {
    using var page = await client.GetAsync(path);
    Assert.Equal(HttpStatusCode.OK, page.StatusCode);

    var html = await page.Content.ReadAsStringAsync();
    var input = Regex.Match(html, "<input\\b[^>]*\\bname=\"__RequestVerificationToken\"[^>]*>");
    var value = Regex.Match(input.Value, "\\bvalue=\"([^\"]+)\"");
    Assert.True(value.Success, "The form did not render an antiforgery token.");
    return WebUtility.HtmlDecode(value.Groups[1].Value);
  }

  public static async Task<ClaimsPrincipal> AuthenticateAsync(IServiceProvider services, string cookie)
  {
    var request = new DefaultHttpContext { RequestServices = services };
    request.Request.Scheme = "https";
    request.Request.Host = new HostString("localhost");
    request.Request.Headers.Cookie = cookie;
    var result = await request.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    Assert.True(result.Succeeded, "The cookie did not authenticate an active session.");
    return Assert.IsAssignableFrom<ClaimsPrincipal>(result.Principal);
  }

  public static void SetCircuitPrincipal(IServiceProvider services, ClaimsPrincipal principal)
  {
    var provider = services.GetRequiredService<AuthenticationStateProvider>();
    var circuit = Assert.IsAssignableFrom<IHostEnvironmentAuthenticationStateProvider>(provider);
    circuit.SetAuthenticationState(Task.FromResult(new AuthenticationState(principal)));
  }
}
