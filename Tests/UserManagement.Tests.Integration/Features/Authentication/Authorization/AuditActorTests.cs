using MediatR;
using UserManagement.Application.Abstractions.Persistence;
using UserManagement.Application.Features.Users.Commands.Create;
using UserManagement.Infrastructure.Persistence.Csv;

namespace UserManagement.Tests.Integration.Features.Authentication.Authorization;

public sealed class AuditActorTests(UserAuthorizationFixture fixture) : IClassFixture<UserAuthorizationFixture>
{
  [Fact]
  public async Task ConcurrentOperationsRetainTheirOwnVerifiedAuditActor()
  {
    using var firstClient = fixture.CreateClient();
    using var secondClient = fixture.CreateClient();
    var firstCookie = await AuthSession.SignInAsTestUserAsync(firstClient);
    using var secondLogin = await new LoginClient(secondClient).SignInAsync(LoginRequests.AdminCredentials());
    Assert.Equal("/users", secondLogin.Headers.Location?.OriginalString);
    var secondCookie = AuthSession.ReadAuthCookie(secondLogin);

    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    // Authenticate each cookie in its own HTTP scope to avoid sharing the scoped cookie handler.
    ClaimsPrincipal secondPrincipal;
    await using (var secondAuthScope = fixture.Factory.Services.CreateAsyncScope())
    {
      secondPrincipal = await AuthSession.AuthenticateAsync(secondAuthScope.ServiceProvider, secondCookie);
    }

    var firstPrincipal = await AuthSession.AuthenticateAsync(services, firstCookie);
    var sender = services.GetRequiredService<ISender>();
    var first = NewUser("first-audited-user");
    var second = NewUser("second-audited-user");

    AuthSession.SetCircuitPrincipal(services, firstPrincipal);
    var firstWrite = sender.Send(first);
    AuthSession.SetCircuitPrincipal(services, secondPrincipal);
    var secondWrite = sender.Send(second);

    Assert.All(await Task.WhenAll(firstWrite, secondWrite), result => Assert.True(result.IsSuccess));
    Assert.Null(services.GetRequiredService<IUserAuditActor>().UserName);

    var options = services.GetRequiredService<IOptions<FileDbOptions>>().Value;
    var serializer = services.GetRequiredService<ICsvSerializer<UserAuditRecord>>();
    var records = serializer.Deserialize(await File.ReadAllTextAsync(options.UserAuditPath, options.Encoding));
    Assert.Equal(LoginRequests.Valid().UserName, Assert.Single(records, entry => entry.UserId == first.UserId).ChangedByUserName);
    Assert.Equal(LoginRequests.AdminCredentials().UserName,
      Assert.Single(records, entry => entry.UserId == second.UserId).ChangedByUserName);
  }

  private static CreateUserCommand NewUser(string name) => new(Guid.NewGuid(), name, $"{name}@example.test",
    "Synthetic-Audit-42!", "Audit", "User", new DateOnly(1990, 1, 1), "Budapest", "Szeged");
}
