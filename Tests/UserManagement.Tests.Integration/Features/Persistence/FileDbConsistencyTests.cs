using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using UserManagement.Application.Abstractions.Persistence;
using UserManagement.Application.Common;
using UserManagement.Application.Features.Users;
using UserManagement.Domain.Entities;
using UserManagement.Infrastructure.DependencyInjection;
using FileAuthentication = UserManagement.Application.Abstractions.Authentication.IAuthenticationService;

namespace UserManagement.Tests.Integration.Features.Persistence;

public sealed class FileDbConsistencyTests : IDisposable
{
  private readonly DirectoryInfo _data = Directory.CreateTempSubdirectory("UserManagement-Etap3-");
  private static CancellationToken Ct => CancellationToken.None;
  private string CredentialsPath => Path.Combine(_data.FullName, "credentials.csv");
  private string UsersPath => Path.Combine(_data.FullName, "users.csv");
  private string AuditPath => Path.Combine(_data.FullName, "user_audit.csv");
  private string MarkerPath => CredentialsPath + ".pair.pending";

  [Fact]
  public async Task CrudPersistsAndDeletesTheSameIdInBothFiles()
  {
    var user = NewUser("crud");
    using (var store = OpenStore())
    using (var scope = store.CreateScope())
    {
      var repository = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
      Assert.Equal(user.Id, await repository.CreateAsync(user, Ct));
      var saved = await repository.GetByIdAsync(user.Id, Ct);
      Assert.NotNull(saved);
      var version = saved.Profile.GetProfileVersion(saved.Credential.UserName);
      saved.Profile.City = "Debrecen";
      Assert.True((await repository.UpdateAsync(saved.Profile, "crud-updated", null, Ct, version)).IsSuccess);
    }

    using var restarted = OpenStore();
    using var restartedScope = restarted.CreateScope();
    var users = restartedScope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var context = restarted.GetRequiredService<IFileDbContext>();
    var state = await context.ReadStateAsync(Ct);
    Assert.Equal(user.Id, Assert.Single(state.Users).UserId);
    Assert.Equal(user.Id, Assert.Single(state.Credentials).UserId);
    Assert.Equal("Debrecen", (await users.GetByUsernameAsync("CRUD-UPDATED", Ct))?.Profile.City);

    Assert.True(await users.DeleteByIdAsync(user.Id, Ct));
    Assert.False(await users.DeleteByIdAsync(user.Id, Ct));
    Assert.Null(await users.GetByIdAsync(user.Id, Ct));
    var deleted = await context.ReadStateAsync(Ct);
    Assert.Empty(deleted.Users);
    Assert.Empty(deleted.Credentials);
    Assert.False(File.Exists(MarkerPath));
  }

  [Fact]
  public async Task AnActualStagingWriteFailureKeepsBothFilesAndAllowsRetry()
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    await users.CreateAsync(NewUser("existing"), Ct);
    var original = await ReadPairAsync();
    var next = NewUser("retry");

    var blocked = Directory.CreateDirectory(UsersPath + ".tmp");
    var error = await Record.ExceptionAsync(() => users.CreateAsync(next, Ct));
    Assert.True(error is IOException or UnauthorizedAccessException);
    await AssertPairAsync(original);
    Assert.False(File.Exists(MarkerPath));

    blocked.Delete();
    Assert.Equal(next.Id, await users.CreateAsync(next, Ct));
  }

  [WindowsTheory]
  [InlineData(false, "credentials file")]
  [InlineData(true, "profile file")]
  public async Task ARealReplacementFailureRestoresBothFiles(bool blockProfiles, string step)
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    await users.CreateAsync(NewUser("before"), Ct);
    var original = await ReadPairAsync();
    var next = NewUser("after");

    using (File.Open(blockProfiles ? UsersPath : CredentialsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
      var error = await Assert.ThrowsAsync<IOException>(() => users.CreateAsync(next, Ct));
      Assert.Contains(step, error.Message);
      Assert.Contains("previous user data was restored", error.Message);
      await AssertPairAsync(original);
      Assert.False(File.Exists(MarkerPath));
      Assert.Null(await users.GetByIdAsync(next.Id, Ct));
    }

    Assert.Equal(next.Id, await users.CreateAsync(next, Ct));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RestartRollsBackInterruptedReplacementBeforeSeeding(bool bothFilesReplaced)
  {
    using (var store = OpenStore())
    using (var scope = store.CreateScope())
    {
      var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
      await users.CreateAsync(NewUser("before"), Ct);
    }

    var original = await ReadPairAsync();
    await WriteMarkerAsync(original.Credentials, original.Users);
    await File.WriteAllTextAsync(CredentialsPath, "Interrupted credentials replacement.", Ct);
    if (bothFilesReplaced)
      await File.WriteAllTextAsync(UsersPath, "Interrupted profile replacement.", Ct);
    await File.WriteAllBytesAsync(CredentialsPath + ".tmp", original.Credentials, Ct);
    await File.WriteAllTextAsync(UsersPath + ".tmp", "Unpublished data.", Ct);

    using var restarted = OpenStore();
    await restarted.GetServices<IHostedService>().Single().StartAsync(Ct);
    await AssertPairAsync(original);
    var state = await restarted.GetRequiredService<IFileDbContext>().ReadStateAsync(Ct);
    Assert.Equal("before", Assert.Single(state.Credentials).UserName);
    Assert.Single(state.Users);
    Assert.False(File.Exists(MarkerPath));
    Assert.False(File.Exists(CredentialsPath + ".tmp"));
    Assert.False(File.Exists(UsersPath + ".tmp"));
  }

  [Fact]
  public async Task InterruptedFirstWriteRestoresAbsentFiles()
  {
    await WriteMarkerAsync(null, null);
    await File.WriteAllTextAsync(CredentialsPath, "Interrupted initial replacement.", Ct);
    using var store = OpenStore();
    var context = store.GetRequiredService<IFileDbContext>();

    var empty = await context.ReadStateAsync(Ct);
    Assert.Empty(empty.Users);
    Assert.Empty(empty.Credentials);
    Assert.False(File.Exists(CredentialsPath));
    Assert.False(File.Exists(UsersPath));
    Assert.False(File.Exists(MarkerPath));

    await store.GetServices<IHostedService>().Single().StartAsync(Ct);
    var seeded = await context.ReadStateAsync(Ct);
    Assert.NotEmpty(seeded.Users);
    Assert.Equal(seeded.Users.Select(x => x.UserId).Order(), seeded.Credentials.Select(x => x.UserId).Order());
  }

  [WindowsFact]
  public async Task BlockedRecoveryKeepsItsMarkerAndCanRetry()
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var context = store.GetRequiredService<IFileDbContext>();
    await users.CreateAsync(NewUser("before"), Ct);
    var original = await ReadPairAsync();
    await WriteMarkerAsync(original.Credentials, original.Users);
    await File.WriteAllTextAsync(CredentialsPath, "Interrupted credentials replacement.", Ct);
    await File.WriteAllTextAsync(UsersPath, "Interrupted profile replacement.", Ct);

    using (File.Open(UsersPath, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
      var error = await Assert.ThrowsAsync<IOException>(() => context.ReadStateAsync(Ct));
      Assert.Contains("recovery is pending", error.Message);
      Assert.True(File.Exists(MarkerPath));
      var credentials = await File.ReadAllBytesAsync(CredentialsPath, Ct);
      Assert.True(original.Credentials.SequenceEqual(credentials));
      await Assert.ThrowsAsync<IOException>(() => users.CreateAsync(NewUser("blocked"), Ct));
    }

    Assert.Single((await context.ReadStateAsync(Ct)).Users);
    await AssertPairAsync(original);
    Assert.False(File.Exists(MarkerPath));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task InvalidOrMismatchedRecoveryMarkerFailsClosed(bool mismatchedPaths)
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    await scope.ServiceProvider.GetRequiredService<IFileUserRepository>().CreateAsync(NewUser("before"), Ct);
    var original = await ReadPairAsync();

    if (mismatchedPaths)
      await WriteMarkerAsync(null, null, UsersPath + ".different");
    else
      await File.WriteAllTextAsync(MarkerPath, "{", Ct);

    var context = store.GetRequiredService<IFileDbContext>();
    var error = await Assert.ThrowsAsync<IOException>(() => context.ReadCredentialsAsync(Ct));
    Assert.Contains("recovery marker", error.Message);
    await AssertPairAsync(original);
    Assert.True(File.Exists(MarkerPath));
  }

  [Fact]
  public async Task AReaderWaitingForAnUpdateSeesTheCommittedPair()
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var repository = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var context = store.GetRequiredService<IFileDbContext>();
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var user = NewUser("before");
    await repository.CreateAsync(user, Ct);

    var write = context.WithWriteLockAsync(async state =>
    {
      state.Users[0] = state.Users[0] with { City = "New city" };
      state.Credentials[0] = state.Credentials[0] with { UserName = "after" };
      entered.SetResult();
      await release.Task;
      return true;
    }, Ct);

    await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
    var read = repository.GetByIdAsync(user.Id, Ct);
    try
    {
      Assert.False(read.IsCompleted);
    }
    finally
    {
      release.SetResult();
    }

    await write;
    var saved = await read;
    Assert.NotNull(saved);
    Assert.Equal("after", saved.Credential.UserName);
    Assert.Equal("New city", saved.Profile.City);
  }

  [Fact]
  public async Task ConcurrentCreatesAndUpdatesDoNotDropOtherRecords()
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var repository = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var existing = Enumerable.Range(0, 4).Select(number => NewUser($"update-{number}")).ToArray();
    var newUsers = Enumerable.Range(0, 4).Select(number => NewUser($"create-{number}")).ToArray();
    foreach (var user in existing)
      await repository.CreateAsync(user, Ct);

    var updates = existing.Select(user =>
    {
      var version = user.Profile.GetProfileVersion(user.Credential.UserName);
      user.Profile.City = "Updated";
      return repository.UpdateAsync(user.Profile, user.Credential.UserName, null, Ct, version);
    }).ToArray();
    var creates = newUsers.Select(user => repository.CreateAsync(user, Ct)).ToArray();
    await Task.WhenAll(updates.Cast<Task>().Concat(creates));

    Assert.All(await Task.WhenAll(updates), result => Assert.True(result.IsSuccess));
    var saved = await repository.GetAllAsync(Ct);
    Assert.Equal(existing.Concat(newUsers).Select(user => user.Id).Order(), saved.Select(user => user.Id).Order());
    Assert.All(saved.Where(user => user.Credential.UserName.StartsWith("update-", StringComparison.Ordinal)),
      user => Assert.Equal("Updated", user.Profile.City));
  }

  [Fact]
  public async Task ConcurrentProfileAndPasswordUpdatesPreserveBothChanges()
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var services = scope.ServiceProvider;
    var users = services.GetRequiredService<IFileUserRepository>();
    var credentials = services.GetRequiredService<IFileCredentialRepository>();
    var hasher = services.GetRequiredService<IPasswordHasher>();
    var authentication = services.GetRequiredService<FileAuthentication>();
    const string originalPassword = "Synthetic-Old-31!";
    const string newPassword = "Synthetic-New-42!";
    var user = NewUser("concurrent");
    user.Credential.PasswordHash = hasher.Hash(originalPassword);
    await users.CreateAsync(user, Ct);
    var version = user.Profile.GetProfileVersion(user.Credential.UserName);
    user.Profile.City = "Updated";
    var newPasswordHash = hasher.Hash(newPassword);

    var changePassword = credentials.UpdatePasswordHashAsync(user.Id, newPasswordHash, Ct);
    var changeProfile = users.UpdateAsync(user.Profile, user.Credential.UserName, null, Ct, version);
    await Task.WhenAll(changePassword, changeProfile);

    Assert.True((await changeProfile).IsSuccess);
    Assert.Null(await authentication.LoginAsync(user.Credential.UserName, originalPassword, Ct));
    var saved = await authentication.LoginAsync(user.Credential.UserName, newPassword, Ct);
    Assert.NotNull(saved);
    Assert.Equal("Updated", saved.Profile.City);
  }

  [Fact]
  public async Task AStaleEditCannotOverwriteAConcurrentProfileUpdate()
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var repository = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var user = NewUser("conflict");
    await repository.CreateAsync(user, Ct);
    var stale = await repository.GetByIdAsync(user.Id, Ct);
    Assert.NotNull(stale);
    var version = stale.ToDetailsResponse().ProfileVersion;
    user.Profile.City = "First edit";
    Assert.True((await repository.UpdateAsync(user.Profile, user.Credential.UserName, null, Ct, version)).IsSuccess);

    stale.Profile.City = "Stale edit";
    var rejected = await repository.UpdateAsync(stale.Profile, stale.Credential.UserName, "synthetic-other-hash", Ct, version);
    Assert.Equal(ErrorType.Conflict, rejected.Error?.Type);
    var saved = await repository.GetByIdAsync(user.Id, Ct);
    Assert.NotNull(saved);
    Assert.Equal("First edit", saved.Profile.City);
    Assert.True(user.Credential.PasswordHash == saved.Credential.PasswordHash);

    Assert.True(await repository.DeleteByIdAsync(user.Id, Ct));
    var deleted = await repository.UpdateAsync(stale.Profile, stale.Credential.UserName, null, Ct, version);
    Assert.Equal(ErrorType.NotFound, deleted.Error?.Type);
  }

  [Theory]
  [InlineData(";")]
  [InlineData("|")]
  [InlineData("||")]
  public async Task LegacyRowsRoundTripWithTheConfiguredDelimiterAndInvariantDate(string delimiter)
  {
    var user = NewUser("legacy");
    var id = user.Id;
    var encoding = Encoding.Unicode;
    await File.WriteAllTextAsync(CredentialsPath, string.Join(delimiter, "UserId", "UserName", "PasswordHash") +
      "\r\n" + string.Join(delimiter, id, user.Credential.UserName, user.Credential.PasswordHash) + "\r\n", encoding, Ct);
    var header = string.Join(delimiter, "UserId", "Email", "LastName", "FirstName", "BirthDate", "BirthPlace", "City");
    await File.WriteAllTextAsync(UsersPath, header + "\r\n" +
      string.Join(delimiter, id, user.Profile.Email, "Teszt", "Árvíz", "1990-12-30", "Pécs", "Pécs") + "\n", encoding, Ct);

    using var store = OpenStore(delimiter, encoding);
    using var scope = store.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var originalCulture = CultureInfo.CurrentCulture;
    try
    {
      CultureInfo.CurrentCulture = new CultureInfo("th-TH");
      var saved = await users.GetByIdAsync(id, Ct);
      Assert.NotNull(saved);
      Assert.Equal("Árvíz", saved.Profile.FirstName);
      saved.Profile.City = "\"Szeged\"";
      Assert.True((await users.UpdateAsync(saved.Profile, saved.Credential.UserName, null, Ct)).IsSuccess);
      var reread = await users.GetByIdAsync(id, Ct);
      Assert.NotNull(reread);
      Assert.Equal(new DateOnly(1990, 12, 30), reread.Profile.BirthDate);
      Assert.Equal("\"Szeged\"", reread.Profile.City);
      Assert.StartsWith(header, await File.ReadAllTextAsync(UsersPath, encoding, Ct));
      Assert.EndsWith("NewSnapshotJson", (await File.ReadAllLinesAsync(AuditPath, encoding, Ct))[0]);
    }
    finally
    {
      CultureInfo.CurrentCulture = originalCulture;
    }
  }

  [Theory]
  [InlineData("City;with delimiter")]
  [InlineData("City\nwith line break")]
  [InlineData("City\n")]
  public async Task UnrepresentableFieldDoesNotChangeEitherFile(string city)
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    await users.CreateAsync(NewUser("existing"), Ct);
    var original = await ReadPairAsync();
    var invalid = NewUser("bad-field");
    invalid.Profile.City = city;

    var error = await Assert.ThrowsAsync<FormatException>(() => users.CreateAsync(invalid, Ct));
    Assert.DoesNotContain(city, error.Message);
    await AssertPairAsync(original);
    Assert.False(File.Exists(MarkerPath));
  }

  [Fact]
  public async Task MultiCharacterDelimiterOverlapDoesNotChangeEitherFile()
  {
    using var store = OpenStore("||");
    using var scope = store.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    await users.CreateAsync(NewUser("existing"), Ct);
    var original = await ReadPairAsync();
    var invalid = NewUser("overlap");
    invalid.Profile.BirthPlace = "Budapest|";

    var error = await Assert.ThrowsAsync<FormatException>(() => users.CreateAsync(invalid, Ct));
    Assert.Contains("overlaps", error.Message);
    await AssertPairAsync(original);
    Assert.False(File.Exists(MarkerPath));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task CorruptUtf8IsRejectedWithoutRewritingEitherFile(bool withByteOrderMark)
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    await users.CreateAsync(NewUser("existing"), Ct);
    var profile = await File.ReadAllBytesAsync(UsersPath, Ct);
    var preamble = withByteOrderMark ? Encoding.UTF8.GetPreamble() : Array.Empty<byte>();
    var city = Encoding.UTF8.GetBytes("Pécs");
    var cityPosition = profile.AsSpan().LastIndexOf(city);
    Assert.True(cityPosition >= 0);
    byte[] invalid = [.. preamble, .. profile.AsSpan(0, cityPosition), 0xC3, 0x28,
      .. profile.AsSpan(cityPosition + city.Length)];
    await File.WriteAllBytesAsync(UsersPath, invalid, Ct);
    var original = await ReadPairAsync();

    var error = await Assert.ThrowsAsync<FormatException>(() => users.CreateAsync(NewUser("blocked"), Ct));
    Assert.Equal("Invalid FileDb text encoding.", error.Message);
    await AssertPairAsync(original);
    Assert.False(File.Exists(MarkerPath));
  }

  [Fact]
  public async Task MalformedLegacyProfileFailsWithoutBeingRewritten()
  {
    await File.WriteAllTextAsync(UsersPath, "11111111-2222-3333-4444-555555555555;a@synthetic.invalid;One;Two;1990-12-30;Pécs\n", Ct);
    var original = await File.ReadAllBytesAsync(UsersPath, Ct);
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();

    var error = await Assert.ThrowsAsync<FormatException>(() => users.CreateAsync(NewUser("blocked"), Ct));
    Assert.Equal("Invalid user profile row.", error.Message);
    var unchanged = await File.ReadAllBytesAsync(UsersPath, Ct);
    Assert.True(original.SequenceEqual(unchanged));
    Assert.False(File.Exists(CredentialsPath));
    Assert.False(File.Exists(MarkerPath));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AuditWriteFailureReportsTheAlreadyCommittedUpdate(bool incompleteAuditRow)
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    var user = NewUser("audit-before");
    await users.CreateAsync(user, Ct);
    const string partialAudit = "AuditId;UserId;ChangedAtUtc;ChangedByUserName;ChangeType;OldSnapshotJson;NewSnapshotJson\nIncomplete";
    if (incompleteAuditRow)
      await File.WriteAllTextAsync(AuditPath, partialAudit, Ct);
    else
    {
      File.Delete(AuditPath);
      Directory.CreateDirectory(AuditPath);
    }
    user.Profile.City = "Updated";

    var error = await Assert.ThrowsAsync<UserAuditWriteException>(() => users.UpdateAsync(user.Profile, "audit-after", null, Ct));
    Assert.Contains("User data was saved", error.Message);
    Assert.Equal("Updated", (await users.GetByUsernameAsync("audit-after", Ct))?.Profile.City);
    Assert.False(File.Exists(MarkerPath));
    if (incompleteAuditRow)
      Assert.Equal(partialAudit, await File.ReadAllTextAsync(AuditPath, Ct));
  }

  [Fact]
  public async Task CancellationBeforePublicationDoesNotSaveAndReleasesTheGate()
  {
    using var store = OpenStore();
    using var scope = store.CreateScope();
    using var cancellation = new CancellationTokenSource();
    var context = store.GetRequiredService<IFileDbContext>();
    var users = scope.ServiceProvider.GetRequiredService<IFileUserRepository>();
    await users.CreateAsync(NewUser("existing"), Ct);
    var original = await ReadPairAsync();

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.WithWriteLockAsync(state =>
    {
      state.Users.Clear();
      state.Credentials.Clear();
      cancellation.Cancel();
      return Task.FromResult(true);
    }, cancellation.Token));

    await AssertPairAsync(original);
    Assert.False(File.Exists(MarkerPath));
    Assert.Single(await users.GetAllAsync(Ct));
  }

  [Fact]
  public async Task StartUpDoesNotOverwriteAnExistingIncompletePair()
  {
    var user = NewUser("legacy-orphan");
    await File.WriteAllTextAsync(CredentialsPath,
      $"UserId;UserName;PasswordHash\n{user.Id};{user.Credential.UserName};{user.Credential.PasswordHash}\n", Ct);
    var original = await File.ReadAllBytesAsync(CredentialsPath, Ct);
    using var store = OpenStore();

    await store.GetServices<IHostedService>().Single().StartAsync(Ct);

    var unchanged = await File.ReadAllBytesAsync(CredentialsPath, Ct);
    Assert.True(original.SequenceEqual(unchanged));
    Assert.False(File.Exists(UsersPath));
  }

  [Fact]
  public void ConfigurationRejectsCollisionsWithDataAndRecoveryPaths()
  {
    var relativeAlias = Path.Combine(_data.FullName, "unused", "..", "credentials.csv");
    using var sameFile = OpenStore(auditPath: relativeAlias);
    using var recoveryPath = OpenStore(auditPath: MarkerPath);
    Assert.Throws<OptionsValidationException>(() => sameFile.GetRequiredService<IOptions<FileDbOptions>>().Value);
    Assert.Throws<OptionsValidationException>(() => recoveryPath.GetRequiredService<IOptions<FileDbOptions>>().Value);
    Assert.Empty(_data.EnumerateFileSystemInfos());
  }

  public void Dispose()
  {
    foreach (var file in _data.EnumerateFiles())
      file.Delete();
    foreach (var directory in _data.EnumerateDirectories())
      directory.Delete();
    _data.Delete();
  }

  private ServiceProvider OpenStore(string delimiter = ";", Encoding? encoding = null, string? auditPath = null)
  {
    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["FileDb:CredentialsPath"] = CredentialsPath,
      ["FileDb:UsersPath"] = UsersPath,
      ["FileDb:UserAuditPath"] = auditPath ?? AuditPath,
      ["FileDb:Delimiter"] = delimiter
    }).Build();
    var services = new ServiceCollection().AddInfrastructure(config, seedDemoUsers: true);
    if (encoding is not null)
      services.PostConfigure<FileDbOptions>(options => options.Encoding = encoding);
    return services.BuildServiceProvider();
  }

  private async Task<(byte[] Credentials, byte[] Users)> ReadPairAsync()
    => (await File.ReadAllBytesAsync(CredentialsPath, Ct), await File.ReadAllBytesAsync(UsersPath, Ct));

  private async Task AssertPairAsync((byte[] Credentials, byte[] Users) expected)
  {
    var actual = await ReadPairAsync();
    Assert.True(expected.Credentials.SequenceEqual(actual.Credentials), "Credentials file changed.");
    Assert.True(expected.Users.SequenceEqual(actual.Users), "Profile file changed.");
  }

  private Task WriteMarkerAsync(byte[]? credentials, byte[]? users, string? usersPath = null)
    => File.WriteAllBytesAsync(MarkerPath, JsonSerializer.SerializeToUtf8Bytes(new
    {
      CredentialsPath,
      UsersPath = usersPath ?? UsersPath,
      Credentials = credentials,
      Users = users
    }), Ct);

  private static User NewUser(string name)
  {
    var id = Guid.NewGuid();
    return new User
    {
      Id = id,
      Credential = new UserCredential { UserId = id, UserName = name, PasswordHash = "synthetic-credential-record" },
      Profile = new UserProfile
      {
        UserId = id,
        Email = name + "@synthetic.invalid",
        FirstName = "Teszt",
        LastName = "Felhasználó",
        BirthDate = new DateOnly(1990, 12, 30),
        BirthPlace = "Pécs",
        City = "Pécs"
      }
    };
  }

  private sealed class WindowsTheoryAttribute : TheoryAttribute
  {
    public WindowsTheoryAttribute()
    {
      if (!OperatingSystem.IsWindows())
        Skip = "The test uses Windows file-sharing locks to fail an actual replacement.";
    }
  }

  private sealed class WindowsFactAttribute : FactAttribute
  {
    public WindowsFactAttribute()
    {
      if (!OperatingSystem.IsWindows())
        Skip = "The test uses Windows file-sharing locks to fail an actual replacement.";
    }
  }
}
