using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;

namespace UserManagement.Web.Services.Authentication;

internal sealed class UserManagementAuthorizationBehavior<TRequest, TValue>(
  AuthenticationStateProvider authenticationStateProvider,
  IAuthorizationPolicyProvider policyProvider,
  IAuthorizationService authorizationService,
  CurrentUserSession session)
  : IPipelineBehavior<TRequest, Result<TValue>> where TRequest : IRequest<Result<TValue>>
{
  public async Task<Result<TValue>> Handle(
    TRequest request,
    RequestHandlerDelegate<Result<TValue>> next,
    CancellationToken ct)
  {
    ClaimsPrincipal? user;
    try
    {
      user = (await authenticationStateProvider.GetAuthenticationStateAsync()).User;
    }
    catch (InvalidOperationException)
    {
      // The server provider requires the renderer or circuit to initialize its authentication state.
      user = null;
    }

    if (user is not null)
    {
      var policy = await policyProvider.GetDefaultPolicyAsync();
      var result = await authorizationService.AuthorizeAsync(user, resource: null, policy);
      if (result.Succeeded && await session.ValidateAsync(user, activity: true, ct))
      {
        return await next(ct);
      }
    }

    return Result<TValue>.Fail(ErrorType.Unauthorized, "Sign in to manage users.");
  }
}
