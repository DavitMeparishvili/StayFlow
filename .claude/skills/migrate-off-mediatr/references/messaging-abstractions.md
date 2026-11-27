# Project-owned messaging abstractions

These replace the MediatR-derived interfaces. Keep the four messaging files in `src/Bookify.Application/Abstractions/Messaging/`; put the domain-event interfaces in `src/Bookify.Domain/Abstractions/`.

## ICommand.cs

```csharp
namespace Bookify.Application.Abstractions.Messaging;

public interface ICommand;

public interface ICommand<TResponse>;
```

## ICommandHandler.cs

```csharp
using Bookify.Domain.Abstractions;

namespace Bookify.Application.Abstractions.Messaging;

public interface ICommandHandler<in TCommand>
    where TCommand : ICommand
{
    Task<Result> Handle(TCommand command, CancellationToken cancellationToken);
}

public interface ICommandHandler<in TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    Task<Result<TResponse>> Handle(TCommand command, CancellationToken cancellationToken);
}
```

## IQuery.cs

```csharp
namespace Bookify.Application.Abstractions.Messaging;

public interface IQuery<TResponse>;
```

## IQueryHandler.cs

```csharp
using Bookify.Domain.Abstractions;

namespace Bookify.Application.Abstractions.Messaging;

public interface IQueryHandler<in TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    Task<Result<TResponse>> Handle(TQuery query, CancellationToken cancellationToken);
}
```

## IDomainEvent.cs

```csharp
namespace Bookify.Domain.Abstractions;

public interface IDomainEvent;
```

## IDomainEventHandler.cs

```csharp
namespace Bookify.Domain.Abstractions;

public interface IDomainEventHandler<in TDomainEvent>
    where TDomainEvent : IDomainEvent
{
    Task Handle(TDomainEvent domainEvent, CancellationToken cancellationToken);
}
```

`ICachedQuery<TResponse>` in `Application/Abstractions/Caching/` already derives from `IQuery<TResponse>` and the non-generic `ICachedQuery`; it keeps working once `IQuery<TResponse>` loses its MediatR base.

## What disappears

- `IBaseCommand` — replace `typeof(IBaseCommand).Assembly` in `test/Bookify.ArchitectureTests/Infrastructure/BaseTest.cs` with `typeof(ICommand).Assembly`.
- Every `using MediatR;`.
- `IRequest`, `IRequestHandler`, `INotification`, `INotificationHandler`, `ISender`, `IPublisher`, `IPipelineBehavior`.
