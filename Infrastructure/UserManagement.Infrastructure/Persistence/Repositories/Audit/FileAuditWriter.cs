namespace UserManagement.Infrastructure.Persistence.Repositories.Audit;

internal sealed class FileAuditWriter(IFileDbContext context, IUserAuditActor? currentActor = null) : IFileAuditWriter
{
  public string GetActor() => currentActor?.UserName ?? "system";

  public async Task WriteCommittedAsync(IReadOnlyList<UserAuditEntry> entries)
  {
    if (entries.Count == 0)
    {
      return;
    }

    var records = entries.Select(entry => new UserAuditRecord(
      AuditId: entry.AuditId == Guid.Empty ? Guid.NewGuid() : entry.AuditId,
      UserId: entry.UserId,
      ChangedAtUtc: entry.ChangedAtUtc == default ? DateTime.UtcNow : entry.ChangedAtUtc,
      ChangedByUserName: entry.ChangedByUserName,
      ChangeType: entry.Type,
      OldSnapshotJson: entry.OldSnapshotJson ?? string.Empty,
      NewSnapshotJson: entry.NewSnapshotJson ?? string.Empty)).ToArray();

    try
    {
      // The paired data write has committed. Caller cancellation must not skip the audit.
      await context.AppendAuditAsync(records, CancellationToken.None);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
    {
      throw new UserAuditWriteException(ex);
    }
  }
}
