namespace UserManagement.Web.Features.Authentication;

internal sealed class LoginFormModel
{
  public string UserName { get; set; } = string.Empty;
  public string Password { get; set; } = string.Empty;
}
