namespace UserManagement.Application.DependencyInjection;

public static class ServiceCollectionExtensions
{
  public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
  {
    var applicationAssembly = typeof(AssemblyMarker).Assembly;
    services.AddMediatR(cfg =>
    {
      cfg.RegisterServicesFromAssembly(applicationAssembly);
      cfg.LicenseKey = configuration["MediatR:LicenseKey"];
    });
    services.AddValidatorsFromAssembly(applicationAssembly);

    services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

    return services;
  }
}
