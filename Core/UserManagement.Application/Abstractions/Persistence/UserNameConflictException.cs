namespace UserManagement.Application.Abstractions.Persistence;

public sealed class UserNameConflictException() : Exception(ConflictMessage)
{
  public const string ConflictMessage = "That username is already in use.";
}
