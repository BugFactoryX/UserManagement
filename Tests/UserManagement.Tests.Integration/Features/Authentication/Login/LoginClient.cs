namespace UserManagement.Tests.Integration.Features.Authentication.Login;

internal sealed class LoginClient(HttpClient _client)
{
  public async Task<HttpResponseMessage> SignInAsync(LoginRequest loginRequest, string returnUrl = "/users")
  {
    var token = await AuthSession.ReadAntiforgeryTokenAsync(_client, "/login");
    using var content = MultipartContentFactory.BuildLoginMultipart(loginRequest.UserName, loginRequest.Password);
    content.Add(new StringContent(token), AuthSession.TokenField);

    return await _client.PostAsync($"/auth/signin?returnUrl={Uri.EscapeDataString(returnUrl)}", content);
  }
}
