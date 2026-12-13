namespace UserManagement.Web.Services.Authentication;

public sealed class WebCookieAuthService(IHttpContextAccessor httpContextAccessor, UserSessions sessions) : IWebAuthService
{
  public async Task<Result<bool>> SignInAsync(LoginUser user, string credentialVersion, CancellationToken ct = default)
  {
    var http = httpContextAccessor.HttpContext;
    if (http is null)
      return Result<bool>.Fail(ErrorType.Unexpected, "No HttpContext available.");

    ct.ThrowIfCancellationRequested();
    var session = sessions.Start(user.UserId, user.UserName, credentialVersion);
    if (session is null)
    {
      return Result<bool>.Fail(ErrorType.Unexpected, "A session could not be started.");
    }

    var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new(UserSessions.SessionClaim, session.Id)
        };

    if (!string.IsNullOrWhiteSpace(user.Role))
      claims.Add(new Claim(ClaimTypes.Role, user.Role));

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);

    try
    {
      await http.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        principal,
        new AuthenticationProperties { IsPersistent = true, ExpiresUtc = session.ExpiresAt });
    }
    catch
    {
      sessions.End(session.Id);
      throw;
    }

    sessions.End(http.User.FindFirstValue(UserSessions.SessionClaim));
    return Result<bool>.Ok(true);
  }

  public async Task SignOutAsync(CancellationToken ct = default)
  {
    var http = httpContextAccessor.HttpContext;
    if (http is null) return;

    sessions.End(http.User.FindFirstValue(UserSessions.SessionClaim));
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
  }
}
