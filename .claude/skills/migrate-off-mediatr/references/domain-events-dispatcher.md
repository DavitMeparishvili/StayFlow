# Domain events dispatcher

Replaces MediatR's `IPublisher` for the outbox. Add these under `src/Bookify.Infrastructure/DomainEvents/`.

## IDomainEventsDispatcher.cs

```csharp
using Bookify.Domain.Abstractions;

namespace Bookify.Infrastructure.DomainEvents;

public interface IDomainEventsDispatcher
{
    Task DispatchAsync(
        IEnumerable<IDomainEvent> domainEvents,
        CancellationToken cancellationToken = default);
}
```

## DomainEventsDispatcher.cs

```csharp
using System.Collections.Concurrent;
using Bookify.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Bookify.Infrastructure.DomainEvents;

internal sealed class DomainEventsDispatcher(IServiceProvider serviceProvider)
    : IDomainEventsDispatcher
{
    private static readonly ConcurrentDictionary<Type, Type> HandlerTypeDictionary = new();
    private static readonly ConcurrentDictionary<Type, Type> WrapperTypeDictionary = new();

    public async Task DispatchAsync(
        IEnumerable<IDomainEvent> domainEvents,
        CancellationToken cancellationToken = default)
    {
        foreach (IDomainEvent domainEvent in domainEvents)
        {
            using IServiceScope scope = serviceProvider.CreateScope();

            Type domainEventType = domainEvent.GetType();

            Type handlerType = HandlerTypeDictionary.GetOrAdd(
                domainEventType,
                eventType => typeof(IDomainEventHandler<>).MakeGenericType(eventType));

            IEnumerable<object?> handlers = scope.ServiceProvider.GetServices(handlerType);

            foreach (object? handler in handlers)
            {
                if (handler is null)
                {
                    continue;
                }

                HandlerWrapper wrapper = HandlerWrapper.Create(handler, domainEventType);

                await wrapper.Handle(domainEvent, cancellationToken);
            }
        }
    }

    private abstract class HandlerWrapper
    {
        public abstract Task Handle(
            IDomainEvent domainEvent,
            CancellationToken cancellationToken);

        public static HandlerWrapper Create(object handler, Type domainEventType)
        {
            Type wrapperType = WrapperTypeDictionary.GetOrAdd(
                domainEventType,
                eventType => typeof(HandlerWrapper<>).MakeGenericType(eventType));

            return (HandlerWrapper)Activator.CreateInstance(wrapperType, handler)!;
        }
    }

    private sealed class HandlerWrapper<T>(object handler) : HandlerWrapper
        where T : IDomainEvent
    {
        private readonly IDomainEventHandler<T> _handler = (IDomainEventHandler<T>)handler;

        public override async Task Handle(
            IDomainEvent domainEvent,
            CancellationToken cancellationToken)
        {
            await _handler.Handle((T)domainEvent, cancellationToken);
        }
    }
}
```

## Registration

In `Infrastructure/DependencyInjection.AddInfrastructure`:

```csharp
services.AddTransient<IDomainEventsDispatcher, DomainEventsDispatcher>();
```

## Outbox usage

In `ProcessOutboxMessagesJob`, replace `IPublisher` with the dispatcher:

```csharp
using Bookify.Infrastructure.DomainEvents;

private readonly IDomainEventsDispatcher _domainEventsDispatcher;

// ...
await _domainEventsDispatcher.DispatchAsync([domainEvent], context.CancellationToken);
```

Domain-event handlers in Application implement `IDomainEventHandler<TEvent>` (not `INotificationHandler<TEvent>`) and are registered by the Scrutor scan in `AddApplication`.

Keep the outbox semantics unchanged: the event is written in the same transaction as the aggregate, and the Quartz job marks `processed_on_utc` or `error` after dispatch.
