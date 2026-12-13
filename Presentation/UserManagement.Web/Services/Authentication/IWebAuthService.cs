using UserManagement.Application.Common;

namespace UserManagement.Web.Services.Authentication;

public interface IWebAuthService
{
  Task<Result<bool>> SignInAsync(LoginUser user, string credentialVersion, CancellationToken ct = default);
  Task SignOutAsync(CancellationToken ct = default);
}
