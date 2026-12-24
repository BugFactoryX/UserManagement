using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.WebUtilities;
using UserManagement.Application.Features.Authentication.Login;

namespace UserManagement.Web.Features.Authentication;

/// <summary>
/// Cookie issuance and clearing happen on HTTP responses outside the Blazor circuit.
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
    HttpContext http, IAntiforgery antiforgery, SignInIpLimit ipLimit, IMediator mediator,
    IWebAuthService webAuth, CancellationToken ct)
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
    var destination = LocalDestination(http.Request.Query["returnUrl"].FirstOrDefault());
    var failedLogin = destination == "/users"
      ? "/login?failed=1"
      : QueryHelpers.AddQueryString("/login?failed=1", "returnUrl", destination);

    var result = await mediator.Send(new LoginCommand(username, password), ct);
    if (!result.IsSuccess || result.Value is null)
    {
      return Results.LocalRedirect(failedLogin);
    }

    var signInResult = await webAuth.SignInAsync(result.Value, ct);
    if (!signInResult.IsSuccess)
    {
      return Results.LocalRedirect(failedLogin);
    }

    return Results.LocalRedirect(destination);
  }

  internal static string LocalDestination(string? returnUrl)
  {
    if (returnUrl is null || !RedirectHttpResult.IsLocalUrl(returnUrl))
    {
      return "/users";
    }

    var destination = returnUrl[0] == '~' ? returnUrl[1..] : returnUrl;
    // Resolve dot segments before checking the route. Keep the original query and fragment.
    if (!Uri.TryCreate("https://localhost" + destination, UriKind.Absolute, out var uri) ||
        !uri.IsWellFormedOriginalString())
    {
      return "/users";
    }

    var path = Uri.UnescapeDataString(uri.AbsolutePath);
    if (!RedirectHttpResult.IsLocalUrl(path) || path.Contains('\\') ||
        path.TrimEnd('/').Equals("/login", StringComparison.OrdinalIgnoreCase) || path == "/")
    {
      return "/users";
    }

    return destination;
  }

  private static async Task<IResult> SignOutAsync(
    HttpContext http, IAntiforgery antiforgery, IWebAuthService webAuth, CancellationToken ct)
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
