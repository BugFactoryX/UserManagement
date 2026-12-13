namespace UserManagement.Infrastructure.Persistence.Repositories;

using UserManagement.Application.Common;
using UserManagement.Application.Mapping;

internal class FileUserRepository(IFileDbContext _context, IFileAuditWriter _audit) : IFileUserRepository
{
  public async Task<IReadOnlyList<User>> GetAllAsync(CancellationToken ct)
  {
    var state = await _context.ReadStateAsync(ct);
    var profileById = state.Users.ToDictionary(x => x.UserId);

    var result = new List<User>();
    foreach (var credentialRecord in state.Credentials)
    {
      if (profileById.TryGetValue(credentialRecord.UserId, out var profileRecord))
        result.Add(UserMapper.ToUser(credentialRecord, profileRecord));
    }
    return result;
  }

  public async Task<User?> GetByIdAsync(Guid id, CancellationToken ct)
  {
    var state = await _context.ReadStateAsync(ct);
    var credential = state.Credentials.FirstOrDefault(x => x.UserId == id);
    if (credential is null) return null;

    var profileRecord = state.Users.FirstOrDefault(x => x.UserId == id);
    if (profileRecord is null) return null;

    return UserMapper.ToUser(credential, profileRecord);
  }

  public async Task<User?> GetByUsernameAsync(string username, CancellationToken ct)
  {
    var state = await _context.ReadStateAsync(ct);
    var name = username.Trim();
    var matches = state.Credentials.Where(x => StringComparer.OrdinalIgnoreCase.Equals(x.UserName, name))
      .Take(2).ToArray();
    if (matches.Length != 1)
    {
      return null;
    }

    var credential = matches[0];
    var profileRecord = state.Users.FirstOrDefault(x => x.UserId == credential.UserId);
    if (profileRecord is null) return null;

    return UserMapper.ToUser(credential, profileRecord);
  }

  public Task<Guid> AddUserAsync(User user, CancellationToken ct)
  {
    if (user.Id == Guid.Empty || user.Profile?.UserId != user.Id || user.Credential?.UserId != user.Id)
    {
      throw new ArgumentException("User, profile and credential must share a non-empty ID.", nameof(user));
    }

    return _context.WithWriteLockAsync(state =>
    {
      if (state.Users.Any(profile => profile.UserId == user.Id))
      {
        throw new InvalidOperationException("User already exists.");
      }

      if (state.Credentials.Any(credential => credential.UserId == user.Id))
      {
        throw new InvalidOperationException("User credentials already exist.");
      }

      var name = user.Credential.UserName.Trim();
      if (state.Credentials.Any(credential => StringComparer.OrdinalIgnoreCase.Equals(credential.UserName, name)))
      {
        throw new UserNameConflictException();
      }

      state.Users.Add(user.Profile.ToProfileRecord());
      state.Credentials.Add(user.Credential.ToCredentialRecord());
      return Task.FromResult(user.Id);
    }, ct);
  }

  public async Task<Result<string>> UpdateAsync(UserProfile profile, string userName, string? newPasswordHash,
    CancellationToken ct, string? expectedProfileVersion = null)
  {
    if (profile.UserId == Guid.Empty)
    {
      throw new ArgumentException("User ID must not be empty.", nameof(profile));
    }

    UserAuditEntry? auditEntry = null;
    var result = await _context.WithWriteLockAsync(state =>
    {
      var currentProfile = state.Users.FirstOrDefault(item => item.UserId == profile.UserId);
      var currentCredential = state.Credentials.FirstOrDefault(item => item.UserId == profile.UserId);
      if (currentProfile is null || currentCredential is null)
      {
        return Task.FromResult(Result<string>.Fail(ErrorType.NotFound, "User not found."));
      }

      if (expectedProfileVersion is not null &&
          expectedProfileVersion != UserMapper.ToUser(currentCredential, currentProfile).Profile.GetProfileVersion(currentCredential.UserName))
      {
        return Task.FromResult(Result<string>.Fail(ErrorType.Conflict, "The profile changed. Reload it before saving again."));
      }

      var name = userName.Trim();
      if (state.Credentials.Any(credential => credential.UserId != profile.UserId &&
          StringComparer.OrdinalIgnoreCase.Equals(credential.UserName, name)))
      {
        return Task.FromResult(Result<string>.Fail(ErrorType.Conflict, UserNameConflictException.ConflictMessage));
      }

      var updatedProfile = profile.ToProfileRecord();
      var updatedCredential = currentCredential with
      {
        UserName = userName,
        PasswordHash = newPasswordHash ?? currentCredential.PasswordHash
      };

      state.Users[state.Users.IndexOf(currentProfile)] = updatedProfile;
      state.Credentials[state.Credentials.IndexOf(currentCredential)] = updatedCredential;

      auditEntry = new UserAuditEntry
      {
        AuditId = Guid.NewGuid(),
        UserId = profile.UserId,
        ChangedAtUtc = DateTime.UtcNow,
        ChangedByUserName = userName,
        Type = ChangeType.UpdateProfile,
        OldSnapshotJson = UserMapper.Snapshot(currentCredential, currentProfile),
        NewSnapshotJson = UserMapper.Snapshot(updatedCredential, updatedProfile)
      };
      return Task.FromResult(Result<string>.Ok(profile.GetProfileVersion(userName)));
    }, ct);

    if (auditEntry is not null)
      await WriteCommittedAuditAsync(auditEntry);

    return result;
  }

  public async Task<bool> DeleteByIdAsync(Guid userId, CancellationToken ct)
  {
    if (userId == Guid.Empty) return false;

    string? oldSnapshot = null;

    var deleted = await _context.WithWriteLockAsync(state =>
    {
      var userProfile = state.Users.FirstOrDefault(x => x.UserId == userId);
      var credential = state.Credentials.FirstOrDefault(x => x.UserId == userId);
      if (userProfile is null || credential is null)
      {
        return Task.FromResult(false);
      }

      oldSnapshot = UserMapper.Snapshot(credential, userProfile);
      state.Users.Remove(userProfile);
      state.Credentials.Remove(credential);

      return Task.FromResult(true);
    }, ct);

    if (!deleted) return false;

    var auditEntry = new UserAuditEntry
    {
      AuditId = Guid.NewGuid(),
      UserId = userId,
      ChangedAtUtc = DateTime.UtcNow,
      ChangedByUserName = "system",
      Type = ChangeType.DeleteUser,
      OldSnapshotJson = oldSnapshot ?? string.Empty,
      NewSnapshotJson = string.Empty
    };

    await WriteCommittedAuditAsync(auditEntry);
    return true;
  }

  private async Task WriteCommittedAuditAsync(UserAuditEntry entry)
  {
    try
    {
      await _audit.WriteUserAuditAsync(entry, CancellationToken.None);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
    {
      throw new UserAuditWriteException(ex);
    }
  }
}
