namespace UserManagement.Infrastructure.Authentication;

public sealed class LoginFailureLimiter(TimeProvider clock)
{
  private const int AttemptLimit = 5;
  private const int MaximumTrackedAccounts = 4096;
  private static readonly TimeSpan AttemptWindow = TimeSpan.FromMinutes(5);

  private readonly object gate = new();
  private readonly Dictionary<Guid, Attempts> accounts = new();
  private DateTimeOffset nextCleanup;

  internal bool? Verify(Guid userId, Func<bool> verify)
  {
    Attempts attempts;
    lock (gate)
    {
      var now = clock.GetUtcNow();
      if (now >= nextCleanup)
      {
        var expired = accounts.Where(x => x.Value.InFlight == 0 && x.Value.ExpiresAt <= now)
          .Select(x => x.Key).ToArray();
        foreach (var id in expired)
        {
          accounts.Remove(id);
        }

        nextCleanup = now.AddSeconds(15);
      }

      if (!accounts.TryGetValue(userId, out var current))
      {
        if (accounts.Count >= MaximumTrackedAccounts)
        {
          return null;
        }

        current = new Attempts();
        accounts.Add(userId, current);
      }

      attempts = current;
      if (attempts.ExpiresAt <= now)
      {
        attempts.Failures = 0;
      }

      if (attempts.Failures + attempts.InFlight >= AttemptLimit)
      {
        return null;
      }

      attempts.InFlight++;
    }

    bool? verified = null;
    try
    {
      verified = verify();
      return verified;
    }
    finally
    {
      lock (gate)
      {
        attempts.InFlight--;
        if (verified == true)
        {
          attempts.Failures = 0;
        }
        else if (verified == false)
        {
          var now = clock.GetUtcNow();
          attempts.Failures = attempts.ExpiresAt <= now ? 1 : attempts.Failures + 1;
          attempts.ExpiresAt = now + AttemptWindow;
        }

        if (attempts.InFlight == 0 && attempts.Failures == 0)
        {
          accounts.Remove(userId);
        }
      }
    }
  }

  private sealed class Attempts
  {
    public int Failures { get; set; }
    public int InFlight { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
  }
}
