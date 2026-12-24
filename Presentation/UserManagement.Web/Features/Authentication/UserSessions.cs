using Microsoft.Extensions.Caching.Memory;

namespace UserManagement.Web.Features.Authentication;

public sealed class UserSessions(TimeProvider clock) : IDisposable
{
  internal const string SessionClaim = "user-management:session";
  internal static readonly TimeSpan MaximumLifetime = TimeSpan.FromHours(8);
  private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);
  private const int MaximumSessions = 4096;

  private readonly object gate = new();
  private readonly MemoryCache entries = new(new MemoryCacheOptions { SizeLimit = MaximumSessions });

  internal Session? Start(Guid userId, string username, string credentialVersion)
  {
    lock (gate)
    {
      if (entries.Count >= MaximumSessions)
      {
        entries.Compact(0);
        if (entries.Count >= MaximumSessions)
        {
          return null;
        }
      }

      var now = clock.GetUtcNow();
      var session = new Session(Guid.NewGuid().ToString("N"), userId, username, credentialVersion, now + MaximumLifetime);
      Store(session, now);
      return session;
    }
  }

  internal Session? Find(ClaimsPrincipal principal)
  {
    var sessionId = principal.FindFirstValue(SessionClaim);
    if (sessionId is null)
    {
      return null;
    }

    lock (gate)
    {
      var session = FindActive(sessionId, clock.GetUtcNow());
      return session is not null &&
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) && userId == session.UserId &&
        string.Equals(principal.Identity?.Name, session.Username, StringComparison.Ordinal)
          ? session
          : null;
    }
  }

  internal bool Confirm(Session session, bool activity)
  {
    lock (gate)
    {
      var now = clock.GetUtcNow();
      if (FindActive(session.Id, now) != session)
      {
        return false;
      }

      if (activity)
      {
        Store(session, now);
      }

      return true;
    }
  }

  internal void End(string? sessionId)
  {
    if (sessionId is not null)
    {
      lock (gate)
      {
        entries.Remove(sessionId);
      }
    }
  }

  private Session? FindActive(string id, DateTimeOffset now)
  {
    if (!entries.TryGetValue<Session>(id, out var session) || session is null)
    {
      return null;
    }

    if (session.IdleUntil <= now || session.ExpiresAt <= now)
    {
      entries.Remove(id);
      return null;
    }

    return session;
  }

  private void Store(Session session, DateTimeOffset now)
  {
    var remaining = session.ExpiresAt - now;
    var lifetime = remaining < IdleTimeout ? remaining : IdleTimeout;
    session.IdleUntil = now + lifetime;
    entries.Set(session.Id, session, new MemoryCacheEntryOptions
    {
      AbsoluteExpirationRelativeToNow = lifetime,
      Priority = CacheItemPriority.NeverRemove,
      Size = 1
    });
  }

  public void Dispose() => entries.Dispose();

  internal sealed class Session(string id, Guid userId, string username, string credentialVersion, DateTimeOffset expiresAt)
  {
    public string Id { get; } = id;
    public Guid UserId { get; } = userId;
    public string Username { get; } = username;
    public string CredentialVersion { get; } = credentialVersion;
    public DateTimeOffset ExpiresAt { get; } = expiresAt;
    public DateTimeOffset IdleUntil { get; set; }
  }
}
