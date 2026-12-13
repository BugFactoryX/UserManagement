namespace UserManager.Tests.Integration.Features.Users.CreateUser;

internal sealed class CreateUserApi(HttpClient client)
{
  public async Task<HttpResponseMessage> PostWithoutAntiforgeryAsync(CreateUserRequest request)
  {
    using var content = MultipartContentFactory.BuildCreateUserMultipart(request);
    return await client.PostAsync("/users/new", content);
  }
}
