using Microsoft.Extensions.DependencyInjection;
using UserManagement.Infrastructure.Persistence.Seeding;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace UserManagement.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
  public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration,
    bool seedDemoUsers = false)
  {
    var fileDbSection = configuration.GetSection("FileDb");
    services.AddOptions<FileDbOptions>()
      .Bind(fileDbSection)
      .Validate(o => !string.IsNullOrWhiteSpace(o.CredentialsPath), "FileDb:CredentialsPath is missing.")
      .Validate(o => !string.IsNullOrWhiteSpace(o.UsersPath), "FileDb:UsersPath is missing.")
      .Validate(o => !string.IsNullOrWhiteSpace(o.UserAuditPath), "FileDb:UserAuditPath is missing.")
      .Validate(o => !string.IsNullOrWhiteSpace(o.Delimiter), "FileDb:Delimiter is missing.")
      .Validate(o => o.Delimiter is not null && o.Delimiter.IndexOfAny(['\r', '\n', '\0']) < 0,
        "FileDb:Delimiter must not contain a line break or a null character.")
      .Validate(o => string.IsNullOrWhiteSpace(o.CredentialsPath) || string.IsNullOrWhiteSpace(o.UsersPath) ||
        string.IsNullOrWhiteSpace(o.UserAuditPath) || FileDbPairWrite.HasDistinctPaths(o),
        "FileDb data, backup and recovery paths must be distinct.")
      .Validate(_ => fileDbSection["Encoding"] is null ||
        string.Equals(fileDbSection["Encoding"]?.Trim(), "utf-8", StringComparison.OrdinalIgnoreCase),
        "FileDb:Encoding supports utf-8.")
      .ValidateOnStart();

    services.PostConfigure<FileDbOptions>(o =>
    {
      o.CredentialsPath = NormalizeFilePath(o.CredentialsPath, nameof(o.CredentialsPath));
      o.UsersPath = NormalizeFilePath(o.UsersPath, nameof(o.UsersPath));
      o.UserAuditPath = NormalizeFilePath(o.UserAuditPath, nameof(o.UserAuditPath));
    });

    services.AddSingleton<ICsvSerializer<CredentialRecord>>(sp => new CredentialsCsvSerializer(sp.GetRequiredService<IOptions<FileDbOptions>>().Value.Delimiter));
    services.AddSingleton<ICsvSerializer<UserProfileRecord>>(sp => new UsersCsvSerializer(sp.GetRequiredService<IOptions<FileDbOptions>>().Value.Delimiter));
    services.AddSingleton<ICsvSerializer<UserAuditRecord>>(sp => new AuditCsvSerializer(sp.GetRequiredService<IOptions<FileDbOptions>>().Value.Delimiter));
    services.TryAddSingleton(TimeProvider.System);
    services.AddSingleton<IPasswordHasher, PasswordHasher>();
    services.AddSingleton<LoginFailureLimiter>();
    services.AddSingleton<IFileDbContext, FileDbContext>();
    services.AddScoped<IAuthenticationService, FileAuthenticationService>();
    services.AddScoped<IFileUserRepository, FileUserRepository>();
    services.AddScoped<IFileAuditWriter, FileAuditWriter>();
    services.AddScoped<IFileCredentialRepository, FileCredentialRepository>();
    services.AddScoped<ISeedGenerator, SeedGenerator>();
    services.AddHostedService(provider =>
      new SeedDataHostedService(provider.GetRequiredService<IServiceScopeFactory>(), seedDemoUsers));

    return services;
  }

  private static string NormalizeFilePath(string path, string key)
  {
    if (string.IsNullOrWhiteSpace(path))
      return path;

    try
    {
      var fullPath = Path.GetFullPath(path, AppContext.BaseDirectory);
      if (!Path.EndsInDirectorySeparator(fullPath) && !Directory.Exists(fullPath))
      {
        for (var parent = Path.GetDirectoryName(fullPath); parent is not null; parent = Path.GetDirectoryName(parent))
        {
          if (Directory.Exists(parent))
            return fullPath;
          if (File.Exists(parent))
            break;
        }
      }
    }
    catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
    {
    }

    throw new OptionsValidationException(Microsoft.Extensions.Options.Options.DefaultName, typeof(FileDbOptions),
      [$"FileDb:{key} must name a valid file path."]);
  }
}
