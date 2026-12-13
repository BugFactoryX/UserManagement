using MediatR;

namespace UserManagement.Application.Features.Users.Commands.Update;

internal sealed class UpdateUserHandler(IFileUserRepository _userRepository, 
  IPasswordHasher _hasher) : IRequestHandler<UpdateUserCommand, Result<UpdateUserResponse>>
{
  public async Task<Result<UpdateUserResponse>> Handle(UpdateUserCommand command, CancellationToken ct)
  {
    var expectedVersion = command.ExpectedProfileVersion;
    if (expectedVersion is null)
    {
      var user = await _userRepository.GetByIdAsync(command.UserId, ct);
      if (user is null)
        return Result<UpdateUserResponse>.Fail(ErrorType.NotFound, "User not found.");

      expectedVersion = user.Profile.GetProfileVersion(user.Credential.UserName);
    }

    var newPasswordHash = string.IsNullOrWhiteSpace(command.Password)
      ? null
      : _hasher.Hash(command.Password);

    var result = await _userRepository.UpdateAsync(command.ToProfile(DateTime.UtcNow), command.UserName,
      newPasswordHash, ct, expectedVersion);
    return result.Map(version => new UpdateUserResponse(command.UserId, version));
  }
}
