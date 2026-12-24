using MediatR;
using UserManagement.Application.Common;
using UserManagement.Application.Features.Users.Commands.Create;
using UserManagement.Application.Features.Users.Commands.Update;
using UserManagement.Application.Features.Users.Queries.ExportUsersXml;
using UserManagement.Application.Features.Users.Queries.GetById;

namespace UserManagement.Tests.Integration.Features.Users;

public sealed class UserValidationTests : IAsyncLifetime
{
  private readonly UserAuthorizationFixture fixture = new();
  private const string Password = "Synthetic-Validation-42!";

  public Task InitializeAsync() => fixture.InitializeAsync();
  public Task DisposeAsync() => fixture.DisposeAsync();

  [Fact]
  public async Task CreateAndUpdateEnforceTheSameRulesForNewValues()
  {
    using var client = fixture.CreateClient();
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureSenderAsync(client, scope.ServiceProvider);
    var user = NewUser("valid.user@example.test");
    var tooOld = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-121));

    AssertInvalid(await sender.Send(user with { UserName = " a " }), nameof(user.UserName));
    AssertInvalid(await sender.Send(user with { Password = "lowercase-only" }), nameof(user.Password));
    AssertInvalid(await sender.Send(user with { BirthDate = tooOld }), nameof(user.BirthDate));
    AssertInvalid(await sender.Send(user with { City = "City\u0001" }), nameof(user.City));

    Assert.True((await sender.Send(user)).IsSuccess);
    var update = BuildUpdate(user);
    AssertInvalid(await sender.Send(update with { UserName = " a " }), nameof(update.UserName));
    AssertInvalid(await sender.Send(update with { Password = "lowercase-only" }), nameof(update.Password));
    AssertInvalid(await sender.Send(update with { Password = "   " }), nameof(update.Password));
    AssertInvalid(await sender.Send(update with { BirthDate = tooOld }), nameof(update.BirthDate));
    AssertInvalid(await sender.Send(update with { City = "City\u0001" }), nameof(update.City));

    var unchanged = (await sender.Send(new GetUserByIdQuery(user.UserId))).Value!;
    Assert.Equal(user.UserName, unchanged.UserName);
    Assert.Equal(user.BirthDate, unchanged.BirthDate);
    Assert.Equal(user.City, unchanged.City);
    using var loginClient = fixture.CreateClient();
    using var login = await new LoginClient(loginClient).SignInAsync(new LoginRequest("VALID.USER@EXAMPLE.TEST", Password));
    Assert.Equal("/users", login.Headers.Location?.OriginalString);
  }

  [Fact]
  public async Task CreateAndUpdateAcceptInclusiveLimitsAndRejectValuesOutsideThem()
  {
    using var client = fixture.CreateClient();
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureSenderAsync(client, scope.ServiceProvider);
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var user = NewUser("a.1") with { Password = "Abcdefg1", BirthDate = today.AddYears(-120) };

    AssertInvalid(await sender.Send(user with { UserName = "ab" }), nameof(user.UserName));
    AssertInvalid(await sender.Send(user with { Password = "Abcdef1" }), nameof(user.Password));
    AssertInvalid(await sender.Send(user with { BirthDate = user.BirthDate.AddDays(-1) }), nameof(user.BirthDate));
    Assert.True((await sender.Send(user)).IsSuccess);

    var update = BuildUpdate(user) with
    {
      UserName = new string('a', 50),
      Password = "A1" + new string('b', 126),
      BirthDate = today
    };
    AssertInvalid(await sender.Send(update with { UserName = update.UserName + "a" }), nameof(update.UserName));
    AssertInvalid(await sender.Send(update with { Password = update.Password + "a" }), nameof(update.Password));
    AssertInvalid(await sender.Send(update with { BirthDate = today.AddDays(1) }), nameof(update.BirthDate));
    Assert.True((await sender.Send(update)).IsSuccess);
  }

  [Fact]
  public async Task UnchangedLegacyNameAndBirthDateRemainEditableAndCanBeCorrected()
  {
    using var client = fixture.CreateClient();
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureSenderAsync(client, scope.ServiceProvider);
    var user = NewUser("legacy-source");
    Assert.True((await sender.Send(user)).IsSuccess);

    const string legacyName = "legacy name";
    var legacyBirthDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-121));
    var context = scope.ServiceProvider.GetRequiredService<IFileDbContext>();
    await context.WithWriteLockAsync(state =>
    {
      var credential = state.Credentials.Single(row => row.UserId == user.UserId);
      var profile = state.Users.Single(row => row.UserId == user.UserId);
      state.Credentials[state.Credentials.IndexOf(credential)] = credential with { UserName = legacyName };
      state.Users[state.Users.IndexOf(profile)] = profile with { BirthDate = legacyBirthDate };
      return Task.FromResult(true);
    }, CancellationToken.None);

    var loaded = (await sender.Send(new GetUserByIdQuery(user.UserId))).Value!;
    var update = BuildUpdate(user) with
    {
      UserName = legacyName,
      BirthDate = legacyBirthDate,
      City = "Debrecen",
      ExpectedProfileVersion = loaded.ProfileVersion
    };

    var saved = await sender.Send(update);
    Assert.True(saved.IsSuccess);
    var current = update with { ExpectedProfileVersion = saved.Value!.ProfileVersion };
    AssertInvalid(await sender.Send(current with { UserName = "different legacy name" }), nameof(current.UserName));
    AssertInvalid(await sender.Send(current with { BirthDate = legacyBirthDate.AddYears(-1) }), nameof(current.BirthDate));

    using var legacyClient = fixture.CreateClient();
    using var legacyLogin = await new LoginClient(legacyClient).SignInAsync(new LoginRequest(legacyName, Password));
    Assert.Equal("/users", legacyLogin.Headers.Location?.OriginalString);

    var corrected = await sender.Send(current with { UserName = "legacy.new@example.test", BirthDate = user.BirthDate });
    Assert.True(corrected.IsSuccess);
    var profile = (await sender.Send(new GetUserByIdQuery(user.UserId))).Value!;
    Assert.Equal("legacy.new@example.test", profile.UserName);
    Assert.Equal(user.BirthDate, profile.BirthDate);
    Assert.Equal("Debrecen", profile.City);
  }

  [Fact]
  public async Task ExportRejectsEmptyRowsAndPreservesXmlSpecialCharacters()
  {
    using var client = fixture.CreateClient();
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureSenderAsync(client, scope.ServiceProvider);

    var empty = await sender.Send(new ExportUsersXmlQuery([]));
    Assert.Equal(ErrorType.BadRequest, empty.Error?.Type);
    Assert.Null(empty.Value);

    var row = new UserExportRow(Guid.NewGuid(), "xml-user", "xml@example.test", new DateOnly(1990, 1, 1),
      "Pécs", "A & B <C>", "Dóra O'Neil");
    var result = await sender.Send(new ExportUsersXmlQuery([row]));
    Assert.True(result.IsSuccess);
    var file = Assert.IsType<ExportFileResult>(result.Value);
    Assert.Equal("application/xml", file.ContentType);
    using var stream = new MemoryStream(file.Content);
    var document = System.Xml.Linq.XDocument.Load(stream);
    Assert.Equal("Users", document.Root!.Name.LocalName);
    var user = Assert.Single(document.Root.Elements("User"));
    Assert.Equal(row.UserId, (Guid)user.Element("UserId")!);
    Assert.Equal(row.City, user.Element("City")!.Value);
    Assert.Equal(row.FullName, user.Element("FullName")!.Value);
  }

  [Fact]
  public async Task ExportWithAnUnrepresentableLegacyValueReturnsAControlledError()
  {
    using var client = fixture.CreateClient();
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var sender = await CaptureSenderAsync(client, scope.ServiceProvider);
    var row = new UserExportRow(Guid.NewGuid(), "legacy", "legacy@example.test", new DateOnly(1990, 1, 1),
      "Budapest", "Invalid\u0001city", "Legacy User");

    var rejected = await sender.Send(new ExportUsersXmlQuery([row]));
    Assert.False(rejected.IsSuccess);
    Assert.Equal(ErrorType.BadRequest, rejected.Error?.Type);
    Assert.DoesNotContain("Invalid", rejected.Error!.Message);

    var accepted = await sender.Send(new ExportUsersXmlQuery([row with { City = "Pécs" }]));
    Assert.True(accepted.IsSuccess);
    var document = System.Xml.Linq.XDocument.Parse(Encoding.UTF8.GetString(accepted.Value!.Content));
    Assert.Equal("Pécs", document.Root!.Element("User")!.Element("City")!.Value);
  }

  private static async Task<ISender> CaptureSenderAsync(HttpClient client, IServiceProvider services)
  {
    var cookie = await AuthSession.SignInAsTestUserAsync(client);
    AuthSession.SetCircuitPrincipal(services, await AuthSession.AuthenticateAsync(services, cookie));
    return services.GetRequiredService<ISender>();
  }

  private static CreateUserCommand NewUser(string userName) => new(Guid.NewGuid(), userName,
    "validation@example.test", Password, "Validation", "User", new DateOnly(1990, 1, 1), "Budapest", "Szeged");

  private static UpdateUserCommand BuildUpdate(CreateUserCommand user) => new(user.UserId, user.UserName, user.Email,
    string.Empty, user.FirstName, user.LastName, user.BirthDate, user.BirthPlace, user.City, $"{user.FirstName} {user.LastName}");

  private static void AssertInvalid<T>(Result<T> result, string field)
  {
    Assert.False(result.IsSuccess);
    Assert.Equal(ErrorType.Validation, result.Error?.Type);
    Assert.Contains(field, result.Error!.ValidationErrors!.Keys);
  }
}
