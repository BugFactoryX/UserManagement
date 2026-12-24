namespace UserManagement.Tests.Integration.Features.Users.Create;

internal sealed class CreateUserClient(HttpClient client)
{
  public async Task<HttpResponseMessage> PostWithoutAntiforgeryAsync(CreateUserRequest request)
  {
    using var content = MultipartContentFactory.BuildCreateUserMultipart(request);
    return await client.PostAsync("/users/new", content);
  }
}
