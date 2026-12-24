namespace UserManagement.Application.Abstractions.Persistence;

public interface IUserAuditActor
{
  string? UserName { get; }
}
