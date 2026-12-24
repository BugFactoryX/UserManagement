namespace UserManagement.Application.Features.Users.Commands.Create;

public sealed record CreateUserCommand(Guid UserId,
  string UserName,
  string Email,
  string Password,
  string FirstName,
  string LastName,
  DateOnly BirthDate,
  string BirthPlace,
  string City) : IRequest<Result<CreateUserResponse>>;
