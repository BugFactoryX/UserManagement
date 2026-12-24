namespace UserManagement.Infrastructure.Persistence.Mappers;

public static class UserRecordMappings
{
  public static User ToUser(this CredentialRecord credential, UserProfileRecord profile) => new()
  {
    Id = credential.UserId,
    Credential = credential.ToCredential(),
    Profile = new UserProfile
    {
      UserId = profile.UserId,
      Email = profile.Email,
      LastName = profile.LastName,
      FirstName = profile.FirstName,
      BirthDate = profile.BirthDate,
      BirthPlace = profile.BirthPlace,
      City = profile.City
    }
  };

  public static UserProfileRecord ToProfileRecord(this UserProfile profile) => new(
    profile.UserId,
    profile.Email,
    profile.LastName,
    profile.FirstName,
    profile.BirthDate,
    profile.BirthPlace,
    profile.City);

  public static string Snapshot(CredentialRecord credential, UserProfileRecord profile)
    => JsonSerializer.Serialize(new
    {
      Id = profile.UserId,
      Credential = new { credential.UserId, UserName = credential.UserName.Trim() },
      Profile = new
      {
        profile.UserId,
        Email = profile.Email.Trim(),
        LastName = profile.LastName.Trim(),
        FirstName = profile.FirstName.Trim(),
        profile.BirthDate,
        BirthPlace = profile.BirthPlace.Trim(),
        City = profile.City.Trim()
      }
    });

  internal static UserAuditEntry CreateAuditEntry(Guid userId, string actor, ChangeType changeType,
    string oldSnapshot, string newSnapshot, DateTime changedAtUtc) => new()
    {
      AuditId = Guid.NewGuid(),
      UserId = userId,
      ChangedAtUtc = changedAtUtc,
      ChangedByUserName = actor,
      Type = changeType,
      OldSnapshotJson = oldSnapshot,
      NewSnapshotJson = newSnapshot
    };
}
