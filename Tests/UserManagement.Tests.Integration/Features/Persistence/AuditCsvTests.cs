using Microsoft.Extensions.Configuration;
using UserManagement.Application.Abstractions.Persistence;
using UserManagement.Domain.Entities;
using UserManagement.Domain.Enums;
using UserManagement.Infrastructure.DependencyInjection;
using UserManagement.Infrastructure.Persistence.Csv;

namespace UserManagement.Tests.Integration.Features.Persistence;

public sealed class AuditCsvTests : IDisposable
{
  private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("UserManagement-audit-");
  private string UsersPath => Path.Combine(directory.FullName, "users.csv");
  private string AuditPath => Path.Combine(directory.FullName, "audit.csv");

  [Fact]
  public void AuditCodesAndEncodedSnapshotsRoundTrip()
  {
    using var services = OpenStore();
    var serializer = services.GetRequiredService<ICsvSerializer<UserAuditRecord>>();
    var timestamp = DateTime.UtcNow;
    var records = Enum.GetValues<ChangeType>().Select(change => new UserAuditRecord(
      Guid.NewGuid(), Guid.NewGuid(), timestamp, "operator@example.test", change,
      change == ChangeType.Create ? string.Empty : "{\"City\":\"Pécs; Győr\"}",
      change == ChangeType.DeleteUser ? string.Empty : "{\"City\":\"Szeged\"}")).ToArray();

    var serialized = serializer.Serialize(records);
    Assert.Equal(records, serializer.Deserialize(serialized));
    Assert.Contains(";DeleteUser;", serialized, StringComparison.Ordinal);
    Assert.DoesNotContain("Pécs", serialized, StringComparison.Ordinal);

    var invalid = serializer.SerializeHeaderOnly() +
      $"{records[0].AuditId};{records[0].UserId};{timestamp:O};system;Create;private-marker!;\n";
    var error = Assert.Throws<FormatException>(() => serializer.Deserialize(invalid));
    Assert.DoesNotContain("private-marker", error.ToString());

    var invalidSnapshot = records[0] with { NewSnapshotJson = new string('\uD800', 1) };
    var encodingError = Assert.Throws<FormatException>(() => serializer.SerializeLine(invalidSnapshot));
    Assert.Equal("Invalid audit snapshot encoding.", encodingError.Message);
  }

  [Fact]
  public async Task EmptyAuditFileIsInitializedAndMaintenanceIsAudited()
  {
    await File.WriteAllBytesAsync(AuditPath, []);
    using var services = OpenStore();
    using var scope = services.CreateScope();
    var repository = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var credentials = scope.ServiceProvider.GetRequiredService<IFileCredentialRepository>();
    var serializer = services.GetRequiredService<ICsvSerializer<UserAuditRecord>>();
    var user = NewUser();
    Assert.Equal(user.Id, await repository.CreateAsync(user, CancellationToken.None));

    var originalProfile = await File.ReadAllBytesAsync(UsersPath);
    user.Profile.City = "  Szeged  ";
    Assert.True((await repository.UpdateAsync(user.Profile, user.Credential.UserName, null,
      CancellationToken.None)).IsSuccess);
    Assert.Equal(originalProfile, await File.ReadAllBytesAsync(UsersPath));
    user.Profile.City = "Szeged\n";
    await Assert.ThrowsAsync<FormatException>(() => repository.UpdateAsync(user.Profile, user.Credential.UserName,
      null, CancellationToken.None));
    Assert.Equal(originalProfile, await File.ReadAllBytesAsync(UsersPath));
    await credentials.UpdatePasswordHashAsync(user.Id, "replacement-synthetic-record", CancellationToken.None);
    user.Profile.City = "Debrecen";
    Assert.True((await repository.UpdateAsync(user.Profile, user.Credential.UserName, null,
      CancellationToken.None)).IsSuccess);
    Assert.True(await repository.DeleteByIdAsync(user.Id, CancellationToken.None));

    var records = serializer.Deserialize(await File.ReadAllTextAsync(AuditPath));
    Assert.Equal(new[] { ChangeType.Create, ChangeType.ChangePassword, ChangeType.UpdateProfile, ChangeType.DeleteUser },
      records.Select(record => record.ChangeType));
    Assert.All(records, record =>
    {
      Assert.Equal(user.Id, record.UserId);
      Assert.Equal("system", record.ChangedByUserName);
      Assert.DoesNotContain("synthetic-record", record.OldSnapshotJson + record.NewSnapshotJson);
      Assert.DoesNotContain("PasswordHash", record.OldSnapshotJson + record.NewSnapshotJson);
    });
  }

  [Fact]
  public async Task UnencodableAuditActorLeavesAnExistingAuditFileUnchanged()
  {
    using var services = OpenStore();
    var context = services.GetRequiredService<IFileDbContext>();
    var row = new UserAuditRecord(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow, "system",
      ChangeType.Create, string.Empty, "{}");
    await context.AppendAuditAsync([row], CancellationToken.None);
    var original = await File.ReadAllBytesAsync(AuditPath);
    var invalid = row with { ChangedByUserName = new string('\uD800', 1) };

    var error = await Assert.ThrowsAsync<FormatException>(() => context.AppendAuditAsync([invalid], CancellationToken.None));
    Assert.Equal("Audit data cannot be encoded with the configured encoding.", error.Message);
    Assert.Equal(original, await File.ReadAllBytesAsync(AuditPath));
  }

  [Fact]
  public async Task AuditFailureAfterCreationReportsTheCommittedPair()
  {
    using var services = OpenStore();
    using var scope = services.CreateScope();
    var repository = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    Directory.CreateDirectory(AuditPath);
    var user = NewUser();

    var error = await Assert.ThrowsAsync<UserAuditWriteException>(() => repository.CreateAsync(user, CancellationToken.None));
    Assert.Contains("User data was saved", error.Message);
    var state = await services.GetRequiredService<IFileDbContext>().ReadStateAsync(CancellationToken.None);
    Assert.Equal(user.Id, Assert.Single(state.Users).UserId);
    Assert.Equal(user.Id, Assert.Single(state.Credentials).UserId);
  }

  private ServiceProvider OpenStore()
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["FileDb:CredentialsPath"] = Path.Combine(directory.FullName, "credentials.csv"),
      ["FileDb:UsersPath"] = UsersPath,
      ["FileDb:UserAuditPath"] = AuditPath,
      ["FileDb:Delimiter"] = ";"
    }).Build();
    return new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
  }

  private static User NewUser()
  {
    var id = Guid.NewGuid();
    return new User
    {
      Id = id,
      Credential = new UserCredential { UserId = id, UserName = "audit-user", PasswordHash = "initial-synthetic-record" },
      Profile = new UserProfile
      {
        UserId = id,
        Email = "audit@example.test",
        FirstName = "Audit",
        LastName = "User",
        BirthDate = new DateOnly(1990, 1, 1),
        BirthPlace = "Budapest",
        City = "Szeged"
      }
    };
  }

  public void Dispose() => directory.Delete(recursive: true);
}
