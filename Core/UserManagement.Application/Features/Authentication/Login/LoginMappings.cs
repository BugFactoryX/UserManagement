using System.Security.Cryptography;
using System.Text;

namespace UserManagement.Application.Features.Authentication.Login;

public static class LoginMappings
{
  internal static LoginResponse ToLoginResponse(this User user) => new(
    UserId: user.Id,
    UserName: user.Credential.UserName,
    FirstName: user.Profile.FirstName,
    LastName: user.Profile.LastName,
    Email: user.Profile.Email)
  {
    CredentialVersion = user.Credential.GetCredentialVersion()
  };

  public static string GetCredentialVersion(this UserCredential credential) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential.PasswordHash)));
}
