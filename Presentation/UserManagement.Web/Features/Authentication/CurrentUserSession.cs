using FileAuthentication = UserManagement.Application.Abstractions.Authentication.IAuthenticationService;

namespace UserManagement.Web.Features.Authentication;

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
