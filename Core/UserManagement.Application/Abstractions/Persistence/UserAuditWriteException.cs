namespace UserManagement.Application.Abstractions.Persistence;

public sealed class UserAuditWriteException(Exception cause)
  : IOException("User data was saved, but writing the audit entry failed.", cause);
