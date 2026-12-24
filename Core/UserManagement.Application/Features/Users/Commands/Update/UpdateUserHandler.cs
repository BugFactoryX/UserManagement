namespace UserManagement.Application.Features.Users.Commands.Update;

internal sealed class UpdateUserHandler(IFileUserRepository userRepository, IPasswordHasher hasher)
  : IRequestHandler<UpdateUserCommand, Result<UpdateUserResponse>>
{
  public async Task<Result<UpdateUserResponse>> Handle(UpdateUserCommand command, CancellationToken ct)
  {
    var expectedVersion = command.ExpectedProfileVersion;
    var validationErrors = ValidateChangedInput(command);
    if (expectedVersion is null || validationErrors.Count > 0)
    {
      var user = await userRepository.GetByIdAsync(command.UserId, ct);
      if (user is null)
      {
        return Result<UpdateUserResponse>.Fail(ErrorType.NotFound, "User not found.");
      }

      // Legacy values may be retained. Use the same snapshot for optimistic concurrency.
      if (validationErrors.Count > 0)
      {
        PreserveUnchangedLegacyValues(validationErrors, command, user);
        if (validationErrors.Count > 0)
        {
          return Result<UpdateUserResponse>.Validation(validationErrors);
        }
      }

      expectedVersion ??= user.Profile.GetProfileVersion(user.Credential.UserName);
    }

    ct.ThrowIfCancellationRequested();
    var newPasswordHash = string.IsNullOrEmpty(command.Password) ? null : hasher.Hash(command.Password);
    var result = await userRepository.UpdateAsync(command.ToProfile(), command.UserName,
      newPasswordHash, ct, expectedVersion);
    return result.Map(version => new UpdateUserResponse(command.UserId, version));
  }

  private static Dictionary<string, string[]> ValidateChangedInput(UpdateUserCommand command)
  {
    var errors = new Dictionary<string, string[]>();
    if (!UserInputRules.IsValidUserName(command.UserName))
    {
      errors.Add(nameof(command.UserName), [UserInputRules.UserNameError]);
    }

    if (!UserInputRules.IsValidBirthDate(command.BirthDate))
    {
      errors.Add(nameof(command.BirthDate), [UserInputRules.BirthDateError]);
    }

    var fields = new[]
    {
      (nameof(command.Email), command.Email),
      (nameof(command.FirstName), command.FirstName),
      (nameof(command.LastName), command.LastName),
      (nameof(command.BirthPlace), command.BirthPlace),
      (nameof(command.City), command.City)
    };

    foreach (var (name, value) in fields)
    {
      if (!UserInputRules.IsXmlText(value))
      {
        errors.Add(name, [UserInputRules.XmlTextError]);
      }
    }

    return errors;
  }

  private static void PreserveUnchangedLegacyValues(
    Dictionary<string, string[]> errors, UpdateUserCommand command, User current)
  {
    var unchangedFields = new (string Name, bool Unchanged)[]
    {
      (nameof(command.UserName), command.UserName == current.Credential.UserName),
      (nameof(command.BirthDate), command.BirthDate == current.Profile.BirthDate),
      (nameof(command.Email), command.Email == current.Profile.Email),
      (nameof(command.FirstName), command.FirstName == current.Profile.FirstName),
      (nameof(command.LastName), command.LastName == current.Profile.LastName),
      (nameof(command.BirthPlace), command.BirthPlace == current.Profile.BirthPlace),
      (nameof(command.City), command.City == current.Profile.City)
    };
    foreach (var (name, unchanged) in unchangedFields)
    {
      if (unchanged)
      {
        errors.Remove(name);
      }
    }
  }
}
