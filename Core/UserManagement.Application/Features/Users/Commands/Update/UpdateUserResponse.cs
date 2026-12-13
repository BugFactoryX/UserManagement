namespace UserManagement.Application.Features.Users.Commands.Update;

public sealed record UpdateUserResponse(Guid UserId, string ProfileVersion);
