namespace UserManagement.Application.Abstractions.Persistence;

public interface IFileAuditWriter
{
  string GetActor();
  Task WriteCommittedAsync(IReadOnlyList<UserAuditEntry> entries);
}
