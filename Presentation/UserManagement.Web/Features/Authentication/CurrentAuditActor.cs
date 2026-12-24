using UserManagement.Application.Abstractions.Persistence;

namespace UserManagement.Web.Features.Authentication;

internal sealed class CurrentAuditActor : IUserAuditActor
{
  private readonly AsyncLocal<string?> actorName = new();

  public string? UserName => actorName.Value;

  internal async Task<T> RunAsAsync<T>(string userName, Func<Task<T>> action)
  {
    var previous = actorName.Value;
    actorName.Value = userName;
    try
    {
      return await action();
    }
    finally
    {
      actorName.Value = previous;
    }
  }
}
