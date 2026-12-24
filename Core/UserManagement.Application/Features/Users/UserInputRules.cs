using System.Text;
using System.Xml;

namespace UserManagement.Application.Features.Users;

internal static class UserInputRules
{
  internal const string UserNameError = "Username must contain 3 to 50 letters, numbers, '.', '_', '-' or '@' characters.";
  internal const string BirthDateError = "Birth date must be between today and 120 years ago.";
  internal const string XmlTextError = "This value contains characters that cannot be exported to XML.";

  internal static bool IsValidUserName(string? userName)
  {
    if (userName is null || userName.Length is < 3 or > 50)
    {
      return false;
    }

    foreach (var character in userName.EnumerateRunes())
    {
      if (!Rune.IsLetterOrDigit(character) && character.Value is not ('.' or '_' or '-' or '@'))
      {
        return false;
      }
    }

    return true;
  }

  internal static bool IsValidBirthDate(DateOnly birthDate)
  {
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    return birthDate <= today && birthDate >= today.AddYears(-120);
  }

  internal static bool IsXmlText(string? value)
  {
    if (value is null)
    {
      return true;
    }

    try
    {
      XmlConvert.VerifyXmlChars(value);
      return true;
    }
    catch (XmlException)
    {
      return false;
    }
  }

  internal static IRuleBuilderOptions<T, string> WithNewPasswordRules<T>(this IRuleBuilderInitial<T, string> rule)
    => rule.Cascade(CascadeMode.Stop)
      .NotEmpty().WithMessage("Password is required.")
      .MinimumLength(8).WithMessage("Password must be at least 8 characters.")
      .MaximumLength(128).WithMessage("Password must be at most 128 characters.")
      .Must(password => password.Any(char.IsUpper)).WithMessage("The password must contain at least one uppercase letter.")
      .Must(password => password.Any(char.IsLower)).WithMessage("The password must contain at least one lowercase letter.")
      .Must(password => password.Any(char.IsDigit)).WithMessage("The password must contain at least one digit.");
}
