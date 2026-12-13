namespace UserManagement.Infrastructure.Authentication;

public class FileAuthenticationService : IAuthenticationService
{
  private readonly IFileUserRepository _users;
  private readonly IPasswordHasher _hasher;

  public FileAuthenticationService(
      IFileUserRepository users,
      IPasswordHasher hasher)
  {
    _users = users;
    _hasher = hasher;
  }

  public async Task<User?> LoginAsync(string username, string password, CancellationToken ct)
  {
    if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
      return null;

    var user = await _users.GetByUsernameAsync(username, ct);
    if (user?.Credential is null)
      return null;

    return _hasher.Verify(password, user.Credential.PasswordHash) ? user : null;
  }
}
