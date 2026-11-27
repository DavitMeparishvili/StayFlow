# Decorators replacing MediatR pipeline behaviors

Create these in `src/Bookify.Application/Abstractions/Behaviors/`. They keep Bookify's existing HTTP contract: validation throws `ValidationException`, which the API middleware turns into 400 ProblemDetails.

## ValidationDecorator.cs

```csharp
using Bookify.Application.Abstractions.Messaging;
using Bookify.Application.Exceptions;
using Bookify.Domain.Abstractions;
using FluentValidation;
using FluentValidation.Results;

namespace Bookify.Application.Abstractions.Behaviors;

internal static class ValidationDecorator
{
    internal sealed class CommandBaseHandler<TCommand>(
        ICommandHandler<TCommand> innerHandler,
        IEnumerable<IValidator<TCommand>> validators)
        : ICommandHandler<TCommand>
        where TCommand : ICommand
    {
        public async Task<Result> Handle(TCommand command, CancellationToken cancellationToken)
        {
            await ValidateAsync(command, validators, cancellationToken);

            return await innerHandler.Handle(command, cancellationToken);
        }
    }

    internal sealed class CommandHandler<TCommand, TResponse>(
        ICommandHandler<TCommand, TResponse> innerHandler,
        IEnumerable<IValidator<TCommand>> validators)
        : ICommandHandler<TCommand, TResponse>
        where TCommand : ICommand<TResponse>
    {
        public async Task<Result<TResponse>> Handle(
            TCommand command,
            CancellationToken cancellationToken)
        {
            await ValidateAsync(command, validators, cancellationToken);

            return await innerHandler.Handle(command, cancellationToken);
        }
    }

    private static async Task ValidateAsync<TCommand>(
        TCommand command,
        IEnumerable<IValidator<TCommand>> validators,
        CancellationToken cancellationToken)
    {
        if (!validators.Any())
        {
            return;
        }

        var context = new ValidationContext<TCommand>(command);

        ValidationResult[] results = await Task.WhenAll(
            validators.Select(validator => validator.ValidateAsync(context, cancellationToken)));

        List<ValidationError> errors = results
            .Where(result => !result.IsValid)
            .SelectMany(result => result.Errors)
            .Select(failure => new ValidationError(failure.PropertyName, failure.ErrorMessage))
            .ToList();

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }
}
```

## LoggingDecorator.cs

```csharp
using Bookify.Application.Abstractions.Messaging;
using Bookify.Domain.Abstractions;
using Microsoft.Extensions.Logging;
using Serilog.Context;

namespace Bookify.Application.Abstractions.Behaviors;

internal static class LoggingDecorator
{
    internal sealed class CommandBaseHandler<TCommand>(
        ICommandHandler<TCommand> innerHandler,
        ILogger<CommandBaseHandler<TCommand>> logger)
        : ICommandHandler<TCommand>
        where TCommand : ICommand
    {
        public async Task<Result> Handle(TCommand command, CancellationToken cancellationToken)
        {
            string name = typeof(TCommand).Name;

            logger.LogInformation("Executing command {Command}", name);

            Result result = await innerHandler.Handle(command, cancellationToken);

            if (result.IsSuccess)
            {
                logger.LogInformation("Command {Command} processed successfully", name);
            }
            else
            {
                using (LogContext.PushProperty("Error", result.Error, true))
                {
                    logger.LogError("Command {Command} processed with error", name);
                }
            }

            return result;
        }
    }

    internal sealed class CommandHandler<TCommand, TResponse>(
        ICommandHandler<TCommand, TResponse> innerHandler,
        ILogger<CommandHandler<TCommand, TResponse>> logger)
        : ICommandHandler<TCommand, TResponse>
        where TCommand : ICommand<TResponse>
    {
        public async Task<Result<TResponse>> Handle(
            TCommand command,
            CancellationToken cancellationToken)
        {
            string name = typeof(TCommand).Name;

            logger.LogInformation("Executing command {Command}", name);

            Result<TResponse> result = await innerHandler.Handle(command, cancellationToken);

            if (result.IsSuccess)
            {
                logger.LogInformation("Command {Command} processed successfully", name);
            }
            else
            {
                using (LogContext.PushProperty("Error", result.Error, true))
                {
                    logger.LogError("Command {Command} processed with error", name);
                }
            }

            return result;
        }
    }

    internal sealed class QueryHandler<TQuery, TResponse>(
        IQueryHandler<TQuery, TResponse> innerHandler,
        ILogger<QueryHandler<TQuery, TResponse>> logger)
        : IQueryHandler<TQuery, TResponse>
        where TQuery : IQuery<TResponse>
    {
        public async Task<Result<TResponse>> Handle(
            TQuery query,
            CancellationToken cancellationToken)
        {
            string name = typeof(TQuery).Name;

            logger.LogInformation("Executing query {Query}", name);

            Result<TResponse> result = await innerHandler.Handle(query, cancellationToken);

            if (result.IsSuccess)
            {
                logger.LogInformation("Query {Query} processed successfully", name);
            }
            else
            {
                using (LogContext.PushProperty("Error", result.Error, true))
                {
                    logger.LogError("Query {Query} processed with error", name);
                }
            }

            return result;
        }
    }
}
```

## QueryCachingDecorator.cs

Port of `QueryCachingBehavior`. Caches the whole `Result<TResponse>` with the same key and expiration the query already exposes.

```csharp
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

        Result<TResponse>? cachedResult = await cacheService.GetAsync<Result<TResponse>>(
            cachedQuery.CacheKey,
            cancellationToken);

        string name = typeof(TQuery).Name;

        if (cachedResult is not null)
        {
            logger.LogInformation("Cache hit for {Query}", name);

            return cachedResult;
        }

        logger.LogInformation("Cache miss for {Query}", name);

        Result<TResponse> result = await innerHandler.Handle(query, cancellationToken);

        if (result.IsSuccess)
        {
            await cacheService.SetAsync(
                cachedQuery.CacheKey,
                result,
                cachedQuery.Expiration,
                cancellationToken);
        }

        return result;
    }
}
```

Register caching before logging so logging remains the outermost wrapper:

```csharp
services.Decorate(typeof(IQueryHandler<,>), typeof(QueryCachingDecorator<,>));
services.Decorate(typeof(IQueryHandler<,>), typeof(LoggingDecorator.QueryHandler<,>));
```

Do not delete `QueryCachingBehavior.cs` until this decorator is registered and the cached `GetBookingQuery` still hits the cache. The existing `ConfirmBooking`/`CancelBooking` commands do not invalidate `bookings-{id}`; add the missing `ICacheService.RemoveAsync` while you are in those slices.
