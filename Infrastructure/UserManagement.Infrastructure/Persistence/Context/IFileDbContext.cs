namespace UserManagement.Infrastructure.Persistence.Context;

public interface IFileDbContext
{
  Task<IReadOnlyList<CredentialRecord>> ReadCredentialsAsync(CancellationToken ct);
  Task<IReadOnlyList<UserProfileRecord>> ReadUsersAsync(CancellationToken ct);
  Task<FileDbState> ReadStateAsync(CancellationToken ct);
  Task AppendAuditAsync(UserAuditRecord entry, CancellationToken ct);
  Task<TResult> WithWriteLockAsync<TResult>(Func<FileDbState, Task<TResult>> action, CancellationToken ct);
}
