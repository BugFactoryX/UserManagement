namespace UserManagement.Web.Endpoints;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;

/// <summary>
/// HTTP authentication endpoints required for cookie-based auth in Blazor Interactive Server.
/// Cookie issuance is performed here because Razor component events execute via SignalR
/// and do not support HTTP response header modification.
/// </summary>
public static class AuthenticationEndpoints
{
  public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
  {
    var group = app.MapGroup("/auth");

    group.MapPost("/signin", SignInAsync);
    group.MapPost("/signout", SignOutAsync).RequireAuthorization();

    return group;
  }

  private static async Task<IResult> SignInAsync(
      HttpContext http,
      IAntiforgery antiforgery,
      SignInIpLimit ipLimit,
      IMediator mediator,
      IWebAuthService webAuth,
      CancellationToken ct)
  {
    if (!ipLimit.TryAcquire(http.Connection.RemoteIpAddress))
    {
      return Results.Text("Too many sign-in requests. Try again shortly.", statusCode: StatusCodes.Status429TooManyRequests);
    }

    if (!http.Request.HasFormContentType || !await antiforgery.IsRequestValidAsync(http))
    {
      return Results.BadRequest("Invalid sign-in request.");
    }

    var form = await http.Request.ReadFormAsync(ct);
    var username = form["UserName"].FirstOrDefault() ?? string.Empty;
    var password = form["Password"].FirstOrDefault() ?? string.Empty;

    var returnUrl = http.Request.Query["returnUrl"].FirstOrDefault();

    var result = await mediator.Send(new LoginCommand(username, password), ct);
    if (!result.IsSuccess || result.Value is null)
      return Results.Redirect("/login?failed=1");

    var user = new LoginUser
    {
      UserId = result.Value.UserId,
      UserName = result.Value.UserName,
      Role = string.Empty
    };

    var signInResult = await webAuth.SignInAsync(user, result.Value.CredentialVersion, ct);
    if (!signInResult.IsSuccess)
      return Results.Redirect("/login?failed=1");

    return Results.LocalRedirect(returnUrl is not null && RedirectHttpResult.IsLocalUrl(returnUrl) ? returnUrl : "/users");
  }

  private static async Task<IResult> SignOutAsync(
      HttpContext http,
      IAntiforgery antiforgery,
      IWebAuthService webAuth,
      CancellationToken ct)
  {
    if (!http.Request.HasFormContentType || !await antiforgery.IsRequestValidAsync(http))
    {
      return Results.BadRequest("Invalid sign-out request.");
    }

    var form = await http.Request.ReadFormAsync(ct);
    await webAuth.SignOutAsync(ct);
    return form["ReturnToLogin"] == "1" ? Results.LocalRedirect("/login") : Results.Ok(new { ok = true });
  }
}
