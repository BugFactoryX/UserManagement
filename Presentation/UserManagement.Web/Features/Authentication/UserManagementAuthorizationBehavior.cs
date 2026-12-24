using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;

namespace UserManagement.Web.Features.Authentication;

internal sealed class UserManagementAuthorizationBehavior<TRequest, TValue>(
  AuthenticationStateProvider authenticationStateProvider,
  IAuthorizationPolicyProvider policyProvider,
  IAuthorizationService authorizationService,
  CurrentUserSession session,
  CurrentAuditActor auditActor)
  : IPipelineBehavior<TRequest, Result<TValue>> where TRequest : IRequest<Result<TValue>>
{
  public async Task<Result<TValue>> Handle(
    TRequest request, RequestHandlerDelegate<Result<TValue>> next, CancellationToken ct)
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

    if (user?.Identity?.Name is { Length: > 0 } userName)
    {
      var policy = await policyProvider.GetDefaultPolicyAsync();
      var result = await authorizationService.AuthorizeAsync(user, resource: null, policy);
      if (result.Succeeded && await session.ValidateAsync(user, activity: true, ct))
      {
        // Scope the verified identity to this operation, including concurrent circuit requests.
        return await auditActor.RunAsAsync(userName, () => next(ct));
      }
    }

    return Result<TValue>.Fail(ErrorType.Unauthorized, "Sign in to manage users.");
  }
}
