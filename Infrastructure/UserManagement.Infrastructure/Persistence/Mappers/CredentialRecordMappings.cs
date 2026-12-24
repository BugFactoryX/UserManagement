namespace UserManagement.Infrastructure.Persistence.Mappers;

public static class CredentialRecordMappings
{
  public static UserCredential ToCredential(this CredentialRecord record) => new()
  {
    UserId = record.UserId,
    UserName = record.UserName,
    PasswordHash = record.PasswordHash
  };

  public static CredentialRecord ToCredentialRecord(this UserCredential credential) => new(
    credential.UserId, credential.UserName, credential.PasswordHash);
}
