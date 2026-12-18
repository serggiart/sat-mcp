using System.Collections.Concurrent;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Infrastructure.Sat;

/// <summary>
/// Coordinador singleton para consultas al servicio SOAP del SAT:
/// provee caché TTL en memoria por (Uuid, Total, RfcEmisor, RfcReceptor),
/// deduplicación single-flight por clave en vuelo y control de concurrencia mediante <see cref="SemaphoreSlim"/>.
/// </summary>
public sealed class SatEstatusCoordinator : ISatEstatusCoordinator, IDisposable
{
    private readonly SatConsultaOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _semaphore;
    private readonly ConcurrentDictionary<SatConsultaCacheKey, CacheEntry> _cache = new();
    private readonly ConcurrentDictionary<SatConsultaCacheKey, Lazy<Task<EstatusSatResultado>>> _inFlight = new();
    private readonly Lock _evictionLock = new();
    private long _sequence;
    private bool _disposed;

    public SatEstatusCoordinator(SatConsultaOptions options, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _timeProvider = timeProvider ?? TimeProvider.System;
        var maxConcurrency = Math.Max(1, options.MaxConcurrentRequests);
        _semaphore = new SemaphoreSlim(maxConcurrency, maxConcurrency);
    }

    public async Task<EstatusSatResultado> ConsultarConControlAsync(
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        string expresionImpresa,
        ISatConsultaClient client,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(client);
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedUuid = uuid.Trim().ToUpperInvariant();
        var normalizedEmisor = rfcEmisor.Trim().ToUpperInvariant();
        var normalizedReceptor = rfcReceptor.Trim().ToUpperInvariant();

        var key = new SatConsultaCacheKey(
            normalizedUuid,
            total,
            normalizedEmisor,
            normalizedReceptor);

        if (TryGetValidCacheEntry(key, out var cached))
        {
            return cached with { DesdeCache = true };
        }

        Lazy<Task<EstatusSatResultado>>? createdLazy = null;
        createdLazy = new Lazy<Task<EstatusSatResultado>>(() =>
            ExecuteSingleFlightAsync(
                key,
                normalizedUuid,
                normalizedEmisor,
                normalizedReceptor,
                total,
                expresionImpresa,
                client,
                createdLazy!));

        var activeLazy = _inFlight.GetOrAdd(key, createdLazy);
        return await activeLazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<EstatusSatResultado> ExecuteSingleFlightAsync(
        SatConsultaCacheKey key,
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        string expresionImpresa,
        ISatConsultaClient client,
        Lazy<Task<EstatusSatResultado>> selfLazy)
    {
        var acquired = false;
        try
        {
            await _semaphore.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            acquired = true;

            if (TryGetValidCacheEntry(key, out var cached))
            {
                return cached with { DesdeCache = true };
            }

            var resultado = await client.ConsultarEstatusAsync(
                uuid,
                rfcEmisor,
                rfcReceptor,
                total,
                expresionImpresa,
                CancellationToken.None).ConfigureAwait(false);

            if (resultado.ConsultaExitosa && _options.CacheTtlMinutes > 0)
            {
                StoreInCache(key, resultado);
            }

            return resultado with { DesdeCache = false };
        }
        finally
        {
            if (acquired)
            {
                try
                {
                    _semaphore.Release();
                }
                catch (ObjectDisposedException)
                {
                }
            }

            _inFlight.TryRemove(new KeyValuePair<SatConsultaCacheKey, Lazy<Task<EstatusSatResultado>>>(key, selfLazy));
        }
    }

    private bool TryGetValidCacheEntry(SatConsultaCacheKey key, out EstatusSatResultado resultado)
    {
        if (_options.CacheTtlMinutes <= 0)
        {
            resultado = default!;
            return false;
        }

        if (_cache.TryGetValue(key, out var entry))
        {
            if (entry.ExpiresAtUtc > _timeProvider.GetUtcNow())
            {
                resultado = entry.Resultado;
                return true;
            }

            _cache.TryRemove(new KeyValuePair<SatConsultaCacheKey, CacheEntry>(key, entry));
        }

        resultado = default!;
        return false;
    }

    private void StoreInCache(SatConsultaCacheKey key, EstatusSatResultado resultado)
    {
        var maxEntries = _options.MaxCacheEntries;
        if (maxEntries <= 0)
        {
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(_options.CacheTtlMinutes);
        var seq = Interlocked.Increment(ref _sequence);
        var entry = new CacheEntry(resultado with { DesdeCache = false }, expiresAt, seq);

        _cache[key] = entry;

        if (_cache.Count > maxEntries)
        {
            lock (_evictionLock)
            {
                if (_cache.Count <= maxEntries)
                {
                    return;
                }

                var currentNow = _timeProvider.GetUtcNow();
                foreach (var kv in _cache)
                {
                    if (kv.Value.ExpiresAtUtc <= currentNow)
                    {
                        _cache.TryRemove(new KeyValuePair<SatConsultaCacheKey, CacheEntry>(kv.Key, kv.Value));
                    }
                }

                while (_cache.Count > maxEntries)
                {
                    SatConsultaCacheKey? oldestKey = null;
                    CacheEntry? oldestEntry = null;
                    var minSeq = long.MaxValue;

                    foreach (var kv in _cache)
                    {
                        if (kv.Value.CreatedSequence < minSeq)
                        {
                            minSeq = kv.Value.CreatedSequence;
                            oldestKey = kv.Key;
                            oldestEntry = kv.Value;
                        }
                    }

                    if (oldestKey is null || oldestEntry is null)
                    {
                        break;
                    }

                    _cache.TryRemove(new KeyValuePair<SatConsultaCacheKey, CacheEntry>(oldestKey.Value, oldestEntry));
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _semaphore.Dispose();
    }

    private readonly record struct SatConsultaCacheKey(
        string Uuid,
        decimal Total,
        string RfcEmisor,
        string RfcReceptor);

    private sealed record CacheEntry(
        EstatusSatResultado Resultado,
        DateTimeOffset ExpiresAtUtc,
        long CreatedSequence);
}
