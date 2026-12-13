namespace UserManagement.Infrastructure.Persistence.Mappers;

public static class UserMapper
{
  public static User ToUser(this CredentialRecord cred, UserProfileRecord profile)
    => new User
    {
      Id = cred.UserId,
      Credential = new UserCredential
      {
        UserId = cred.UserId,
        UserName = cred.UserName,
        PasswordHash = cred.PasswordHash,
        CreatedAtUtc = DateTime.UtcNow
      },
      Profile = new UserProfile
      {
        UserId = profile.UserId,
        Email = profile.Email,
        LastName = profile.LastName,
        FirstName = profile.FirstName,
        BirthDate = profile.BirthDate,
        BirthPlace = profile.BirthPlace,
        City = profile.City,
        UpdatedAtUtc = DateTime.UtcNow
      }
    };

  public static UserProfileRecord ToProfileRecord(this UserProfile p) => new UserProfileRecord(
      p.UserId,
      p.Email,
      p.LastName,
      p.FirstName,
      p.BirthDate,
      p.BirthPlace,
      p.City
    );

  public static string Snapshot(CredentialRecord credential, UserProfileRecord profile)
    => JsonSerializer.Serialize(new
    {
      Id = profile.UserId,
      Credential = new { credential.UserId, credential.UserName },
      Profile = new { profile.UserId, profile.Email, profile.LastName,
        profile.FirstName, profile.BirthDate, profile.BirthPlace, profile.City }
    });
}
