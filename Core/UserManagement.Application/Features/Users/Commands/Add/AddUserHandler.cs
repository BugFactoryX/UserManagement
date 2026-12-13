namespace UserManagement.Application.Features.Users.Commands.Add;

internal sealed class AddUserHandler(IFileUserRepository _userRepository,
  IPasswordHasher _hasher) : IRequestHandler<AddUserCommand, Result<AddUserResponse>>
{
  public async Task<Result<AddUserResponse>> Handle(AddUserCommand command, CancellationToken ct)
  {
    if (command.UserId == Guid.Empty)
    {
      command = command with { UserId = Guid.NewGuid() };
    }

    var passwordHash = _hasher.Hash(command.Password);

    try
    {
      var id = await _userRepository.AddUserAsync(command.ToUser(passwordHash, DateTime.UtcNow), ct);
      return Result<AddUserResponse>.Ok(new AddUserResponse(id));
    }
    catch (UserNameConflictException ex)
    {
      return Result<AddUserResponse>.Fail(ErrorType.Conflict, ex.Message);
    }
  }
}
