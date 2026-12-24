namespace UserManagement.Application.Abstractions.Persistence;

public sealed class UserIdConflictException() : InvalidOperationException("That user ID is already in use.");
