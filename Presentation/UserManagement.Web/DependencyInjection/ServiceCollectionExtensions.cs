using UserManagement.Application.Features.Users.Commands.Add;
using UserManagement.Application.Features.Users.Commands.Delete;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;

namespace UserManagement.Web.DependencyInjection;

public static class ServiceCollectionExtensions
{
  public static IServiceCollection AddWeb(this IServiceCollection services, IConfiguration cofiguration)
  {
    services.AddHttpContextAccessor();
    services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(options =>
        {
          options.LoginPath = "/login";
          options.LogoutPath = "/logout";
          options.AccessDeniedPath = "/access-denied";
          options.ExpireTimeSpan = UserSessions.MaximumLifetime;
          options.SlidingExpiration = false;
          options.Cookie.HttpOnly = true;
          options.Cookie.SameSite = SameSiteMode.Lax;
          options.Events.OnValidatePrincipal = async context =>
          {
            var session = context.HttpContext.RequestServices.GetRequiredService<CurrentUserSession>();
            var request = context.HttpContext.Request;
            var activity = HttpMethods.IsGet(request.Method) &&
              !request.Path.StartsWithSegments("/_blazor", StringComparison.OrdinalIgnoreCase) &&
              context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<IAuthorizeData>() is not null;
            if (context.Principal is not null &&
                await session.ValidateAsync(context.Principal, activity, request.HttpContext.RequestAborted))
            {
              return;
            }

            context.RejectPrincipal();
          };
        });

    services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
      .Configure<IHostEnvironment, TimeProvider>((options, environment, clock) =>
      {
        options.TimeProvider = clock;
        options.Cookie.SecurePolicy = environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
      });

    services.AddAuthorization();
    services.AddCascadingAuthenticationState();

    services.AddSingleton<UserSessions>();
    services.AddSingleton<SignInIpLimit>();
    services.AddScoped<CurrentUserSession>();
    services.AddScoped<AuthenticationStateProvider, UserSessionAuthenticationStateProvider>();
    services.AddScoped<IWebAuthService, WebCookieAuthService>();

    AddAuthorizedUserRequest<GetUsersQuery, IReadOnlyList<GetUsersResponse>>(services);
    AddAuthorizedUserRequest<GetUserByIdQuery, GetUserByIdResponse>(services);
    AddAuthorizedUserRequest<ExportUsersXmlQuery, ExportFileResult>(services);
    AddAuthorizedUserRequest<AddUserCommand, AddUserResponse>(services);
    AddAuthorizedUserRequest<UpdateUserCommand, UpdateUserResponse>(services);
    AddAuthorizedUserRequest<DeleteUserCommand, bool>(services);
    return services;
  }

  private static void AddAuthorizedUserRequest<TRequest, TValue>(IServiceCollection services)
    where TRequest : IRequest<Result<TValue>>
  {
    services.AddTransient<IPipelineBehavior<TRequest, Result<TValue>>, UserManagementAuthorizationBehavior<TRequest, TValue>>();
  }
}
