using UserManagement.Application.Features.Users.Commands.Update;
using UserManagement.Application.Features.Users.Queries.GetAll;
using UserManagement.Application.Features.Users.Queries.GetById;
using UserManagement.Application.Features.Users.Queries.ExportUsersXml;
using UserManagement.Application.Features.Users.Commands.Create;
using UserManagement.Application.Features.Users.Commands.Delete;
using Microsoft.AspNetCore.Authorization;
using UserManagement.Application.Abstractions.Persistence;
using UserManagement.Infrastructure.Persistence.Options;
using Microsoft.AspNetCore.Components.Authorization;

namespace UserManagement.Web.DependencyInjection;

public static class ServiceCollectionExtensions
{
  public static IServiceCollection AddWeb(this IServiceCollection services)
  {
    services.AddHttpContextAccessor();
    services.AddOptions<FileDbOptions>()
      .Validate<IWebHostEnvironment>((options, environment) =>
        !IsInsideWebRoot(options.CredentialsPath, environment.WebRootPath) &&
        !IsInsideWebRoot(options.UsersPath, environment.WebRootPath) &&
        !IsInsideWebRoot(options.UserAuditPath, environment.WebRootPath),
        "FileDb data paths must be outside the public web root.");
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
    services.AddScoped<CurrentAuditActor>();
    services.AddScoped<IUserAuditActor>(sp => sp.GetRequiredService<CurrentAuditActor>());
    services.AddScoped<AuthenticationStateProvider, UserSessionAuthenticationStateProvider>();
    services.AddScoped<IWebAuthService, WebCookieAuthService>();

    AddAuthorizedUserRequest<GetUsersQuery, IReadOnlyList<GetUsersResponse>>(services);
    AddAuthorizedUserRequest<GetUserByIdQuery, GetUserByIdResponse>(services);
    AddAuthorizedUserRequest<ExportUsersXmlQuery, ExportFileResult>(services);
    AddAuthorizedUserRequest<CreateUserCommand, CreateUserResponse>(services);
    AddAuthorizedUserRequest<UpdateUserCommand, UpdateUserResponse>(services);
    AddAuthorizedUserRequest<DeleteUserCommand, bool>(services);
    return services;
  }

  private static bool IsInsideWebRoot(string path, string? webRoot)
  {
    if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(webRoot))
    {
      return false;
    }

    var relative = Path.GetRelativePath(Path.GetFullPath(webRoot), Path.GetFullPath(path));
    return !Path.IsPathRooted(relative) && relative != ".." &&
      !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
  }

  private static void AddAuthorizedUserRequest<TRequest, TValue>(IServiceCollection services)
    where TRequest : IRequest<Result<TValue>>
  {
    services.AddTransient<IPipelineBehavior<TRequest, Result<TValue>>, UserManagementAuthorizationBehavior<TRequest, TValue>>();
  }
}
