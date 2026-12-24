using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;

namespace UserManagement.Web.Features.Authentication;

internal sealed class UserSessionAuthenticationStateProvider(
  ILoggerFactory loggerFactory, CurrentUserSession session)
  : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
  protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(1);

  protected override Task<bool> ValidateAuthenticationStateAsync(AuthenticationState state, CancellationToken ct) =>
    session.ValidateAsync(state.User, activity: false, ct);
}
