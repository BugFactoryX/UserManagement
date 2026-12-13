namespace UserManager.Tests.Integration.Features.Users.CreateUser;

using MediatR;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using UserManagement.Web.Mapper;
using UserManagement.Web.Models;

[Collection(ApiCollection.Name)]
public class CreateUserTests(UserAuthorizationFixture fixture)
{
  [Fact]
  public async Task CreateUser_WithValidRequest_ReturnsSuccess()
  {
    using var client = fixture.CreateClient();
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    using var page = await client.GetAsync("/users/new");
    Assert.Equal(HttpStatusCode.OK, page.StatusCode);
    Assert.True((await page.Content.ReadAsStringAsync()).Contains("New user", StringComparison.Ordinal),
      "The protected creation page did not render.");

    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    var authenticationRequest = new DefaultHttpContext { RequestServices = services };
    authenticationRequest.Request.Scheme = "https";
    authenticationRequest.Request.Host = new HostString("localhost");
    authenticationRequest.Request.Headers.Cookie = cookie;
    var authentication = await authenticationRequest.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    Assert.True(authentication.Succeeded, "The cookie did not authenticate the test user's session.");
    var provider = services.GetRequiredService<AuthenticationStateProvider>();
    var circuit = Assert.IsAssignableFrom<IHostEnvironmentAuthenticationStateProvider>(provider);
    circuit.SetAuthenticationState(Task.FromResult(new AuthenticationState(authentication.Principal!)));

    var request = CreateUserRequests.Valid();
    var model = new UserViewModel
    {
      UserName = request.UserName,
      Email = request.Email,
      Password = request.Password,
      FirstName = request.FirstName,
      LastName = request.LastName,
      BirthPlace = request.BirthPlace,
      City = request.City
    };
    var sender = services.GetRequiredService<ISender>();
    var result = await sender.Send(model.ToAddUserCommand(request.BirthDate));
    Assert.True(result.IsSuccess);
    Assert.NotNull(result.Value);
    var id = result.Value.guid;
    Assert.NotEqual(Guid.Empty, id);

    var state = await services.GetRequiredService<IFileDbContext>().ReadStateAsync(CancellationToken.None);
    var profile = Assert.Single(state.Users, row => row.UserId == id);
    var credential = Assert.Single(state.Credentials, row => row.UserId == id);
    Assert.Equal(request.Email, profile.Email);
    Assert.Equal(request.BirthDate, profile.BirthDate);
    Assert.Equal(request.City, profile.City);
    Assert.Equal(request.UserName, credential.UserName);

    using var newUser = fixture.CreateClient();
    using var signIn = await new LoginApi(newUser).SingInAsync(new LoginRequest(request.UserName, request.Password));
    Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
    Assert.Equal("/users", signIn.Headers.Location?.OriginalString);
    using var protectedPage = await newUser.GetAsync("/users/new");
    Assert.Equal(HttpStatusCode.OK, protectedPage.StatusCode);
  }

  [Fact]
  public async Task RazorPost_WithoutAntiforgeryToken_IsRejectedWithoutCreatingRecords()
  {
    using var client = fixture.CreateClient();
    await AuthSession.SignInAsTestUserAsync(client);
    var database = fixture.Factory.Services.GetRequiredService<IFileDbContext>();
    var before = await database.ReadStateAsync(CancellationToken.None);

    using var response = await new CreateUserApi(client).PostWithoutAntiforgeryAsync(CreateUserRequests.Valid());

    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    var after = await database.ReadStateAsync(CancellationToken.None);
    Assert.True(before.Users.SequenceEqual(after.Users), "The profiles file changed.");
    Assert.True(before.Credentials.SequenceEqual(after.Credentials), "The credentials file changed.");
  }
}
