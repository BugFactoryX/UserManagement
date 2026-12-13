using FileAuthentication = UserManagement.Application.Abstractions.Authentication.IAuthenticationService;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;

namespace UserManagement.Web.Services.Authentication;

internal sealed class CurrentUserSession(
  UserSessions sessions, FileAuthentication authentication, ILogger<CurrentUserSession> logger)
{
  public async Task<bool> ValidateAsync(ClaimsPrincipal principal, bool activity, CancellationToken ct)
  {
    if (principal.Identity?.IsAuthenticated != true || sessions.Find(principal) is not { } session)
    {
      return false;
    }

    try
    {
      if (!await authentication.IsCurrentCredentialAsync(session.UserId, session.Username, session.CredentialVersion, ct))
      {
        sessions.End(session.Id);
        return false;
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
    {
      logger.LogWarning("Authentication session could not be checked against the credential store.");
      return false;
    }

    return sessions.Confirm(session, activity);
  }
}

internal sealed class UserSessionAuthenticationStateProvider(
  ILoggerFactory loggerFactory, CurrentUserSession session)
  : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
  protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(1);

  protected override Task<bool> ValidateAuthenticationStateAsync(AuthenticationState state, CancellationToken ct) =>
    session.ValidateAsync(state.User, activity: false, ct);
}
