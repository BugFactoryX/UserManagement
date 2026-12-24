using System.Net;
using Microsoft.Extensions.Caching.Memory;

namespace UserManagement.Web.Features.Authentication;

internal sealed class SignInIpLimit(TimeProvider clock) : IDisposable
{
  private const int Limit = 10;
  private const int MaximumAddresses = 4096;
  private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

  private readonly object gate = new();
  private readonly MemoryCache counters = new(new MemoryCacheOptions { SizeLimit = MaximumAddresses });

  public bool TryAcquire(IPAddress? address)
  {
    var key = address?.IsIPv4MappedToIPv6 == true ? address.MapToIPv4() : address ?? IPAddress.None;
    lock (gate)
    {
      var now = clock.GetUtcNow();
      if (counters.TryGetValue<Counter>(key, out var counter) && counter is not null)
      {
        if (counter.ExpiresAt > now)
        {
          if (counter.Requests >= Limit)
          {
            return false;
          }

          counter.Requests++;
          return true;
        }

        counters.Remove(key);
      }

      if (counters.Count >= MaximumAddresses)
      {
        counters.Compact(0);
        if (counters.Count >= MaximumAddresses)
        {
          return false;
        }
      }

      counters.Set(key, new Counter(now + Window), new MemoryCacheEntryOptions
      {
        AbsoluteExpirationRelativeToNow = Window,
        Priority = CacheItemPriority.NeverRemove,
        Size = 1
      });
      return true;
    }
  }

  public void Dispose() => counters.Dispose();

  private sealed class Counter(DateTimeOffset expiresAt)
  {
    public DateTimeOffset ExpiresAt { get; } = expiresAt;
    public int Requests { get; set; } = 1;
  }
}
