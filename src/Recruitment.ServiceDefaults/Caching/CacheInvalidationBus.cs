using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Recruitment.ServiceDefaults.Caching;

/// <summary>
/// Узгодженість L1 між екземплярами через Redis pub/sub. Кожна інвалідація публікується в канал
/// <c>recruitment:cache:invalidations</c>; кожен екземпляр кожного сервісу підписаний на нього і прибирає ці ключі зі
/// своєї пам'яті (L1 інших реплік інакше жив би до кінця свого TTL). Ключі мають префікс сервісу, тож
/// <c>catalog:vacancy:1</c> у recruitment-api нічого не знайде; а Aggregator через <see cref="ICacheInvalidationListener"/>
/// за цими повідомленнями прибирає свої агреговані відповіді.
/// Без Redis (тести, запуск без Aspire) шина вимкнена: один процес — один L1, синхронізувати нічого.
/// </summary>
public sealed class CacheInvalidationBus(
    IServiceProvider services,
    IMemoryCache memory,
    CacheMetrics metrics,
    IOptions<TwoLevelCacheOptions> options,
    IHostEnvironment environment,
    Microsoft.Extensions.Configuration.IConfiguration configuration,
    ILogger<CacheInvalidationBus> logger) : BackgroundService
{
    public static readonly RedisChannel Channel = RedisChannel.Literal("recruitment:cache:invalidations");

    private readonly string _service = configuration["OTEL_SERVICE_NAME"] is { Length: > 0 } name ? name : environment.ApplicationName;
    private readonly string _origin = $"{environment.ApplicationName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
    private IConnectionMultiplexer? _redis;
    private ISubscriber? _subscriber;

    /// <summary>disabled / connecting / subscribed — для health check.</summary>
    public string State => _subscriber is not null ? "subscribed" : _redis is not null ? "connecting" : "disabled";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield(); // підключення до Redis — не на шляху старту застосунку

        _redis = services.GetService<IConnectionMultiplexer>();
        if (_redis is null)
        {
            logger.LogInformation("Redis is not configured: cross-instance L1 invalidation is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var subscriber = _redis.GetSubscriber();
                await subscriber.SubscribeAsync(Channel, (_, message) => OnMessage(message));
                _subscriber = subscriber;
                logger.LogInformation("Subscribed to cache invalidation channel {Channel} as {Origin}",
                    Channel.ToString(), _origin);
                return; // після обриву з'єднання StackExchange.Redis відновлює підписки сам
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Could not subscribe to {Channel}; retrying in 5 s", Channel.ToString());
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    /// <summary>Повідомити інші екземпляри й сервіси. Збій Redis не ламає запит: їхні копії зникнуть за TTL.</summary>
    public async Task PublishAsync(IReadOnlyCollection<string> keys, string reason)
    {
        if (_subscriber is null || _redis is not { IsConnected: true })
        {
            return;
        }

        var message = JsonSerializer.Serialize(new InvalidationMessage(_origin, _service, reason, keys));
        try
        {
            await _subscriber.PublishAsync(Channel, message).WaitAsync(options.Value.L2Timeout);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Could not publish invalidation of {CacheKeys}; other instances will drop their L1 copies by TTL", keys);
        }
    }

    private void OnMessage(RedisValue value)
    {
        InvalidationMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<InvalidationMessage>(value.ToString());
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Ignoring malformed cache invalidation message");
            return;
        }

        if (message is null || message.Origin == _origin)
        {
            return; // власні повідомлення: L1 уже очищено синхронно
        }

        var removed = 0;
        foreach (var key in message.Keys)
        {
            if (memory.TryGetValue(key, out _))
            {
                memory.Remove(key);
                removed++;
            }
        }

        if (removed > 0)
        {
            metrics.Invalidated(removed, message.Reason, remote: true);
            logger.LogDebug("Remote cache invalidation from {OriginService}: {CacheKeys}, reason {Reason}",
                message.Service, message.Keys, message.Reason);
        }

        // Слухачі (Aggregator) — асинхронно, щоб не блокувати потік обробки повідомлень Redis.
        var listeners = services.GetServices<ICacheInvalidationListener>().ToList();
        if (listeners.Count > 0)
        {
            _ = NotifyAsync(listeners, message);
        }
    }

    private async Task NotifyAsync(List<ICacheInvalidationListener> listeners, InvalidationMessage message)
    {
        foreach (var listener in listeners)
        {
            try
            {
                await listener.OnInvalidatedAsync(message.Keys, $"{message.Service}: {message.Reason}", CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Cache invalidation listener {Listener} failed", listener.GetType().Name);
            }
        }
    }

    private sealed record InvalidationMessage(string Origin, string Service, string Reason, IReadOnlyCollection<string> Keys);
}
