---
name: migrate-off-mediatr
description: Use when removing MediatR from Bookify, replacing its CQRS pipeline with project-owned command/query handlers, Scrutor decorators, and a domain-event dispatcher.
argument-hint: [optional scope, e.g. "all of Bookify" or one feature]
---

# Migrate Bookify off MediatR

MediatR is no longer free. Move to the same style as the `clean-architecture` reference: project-owned messaging interfaces, `internal sealed` handlers discovered by Scrutor, decorators for validation/logging/caching, and a project-owned domain-event dispatcher. Do this as one deliberate migration; do not mix MediatR and custom dispatch in the same path.

## Inventory first

```bash
grep -rn "MediatR\|IRequest\|IRequestHandler\|INotification\|INotificationHandler\|ISender\|IPublisher\|IPipelineBehavior\|AddMediatR" src test --include="*.cs" --include="*.csproj"
```

Expected hotspots in Bookify:

- `src/Bookify.Domain/Bookify.Domain.csproj` (`MediatR.Contracts`)
- `src/Bookify.Domain/Abstractions/IDomainEvent.cs`
- `src/Bookify.Application/Bookify.Application.csproj` (`MediatR`)
- `src/Bookify.Application/Abstractions/Messaging/*`
- `src/Bookify.Application/Abstractions/Behaviors/*`
- `src/Bookify.Application/DependencyInjection.cs`
- `src/Bookify.Application/Bookings/ReserveBooking/BookingReservedDomainEventHandler.cs`
- `src/Bookify.Api/Controllers/**` (`ISender`)
- `src/Bookify.Infrastructure/Outbox/ProcessOutboxMessagesJob.cs` (`IPublisher`)
- `test/Bookify.Application.IntegrationTests/Infrastructure/BaseIntegrationTest.cs` (`ISender`)

## 1. Project-owned messaging interfaces

Replace the MediatR-derived interfaces in `src/Bookify.Application/Abstractions/Messaging/`. Keep the four files. Full definitions: [references/messaging-abstractions.md](references/messaging-abstractions.md).

`ICommand.cs`:

```csharp
namespace Bookify.Application.Abstractions.Messaging;

public interface ICommand;

public interface ICommand<TResponse>;
```

`ICommandHandler.cs`:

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

`IQuery.cs`:

```csharp
namespace Bookify.Application.Abstractions.Messaging;

public interface IQuery<TResponse>;
```

`IQueryHandler.cs`:

```csharp
using Bookify.Domain.Abstractions;

namespace Bookify.Application.Abstractions.Messaging;

public interface IQueryHandler<in TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    Task<Result<TResponse>> Handle(TQuery query, CancellationToken cancellationToken);
}
```

Delete `IBaseCommand` and every `using MediatR;`. The validation/logging decorators below apply to command handlers, so the marker is no longer needed.

## 2. Project-owned domain events

`src/Bookify.Domain/Abstractions/IDomainEvent.cs`:

```csharp
namespace Bookify.Domain.Abstractions;

public interface IDomainEvent;
```

Add `src/Bookify.Domain/Abstractions/IDomainEventHandler.cs`:

```csharp
namespace Bookify.Domain.Abstractions;

public interface IDomainEventHandler<in TDomainEvent>
    where TDomainEvent : IDomainEvent
{
    Task Handle(TDomainEvent domainEvent, CancellationToken cancellationToken);
}
```

Replace `INotificationHandler<T>` with `IDomainEventHandler<T>` in every Application event handler. The method signature keeps the same shape:

```csharp
internal sealed class BookingReservedDomainEventHandler
    : IDomainEventHandler<BookingReservedDomainEvent>
{
    public async Task Handle(
        BookingReservedDomainEvent domainEvent,
        CancellationToken cancellationToken)
    {
        // existing logic
    }
}
```

## 3. Domain-event dispatcher

Add `src/Bookify.Infrastructure/DomainEvents/IDomainEventsDispatcher.cs` and `DomainEventsDispatcher.cs`. Full implementation: [references/domain-events-dispatcher.md](references/domain-events-dispatcher.md). The namespace is `Bookify.Infrastructure.DomainEvents` and the event type is `Bookify.Domain.Abstractions.IDomainEvent`.

```csharp
public interface IDomainEventsDispatcher
{
    Task DispatchAsync(
        IEnumerable<IDomainEvent> domainEvents,
        CancellationToken cancellationToken = default);
}
```

Register it in `AddInfrastructure`:

```csharp
services.AddTransient<IDomainEventsDispatcher, DomainEventsDispatcher>();
```

The dispatcher creates a DI scope per event and resolves every `IDomainEventHandler<TEvent>`. Keep Bookify's outbox semantics: the outbox job is still the publisher of record; the dispatcher only replaces `IPublisher`.

## 4. Outbox job

In `ProcessOutboxMessagesJob`, replace `IPublisher` with `IDomainEventsDispatcher`:

```csharp
private readonly IDomainEventsDispatcher _domainEventsDispatcher;

// ...
await _domainEventsDispatcher.DispatchAsync([domainEvent], context.CancellationToken);
```

Remove `using MediatR;`. Do not change the outbox table, retry, or transaction behavior.

## 5. Controllers

Replace `ISender` with direct handler injection. A controller with a few actions injects the interfaces it needs:

```csharp
public class BookingsController : ControllerBase
{
    private readonly ICommandHandler<ReserveBookingCommand, Guid> _reserveBookingHandler;
    private readonly IQueryHandler<GetBookingQuery, BookingResponse> _getBookingHandler;

    public BookingsController(
        ICommandHandler<ReserveBookingCommand, Guid> reserveBookingHandler,
        IQueryHandler<GetBookingQuery, BookingResponse> getBookingHandler)
    {
        _reserveBookingHandler = reserveBookingHandler;
        _getBookingHandler = getBookingHandler;
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetBooking(Guid id, CancellationToken cancellationToken)
    {
        Result<BookingResponse> result = await _getBookingHandler.Handle(
            new GetBookingQuery(id),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : NotFound();
    }
}
```

The handler interfaces are public even though the implementations are internal, so this compiles. If a controller grows past a handful of handlers, add a thin project-owned dispatcher; do not pull MediatR back in.

## 6. Application registration

Add `Scrutor` to `Bookify.Application.csproj`, remove `MediatR`, and replace `AddMediatR` in `Application/DependencyInjection.cs`. Step 7 creates the decorator types referenced below; do that step first if you are following the code blocks in order.

```csharp
using Bookify.Application.Abstractions.Behaviors;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Bookify.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.Scan(scan => scan.FromAssembliesOf(typeof(DependencyInjection))
            .AddClasses(classes => classes.AssignableTo(typeof(ICommandHandler<>)), publicOnly: false)
                .AsImplementedInterfaces()
                .WithScopedLifetime()
            .AddClasses(classes => classes.AssignableTo(typeof(ICommandHandler<,>)), publicOnly: false)
                .AsImplementedInterfaces()
                .WithScopedLifetime()
            .AddClasses(classes => classes.AssignableTo(typeof(IQueryHandler<,>)), publicOnly: false)
                .AsImplementedInterfaces()
                .WithScopedLifetime()
            .AddClasses(classes => classes.AssignableTo(typeof(IDomainEventHandler<>)), publicOnly: false)
                .AsImplementedInterfaces()
                .WithScopedLifetime());

        services.Decorate(typeof(ICommandHandler<>), typeof(ValidationDecorator.CommandBaseHandler<>));
        services.Decorate(typeof(ICommandHandler<,>), typeof(ValidationDecorator.CommandHandler<,>));

        services.Decorate(typeof(IQueryHandler<,>), typeof(QueryCachingDecorator<,>));

        services.Decorate(typeof(ICommandHandler<>), typeof(LoggingDecorator.CommandBaseHandler<>));
        services.Decorate(typeof(ICommandHandler<,>), typeof(LoggingDecorator.CommandHandler<,>));
        services.Decorate(typeof(IQueryHandler<,>), typeof(LoggingDecorator.QueryHandler<,>));

        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        services.AddTransient<PricingService>();

        return services;
    }
}
```

Decorator order matters: the last `Decorate` is the outermost wrapper. For commands the order is logging → validation → handler; for queries it is logging → caching → handler. The `QueryCachingDecorator` keeps `GetBookingQuery` caching alive — do not drop it while removing the MediatR behavior.

## 7. Behaviors → decorators

Replace the three MediatR `IPipelineBehavior` classes with decorators. Full implementations: [references/decorators.md](references/decorators.md).

- `ValidationDecorator` — resolves `IEnumerable<IValidator<TCommand>>`, runs them before the inner handler, and throws Bookify's `ValidationException` on failure.
- `LoggingDecorator` — logs start/completion and the `Result` error with `LogContext`.
- `QueryCachingDecorator` — if the query is not `ICachedQuery`, delegate; otherwise read/write `ICacheService` exactly as today.

Keep Bookify's existing `ValidationException` contract (400 ProblemDetails via the middleware) unless the user explicitly wants the reference's Result-based validation errors. The handler style and registration are the point; changing the HTTP contract is a separate decision. Do not delete `QueryCachingBehavior.cs` until `QueryCachingDecorator` is registered and the cached `GetBookingQuery` still hits.

## 8. Tests

- Unit tests instantiate handlers directly; they need no change except any `using MediatR;`.
- `BaseIntegrationTest` currently exposes `Sender`. Replace it with the scope/service provider, then resolve the handler interface explicitly:

```csharp
using Bookify.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

public abstract class BaseIntegrationTest : IClassFixture<IntegrationTestWebAppFactory>
{
    private readonly IServiceScope _scope;

    protected readonly ApplicationDbContext DbContext;

    protected BaseIntegrationTest(IntegrationTestWebAppFactory factory)
    {
        _scope = factory.Services.CreateScope();

        DbContext = _scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    }

    protected T GetHandler<T>() where T : notnull =>
        _scope.ServiceProvider.GetRequiredService<T>();
}
```

Usage:

```csharp
IQueryHandler<SearchApartmentsQuery, IReadOnlyList<ApartmentResponse>> handler =
    GetHandler<IQueryHandler<SearchApartmentsQuery, IReadOnlyList<ApartmentResponse>>>();

Result<IReadOnlyList<ApartmentResponse>> result = await handler.Handle(query, default);
```

- Existing integration call sites must be updated after the base change: `Bookings/ConfirmBookingTests.cs`, `Bookings/GetBookingTests.cs`, and `Apartments/SearchApartmentsTests.cs` (two calls). Replace `Sender.Send(x)` with the matching `GetHandler<ICommandHandler<...>>()` / `GetHandler<IQueryHandler<...>>()` call.
- Functional tests use HTTP and need no change.
- Architecture tests: `test/Bookify.ArchitectureTests/Infrastructure/BaseTest.cs` uses `typeof(IBaseCommand).Assembly`. After deleting `IBaseCommand`, change it to `typeof(ICommand).Assembly` (from `Bookify.Application.Abstractions.Messaging`). The handler/validator naming tests keep working.

## 9. Remove the packages

- Remove `MediatR` from `Bookify.Application.csproj`.
- Remove `MediatR.Contracts` from `Bookify.Domain.csproj`.
- Add `Scrutor` to `Bookify.Application.csproj`.
- Delete `LoggingBehavior.cs`, `ValidationBehavior.cs`, and `QueryCachingBehavior.cs` only after the decorators are registered and verified (especially the `GetBookingQuery` cache hit).
- Update `ArchitectureTests/Infrastructure/BaseTest.cs` as described in step 8.
- Search again; the only allowed hits are historical docs/migrations.

## 10. Verify

```bash
grep -rn "MediatR\|ISender\|IPublisher\|IPipelineBehavior\|INotificationHandler" src test --include="*.cs" --include="*.csproj"
dotnet build Bookify.sln
dotnet test Bookify.sln        # Docker required
```

- Confirm each command/query still resolves through its decorator chain.
- Confirm a domain event is still written to `outbox_messages` and dispatched by the Quartz job.
- Confirm a validation failure still returns 400 and a domain failure still returns the same controller response.
- Update `CLAUDE.md`, `.claude/skills/add-feature`, `.claude/skills/add-entity`, `.claude/skills/add-tests`, and `.claude/skills/ca-review` if the migration changes any path or registration detail.

## Reference

Self-contained copies in this skill:

- [references/messaging-abstractions.md](references/messaging-abstractions.md)
- [references/decorators.md](references/decorators.md)
- [references/domain-events-dispatcher.md](references/domain-events-dispatcher.md)

External reference repo (outside Bookify; use only as a model):

- `file:///c:/Users/mefar/Downloads/clean-architecture/src/Application/Abstractions/Messaging/`
- `file:///c:/Users/mefar/Downloads/clean-architecture/src/Application/DependencyInjection.cs`
- `file:///c:/Users/mefar/Downloads/clean-architecture/src/Application/Abstractions/Behaviors/`
- `file:///c:/Users/mefar/Downloads/clean-architecture/src/Infrastructure/DomainEvents/`
- `file:///c:/Users/mefar/Downloads/clean-architecture/src/Web.Api/Endpoints/Todos/Create.cs`
