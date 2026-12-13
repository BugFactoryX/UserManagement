namespace UserManagement.Application.Abstractions.Authentication;

public interface IAuthenticationService
{
  Task<User?> LoginAsync(string username, string password, CancellationToken ct);
  Task<bool> IsCurrentCredentialAsync(Guid userId, string username, string credentialVersion, CancellationToken ct);
}
