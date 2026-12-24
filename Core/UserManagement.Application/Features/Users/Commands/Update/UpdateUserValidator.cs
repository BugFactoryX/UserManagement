namespace UserManagement.Application.Features.Users.Commands.Update;

public sealed class UpdateUserValidator : AbstractValidator<UpdateUserCommand>
{
  public UpdateUserValidator()
  {
    RuleFor(x => x.UserId).NotEmpty();

    RuleFor(x => x.Email)
      .NotEmpty().EmailAddress().MaximumLength(254);
    RuleFor(x => x.FirstName)
      .NotEmpty().MaximumLength(100);
    RuleFor(x => x.LastName)
      .NotEmpty().MaximumLength(100);
    RuleFor(x => x.BirthPlace)
      .NotEmpty().MaximumLength(120);
    RuleFor(x => x.City)
      .NotEmpty().MaximumLength(120);

    RuleFor(x => x.Password)
      .WithNewPasswordRules()
      .When(x => !string.IsNullOrEmpty(x.Password));

    RuleFor(x => x.FullName)
      .Must((command, fullName) =>
        string.IsNullOrWhiteSpace(fullName) ||
        fullName.Trim() == $"{command.FirstName} {command.LastName}".Trim())
      .WithMessage("FullName must match the combination of FirstName and LastName.");
  }
}
