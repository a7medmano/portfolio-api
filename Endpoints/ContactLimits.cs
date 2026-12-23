using Microsoft.Extensions.Caching.Memory;

namespace PortfolioApi.Endpoints;

/// <summary>
/// Counts accepted contact submissions per caller and window.
///
/// The route-level limiter counts every attempt, which is right for probing but wrong
/// for a visitor who mistypes their address a few times: five typos locked a real
/// client out for ten minutes. So attempts get a high ceiling and only a message that
/// is actually accepted counts against the five-per-window budget.
/// </summary>
public sealed class ContactLimits
{
    public const int AcceptedPerWindow = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private readonly IMemoryCache _cache;

    public ContactLimits(IMemoryCache cache) => _cache = cache;

    private static string Key(string caller) => $"contact-accepted:{caller}";

    public (bool Allowed, int Remaining, int ResetSeconds) TryAccept(string caller)
    {
        var key = Key(caller);
        var now = DateTimeOffset.UtcNow;
        var window = _cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Window;
            return new Bucket(now, 0);
        })!;

        var reset = Math.Max(0, (int)Math.Ceiling((window.StartedAt + Window - now).TotalSeconds));
        if (window.Count >= AcceptedPerWindow)
            return (false, 0, reset == 0 ? (int)Window.TotalSeconds : reset);

        window.Count += 1;
        _cache.Set(key, window, window.StartedAt + Window);
        return (true, Math.Max(0, AcceptedPerWindow - window.Count), reset == 0 ? (int)Window.TotalSeconds : reset);
    }

    /// <summary>What the caller has left, without spending anything.</summary>
    public (int Remaining, int ResetSeconds) Peek(string caller)
    {
        if (!_cache.TryGetValue(Key(caller), out Bucket? window) || window is null)
            return (AcceptedPerWindow, (int)Window.TotalSeconds);

        var reset = Math.Max(0, (int)Math.Ceiling((window.StartedAt + Window - DateTimeOffset.UtcNow).TotalSeconds));
        return (Math.Max(0, AcceptedPerWindow - window.Count), reset == 0 ? (int)Window.TotalSeconds : reset);
    }

    private sealed class Bucket
    {
        public Bucket(DateTimeOffset startedAt, int count)
        {
            StartedAt = startedAt;
            Count = count;
        }

        public DateTimeOffset StartedAt { get; }
        public int Count { get; set; }
    }
}
