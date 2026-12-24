namespace UserManagement.Infrastructure.Persistence.Context;

public sealed class FileDbState(IList<CredentialRecord> credentials, IList<UserProfileRecord> users)
{
  public IList<CredentialRecord> Credentials { get; } = credentials;
  public IList<UserProfileRecord> Users { get; } = users;

  internal (CredentialRecord Credential, UserProfileRecord Profile)? FindUniqueUser(Guid userId)
  {
    if (userId == Guid.Empty)
    {
      return null;
    }

    var matches = Credentials.Where(record => record.UserId == userId).Take(2).ToArray();
    if (matches.Length != 1)
    {
      return null;
    }

    var profiles = Users.Where(record => record.UserId == userId).Take(2).ToArray();
    return profiles.Length == 1 ? (matches[0], profiles[0]) : null;
  }
}
