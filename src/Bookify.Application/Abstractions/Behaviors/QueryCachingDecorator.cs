using Bookify.Application.Abstractions.Caching;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Bookify.Application.Abstractions.Behaviors;

internal sealed class QueryCachingDecorator<TQuery, TResponse>(
    IQueryHandler<TQuery, TResponse> innerHandler,
    ICacheService cacheService,
    ILogger<QueryCachingDecorator<TQuery, TResponse>> logger)
    : IQueryHandler<TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    public async Task<Result<TResponse>> Handle(
        TQuery query,
        CancellationToken cancellationToken)
    {
        if (query is not ICachedQuery cachedQuery)
        {
            return await innerHandler.Handle(query, cancellationToken);
        }

        CachedSuccess<TResponse>? cached = await cacheService.GetAsync<CachedSuccess<TResponse>>(
            cachedQuery.CacheKey,
            cancellationToken);

        string name = typeof(TQuery).Name;

        if (cached is not null)
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Cache hit for {Query}", name);
            }

            return cached.Value;
        }

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Cache miss for {Query}", name);
        }

        Result<TResponse> result = await innerHandler.Handle(query, cancellationToken);

        if (result is TResponse value)
        {
            await cacheService.SetAsync(
                cachedQuery.CacheKey,
                new CachedSuccess<TResponse>(value),
                cachedQuery.Expiration,
                cancellationToken);
        }

        return result;
    }
}

internal sealed record CachedSuccess<T>(T Value);
