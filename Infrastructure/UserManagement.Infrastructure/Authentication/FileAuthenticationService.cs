namespace UserManagement.Infrastructure.Authentication;

using UserManagement.Application.Features.Authentication.Login;

public class FileAuthenticationService(
  IFileUserRepository users, IPasswordHasher hasher, LoginFailureLimiter failures) : IAuthenticationService
{
  public async Task<User?> LoginAsync(string username, string password, CancellationToken ct)
  {
    if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
      return null;

    var user = await users.GetByUsernameAsync(username, ct);
    ct.ThrowIfCancellationRequested();
    var verified = user?.Credential is { } credential
      ? failures.Verify(user.Id, () => hasher.Verify(password, credential.PasswordHash))
      : null;

    return (verified ?? hasher.Verify(password, null)) ? user : null;
  }

  public async Task<bool> IsCurrentCredentialAsync(Guid userId, string username, string credentialVersion, CancellationToken ct)
  {
    var user = await users.GetByUsernameAsync(username, ct);
    return user?.Id == userId &&
      string.Equals(user.Credential.UserName, username, StringComparison.Ordinal) &&
      string.Equals(user.Credential.GetCredentialVersion(), credentialVersion, StringComparison.Ordinal);
  }
}
