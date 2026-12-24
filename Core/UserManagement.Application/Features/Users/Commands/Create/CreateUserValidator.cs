namespace UserManagement.Application.Features.Users.Commands.Create;

public sealed class CreateUserValidator : AbstractValidator<CreateUserCommand>
{
  public CreateUserValidator()
  {
    RuleFor(x => x.UserName)
      .Must(UserInputRules.IsValidUserName).WithMessage(UserInputRules.UserNameError);

    RuleFor(x => x.Email)
      .NotEmpty().WithMessage("Email is required.")
      .MaximumLength(254).WithMessage("Email must be at most 254 characters.")
      .EmailAddress().WithMessage("Email is not valid.")
      .Must(UserInputRules.IsXmlText).WithMessage(UserInputRules.XmlTextError);

    RuleFor(x => x.Password).WithNewPasswordRules();

    RuleFor(x => x.FirstName)
      .NotEmpty().WithMessage("First name is required.")
      .MaximumLength(100).WithMessage("First name must be at most 100 characters.")
      .Must(UserInputRules.IsXmlText).WithMessage(UserInputRules.XmlTextError);

    RuleFor(x => x.LastName)
      .NotEmpty().WithMessage("Last name is required.")
      .MaximumLength(100).WithMessage("Last name must be at most 100 characters.")
      .Must(UserInputRules.IsXmlText).WithMessage(UserInputRules.XmlTextError);

    RuleFor(x => x.BirthPlace)
      .NotEmpty().WithMessage("Birth place is required.")
      .MaximumLength(120).WithMessage("Birth place must be at most 120 characters.")
      .Must(UserInputRules.IsXmlText).WithMessage(UserInputRules.XmlTextError);

    RuleFor(x => x.City)
      .NotEmpty().WithMessage("City is required.")
      .MaximumLength(120).WithMessage("City must be at most 120 characters.")
      .Must(UserInputRules.IsXmlText).WithMessage(UserInputRules.XmlTextError);

    RuleFor(x => x.BirthDate)
      .Must(UserInputRules.IsValidBirthDate).WithMessage(UserInputRules.BirthDateError);
  }
}
