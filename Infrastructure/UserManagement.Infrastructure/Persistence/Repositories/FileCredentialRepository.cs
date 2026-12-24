namespace UserManagement.Infrastructure.Persistence.Repositories;

internal sealed class FileCredentialRepository(IFileDbContext context, IFileAuditWriter audit,
  ICsvSerializer<CredentialRecord> credentialSerializer)
  : IFileCredentialRepository
{
  public async Task<UserCredential?> GetByUserIdAsync(Guid userId, CancellationToken ct)
  {
    if (userId == Guid.Empty)
    {
      return null;
    }

    var records = await context.ReadCredentialsAsync(ct);
    var matches = records.Where(record => record.UserId == userId).Take(2).ToArray();
    return matches.Length == 1 ? matches[0].ToCredential() : null;
  }

  public async Task<UserCredential?> GetByUsernameAsync(string username, CancellationToken ct)
  {
    if (string.IsNullOrWhiteSpace(username))
    {
      return null;
    }

    var records = await context.ReadCredentialsAsync(ct);
    var name = username.Trim();
    var matches = records.Where(record => StringComparer.OrdinalIgnoreCase.Equals(record.UserName, name))
      .Take(2).ToArray();
    if (matches.Length != 1 || matches[0].UserId == Guid.Empty ||
        records.Count(record => record.UserId == matches[0].UserId) != 1)
    {
      return null;
    }

    return matches[0].ToCredential();
  }

  public async Task UpdatePasswordHashAsync(Guid userId, string newPasswordHash, CancellationToken ct)
  {
    if (userId == Guid.Empty)
    {
      throw new ArgumentException("UserId must not be empty.", nameof(userId));
    }

    if (string.IsNullOrWhiteSpace(newPasswordHash))
    {
      throw new ArgumentException("New password hash must not be empty.", nameof(newPasswordHash));
    }

    var actor = audit.GetActor();
    var entry = await context.WithWriteLockAsync<UserAuditEntry?>(state =>
    {
      if (state.FindUniqueUser(userId) is not { } pair)
      {
        throw new InvalidOperationException("User credential and profile could not be matched.");
      }

      var updated = CsvRowFormat.NormalizeRecord(credentialSerializer,
        pair.Credential with { PasswordHash = newPasswordHash });
      if (pair.Credential == updated)
      {
        return Task.FromResult<UserAuditEntry?>(null);
      }
      state.Credentials[state.Credentials.IndexOf(pair.Credential)] = updated;
      var snapshot = UserRecordMappings.Snapshot(pair.Credential, pair.Profile);
      return Task.FromResult<UserAuditEntry?>(UserRecordMappings.CreateAuditEntry(userId, actor,
        ChangeType.ChangePassword, snapshot, snapshot, DateTime.UtcNow));
    }, ct);

    if (entry is not null)
    {
      await audit.WriteCommittedAsync([entry]);
    }
  }
}
