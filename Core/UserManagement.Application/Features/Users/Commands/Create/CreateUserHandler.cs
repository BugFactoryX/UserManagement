namespace UserManagement.Application.Features.Users.Commands.Create;

internal sealed class CreateUserHandler(IFileUserRepository userRepository, IPasswordHasher hasher)
  : IRequestHandler<CreateUserCommand, Result<CreateUserResponse>>
{
  public async Task<Result<CreateUserResponse>> Handle(CreateUserCommand command, CancellationToken ct)
  {
    if (command.UserId == Guid.Empty)
    {
      command = command with { UserId = Guid.NewGuid() };
    }

    ct.ThrowIfCancellationRequested();
    var passwordHash = hasher.Hash(command.Password);

    try
    {
      var userId = await userRepository.CreateAsync(command.ToUser(passwordHash), ct);
      return Result<CreateUserResponse>.Ok(new CreateUserResponse(userId));
    }
    catch (UserNameConflictException ex)
    {
      return Result<CreateUserResponse>.Fail(ErrorType.Conflict, ex.Message);
    }
    catch (UserIdConflictException ex)
    {
      return Result<CreateUserResponse>.Fail(ErrorType.Conflict, ex.Message);
    }
  }
}
