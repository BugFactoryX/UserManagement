using UserManagement.Application.Features.Authentication.Login;

namespace UserManagement.Web.Features.Authentication;

public interface IWebAuthService
{
  Task<Result<bool>> SignInAsync(LoginResponse user, CancellationToken ct = default);
  Task SignOutAsync(CancellationToken ct = default);
}
