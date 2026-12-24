using UserManagement.Application.Common;
using UserManagement.Application.Features.Users;

namespace UserManagement.Infrastructure.Persistence.Repositories;

internal sealed class FileUserRepository(IFileDbContext context, IFileAuditWriter audit,
  ICsvSerializer<UserProfileRecord> profileSerializer, ICsvSerializer<CredentialRecord> credentialSerializer)
  : IFileUserRepository
{
  public async Task<IReadOnlyList<User>> GetAllAsync(CancellationToken ct)
  {
    var state = await context.ReadStateAsync(ct);
    var profilesById = new Dictionary<Guid, UserProfileRecord>();
    foreach (var profile in state.Users)
    {
      if (profile.UserId == Guid.Empty || !profilesById.TryAdd(profile.UserId, profile))
      {
        throw new FormatException("User data contains invalid or duplicate profile identifiers.");
      }
    }

    var credentialIds = new HashSet<Guid>();
    var users = new List<User>();
    foreach (var credential in state.Credentials)
    {
      if (credential.UserId == Guid.Empty || !credentialIds.Add(credential.UserId))
      {
        throw new FormatException("User data contains invalid or duplicate credential identifiers.");
      }

      if (profilesById.TryGetValue(credential.UserId, out var profile))
      {
        users.Add(credential.ToUser(profile));
      }
    }

    return users;
  }

  public async Task<User?> GetByIdAsync(Guid id, CancellationToken ct)
  {
    var state = await context.ReadStateAsync(ct);
    var pair = state.FindUniqueUser(id);
    return pair is { } user ? user.Credential.ToUser(user.Profile) : null;
  }

  public async Task<User?> GetByUsernameAsync(string username, CancellationToken ct)
  {
    if (string.IsNullOrWhiteSpace(username))
    {
      return null;
    }

    var state = await context.ReadStateAsync(ct);
    var name = username.Trim();
    var matches = state.Credentials.Where(item => StringComparer.OrdinalIgnoreCase.Equals(item.UserName, name))
      .Take(2).ToArray();
    if (matches.Length != 1)
    {
      return null;
    }

    var pair = state.FindUniqueUser(matches[0].UserId);
    return pair is { } user ? user.Credential.ToUser(user.Profile) : null;
  }

  public async Task<Guid> CreateAsync(User user, CancellationToken ct)
  {
    if (user.Id == Guid.Empty || user.Profile?.UserId != user.Id || user.Credential?.UserId != user.Id)
    {
      throw new ArgumentException("User, profile and credential must share a non-empty ID.", nameof(user));
    }

    var actor = audit.GetActor();
    var entry = await context.WithWriteLockAsync(state =>
    {
      if (state.Users.Any(profile => profile.UserId == user.Id) ||
          state.Credentials.Any(credential => credential.UserId == user.Id))
      {
        throw new UserIdConflictException();
      }

      var name = user.Credential.UserName.Trim();
      if (state.Credentials.Any(credential => StringComparer.OrdinalIgnoreCase.Equals(credential.UserName, name)))
      {
        throw new UserNameConflictException();
      }

      var profile = CsvRowFormat.NormalizeRecord(profileSerializer, user.Profile.ToProfileRecord());
      var credential = CsvRowFormat.NormalizeRecord(credentialSerializer, user.Credential.ToCredentialRecord());
      state.Users.Add(profile);
      state.Credentials.Add(credential);

      return Task.FromResult(UserRecordMappings.CreateAuditEntry(user.Id, actor, ChangeType.Create,
        string.Empty, UserRecordMappings.Snapshot(credential, profile), DateTime.UtcNow));
    }, ct);

    await audit.WriteCommittedAsync([entry]);
    return user.Id;
  }

  public async Task<Result<string>> UpdateAsync(UserProfile profile, string userName, string? newPasswordHash,
    CancellationToken ct, string? expectedProfileVersion = null)
  {
    if (profile.UserId == Guid.Empty)
    {
      throw new ArgumentException("User ID must not be empty.", nameof(profile));
    }

    var actor = audit.GetActor();
    var entries = new List<UserAuditEntry>();
    var result = await context.WithWriteLockAsync(state =>
    {
      if (state.FindUniqueUser(profile.UserId) is not { } pair)
      {
        return Task.FromResult(Result<string>.Fail(ErrorType.NotFound, "User not found or identity is ambiguous."));
      }

      var (currentCredential, currentProfile) = pair;
      var currentUser = currentCredential.ToUser(currentProfile);
      if (expectedProfileVersion is not null &&
          expectedProfileVersion != currentUser.Profile.GetProfileVersion(currentCredential.UserName))
      {
        return Task.FromResult(Result<string>.Fail(ErrorType.Conflict, "The profile changed. Reload it before saving again."));
      }

      var name = userName.Trim();
      if (state.Credentials.Any(credential => credential.UserId != profile.UserId &&
          StringComparer.OrdinalIgnoreCase.Equals(credential.UserName, name)))
      {
        return Task.FromResult(Result<string>.Fail(ErrorType.Conflict, UserNameConflictException.ConflictMessage));
      }

      var updatedProfile = CsvRowFormat.NormalizeRecord(profileSerializer, profile.ToProfileRecord());
      var updatedCredential = CsvRowFormat.NormalizeRecord(credentialSerializer, currentCredential with
      {
        UserName = userName,
        PasswordHash = newPasswordHash ?? currentCredential.PasswordHash
      });

      var profileChanged = updatedProfile != currentProfile || updatedCredential.UserName != currentCredential.UserName;
      var passwordChanged = updatedCredential.PasswordHash != currentCredential.PasswordHash;
      if (profileChanged || passwordChanged)
      {
        state.Users[state.Users.IndexOf(currentProfile)] = updatedProfile;
        state.Credentials[state.Credentials.IndexOf(currentCredential)] = updatedCredential;
        var changedAt = DateTime.UtcNow;
        var oldSnapshot = UserRecordMappings.Snapshot(currentCredential, currentProfile);
        var newSnapshot = UserRecordMappings.Snapshot(updatedCredential, updatedProfile);
        if (profileChanged)
        {
          entries.Add(UserRecordMappings.CreateAuditEntry(profile.UserId, actor, ChangeType.UpdateProfile,
            oldSnapshot, newSnapshot, changedAt));
        }

        if (passwordChanged)
        {
          entries.Add(UserRecordMappings.CreateAuditEntry(profile.UserId, actor, ChangeType.ChangePassword,
            oldSnapshot, newSnapshot, changedAt));
        }
      }

      return Task.FromResult(Result<string>.Ok(profile.GetProfileVersion(name)));
    }, ct);

    await audit.WriteCommittedAsync(entries);
    return result;
  }

  public async Task<bool> DeleteByIdAsync(Guid userId, CancellationToken ct)
  {
    if (userId == Guid.Empty)
    {
      return false;
    }

    var actor = audit.GetActor();
    var entry = await context.WithWriteLockAsync<UserAuditEntry?>(state =>
    {
      if (state.FindUniqueUser(userId) is not { } pair)
      {
        return Task.FromResult<UserAuditEntry?>(null);
      }

      var snapshot = UserRecordMappings.Snapshot(pair.Credential, pair.Profile);
      state.Users.Remove(pair.Profile);
      state.Credentials.Remove(pair.Credential);
      return Task.FromResult<UserAuditEntry?>(UserRecordMappings.CreateAuditEntry(userId, actor, ChangeType.DeleteUser,
        snapshot, string.Empty, DateTime.UtcNow));
    }, ct);

    if (entry is null)
    {
      return false;
    }

    await audit.WriteCommittedAsync([entry]);
    return true;
  }
}
