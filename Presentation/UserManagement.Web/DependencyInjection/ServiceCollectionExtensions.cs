using UserManagement.Application.Features.Users.Commands.Add;
using UserManagement.Application.Features.Users.Commands.Delete;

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
          options.AccessDeniedPath = "/login";
          options.AccessDeniedPath = "/access-denied";
          options.SlidingExpiration = true;
        });

    services.AddAuthorization();
    services.AddCascadingAuthenticationState();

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
